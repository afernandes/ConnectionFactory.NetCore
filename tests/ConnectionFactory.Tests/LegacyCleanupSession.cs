using System.Data;
using System.Data.Common;

namespace ConnectionFactory.Tests;

internal sealed class LegacyCleanupSession(DbConnection db) : CfConnection(db, null, leaveOpen: true)
{
    internal int CleanupCount { get; private set; }
    internal ConnectionState StateDuringCleanup { get; private set; }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CleanupCount++;
            StateDuringCleanup = State;
        }
        base.Dispose(disposing);
    }
}
