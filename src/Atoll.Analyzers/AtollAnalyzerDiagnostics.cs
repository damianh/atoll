using Microsoft.CodeAnalysis;

namespace Atoll.Analyzers;

/// <summary>
/// Diagnostic descriptors reported by the Atoll analyzers. Codes are documented at
/// <c>https://damianh.github.io/atoll/error-codes/</c>.
/// </summary>
public static class AtollAnalyzerDiagnostics
{
    private const string HelpBaseUrl = "https://damianh.github.io/atoll/error-codes/#";

    /// <summary>ATOLL0001: a page has no <c>[PageRoute]</c>.</summary>
    public static readonly DiagnosticDescriptor PageWithoutRoute = new(
        "ATOLL0001",
        "Page has no [PageRoute]",
        "Page '{0}' has no [PageRoute]; its URL is inferred from the type name and changes if the type is renamed",
        "Atoll.Routing",
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "Add [PageRoute(\"/path\")] to make the page's URL explicit and stable.",
        helpLinkUri: HelpBaseUrl + "atoll0001");

    /// <summary>ATOLL0002: <c>[PageRoute]</c> on a type that is neither a page nor an endpoint.</summary>
    public static readonly DiagnosticDescriptor RouteOnNonRoutableType = new(
        "ATOLL0002",
        "[PageRoute] on a type that is not a component or endpoint",
        "'{0}' has [PageRoute] but is not a component or endpoint, so the route is ignored",
        "Atoll.Routing",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Derive from AtollComponent and implement IAtollPage (HTML pages), implement IAtollEndpoint (JSON/text endpoints), or remove the attribute.",
        helpLinkUri: HelpBaseUrl + "atoll0002");

    /// <summary>ATOLL0003: an island has no client directive.</summary>
    public static readonly DiagnosticDescriptor IslandWithoutDirective = new(
        "ATOLL0003",
        "Island has no client directive",
        "Island '{0}' has no client directive, so it is rendered as static HTML and never hydrated",
        "Atoll.Islands",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Add exactly one of [ClientLoad], [ClientIdle], [ClientVisible] or [ClientMedia(\"...\")]. Directives are not inherited.",
        helpLinkUri: HelpBaseUrl + "atoll0003");

    /// <summary>ATOLL0004: an island has more than one client directive.</summary>
    public static readonly DiagnosticDescriptor IslandWithMultipleDirectives = new(
        "ATOLL0004",
        "Island has more than one client directive",
        "Island '{0}' has more than one client directive; keep exactly one",
        "Atoll.Islands",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "An island must have exactly one client directive; multiple directives fail at render time.",
        helpLinkUri: HelpBaseUrl + "atoll0004");

    /// <summary>ATOLL0005: a layout type is not a component.</summary>
    public static readonly DiagnosticDescriptor InvalidLayoutType = new(
        "ATOLL0005",
        "Layout type is not a component",
        "Layout type '{0}' does not implement IAtollComponent or derive from RazorSlice",
        "Atoll.Components",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "The type passed to [Layout(typeof(...))] must derive from AtollComponent or AtollLayoutSlice and render the page with RenderSlotAsync().",
        helpLinkUri: HelpBaseUrl + "atoll0005");

    /// <summary>ATOLL0006: a <c>[Parameter]</c> value is written without HTML encoding.</summary>
    public static readonly DiagnosticDescriptor UnencodedParameter = new(
        "ATOLL0006",
        "Parameter written as raw HTML",
        "Parameter '{0}' is written with WriteHtml without HTML encoding; use WriteText or HtmlEncoder.Encode",
        "Atoll.Security",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "WriteHtml does not escape its input. Writing a [Parameter] value with it can inject markup (XSS). Use WriteText(value) or wrap interpolation holes in HtmlEncoder.Encode(value). Suppress this warning if the parameter contains trusted HTML.",
        helpLinkUri: HelpBaseUrl + "atoll0006");
}
