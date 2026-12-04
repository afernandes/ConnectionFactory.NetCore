using System.Data.Common;
using Dapper;

[DapperAot]
internal static class GeneratedWrites
{
    internal static DbDataReader Reader(Small[] rows, string[] fields) => TypeAccessor.CreateDataReader(rows, fields);
    internal static DbDataReader Reader(Wide[] rows, string[] fields) => TypeAccessor.CreateDataReader(rows, fields);

    [BatchSize(0)]
    internal static int Single(DbConnection db, string sql, Small[] items, DbTransaction tx) =>
        db.Execute(sql, items, tx);

    [BatchSize(0)]
    internal static int Single(DbConnection db, string sql, Wide[] items, DbTransaction tx) =>
        db.Execute(sql, items, tx);

    [BatchSize(250)]
    internal static int Execute(DbConnection db, string sql, Small[] items, DbTransaction tx) =>
        db.Execute(sql, items, tx);

    [BatchSize(250)]
    internal static int Execute(DbConnection db, string sql, Wide[] items, DbTransaction tx) =>
        db.Execute(sql, items, tx);
}
