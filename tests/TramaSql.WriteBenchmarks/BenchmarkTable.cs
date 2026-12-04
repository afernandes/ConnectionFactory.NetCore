using Microsoft.Data.SqlClient;
using TramaSql;
using System.Data.Common;

/// <summary>Creates one uniquely named table in a scratch SQL Server database.</summary>
internal sealed class BenchmarkTable : IDisposable
{
    private readonly DbConnection _connection;
    internal string Name { get; } = "Bench" + Guid.NewGuid().ToString("N");

    internal BenchmarkTable(DbConnection connection, bool tracked, string additionalColumns)
    {
        _connection = connection;
        using var tx = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText = $"CREATE TABLE {Name} (id int PRIMARY KEY, valor int{additionalColumns})";
        if (tracked) command.CommandText += $"; ALTER TABLE {Name} ENABLE CHANGE_TRACKING";
        command.ExecuteNonQuery();
        tx.Commit();
    }

    internal void Verify()
    {
        using var db = new TramaSqlConnection(_connection, null, leaveOpen: true);
        var map = BulkMap.For<int>().Table(Name).Key(x => 1, "id").Column(x => x, "valor");
        db.Upsert(map, 1);
        db.Upsert(map, 2);
        db.Execute(Sql.Text($"DROP TABLE {Name}"));
        db.Execute(Sql.Text($"CREATE TABLE {Name}(id int, valor int PRIMARY KEY); ALTER TABLE {Name} ENABLE CHANGE_TRACKING"));
        try
        {
            db.Upsert(map, 3);
            throw new InvalidOperationException("The prepared command accepted a different primary key.");
        }
        catch (SqlException error) when (error.Number == 22111)
        {
            if (db.QuerySingle<int>(Sql.Text($"SELECT COUNT(*) FROM {Name}")) != 0)
                throw new InvalidOperationException("Unexpected row after changing the key.");
        }
    }

    public void Dispose()
    {
        using var command = _connection.CreateCommand();
        command.CommandText = $"DROP TABLE {Name}";
        command.ExecuteNonQuery();
    }
}
