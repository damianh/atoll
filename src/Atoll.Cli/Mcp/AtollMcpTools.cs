using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using Atoll.Build.Content.Collections;
using Atoll.Build.Content.Frontmatter;
using Atoll.Build.Ssg;
using Atoll.Cli.Commands;
using Atoll.Cli.Output;
using Atoll.Cli.Project;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Atoll.Cli.Mcp;

/// <summary>
/// The tools exposed by <c>atoll mcp</c>. Project tools work on the site in the server's project root; documentation
/// tools search the Atoll docs embedded in the CLI.
/// </summary>
[McpServerToolType]
public sealed class AtollMcpTools
{
    private const int DefaultMaxHtmlLength = 60_000;
    private readonly AtollMcpSession _session;

    /// <summary>
    /// Initializes the tools for a session.
    /// </summary>
    /// <param name="session">The session holding the loaded project.</param>
    public AtollMcpTools(AtollMcpSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    /// <summary>Compiles the project and validates configuration, routes and content.</summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The check report as JSON.</returns>
    [McpServerTool(Name = "check", Idempotent = true, ReadOnly = true)]
    [Description("Compile the Atoll project and validate atoll.json, routes and every content collection entry against its "
        + "frontmatter schema, without writing output. Returns routes, collections and diagnostics (code, file, line, hint, helpUrl). "
        + "Call this after editing code or content; it also reloads the project for the other tools.")]
    public Task<string> CheckAsync(CancellationToken cancellationToken) =>
        _session.RunExclusiveAsync(async () =>
        {
            var started = DateTime.UtcNow;
            var check = await _session.ReloadAsync(cancellationToken);
            return ToJson(ToReport(check, started));
        }, cancellationToken);

    /// <summary>Builds the static site.</summary>
    /// <param name="noCache">Whether to skip the incremental build cache.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The build report as JSON.</returns>
    [McpServerTool(Name = "build", Destructive = false)]
    [Description("Build the static site into the configured output directory (atoll build --json). Returns per-page results and diagnostics.")]
    public Task<string> BuildAsync(
        [Description("Skip the incremental build cache and re-render every page.")] bool noCache = false,
        CancellationToken cancellationToken = default) =>
        _session.RunExclusiveAsync(async () =>
        {
            var json = new StringWriter();
            var handler = new BuildCommandHandler { JsonOutput = json, IsolatedLoad = true };
            await handler.ExecuteAsync(_session.ProjectRoot, noCache, json: true, cancellationToken);
            return json.ToString().Trim();
        }, cancellationToken);

    /// <summary>Lists the routes.</summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The routes as JSON.</returns>
    [McpServerTool(Name = "list_routes", ReadOnly = true, Idempotent = true)]
    [Description("List every page and endpoint route: URL pattern, implementing type, kind (page/endpoint), whether it is dynamic, and its layout.")]
    public Task<string> ListRoutesAsync(CancellationToken cancellationToken) =>
        WithProjectAsync((_, check) => ToJson(check.Routes ?? []), cancellationToken);

    /// <summary>Lists the content collections.</summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The collections as JSON.</returns>
    [McpServerTool(Name = "list_collections", ReadOnly = true, Idempotent = true)]
    [Description("List the content collections: name, frontmatter schema type, content directory, URL prefix and entry counts.")]
    public Task<string> ListCollectionsAsync(CancellationToken cancellationToken) =>
        WithProjectAsync((project, check) =>
        {
            var collections = (check.Collections ?? []).Select(c => new
            {
                c.Name,
                c.Schema,
                c.Directory,
                Prefix = project.ContentConfig?.GetCollectionPrefix(c.Name),
                c.Entries,
                c.InvalidEntries,
            });
            return ToJson(collections);
        }, cancellationToken);

    /// <summary>Describes a collection's frontmatter schema.</summary>
    /// <param name="collection">The collection name.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The schema as JSON.</returns>
    [McpServerTool(Name = "get_collection_schema", ReadOnly = true, Idempotent = true)]
    [Description("Describe the frontmatter schema of a content collection: each frontmatter key (camelCase), its type, whether it is required, and its default value.")]
    public Task<string> GetCollectionSchemaAsync(
        [Description("The collection name, e.g. \"blog\".")] string collection,
        CancellationToken cancellationToken = default) =>
        WithProjectAsync((project, _) =>
        {
            var definition = GetCollection(project, collection);
            var schemaType = definition.SchemaType;
            var defaults = Activator.CreateInstance(schemaType);
            var properties = schemaType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanWrite)
                .Select(p => new
                {
                    Key = JsonNamingPolicy.CamelCase.ConvertName(p.Name),
                    Property = p.Name,
                    Type = FriendlyTypeName(p.PropertyType),
                    Required = p.GetCustomAttributes().Any(a => a.GetType().Name == "RequiredAttribute"),
                    Default = defaults is null ? null : p.GetValue(defaults),
                    Description = p.GetCustomAttribute<DescriptionAttribute>()?.Description,
                });
            return ToJson(new { Collection = definition.Name, Schema = schemaType.FullName, Properties = properties });
        }, cancellationToken);

    /// <summary>Lists the entries of a collection.</summary>
    /// <param name="collection">The collection name.</param>
    /// <param name="includeBody">Whether to include each entry's Markdown body.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The entries as JSON.</returns>
    [McpServerTool(Name = "list_entries", ReadOnly = true, Idempotent = true)]
    [Description("List the entries of a content collection: slug, file path, URL, parsed frontmatter data and validation errors.")]
    public Task<string> ListEntriesAsync(
        [Description("The collection name, e.g. \"blog\".")] string collection,
        [Description("Include each entry's Markdown body (can be large).")] bool includeBody = false,
        CancellationToken cancellationToken = default) =>
        WithProjectAsync((project, _) =>
        {
            var definition = GetCollection(project, collection);
            var directory = Path.GetFullPath(project.ContentConfig!.GetCollectionDirectory(definition.Name));
            var prefix = project.ContentConfig.GetCollectionPrefix(definition.Name).TrimEnd('/');
            var entries = new PhysicalFileProvider().GetMarkdownFiles(directory, recursive: true)
                .OrderBy(f => f.RelativePath, StringComparer.OrdinalIgnoreCase)
                .Select(file =>
                {
                    var relative = file.RelativePath.Replace('\\', '/');
                    var slug = relative[..relative.LastIndexOf('.')];
                    var parsed = FrontmatterParser.Parse(file.Content);
                    object? data = null;
                    try
                    {
                        data = FrontmatterBinder.Bind(parsed.RawFrontmatter, definition.SchemaType);
                    }
                    catch (Exception ex) when (ex is not OutOfMemoryException)
                    {
                        // Reported through Errors below.
                    }

                    var errors = ProjectChecks.ValidateEntry(file.Content, definition.SchemaType);
                    return new
                    {
                        Slug = slug,
                        File = Path.Combine(directory, relative.Replace('/', Path.DirectorySeparatorChar)),
                        Url = $"{prefix}/{slug}",
                        Data = data,
                        Errors = errors.Count == 0 ? null : errors,
                        Body = includeBody ? parsed.Body : null,
                    };
                })
                .ToList();
            return ToJson(entries);
        }, cancellationToken);

    /// <summary>Renders a page.</summary>
    /// <param name="path">The URL path.</param>
    /// <param name="maxLength">The maximum number of characters to return.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The rendered HTML.</returns>
    [McpServerTool(Name = "render_page", ReadOnly = true, Idempotent = true)]
    [Description("Render a page to HTML exactly as `atoll build` would (before CSS/JS asset injection), "
        + "e.g. to verify output after a change. Dynamic routes are expanded through IStaticPathsProvider.")]
    public Task<string> RenderPageAsync(
        [Description("The URL path to render, e.g. \"/\" or \"/blog/hello-world\".")] string path,
        [Description("Truncate the returned HTML to this many characters.")] int maxLength = DefaultMaxHtmlLength,
        CancellationToken cancellationToken = default) =>
        _session.RunExclusiveAsync(async () =>
        {
            var (project, check) = await _session.GetProjectAsync(cancellationToken);
            EnsureLoaded(project, check);

            var routes = await new RouteEnumerator(project.ServiceProps).EnumerateAsync(project.Routes);
            var target = NormalizePath(path);
            var route = routes.FirstOrDefault(r => string.Equals(NormalizePath(r.UrlPath), target, StringComparison.OrdinalIgnoreCase));
            if (route is null)
            {
                var available = string.Join(", ", routes.Select(r => r.UrlPath).Order(StringComparer.Ordinal).Take(50));
                throw new McpException($"No page renders at '{path}'. Available paths: {available}");
            }

            var generator = new StaticSiteGenerator(new SsgOptions(project.OutputDirectory), project.ServiceProps);
            string html;
            try
            {
                html = await generator.RenderPageToHtmlAsync(route);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                var diagnostic = Atoll.Build.Diagnostics.AtollDiagnostics.FromException(
                    ex, Atoll.Build.Diagnostics.AtollDiagnostics.PageRenderFailed, route.UrlPath);
                throw new McpException(diagnostic.ToString() + (diagnostic.Hint is null ? "" : " Hint: " + diagnostic.Hint));
            }

            var limit = Math.Max(1000, maxLength);
            return html.Length <= limit ? html : html[..limit] + $"\n<!-- truncated: {html.Length - limit} more characters -->";
        }, cancellationToken);

    /// <summary>Searches the documentation.</summary>
    /// <param name="query">The search terms.</param>
    /// <param name="limit">The maximum number of results.</param>
    /// <returns>The results as JSON.</returns>
    [McpServerTool(Name = "search_docs", ReadOnly = true, Idempotent = true)]
    [Description("Search the Atoll documentation (for this version of Atoll) for APIs, concepts and how-tos. "
        + "Returns matching sections with snippets; use get_doc to read a full page.")]
    public static string SearchDocs(
        [Description("Search terms, e.g. \"island client directive\" or \"IStaticPathsProvider\".")] string query,
        [Description("Maximum number of results.")] int limit = 8) =>
        ToJson(DocsIndex.Embedded.Search(query, limit));

    /// <summary>Gets a documentation page.</summary>
    /// <param name="slug">The page slug or URL.</param>
    /// <returns>The page Markdown.</returns>
    [McpServerTool(Name = "get_doc", ReadOnly = true, Idempotent = true)]
    [Description("Read an Atoll documentation page as Markdown. Use \"cheat-sheet\" for a one-page API reference, "
        + "\"error-codes\" for every ATOLL diagnostic, or a slug returned by search_docs.")]
    public static string GetDoc([Description("The page slug (e.g. \"content-collections\") or URL.")] string slug)
    {
        var page = DocsIndex.Embedded.Find(slug)
            ?? throw new McpException(
                $"No documentation page '{slug}'. Available: {string.Join(", ", DocsIndex.Embedded.Pages.Select(p => p.Slug))}");
        var body = page.Markdown.TrimStart();
        return body.StartsWith("# ", StringComparison.Ordinal)
            ? $"Source: {page.Url}\n\n{body}"
            : $"# {page.Title}\n\nSource: {page.Url}\n\n{body}";
    }

    private Task<string> WithProjectAsync(Func<LoadedProject, CheckResult, string> action, CancellationToken cancellationToken) =>
        _session.RunExclusiveAsync(async () =>
        {
            var (project, check) = await _session.GetProjectAsync(cancellationToken);
            EnsureLoaded(project, check);
            return action(project, check);
        }, cancellationToken);

    private static void EnsureLoaded(LoadedProject project, CheckResult check)
    {
        if (!project.IsLoaded)
        {
            var errors = check.Diagnostics.Where(d => d.Severity == "error").Select(d => $"{d.Code}: {d.Message}");
            throw new McpException(
                $"The project could not be loaded. Fix these errors and call the check tool: {string.Join(" | ", errors)}");
        }
    }

    private static ContentCollection GetCollection(LoadedProject project, string name)
    {
        if (project.ContentConfig is not { } config)
        {
            throw new McpException("The project has no content collections (no IContentConfiguration implementation).");
        }

        return config.Collections.TryGetValue(name, out var collection)
            ? collection
            : throw new McpException($"Unknown collection '{name}'. Available: {string.Join(", ", config.Collections.Keys)}");
    }

    private static CliReport ToReport(CheckResult check, DateTime started) => new()
    {
        Command = "check",
        ExitCode = check.ExitCode,
        DurationMs = (long)(DateTime.UtcNow - started).TotalMilliseconds,
        ProjectRoot = check.ProjectRoot,
        Routes = check.Routes,
        Collections = check.Collections,
        Summary = check.Summary,
        Diagnostics = check.Diagnostics,
    };

    internal static string NormalizePath(string path)
    {
        var trimmed = path.Trim();
        var query = trimmed.IndexOfAny(['?', '#']);
        if (query >= 0)
        {
            trimmed = trimmed[..query];
        }

        trimmed = "/" + trimmed.Trim('/');

        // Only a whole "index.html" segment maps to its directory; "/docs/notindex.html" is a distinct path.
        if (trimmed.EndsWith("/index.html", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = "/" + trimmed[..^"index.html".Length].Trim('/');
        }

        return trimmed;
    }

    private static string FriendlyTypeName(Type type)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            return FriendlyTypeName(underlying) + "?";
        }

        if (type.IsArray)
        {
            return FriendlyTypeName(type.GetElementType()!) + "[]";
        }

        if (type.IsGenericType)
        {
            var name = type.Name[..type.Name.IndexOf('`')];
            return $"{name}<{string.Join(", ", type.GetGenericArguments().Select(FriendlyTypeName))}>";
        }

        return type.Name switch
        {
            "String" => "string",
            "Boolean" => "bool",
            "Int32" => "int",
            "Int64" => "long",
            "Double" => "double",
            "Decimal" => "decimal",
            _ => type.Name,
        };
    }

    private static string ToJson(object value) => JsonSerializer.Serialize(value, AtollMcpSession.JsonOptions);
}
