using System.Data.Common;

namespace TramaSql.Tests;

internal sealed class AsyncCleanupSession(DbConnection connection, bool throwOnCleanup, bool throwOnSyncCleanup = false)
    : TramaSqlConnection(connection, null, leaveOpen: true)
{
    internal List<string> CleanupOrder { get; } = [];

    protected override async ValueTask DisposeAsyncCore()
    {
        await Task.Yield();
        CleanupOrder.Add("async");
        if (throwOnCleanup) throw new InvalidOperationException("cleanup");
        await base.DisposeAsyncCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CleanupOrder.Add("sync");
            if (throwOnSyncCleanup) throw new InvalidOperationException("sync cleanup");
        }
        base.Dispose(disposing);
    }
}
