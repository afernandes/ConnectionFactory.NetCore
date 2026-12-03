using System.Data.Common;
using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace TramaSql;

internal sealed class CommandLease : IDisposable, IAsyncDisposable, ISqlParameterSink
{
    private readonly Activity? _activity;
    private readonly string _operation;
    private readonly ILogger? _logger;
    private readonly SessionOptions _sessionOptions;
    private readonly bool _completeOutputsPerItem;
    private List<(TramaSqlParameter Target, DbParameter Bound)>? _outputs;
    private bool _disposed;

    internal DbCommand Command { get; }
    internal bool Strict { get; }
    internal bool HasFailed { get; private set; }
    internal TypeConverters? Converters => _sessionOptions.Converters;

    internal CommandLease(TramaSqlConnection session, Sql sql, QueryOptions? options, string operation,
        ILogger? logger = null, bool completeOutputsPerItem = false)
    {
        ArgumentNullException.ThrowIfNull(sql);
        _operation = options?.OperationName ?? operation;
        _sessionOptions = session.Options;
        _logger = logger ?? _sessionOptions.Logger;
        _completeOutputsPerItem = completeOutputsPerItem;
        Strict = options?.MappingOverride ?? _sessionOptions.StrictMapping;
        Command = session.Connection.CreateCommand();
        try
        {
            _activity = TramaSqlDiagnostics.Source.CreateActivity(_operation, ActivityKind.Client);
            _activity?.Start();
            // SqlClient formats trace messages even when assigning the existing defaults.
            bool sqlServer = session.Provider.IsSqlServer;
            if (!sqlServer || Command.CommandType != sql.CommandType)
                Command.CommandType = sql.CommandType;
            session.Provider.ConfigureCommand(Command);
            var transaction = session.GetTransaction(Command);
            if (!sqlServer || transaction != null || Command.Transaction != null)
                Command.Transaction = transaction;
            if (options?.CommandTimeout is int timeout)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(timeout);
                Command.CommandTimeout = timeout;
            }

            Command.CommandText = sql.Bind(this, session.Dialect);
            _sessionOptions.ConfigureCommand?.Invoke(Command);
            if (_logger?.IsEnabled(LogLevel.Debug) == true)
                _logger.LogDebug("Executing {Operation}", _operation);
        }
        catch (Exception error)
        {
            // Parameter creation or command configuration failed before execution.
            _outputs = null;
            Fail(error);
            Dispose();
            throw;
        }
    }

    void ISqlParameterSink.BindInput(string name, object? value, ISqlDialect dialect) =>
        SqlCommandBinding.AddInput(Command, _sessionOptions, dialect, name, value);

    void ISqlParameterSink.Bind(TramaSqlParameter parameter, ISqlDialect dialect) =>
        SqlCommandBinding.AddParameter(Command, _sessionOptions, dialect, parameter, ref _outputs);

    internal void BindNext(object? parameters, ISqlDialect dialect)
    {
        Command.Parameters.Clear();
        ParameterBinder.Bind(parameters, this, dialect);
    }

    internal void CompleteItem()
    {
        SqlCommandBinding.CopyOutputs(_outputs);
        _outputs?.Clear();
    }

    internal void Fail(Exception error)
    {
        HasFailed = true;
        try
        {
            error.Data["TramaSql.Operation"] = _operation;
            _activity?.SetStatus(ActivityStatusCode.Error, error.GetType().Name);
            _activity?.SetTag("error.type", error.GetType().FullName);
            if (_logger?.IsEnabled(LogLevel.Debug) == true)
                _logger.LogDebug("Operation {Operation} ended with {ErrorType}", _operation, error.GetType().Name);
        }
        catch (Exception)
        {
            // A diagnostic callback must not replace the operation's exception.
        }
    }

    private void StopActivity()
    {
        try { _activity?.Dispose(); }
        catch
        {
            // A throwing listener can interrupt Activity.Stop before it restores its parent.
            if (_activity != null && Activity.Current == _activity) Activity.Current = _activity.Parent;
            throw;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            try { if (!_completeOutputsPerItem) SqlCommandBinding.CopyOutputs(_outputs); }
            finally
            {
                try { Command.Dispose(); }
                finally { StopActivity(); }
            }
        }
        catch (Exception) when (HasFailed)
        {
            // Preserve the operation failure after attempting all cleanup.
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            try { if (!_completeOutputsPerItem) SqlCommandBinding.CopyOutputs(_outputs); }
            finally
            {
                try { await Command.DisposeAsync().ConfigureAwait(false); }
                finally { StopActivity(); }
            }
        }
        catch (Exception) when (HasFailed)
        {
            // Preserve the operation failure after attempting all cleanup.
        }
    }
}
