using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Atoll.Build.Content.Collections;
using Atoll.Build.Content.Frontmatter;
using Atoll.Build.Diagnostics;
using Atoll.Cli.Output;
using Atoll.Components;
using Atoll.Configuration;
using Atoll.Routing;

namespace Atoll.Cli.Project;

/// <summary>
/// Validation shared by <c>atoll check</c>, <c>atoll build</c> and <c>atoll mcp</c>: configuration schema, routes and
/// content collection frontmatter. Every problem is reported as a coded <see cref="BuildDiagnostic"/>.
/// </summary>
public static class ProjectChecks
{
    private static readonly JsonDocumentOptions JsonOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>
    /// Validates <c>atoll.json</c> against the configuration model: unknown keys, wrong value types and an invalid
    /// <c>base</c> are reported as <c>ATOLL1002</c>. Syntax errors are reported by the loader as <c>ATOLL1001</c>.
    /// </summary>
    /// <param name="projectRoot">The project root directory.</param>
    /// <param name="diagnostics">Receives the diagnostics.</param>
    public static void ValidateConfigFile(string projectRoot, BuildReporter diagnostics)
    {
        ArgumentNullException.ThrowIfNull(projectRoot);
        ArgumentNullException.ThrowIfNull(diagnostics);

        var path = Path.Combine(projectRoot, AtollConfigLoader.DefaultFileName);
        if (!File.Exists(path))
        {
            return;
        }

        var text = File.ReadAllText(path);
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text, JsonOptions);
        }
        catch (JsonException)
        {
            return;
        }

        using (document)
        {
            void Report(string key, string message) =>
                diagnostics.Report(BuildDiagnostic.Create(AtollDiagnostics.ConfigSchemaViolation, message)
                    .WithLocation(path, FindLine(text, key)));

            ValidateObject(document.RootElement, typeof(AtollConfig), "", Report);

            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("base", out var baseValue)
                && baseValue.ValueKind == JsonValueKind.String
                && !(baseValue.GetString() ?? "").StartsWith('/'))
            {
                Report("base", $"'base' must start with '/' (found \"{baseValue.GetString()}\").");
            }
        }
    }

    /// <summary>
    /// Reports duplicate route patterns (<c>ATOLL2001</c>) and dynamic pages that cannot be pre-rendered
    /// (<c>ATOLL2002</c>).
    /// </summary>
    /// <param name="routes">The discovered routes.</param>
    /// <param name="diagnostics">Receives the diagnostics.</param>
    /// <returns>A serializable description of each route.</returns>
    public static IReadOnlyList<RouteReport> ValidateRoutes(IReadOnlyList<RouteEntry> routes, BuildReporter diagnostics)
    {
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(diagnostics);

        foreach (var duplicate in routes.GroupBy(r => NormalizePattern(r.Pattern), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            var types = string.Join(", ", duplicate.Select(r => r.ComponentType.FullName));
            diagnostics.Report(BuildDiagnostic.Create(
                AtollDiagnostics.DuplicateRoute,
                $"Route '{duplicate.First().Pattern}' is declared by more than one type: {types}.",
                duplicate.First().Pattern));
        }

        var reports = new List<RouteReport>(routes.Count);
        foreach (var route in routes.OrderBy(r => r.Pattern, StringComparer.Ordinal))
        {
            var isEndpoint = typeof(IAtollEndpoint).IsAssignableFrom(route.ComponentType);
            var isDynamic = route.Pattern.Contains('[');
            if (isDynamic && !isEndpoint && !typeof(IStaticPathsProvider).IsAssignableFrom(route.ComponentType))
            {
                diagnostics.Report(BuildDiagnostic.Create(
                    AtollDiagnostics.DynamicRouteWithoutStaticPaths,
                    $"Dynamic page '{route.ComponentType.FullName}' ({route.Pattern}) does not implement IStaticPathsProvider.",
                    route.Pattern));
            }

            var layout = route.ComponentType.GetCustomAttribute<LayoutAttribute>()?.LayoutType;
            reports.Add(new RouteReport(
                route.Pattern,
                route.ComponentType.FullName ?? route.ComponentType.Name,
                isEndpoint ? "endpoint" : "page",
                isDynamic,
                layout?.FullName,
                null));
        }

        return reports;
    }

    /// <summary>
    /// Validates every entry of every content collection against its schema: missing directories are reported as
    /// <c>ATOLL3003</c>, frontmatter that cannot be parsed, bound or validated as <c>ATOLL3001</c>.
    /// </summary>
    /// <param name="contentConfig">The content configuration (with an absolute base directory).</param>
    /// <param name="diagnostics">Receives the diagnostics.</param>
    /// <returns>A serializable description of each collection.</returns>
    public static IReadOnlyList<CollectionReport> ValidateContent(CollectionConfig contentConfig, BuildReporter diagnostics)
    {
        ArgumentNullException.ThrowIfNull(contentConfig);
        ArgumentNullException.ThrowIfNull(diagnostics);

        var fileProvider = new PhysicalFileProvider();
        var reports = new List<CollectionReport>();
        foreach (var (name, collection) in contentConfig.Collections.OrderBy(c => c.Key, StringComparer.Ordinal))
        {
            var directory = Path.GetFullPath(contentConfig.GetCollectionDirectory(name));
            var schema = collection.SchemaType.FullName ?? collection.SchemaType.Name;
            if (!Directory.Exists(directory))
            {
                diagnostics.Report(BuildDiagnostic.Create(
                    AtollDiagnostics.ContentDirectoryMissing,
                    $"Directory for collection '{name}' does not exist: {directory}",
                    name));
                reports.Add(new CollectionReport(name, schema, directory, 0, 0));
                continue;
            }

            var files = fileProvider.GetMarkdownFiles(directory, recursive: true);
            var invalid = 0;
            foreach (var file in files)
            {
                var filePath = Path.Combine(directory, file.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                var problems = ValidateEntry(file.Content, collection.SchemaType);
                if (problems.Count == 0)
                {
                    continue;
                }

                invalid++;
                foreach (var problem in problems)
                {
                    diagnostics.Report(BuildDiagnostic.Create(AtollDiagnostics.ContentValidationFailed, problem, name)
                        .WithLocation(filePath, 1));
                }
            }

            reports.Add(new CollectionReport(name, schema, directory, files.Count, invalid));
        }

        return reports;
    }

    /// <summary>
    /// Validates a single Markdown document's frontmatter against a schema type.
    /// </summary>
    /// <param name="content">The full Markdown file content.</param>
    /// <param name="schemaType">The collection's frontmatter schema type.</param>
    /// <returns>The validation problems, or an empty list when the entry is valid.</returns>
    public static IReadOnlyList<string> ValidateEntry(string content, Type schemaType)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(schemaType);

        try
        {
            var parsed = FrontmatterParser.Parse(content);
            var data = FrontmatterBinder.Bind(parsed.RawFrontmatter, schemaType);
            var result = FrontmatterValidator.Validate(data);
            return result.IsValid
                ? []
                : result.Errors.Select(e =>
                {
                    var message = e.ErrorMessage ?? "Invalid value.";
                    var member = e.MemberNames.FirstOrDefault();
                    return member is { Length: > 0 }
                        ? $"{message} (frontmatter key '{JsonNamingPolicy.CamelCase.ConvertName(member)}')"
                        : message;
                }).ToList();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var message = ex.InnerException is { } inner && ex is TargetInvocationException ? inner.Message : ex.Message;
            return [message];
        }
    }

    private static string NormalizePattern(string pattern) =>
        pattern.Length > 1 ? pattern.TrimEnd('/') : pattern;

    private static void ValidateObject(JsonElement element, Type type, string path, Action<string, string> report)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            report(path, $"'{(path.Length == 0 ? "atoll.json" : path)}' must be an object.");
            return;
        }

        var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => (Property: p, Name: p.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name))
            .Where(p => p.Name is not null)
            .ToDictionary(p => p.Name!, p => p.Property, StringComparer.Ordinal);

        foreach (var member in element.EnumerateObject())
        {
            var memberPath = path.Length == 0 ? member.Name : path + "." + member.Name;
            if (path.Length == 0 && member.Name == "$schema")
            {
                continue;
            }

            if (!properties.TryGetValue(member.Name, out var property))
            {
                var known = string.Join(", ", properties.Keys);
                report(member.Name, $"Unknown key '{memberPath}'. Expected one of: {known}.");
                continue;
            }

            ValidateValue(member.Value, property.PropertyType, memberPath, member.Name, report);
        }
    }

    private static void ValidateValue(JsonElement value, Type type, string path, string key, Action<string, string> report)
    {
        if (type == typeof(string))
        {
            if (value.ValueKind != JsonValueKind.String)
            {
                report(key, $"'{path}' must be a string.");
            }
        }
        else if (type == typeof(bool))
        {
            if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                report(key, $"'{path}' must be true or false.");
            }
        }
        else if (type == typeof(int))
        {
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out _))
            {
                report(key, $"'{path}' must be an integer.");
            }
        }
        else if (typeof(IDictionary).IsAssignableFrom(type) || IsGeneric(type, typeof(IDictionary<,>)))
        {
            if (value.ValueKind != JsonValueKind.Object)
            {
                report(key, $"'{path}' must be an object.");
            }
        }
        else if (type != typeof(string) && typeof(IEnumerable).IsAssignableFrom(type))
        {
            if (value.ValueKind != JsonValueKind.Array)
            {
                report(key, $"'{path}' must be an array.");
                return;
            }

            var itemType = type.IsGenericType ? type.GetGenericArguments()[0] : typeof(object);
            if (itemType.IsClass && itemType != typeof(string) && itemType != typeof(object))
            {
                var index = 0;
                foreach (var item in value.EnumerateArray())
                {
                    ValidateObject(item, itemType, $"{path}[{index++}]", report);
                }
            }
        }
        else if (type.IsClass)
        {
            ValidateObject(value, type, path, report);
        }
    }

    private static bool IsGeneric(Type type, Type openGeneric) =>
        (type.IsGenericType && type.GetGenericTypeDefinition() == openGeneric)
        || type.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == openGeneric);

    private static int? FindLine(string text, string key)
    {
        if (key.Length == 0)
        {
            return null;
        }

        var index = text.IndexOf($"\"{key}\"", StringComparison.Ordinal);
        if (index < 0)
        {
            return null;
        }

        var line = 1;
        for (var i = 0; i < index; i++)
        {
            if (text[i] == '\n')
            {
                line++;
            }
        }

        return line;
    }
}
