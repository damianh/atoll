using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Atoll.Analyzers;

/// <summary>
/// Reports islands without a client directive (ATOLL0003) or with more than one (ATOLL0004).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ClientDirectiveAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(AtollAnalyzerDiagnostics.IslandWithoutDirective, AtollAnalyzerDiagnostics.IslandWithMultipleDirectives);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var clientComponent = start.Compilation.GetTypeByMetadataName("Atoll.Islands.IClientComponent");
            var directive = start.Compilation.GetTypeByMetadataName("Atoll.Islands.ClientDirectiveAttribute");
            if (clientComponent is null || directive is null)
            {
                return;
            }

            start.RegisterSymbolAction(ctx => Analyze(ctx, clientComponent, directive), SymbolKind.NamedType);
        });
    }

    private static void Analyze(SymbolAnalysisContext context, INamedTypeSymbol clientComponent, INamedTypeSymbol directive)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.TypeKind != TypeKind.Class || type.IsAbstract || !type.Implements(clientComponent))
        {
            return;
        }

        var directives = type.GetAttributes()
            .Where(a => a.AttributeClass is not null && a.AttributeClass.InheritsFrom(directive))
            .ToList();

        if (directives.Count == 0)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                AtollAnalyzerDiagnostics.IslandWithoutDirective, type.GetIdentifierLocation(), type.Name));
        }
        else if (directives.Count > 1)
        {
            foreach (var extra in directives.Skip(1))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    AtollAnalyzerDiagnostics.IslandWithMultipleDirectives, extra.GetLocation(type), type.Name));
            }
        }
    }
}
