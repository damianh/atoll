using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Atoll.Analyzers;

/// <summary>
/// Reports pages without <c>[PageRoute]</c> (ATOLL0001) and <c>[PageRoute]</c> on types that route discovery ignores
/// because they are neither components, endpoints nor Razor slice proxies (ATOLL0002).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class PageRouteAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(AtollAnalyzerDiagnostics.PageWithoutRoute, AtollAnalyzerDiagnostics.RouteOnNonRoutableType);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var page = start.Compilation.GetTypeByMetadataName("Atoll.Routing.IAtollPage");
            var endpoint = start.Compilation.GetTypeByMetadataName("Atoll.Routing.IAtollEndpoint");
            var pageRoute = start.Compilation.GetTypeByMetadataName("Atoll.Routing.PageRouteAttribute");
            var component = start.Compilation.GetTypeByMetadataName("Atoll.Components.IAtollComponent");
            var sliceProxy = start.Compilation.GetTypeByMetadataName("RazorSlices.IRazorSliceProxy");
            if (page is null || pageRoute is null)
            {
                return;
            }

            start.RegisterSymbolAction(
                ctx => Analyze(ctx, page, endpoint, pageRoute, component, sliceProxy),
                SymbolKind.NamedType);
        });
    }

    private static void Analyze(
        SymbolAnalysisContext context,
        INamedTypeSymbol page,
        INamedTypeSymbol? endpoint,
        INamedTypeSymbol pageRoute,
        INamedTypeSymbol? component,
        INamedTypeSymbol? sliceProxy)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.TypeKind != TypeKind.Class)
        {
            return;
        }

        var routeAttribute = type.GetAttributes()
            .FirstOrDefault(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, pageRoute));
        var isPage = type.Implements(page);
        var isEndpoint = type.Implements(endpoint);

        // Mirrors RouteDiscovery.IsRoutableType: components, endpoints and Razor slice proxies are routable.
        var isRoutable = isPage || isEndpoint || type.Implements(component) || type.Implements(sliceProxy);
        if (routeAttribute is not null && !isRoutable)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                AtollAnalyzerDiagnostics.RouteOnNonRoutableType, routeAttribute.GetLocation(type), type.Name));
            return;
        }

        if (isPage && !isEndpoint && !type.IsAbstract && routeAttribute is null && !HasInheritedRoute(type, pageRoute))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                AtollAnalyzerDiagnostics.PageWithoutRoute, type.GetIdentifierLocation(), type.Name));
        }
    }

    private static bool HasInheritedRoute(INamedTypeSymbol type, INamedTypeSymbol pageRoute)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current.GetAttributes().Any(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, pageRoute)))
            {
                return true;
            }
        }

        return false;
    }
}
