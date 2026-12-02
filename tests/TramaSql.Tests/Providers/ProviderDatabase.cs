using System.Data.Common;
using DuckDB.NET.Data;
using FirebirdSql.Data.FirebirdClient;
using Oracle.ManagedDataAccess.Client;
#if SQLCE
using System.Data.SqlServerCe;
#endif

namespace TramaSql.Tests;

internal sealed class ProviderDatabase : IAsyncDisposable
{
    private readonly string? _file;
    internal TramaSqlConnection Session { get; }
    internal string Table { get; } = "cf" + Guid.NewGuid().ToString("N")[..16];

    private ProviderDatabase(DbConnection connection, string? file = null)
    {
        Session = new TramaSqlConnection(connection);
        _file = file;
    }

    internal static async Task<ProviderDatabase> OpenAsync(string provider)
    {
        var db = provider switch
        {
            "DuckDB" => new ProviderDatabase(new DuckDBConnection("Data Source=:memory:")),
            "Firebird" => new ProviderDatabase(new FbConnection(Environment.GetEnvironmentVariable("TRAMASQL_TEST_FIREBIRD"))),
            "Oracle" or "OracleXE" => new ProviderDatabase(new OracleConnection(
                Environment.GetEnvironmentVariable("TRAMASQL_TEST_" + provider.ToUpperInvariant()))
            { BindByName = false }),
#if SQLCE
            "Compact" => CreateCompact(),
#endif
            _ => throw new ArgumentOutOfRangeException(nameof(provider))
        };
        try
        {
            string textType = provider == "Compact" ? "nvarchar(40)" : "varchar(40)";
            await db.Session.ExecuteAsync($"CREATE TABLE {db.Table} (id int PRIMARY KEY, nome {textType})");
            return db;
        }
        catch
        {
            await db.CloseAsync();
            throw;
        }
    }

#if SQLCE
    private static ProviderDatabase CreateCompact()
    {
        var file = Path.Combine(Path.GetTempPath(), $"tramasql-{Guid.NewGuid():N}.sdf");
        var cs = new SqlCeConnectionStringBuilder { DataSource = file }.ConnectionString;
        using var engine = new SqlCeEngine(cs);
        engine.CreateDatabase();
        return new ProviderDatabase(new SqlCeConnection(cs), file);
    }
#endif

    public async ValueTask DisposeAsync()
    {
        try { await Session.ExecuteAsync($"DROP TABLE {Table}"); }
        finally { await CloseAsync(); }
    }

    private async Task CloseAsync()
    {
        try { await Session.DisposeAsync(); }
        finally { if (_file != null) File.Delete(_file); }
    }
}
