using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace ConnectionFactory.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CollectionParameterAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Rule = new(
        "CF0002", "Use an explicit batch for a collection of rows",
        "Use ExecuteMany or ExecuteManyAsync to execute a command per item",
        "Usage", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var session = start.Compilation.GetTypeByMetadataName("ConnectionFactory.CfConnection");
            var parameter = start.Compilation.GetTypeByMetadataName("ConnectionFactory.CfParameter");
            if (session == null || parameter == null) return;

            var compilation = start.Compilation;
            var enumerable = compilation.GetSpecialType(SpecialType.System_Collections_IEnumerable);
            var genericEnumerable = compilation.GetSpecialType(SpecialType.System_Collections_Generic_IEnumerable_T);
            var parameters = genericEnumerable.Construct(parameter);
            var dictionary = compilation.GetTypeByMetadataName("System.Collections.IDictionary");
            var pair = compilation.GetTypeByMetadataName("System.Collections.Generic.KeyValuePair`2");
            if (dictionary == null || pair == null) return;
            var pairs = genericEnumerable.Construct(pair.Construct(compilation.GetSpecialType(SpecialType.System_String),
                compilation.GetSpecialType(SpecialType.System_Object)));

            start.RegisterOperationAction(action =>
            {
                var call = (IInvocationOperation)action.Operation;
                if (call.TargetMethod.Name is not ("Execute" or "ExecuteAsync") ||
                    !SymbolEqualityComparer.Default.Equals(call.TargetMethod.ContainingType, session)) return;

                var value = call.Arguments.FirstOrDefault(arg => arg.Parameter?.Name == "param")?.Value;
                while (value is IConversionOperation conversion && conversion.IsImplicit) value = conversion.Operand;
                if (value?.Type is not { } type || type.TypeKind == TypeKind.Dynamic ||
                    !compilation.ClassifyCommonConversion(type, enumerable).IsImplicit ||
                    compilation.ClassifyCommonConversion(type, parameters).IsImplicit ||
                    compilation.ClassifyCommonConversion(type, dictionary).IsImplicit ||
                    compilation.ClassifyCommonConversion(type, pairs).IsImplicit) return;
                action.ReportDiagnostic(Diagnostic.Create(Rule, value.Syntax.GetLocation()));
            }, OperationKind.Invocation);
        });
    }
}
