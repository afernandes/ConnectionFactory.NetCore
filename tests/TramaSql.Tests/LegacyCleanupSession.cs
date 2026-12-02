using System.Data;
using System.Data.Common;

namespace TramaSql.Tests;

internal sealed class LegacyCleanupSession(DbConnection db) : TramaSqlConnection(db, null, leaveOpen: true)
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
