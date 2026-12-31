using Microsoft.CodeAnalysis;

namespace Atoll.Analyzers;

internal static class SymbolExtensions
{
    public static bool Implements(this ITypeSymbol type, INamedTypeSymbol? @interface) =>
        @interface is not null && type.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i, @interface));

    public static bool InheritsFrom(this ITypeSymbol type, INamedTypeSymbol? baseType)
    {
        if (baseType is null)
        {
            return false;
        }

        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, baseType))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsOrInheritsFrom(this ITypeSymbol type, INamedTypeSymbol? baseType) =>
        baseType is not null
        && (SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, baseType) || type.InheritsFrom(baseType));

    public static Location GetIdentifierLocation(this ISymbol symbol) =>
        symbol.Locations.FirstOrDefault(l => l.IsInSource) ?? Location.None;

    public static Location GetLocation(this AttributeData attribute, ISymbol fallback) =>
        attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? fallback.GetIdentifierLocation();
}
