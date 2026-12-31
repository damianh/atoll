namespace Atoll.Build.Diagnostics;

/// <summary>
/// Describes a diagnostic with a stable code. Codes are part of Atoll's public contract: scripts, CI and AI agents can
/// match on them, and each code is documented at <see cref="HelpUrl"/>.
/// </summary>
/// <param name="Code">The stable diagnostic code, e.g. <c>ATOLL1101</c>.</param>
/// <param name="Title">A short, generic description of the problem.</param>
/// <param name="DefaultSeverity">The severity used when the diagnostic is reported.</param>
/// <param name="Hint">An actionable suggestion for fixing the problem.</param>
public sealed record DiagnosticDescriptor(string Code, string Title, DiagnosticSeverity DefaultSeverity, string Hint)
{
    /// <summary>
    /// Gets the documentation URL for this diagnostic.
    /// </summary>
    public string HelpUrl => AtollDiagnostics.GetHelpUrl(Code);

    /// <summary>
    /// Formats an exception message that carries this diagnostic's code, fix hint and documentation link, e.g.
    /// <c>ATOLL4003: Required parameter 'Title' was not provided ... Fix: ... See https://...</c>.
    /// <see cref="AtollDiagnostics.FromException"/> recovers the code from such messages.
    /// </summary>
    /// <param name="message">The specific problem description.</param>
    /// <returns>The formatted message.</returns>
    public string Format(string message) => $"{Code}: {message} Fix: {Hint} See {HelpUrl}";
}

/// <summary>
/// The catalogue of Atoll diagnostic codes. Ranges: <c>ATOLL0xxx</c> Roslyn analyzers, <c>ATOLL1xxx</c> configuration
/// and project loading, <c>ATOLL2xxx</c> routing, <c>ATOLL3xxx</c> content, <c>ATOLL4xxx</c> rendering,
/// <c>ATOLL5xxx</c> links, <c>ATOLL6xxx</c> integrations.
/// </summary>
public static class AtollDiagnostics
{
    /// <summary>The base URL of the error code reference.</summary>
    public const string HelpBaseUrl = "https://damianh.github.io/atoll/error-codes/";

    /// <summary><c>atoll.json</c> could not be parsed.</summary>
    public static readonly DiagnosticDescriptor ConfigInvalidJson = new(
        "ATOLL1001", "atoll.json is not valid JSON", DiagnosticSeverity.Error,
        "Fix the JSON syntax error at the reported position. Comments and trailing commas are allowed.");

    /// <summary><c>atoll.json</c> does not conform to the schema.</summary>
    public static readonly DiagnosticDescriptor ConfigSchemaViolation = new(
        "ATOLL1002", "atoll.json does not match the schema", DiagnosticSeverity.Error,
        "Use only the documented keys (site, base, outDir, srcDir, publicDir, server, build) with the documented types. "
        + "Add \"$schema\": \"https://raw.githubusercontent.com/damianh/atoll/main/schemas/atoll.schema.json\" for editor validation.");

    /// <summary>No project file was found in the project root.</summary>
    public static readonly DiagnosticDescriptor ProjectNotFound = new(
        "ATOLL1101", "No .csproj found in the project root", DiagnosticSeverity.Error,
        "Run the command from the directory that contains the site's .csproj, or pass --root <dir>.");

    /// <summary>The user project failed to compile.</summary>
    public static readonly DiagnosticDescriptor ProjectBuildFailed = new(
        "ATOLL1102", "The project failed to compile", DiagnosticSeverity.Error,
        "Fix the compiler errors reported alongside this diagnostic, then run `dotnet build` to confirm.");

    /// <summary>The compiled assembly could not be found after building.</summary>
    public static readonly DiagnosticDescriptor AssemblyNotFound = new(
        "ATOLL1103", "Compiled assembly not found", DiagnosticSeverity.Error,
        "Ensure the project's AssemblyName matches the .csproj file name and that it builds to bin/<Configuration>/<TargetFramework>/.");

    /// <summary>The compiled assembly could not be loaded.</summary>
    public static readonly DiagnosticDescriptor AssemblyLoadFailed = new(
        "ATOLL1104", "Compiled assembly could not be loaded", DiagnosticSeverity.Error,
        "Check that all package dependencies are restored (`dotnet restore`) and target a supported framework (net10.0 or net11.0).");

    /// <summary>Two routes share the same pattern.</summary>
    public static readonly DiagnosticDescriptor DuplicateRoute = new(
        "ATOLL2001", "Duplicate route pattern", DiagnosticSeverity.Error,
        "Give each page or endpoint a unique [PageRoute] pattern.");

    /// <summary>A dynamic route cannot be pre-rendered.</summary>
    public static readonly DiagnosticDescriptor DynamicRouteWithoutStaticPaths = new(
        "ATOLL2002", "Dynamic page has no static paths", DiagnosticSeverity.Error,
        "Implement IStaticPathsProvider.GetStaticPathsAsync() so `atoll build` can enumerate the route's parameter values "
        + "(return one StaticPath per page to generate).");

    /// <summary>No routes were discovered.</summary>
    public static readonly DiagnosticDescriptor NoRoutes = new(
        "ATOLL2003", "No routes discovered", DiagnosticSeverity.Warning,
        "Add a page: a public class deriving from AtollComponent that implements IAtollPage and has [PageRoute(\"/\")].");

    /// <summary>A page has no explicit route.</summary>
    public static readonly DiagnosticDescriptor PageWithoutRoute = new(
        "ATOLL2004", "Page has no [PageRoute]; route was inferred from the type name", DiagnosticSeverity.Info,
        "Add [PageRoute(\"/path\")] to make the URL explicit and stable.");

    /// <summary>A content entry's frontmatter does not satisfy its schema.</summary>
    public static readonly DiagnosticDescriptor ContentValidationFailed = new(
        "ATOLL3001", "Content frontmatter does not match the collection schema", DiagnosticSeverity.Error,
        "Add the missing frontmatter keys (camelCase of the schema property names) or fix their values to match the schema types.");

    /// <summary>A content collection could not be loaded.</summary>
    public static readonly DiagnosticDescriptor ContentLoadFailed = new(
        "ATOLL3002", "Content collection could not be loaded", DiagnosticSeverity.Error,
        "Check the YAML frontmatter syntax (delimited by --- lines) and that the IContentConfiguration has a public parameterless constructor.");

    /// <summary>A content collection directory does not exist.</summary>
    public static readonly DiagnosticDescriptor ContentDirectoryMissing = new(
        "ATOLL3003", "Content collection directory not found", DiagnosticSeverity.Warning,
        "Create the directory (Content/<collection>/ by default) or point the collection elsewhere with .FromDirectory(...).");

    /// <summary>A page threw while rendering.</summary>
    public static readonly DiagnosticDescriptor PageRenderFailed = new(
        "ATOLL4001", "Page failed to render", DiagnosticSeverity.Error,
        "Inspect the exception message; common causes are a missing required [Parameter], a null CollectionQuery entry, or an exception in RenderCoreAsync.");

    /// <summary>A page rendered no content.</summary>
    public static readonly DiagnosticDescriptor PageRenderedEmpty = new(
        "ATOLL4002", "Page rendered empty content", DiagnosticSeverity.Warning,
        "Make sure RenderCoreAsync writes output (WriteHtml/WriteText) and that the layout calls RenderSlotAsync().");

    /// <summary>A required component parameter was not supplied.</summary>
    public static readonly DiagnosticDescriptor MissingRequiredParameter = new(
        "ATOLL4003", "Required component parameter not supplied", DiagnosticSeverity.Error,
        "Pass the parameter in the props dictionary, provide it as a route parameter or service prop with the same name, or remove Required = true.");

    /// <summary>A layout type is not a component.</summary>
    public static readonly DiagnosticDescriptor InvalidLayoutType = new(
        "ATOLL4004", "Layout type is not an Atoll component", DiagnosticSeverity.Error,
        "The type passed to [Layout(typeof(...))] must derive from AtollComponent (or implement IAtollComponent) and call RenderSlotAsync().");

    /// <summary>A static path does not supply a value for a route parameter.</summary>
    public static readonly DiagnosticDescriptor StaticPathMissingParameter = new(
        "ATOLL2005", "Static path is missing a route parameter", DiagnosticSeverity.Error,
        "Return a StaticPath whose Parameters contain a value for every [param] segment of the route pattern (names match case-insensitively).");

    /// <summary>A collection name is not registered.</summary>
    public static readonly DiagnosticDescriptor UnknownCollection = new(
        "ATOLL3004", "Unknown content collection", DiagnosticSeverity.Error,
        "Register the collection in your IContentConfiguration with .AddCollection(ContentCollection.Define<TSchema>(\"name\")), or fix the collection name.");

    /// <summary>A collection was queried with a different schema type than it was defined with.</summary>
    public static readonly DiagnosticDescriptor CollectionSchemaMismatch = new(
        "ATOLL3005", "Collection queried with the wrong schema type", DiagnosticSeverity.Error,
        "Use the same TSchema in Query.GetCollection<TSchema>/GetEntry<TSchema> as in ContentCollection.Define<TSchema>.");

    /// <summary>A layout chain references itself.</summary>
    public static readonly DiagnosticDescriptor CircularLayout = new(
        "ATOLL4005", "Circular layout reference", DiagnosticSeverity.Error,
        "Remove the [Layout] attribute that points back into the chain; the outermost layout must not have a [Layout].");

    /// <summary>A parameter value cannot be assigned to the parameter type.</summary>
    public static readonly DiagnosticDescriptor InvalidParameterValue = new(
        "ATOLL4006", "Component parameter value has the wrong type", DiagnosticSeverity.Error,
        "Pass a value of the parameter's type, make the parameter nullable, or change the parameter type (strings are converted to numbers, booleans and enums).");

    /// <summary>A link points at a page that does not exist.</summary>
    public static readonly DiagnosticDescriptor BrokenLink = new(
        "ATOLL5001", "Broken internal link", DiagnosticSeverity.Error,
        "Fix the link target, add the missing page, or add a redirect.");

    /// <summary>An optional integration could not be loaded.</summary>
    public static readonly DiagnosticDescriptor IntegrationUnavailable = new(
        "ATOLL6001", "Integration configured but its package could not be loaded", DiagnosticSeverity.Warning,
        "Add a PackageReference to the integration package (e.g. Atoll.Lagoon) and rebuild.");

    /// <summary>
    /// Gets all catalogued descriptors.
    /// </summary>
    public static IReadOnlyList<DiagnosticDescriptor> All { get; } =
    [
        ConfigInvalidJson, ConfigSchemaViolation, ProjectNotFound, ProjectBuildFailed, AssemblyNotFound, AssemblyLoadFailed,
        DuplicateRoute, DynamicRouteWithoutStaticPaths, NoRoutes, PageWithoutRoute, StaticPathMissingParameter,
        ContentValidationFailed, ContentLoadFailed, ContentDirectoryMissing, UnknownCollection, CollectionSchemaMismatch,
        PageRenderFailed, PageRenderedEmpty, MissingRequiredParameter, InvalidLayoutType, CircularLayout, InvalidParameterValue,
        BrokenLink, IntegrationUnavailable,
    ];

    /// <summary>
    /// Creates a diagnostic from an exception. When the exception (or an inner exception) message was produced by
    /// <see cref="DiagnosticDescriptor.Format"/>, its code, hint and help URL are used; otherwise
    /// <paramref name="fallback"/> is used.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <param name="fallback">The descriptor to use when the exception carries no code.</param>
    /// <param name="source">The route or other source, if any.</param>
    /// <returns>The diagnostic.</returns>
    public static BuildDiagnostic FromException(Exception exception, DiagnosticDescriptor fallback, string? source = null)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentNullException.ThrowIfNull(fallback);

        for (var current = exception; current is not null; current = current.InnerException)
        {
            var message = current.Message;
            var colon = message.IndexOf(": ", StringComparison.Ordinal);
            if (message.StartsWith("ATOLL", StringComparison.Ordinal) && colon == 9
                && All.FirstOrDefault(d => d.Code == message[..colon]) is { } descriptor)
            {
                var text = message[(colon + 2)..];
                var fix = text.IndexOf(" Fix: ", StringComparison.Ordinal);
                return BuildDiagnostic.Create(descriptor, fix >= 0 ? text[..fix] : text, source);
            }
        }

        var innermost = exception is System.Reflection.TargetInvocationException { InnerException: { } inner } ? inner : exception;
        return BuildDiagnostic.Create(fallback, innermost.Message, source);
    }

    /// <summary>
    /// Gets the documentation URL for a diagnostic code.
    /// </summary>
    /// <param name="code">The diagnostic code.</param>
    /// <returns>The URL of the code's entry in the error code reference.</returns>
    public static string GetHelpUrl(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return HelpBaseUrl + "#" + code.ToLowerInvariant();
    }
}
