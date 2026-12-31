using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Atoll.Analyzers;

/// <summary>
/// Reports <c>[Parameter]</c> string properties passed to <c>WriteHtml</c> without HTML encoding, either directly or
/// as an interpolation hole (ATOLL0006).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UnencodedParameterAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic property that tells the code fix which shape was found.</summary>
    public const string KindProperty = "Kind";

    /// <summary>The argument is the parameter itself: fix by calling <c>WriteText</c>.</summary>
    public const string DirectKind = "Direct";

    /// <summary>The parameter is an interpolation hole: fix by wrapping it in <c>HtmlEncoder.Encode</c>.</summary>
    public const string HoleKind = "Hole";

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(AtollAnalyzerDiagnostics.UnencodedParameter);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var parameter = start.Compilation.GetTypeByMetadataName("Atoll.Components.ParameterAttribute");
            var component = start.Compilation.GetTypeByMetadataName("Atoll.Components.AtollComponent");
            var renderContext = start.Compilation.GetTypeByMetadataName("Atoll.Components.RenderContext");
            if (parameter is null || (component is null && renderContext is null))
            {
                return;
            }

            start.RegisterOperationAction(
                ctx => Analyze(ctx, parameter, component, renderContext),
                OperationKind.Invocation);
        });
    }

    private static void Analyze(
        OperationAnalysisContext context,
        INamedTypeSymbol parameter,
        INamedTypeSymbol? component,
        INamedTypeSymbol? renderContext)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        if (method.Name != "WriteHtml" || invocation.Arguments.Length != 1)
        {
            return;
        }

        var containing = method.ContainingType.OriginalDefinition;
        if (!SymbolEqualityComparer.Default.Equals(containing, component)
            && !SymbolEqualityComparer.Default.Equals(containing, renderContext))
        {
            return;
        }

        var value = Unwrap(invocation.Arguments[0].Value);
        if (IsStringParameter(value, parameter, out var name))
        {
            Report(context, value.Syntax, name, DirectKind);
            return;
        }

        if (value is IInterpolatedStringOperation interpolated)
        {
            foreach (var part in interpolated.Parts.OfType<IInterpolationOperation>())
            {
                var hole = Unwrap(part.Expression);
                if (IsStringParameter(hole, parameter, out var holeName))
                {
                    Report(context, hole.Syntax, holeName, HoleKind);
                }
            }
        }
    }

    private static void Report(OperationAnalysisContext context, SyntaxNode node, string name, string kind) =>
        context.ReportDiagnostic(Diagnostic.Create(
            AtollAnalyzerDiagnostics.UnencodedParameter,
            node.GetLocation(),
            ImmutableDictionary<string, string?>.Empty.Add(KindProperty, kind),
            name));

    private static IOperation Unwrap(IOperation operation)
    {
        while (operation is IConversionOperation { IsImplicit: true } conversion)
        {
            operation = conversion.Operand;
        }

        return operation;
    }

    private static bool IsStringParameter(IOperation operation, INamedTypeSymbol parameter, out string name)
    {
        name = "";
        if (operation is not IPropertyReferenceOperation { Property: var property }
            || property.Type.SpecialType != SpecialType.System_String
            || !property.GetAttributes().Any(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, parameter)))
        {
            return false;
        }

        name = property.Name;
        return true;
    }
}
