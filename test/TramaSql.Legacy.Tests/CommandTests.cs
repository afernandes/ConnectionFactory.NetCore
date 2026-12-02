using TramaSql;
using Microsoft.Data.Sqlite;
using Xunit;

namespace TramaSql.Legacy.Tests;

public class CommandTests
{
    [Fact]
    public void ScalarOpensProvidedConnectionAndAllowsOmittedParameters()
    {
        using var database = new SqliteConnection("Data Source=:memory:");
        using var connection = new TramaSqlConnection(database);
        using var command = connection.CreateTramaSqlCommand();

        Assert.Equal(42L, command.ExecuteScalar<long>(TramaSqlCommandType.Text, "SELECT 42"));
        Assert.Equal("Data Source=:memory:", database.ConnectionString);
    }

    [Fact]
    public void NonQueryAndReaderPreserveParameterizedValuesWithLogging()
    {
        using var database = new SqliteConnection("Data Source=:memory:");
        using var connection = new TramaSqlConnection(database);
        using var command = connection.CreateTramaSqlCommand();
        var logger = new RecordingLogger();
        command.Logger = logger;

        command.ExecuteNonQuery(TramaSqlCommandType.Text, "CREATE TABLE items (name TEXT)");
        const string value = "quote ' ; SELECT 1 --";
        Assert.Equal(1, command.ExecuteNonQuery(TramaSqlCommandType.Text,
            "INSERT INTO items VALUES (@name)", new { name = value }));

        using var reader = command.ExecuteReader(TramaSqlCommandType.Text, "SELECT name FROM items");
        Assert.True(reader.Read());
        Assert.Equal(value, reader.GetString(0));
        Assert.False(reader.Read());
        Assert.Contains("Executing Execute", logger.Messages);
        Assert.Contains("Executing ExecuteReader", logger.Messages);
        Assert.DoesNotContain(logger.Messages, message => message.Contains(value));
    }

    [Fact]
    public void LoggingDoesNotEnumerateADeferredParameterSequence()
    {
        using var database = new SqliteConnection("Data Source=:memory:");
        using var connection = new TramaSqlConnection(database);
        using var command = connection.CreateTramaSqlCommand();
        command.Logger = new RecordingLogger();
        var enumerations = 0;
        IEnumerable<TramaSqlParameter> Parameters()
        {
            if (++enumerations > 1) throw new InvalidOperationException("Parameters were consumed twice.");
            yield return new TramaSqlParameter("value", 42L);
        }

        Assert.Equal(42L, command.ExecuteScalar<long>(TramaSqlCommandType.Text, "SELECT @value", Parameters()));
        Assert.Equal(1, enumerations);
    }

    [Fact]
    public void ScalarMapsDatabaseNullToDefault()
    {
        using var database = new SqliteConnection("Data Source=:memory:");
        using var connection = new TramaSqlConnection(database);
        using var command = connection.CreateTramaSqlCommand();
        Assert.Null(command.ExecuteScalar<string>(TramaSqlCommandType.Text, "SELECT NULL"));
    }

    [Theory]
    [InlineData("nonquery")]
    [InlineData("scalar")]
    [InlineData("reader")]
    public void ErrorLoggingPreservesDatabaseErrorsWithDeferredParameters(string operation)
    {
        using var database = new SqliteConnection("Data Source=:memory:");
        using var connection = new TramaSqlConnection(database);
        using var command = connection.CreateTramaSqlCommand();
        var logger = new RecordingLogger();
        command.Logger = logger;
        var enumerations = 0;
        IEnumerable<TramaSqlParameter> Parameters()
        {
            if (++enumerations > 1) throw new InvalidOperationException("Parameters were consumed twice.");
            yield return new TramaSqlParameter("value", 42L);
        }

        const string sql = "SELECT @value FROM missing";
        var error = Assert.Throws<SqliteException>(() =>
        {
            switch (operation)
            {
                case "nonquery": command.ExecuteNonQuery(TramaSqlCommandType.Text, sql, Parameters()); break;
                case "scalar": command.ExecuteScalar<long>(TramaSqlCommandType.Text, sql, Parameters()); break;
                case "reader": using (command.ExecuteReader(TramaSqlCommandType.Text, sql, Parameters())) { } break;
            }
        });
        Assert.Equal(1, error.SqliteErrorCode);
        Assert.Contains(logger.Messages, message => message.Contains(nameof(SqliteException)));
        Assert.Equal(1, enumerations);
    }

    [Fact]
    public void QueryMapsNamedColumnsToObjects()
    {
        using var database = new SqliteConnection("Data Source=:memory:");
        using var connection = new TramaSqlConnection(database);
        using var command = connection.CreateTramaSqlCommand();
        var rows = command.QueryForList<Item>("SELECT 7 AS Id, 'example' AS Name");
        var item = Assert.Single(rows);
        Assert.Equal(7L, item.Id);
        Assert.Equal("example", item.Name);
    }

    [Fact]
    public void InvalidSqlRetainsProviderException()
    {
        using var database = new SqliteConnection("Data Source=:memory:");
        using var connection = new TramaSqlConnection(database);
        using var command = connection.CreateTramaSqlCommand();
        var error = Assert.Throws<SqliteException>(() =>
            command.ExecuteNonQuery(TramaSqlCommandType.Text, "INSERT INTO missing VALUES (1)"));
        Assert.Equal(1, error.SqliteErrorCode);
    }
}
