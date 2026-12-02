using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace ConnectionFactory.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class InterpolatedSqlAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Rule = new(
        "CF0001", "Parameterize interpolated SQL",
        "Use SQL parameters or an explicit interpolated API when passing interpolated values to '{0}'",
        "Usage", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var command = start.Compilation.GetTypeByMetadataName("ConnectionFactory.CfCommand");
            var connection = start.Compilation.GetTypeByMetadataName("ConnectionFactory.CfConnection");
            var session = start.Compilation.GetTypeByMetadataName("ConnectionFactory.ICfConnection");
            var sql = start.Compilation.GetTypeByMetadataName("ConnectionFactory.Sql");
            var extensions = start.Compilation.GetTypeByMetadataName("ConnectionFactory.CfExtensions");
            if (command == null || connection == null || sql == null) return;

            start.RegisterOperationAction(action =>
            {
                var invocation = (IInvocationOperation)action.Operation;
                var target = invocation.TargetMethod;
                var owner = target.ContainingType;
                var symbols = SymbolEqualityComparer.Default;
                if (!symbols.Equals(owner, command) && !symbols.Equals(owner, connection) && !symbols.Equals(owner, session)
                    && !symbols.Equals(owner, sql) && !symbols.Equals(owner, extensions)) return;

                foreach (var argument in invocation.Arguments)
                {
                    if (argument.Parameter?.Type.SpecialType != SpecialType.System_String
                        || argument.Parameter.Name is not ("sql" or "cmdText" or "text")) continue;

                    var value = argument.Value;
                    while (value is IConversionOperation conversion) value = conversion.Operand;
                    if (value is IInterpolatedStringOperation interpolation
                        && interpolation.Parts.Any(part => part is IInterpolationOperation))
                    {
                        action.ReportDiagnostic(Diagnostic.Create(Rule, value.Syntax.GetLocation(), target.Name));
                    }
                }
            }, OperationKind.Invocation);
        });
    }
}
