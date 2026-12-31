using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Atoll.Analyzers;

/// <summary>
/// Reports <c>[Layout(typeof(T))]</c> where <c>T</c> cannot be rendered as a layout (ATOLL0005).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class LayoutAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(AtollAnalyzerDiagnostics.InvalidLayoutType);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var layout = start.Compilation.GetTypeByMetadataName("Atoll.Components.LayoutAttribute");
            var component = start.Compilation.GetTypeByMetadataName("Atoll.Components.IAtollComponent");
            if (layout is null || component is null)
            {
                return;
            }

            var razorSlice = start.Compilation.GetTypeByMetadataName("RazorSlices.RazorSlice");
            var sliceProxy = start.Compilation.GetTypeByMetadataName("RazorSlices.IRazorSliceProxy");
            start.RegisterSymbolAction(ctx => Analyze(ctx, layout, component, razorSlice, sliceProxy), SymbolKind.NamedType);
        });
    }

    private static void Analyze(
        SymbolAnalysisContext context,
        INamedTypeSymbol layout,
        INamedTypeSymbol component,
        INamedTypeSymbol? razorSlice,
        INamedTypeSymbol? sliceProxy)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        foreach (var attribute in type.GetAttributes())
        {
            if (!SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, layout)
                || attribute.ConstructorArguments.Length != 1
                || attribute.ConstructorArguments[0].Value is not INamedTypeSymbol layoutType)
            {
                continue;
            }

            if (layoutType.TypeKind == TypeKind.Error
                || layoutType.Implements(component)
                || layoutType.IsOrInheritsFrom(razorSlice)
                || layoutType.Implements(sliceProxy))
            {
                continue;
            }

            context.ReportDiagnostic(Diagnostic.Create(
                AtollAnalyzerDiagnostics.InvalidLayoutType, attribute.GetLocation(type), layoutType.Name));
        }
    }
}
