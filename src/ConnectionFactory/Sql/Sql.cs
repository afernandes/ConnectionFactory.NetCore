using System.Collections;
using System.Data;
using System.Data.Common;
using System.Globalization;

namespace ConnectionFactory;

/// <summary>A SQL statement with parameters kept separate from command text.</summary>
public sealed class Sql
{
    private readonly string? _text;
    private readonly object? _parameters;
    private readonly FormattableString? _template;
    internal CommandType CommandType { get; }

    private Sql(string text, object? parameters, CommandType commandType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        _text = text;
        _parameters = parameters;
        CommandType = commandType;
    }

    private Sql(FormattableString template)
    {
        _template = template ?? throw new ArgumentNullException(nameof(template));
        CommandType = CommandType.Text;
    }

    public static Sql Text(string text, object? parameters = null) => new(text, parameters, CommandType.Text);
    public static Sql Procedure(string name, object? parameters = null) => new(name, parameters, CommandType.StoredProcedure);
    public static Sql Interpolated(FormattableString template) => new(template);

    /// <summary>Expands values into a parenthesized parameter list for IN or NOT IN.</summary>
    public static SqlList List(IEnumerable values) => new(values);

    /// <summary>Binds this statement to a fresh, caller-owned command. Close any reader before copying outputs.</summary>
    public SqlCommandBinding BindTo(DbCommand command, ISqlDialect? dialect = null, SessionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(command);
        var connection = command.Connection ?? throw new ArgumentException("The command requires a connection.", nameof(command));
        if (command.Parameters.Count != 0)
            throw new ArgumentException("Use a command with an empty parameter collection.", nameof(command));

        var provider = ProviderBehavior.For(connection);
        options ??= SessionOptions.Default;
        var binding = new SqlCommandBinding(command, options);
        command.CommandType = CommandType;
        provider.ConfigureCommand(command);
        command.CommandText = Bind(binding, dialect ?? provider.Dialect);
        options.ConfigureCommand?.Invoke(command);
        return binding;
    }

    internal static Sql Legacy(CfCommandType type, string text, object? parameters) =>
        new(text, parameters, (CommandType)type);

    internal string Bind(ISqlParameterSink command, ISqlDialect dialect)
    {
        if (_template is null)
        {
            ParameterBinder.Bind(_parameters, command, dialect);
            return _text!;
        }

        int counter = 0;
        return Render(command, dialect, ref counter);
    }

    private string Render(ISqlParameterSink command, ISqlDialect dialect, ref int counter)
    {
        if (_template is null)
        {
            if (_parameters != null || CommandType != CommandType.Text)
                throw new ArgumentException("Compose parameterized fragments using Sql.Interpolated.");
            return _text!;
        }

        var slots = new string[_template.ArgumentCount];
        for (var index = 0; index < slots.Length; index++)
        {
            var value = _template.GetArgument(index);
            if (value is Sql fragment)
                slots[index] = fragment.Render(command, dialect, ref counter);
            else if (value is SqlList list)
                slots[index] = RenderList(command, dialect, list, ref counter);
            else
                slots[index] = BindValue(command, dialect, value, ref counter);
        }

        return string.Format(CultureInfo.InvariantCulture, _template.Format, slots);
    }

    private static string RenderList(ISqlParameterSink command, ISqlDialect dialect, SqlList list, ref int counter)
    {
        if (list.Values.Count == 0)
        {
            if (dialect.EmptySetSql is { } emptySet) return emptySet;
            var column = list.EmptySetParameter is { } value ? BindValue(command, dialect, value, ref counter) : "NULL";
            return $"(SELECT {column} WHERE 1=0)";
        }

        var names = new string[list.Values.Count];
        for (int i = 0; i < names.Length; i++)
            names[i] = BindValue(command, dialect, list.Values[i], ref counter);
        return $"({string.Join(", ", names)})";
    }

    private static string BindValue(ISqlParameterSink command, ISqlDialect dialect, object? value, ref int counter)
    {
        var name = $"p{counter++}";
        command.BindInput(name, value, dialect);
        return dialect.CreateParameterName(name);
    }
}
