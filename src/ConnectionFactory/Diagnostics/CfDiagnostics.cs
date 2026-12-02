using System.Diagnostics;

namespace ConnectionFactory;

public static class CfDiagnostics
{
    public const string SourceName = "ConnectionFactory.NetCore";
    internal static readonly ActivitySource Source = new(SourceName);
}
