using System.Data.Common;
using Dapper;

namespace ConnectionFactory.PerformanceTests;

internal static class MappingExperiment
{
    internal static void Compare(DbConnection db, CfConnection session)
    {
        const string recordSql = "SELECT CAST(3 AS BIGINT) AS Id, 'Ana' AS Nome";
        const string aliasSql = "SELECT CAST(3 AS BIGINT) AS codigo, 'Ana' AS Nome";
        const string partialSql = "SELECT CAST(3 AS BIGINT) AS Id";
        var strict = new QueryOptions { StrictMapping = true };
        var expected = new PedidoIdentificado(3, "Ana");
        if (db.QuerySingle<PedidoIdentificado>(recordSql) != expected ||
            session.QuerySingle<PedidoIdentificado>(Sql.Text(aliasSql), strict) != expected)
            throw new InvalidOperationException("Record divergente.");

        Report("Dapper com alias [Column]", () => db.QuerySingle<PedidoIdentificado>(aliasSql));
        Report("Dapper com POCO parcial", () => db.QuerySingle<PedidoLinha>(partialSql).Nome);
        Report("ConnectionFactory compatível com POCO parcial", () => session.QuerySingle<PedidoLinha>(partialSql).Nome);
        Report("ConnectionFactory estrito com POCO parcial", () => session.QuerySingle<PedidoLinha>(Sql.Text(partialSql), strict).Nome);
    }

    private static void Report(string scenario, Func<object> query)
    {
        try { Console.WriteLine($"{scenario} = '{query()}'"); }
        catch (Exception error) when (error is InvalidOperationException or CfException)
        {
            Console.WriteLine($"{scenario} = {error.GetType().Name}, {error.Message}");
        }
    }
}
