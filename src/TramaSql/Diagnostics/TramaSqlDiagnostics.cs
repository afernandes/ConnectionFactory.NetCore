using System.Diagnostics;

namespace TramaSql;

public static class TramaSqlDiagnostics
{
    public const string SourceName = "TramaSql";
    internal static readonly ActivitySource Source = new(SourceName);
}
