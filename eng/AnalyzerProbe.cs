using TramaSql;

internal static class AnalyzerProbe
{
    internal static void Check(TramaSqlCommand command, TramaSqlConnection session, int id)
    {
        _ = command.QueryFirst<int>($"SELECT {id}"); // TRAMASQL0001
        _ = command.ExecuteAsync(sql: $"SELECT {id}"); // TRAMASQL0001
        _ = session.Query<int>($"SELECT {id}"); // TRAMASQL0001
        _ = Sql.Text($"SELECT {id}"); // TRAMASQL0001
        _ = command.QueryFirstInterpolated<int>($"SELECT {id}");
        _ = command.QueryFirst<int>((FormattableString)$"SELECT {id}");
        _ = session.Query<int>(Sql.Interpolated($"SELECT {id}"));
        _ = Sql.Text("SELECT @id", new { id });
        _ = command.QueryFirst<int>("SELECT 1");
        var rows = new[] { new { id }, new { id } };
        ITramaSqlConnection contract = session;
        _ = contract.ExecuteMany($"INSERT INTO t VALUES ({id})", rows); // TRAMASQL0001
        _ = session.Execute("INSERT INTO t VALUES (@id)", rows); // TRAMASQL0002
        _ = session.ExecuteAsync("INSERT INTO t VALUES (@id)", rows); // TRAMASQL0002
        _ = session.ExecuteMany("INSERT INTO t VALUES (@id)", rows);
        _ = session.Execute("SELECT @id", new[] { new TramaSqlParameter("id", id) });
        _ = string.Concat($"SELECT {id}");
    }
}
