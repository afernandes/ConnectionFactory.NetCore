using Microsoft.Data.Sqlite;

namespace ConnectionFactory.Tests;

internal sealed class CountingSqliteConnection() : SqliteConnection("Data Source=:memory:")
{
    public int DisposeCount { get; private set; }
    public int CommandsDisposed { get; private set; }

    protected override System.Data.Common.DbCommand CreateDbCommand()
    {
        var command = base.CreateDbCommand();
        command.Disposed += (_, _) => CommandsDisposed++;
        return command;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) DisposeCount++;
        base.Dispose(disposing);
    }
}
