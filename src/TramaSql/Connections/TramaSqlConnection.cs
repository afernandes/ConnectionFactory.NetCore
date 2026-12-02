using System.Data;
using System.Data.Common;

namespace TramaSql;

public partial class TramaSqlConnection : ITramaSqlConnection
{
    private DbConnection? _connection;
    private DbTransaction? _transaction;
    private bool _borrowsTransaction;
    internal ProviderBehavior Provider { get; }
    private readonly bool _leaveOpen;
    private bool _openedHere;
    private const int SyncDispose = 1;
    private const int AsyncDispose = 2;
    private int _disposeMode;

    public TramaSqlConnection(DbConnection connection) : this(connection, null) { }
    public TramaSqlConnection(DbConnection connection, ISqlDialect? dialect) : this(connection, dialect, leaveOpen: false) { }

    public TramaSqlConnection(DbConnection connection, ISqlDialect? dialect, bool leaveOpen)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        Provider = ProviderBehavior.For(connection);
        Dialect = dialect ?? Provider.Dialect;
        _leaveOpen = leaveOpen;
    }

    /// <summary>Uses a caller-owned open connection and local transaction for the lifetime of this session.</summary>
    public static TramaSqlConnection FromTransaction(DbConnection connection, DbTransaction transaction,
        SessionOptions? options = null, ISqlDialect? dialect = null)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        var session = new TramaSqlConnection(connection, dialect, leaveOpen: true) { Options = options ?? SessionOptions.Default };
        if (!ReferenceEquals(transaction.Connection, connection) || !session.IsTransactionActive(transaction, null))
            throw new ArgumentException("Expected an active transaction from the supplied connection.", nameof(transaction));
        session._transaction = transaction;
        session._borrowsTransaction = true;
        return session;
    }

    public SessionOptions Options { get; init; } = SessionOptions.Default;
    public DbConnection Connection => _connection ?? throw new ObjectDisposedException(nameof(TramaSqlConnection));
    public ConnectionState State => _connection?.State ?? ConnectionState.Closed;
    public ISqlDialect Dialect { get; }

    public DbTransaction? Transaction => GetTransaction(null);

    private bool IsTransactionActive(DbTransaction transaction, DbCommand? command) =>
        (Options.TransactionStateInspector ?? Provider).IsActive(transaction, Connection, command);

    internal DbTransaction? GetTransaction(DbCommand? command)
    {
        if (_transaction != null && !IsTransactionActive(_transaction, command))
        {
            if (_borrowsTransaction)
                throw new InvalidOperationException("The external transaction has ended.");
            _transaction = null;
        }
        return _transaction;
    }

    public void Open()
    {
        if (Connection.State != ConnectionState.Closed) return;
        if (_borrowsTransaction) throw new InvalidOperationException("The external transaction connection is closed.");
        Connection.Open();
        _openedHere = true;
    }

    public async Task OpenAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Connection.State != ConnectionState.Closed) return;
        if (_borrowsTransaction) throw new InvalidOperationException("The external transaction connection is closed.");
        await Connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        _openedHere = true;
    }

    public DbTransaction BeginTransaction(IsolationLevel isolationLevel = IsolationLevel.Unspecified)
    {
        EnsureNoTransaction();
        Open();
        return _transaction = Connection.BeginTransaction(isolationLevel);
    }

    public async Task<DbTransaction> BeginTransactionAsync(IsolationLevel isolationLevel = IsolationLevel.Unspecified,
        CancellationToken cancellationToken = default)
    {
        EnsureNoTransaction();
        await OpenAsync(cancellationToken).ConfigureAwait(false);
        return _transaction = await Connection.BeginTransactionAsync(isolationLevel, cancellationToken).ConfigureAwait(false);
    }

    private void EnsureNoTransaction()
    {
        if (Transaction != null) throw new InvalidOperationException("The session already has an active transaction.");
    }

    public TramaSqlTransaction CreateTransaction(IsolationLevel isolationLevel = IsolationLevel.Unspecified) =>
        new(BeginTransaction(isolationLevel));

    public async Task<TramaSqlTransaction> CreateTransactionAsync(IsolationLevel isolationLevel = IsolationLevel.Unspecified,
        CancellationToken cancellationToken = default) =>
        new(await BeginTransactionAsync(isolationLevel, cancellationToken).ConfigureAwait(false));

    public TramaSqlCommand CreateTramaSqlCommand(int commandTimeout = -1) => new(this, commandTimeout);

    public void Dispose()
    {
        if (Interlocked.CompareExchange(ref _disposeMode, SyncDispose, 0) != 0) return;
        try { Dispose(true); }
        finally { ReleaseConnection(); }
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing && _disposeMode != AsyncDispose) ReleaseConnection();
    }

    private void ReleaseConnection()
    {
        var connection = _connection;
        if (connection == null) return;
        try { if (!_borrowsTransaction) _transaction?.Dispose(); }
        finally
        {
            _transaction = null;
            _connection = null;
            if (!_leaveOpen) connection.Dispose();
            else if (_openedHere) connection.Close();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.CompareExchange(ref _disposeMode, AsyncDispose, 0) != 0) return;
        try
        {
            await DisposeAsyncCore().ConfigureAwait(false);
        }
        finally
        {
            // Existing overrides can still use the live connection to release derived resources.
            try { Dispose(true); }
            finally { await ReleaseConnectionAsync().ConfigureAwait(false); }
        }
        GC.SuppressFinalize(this);
    }

    /// <summary>Releases derived asynchronous resources before Dispose(bool) and provider cleanup.</summary>
    protected virtual ValueTask DisposeAsyncCore() => ValueTask.CompletedTask;

    private async ValueTask ReleaseConnectionAsync()
    {
        var connection = _connection;
        if (connection == null) return;
        try
        {
            if (!_borrowsTransaction && _transaction != null) await _transaction.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            _transaction = null;
            _connection = null;
            if (!_leaveOpen) await connection.DisposeAsync().ConfigureAwait(false);
            else if (_openedHere) await connection.CloseAsync().ConfigureAwait(false);
        }
    }
}
