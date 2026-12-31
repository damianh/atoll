using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using Atoll.Build.Content.Collections;
using Atoll.Build.Diagnostics;
using Atoll.Configuration;
using Atoll.Routing;
using Atoll.Routing.FileSystem;
using BuildDiagnosticSeverity = Atoll.Build.Diagnostics.DiagnosticSeverity;

namespace Atoll.Cli.Project;

/// <summary>
/// The result of loading an Atoll project: configuration, the compiled assembly, discovered routes and content services.
/// Shared by <c>atoll build</c>, <c>atoll check</c> and <c>atoll mcp</c>.
/// </summary>
public sealed class LoadedProject : IDisposable
{
    /// <summary>Gets the absolute project root directory.</summary>
    public required string Root { get; init; }

    /// <summary>Gets the loaded <c>atoll.json</c> configuration (defaults when absent or invalid).</summary>
    public required AtollConfig Config { get; init; }

    /// <summary>Gets the absolute output directory.</summary>
    public required string OutputDirectory { get; init; }

    /// <summary>Gets the absolute public (static assets) directory.</summary>
    public required string PublicDirectory { get; init; }

    /// <summary>Gets the absolute directory used for file-based route discovery.</summary>
    public required string SourceDirectory { get; init; }

    /// <summary>Gets the normalized base path (<c>/</c> for root).</summary>
    public required string BasePath { get; init; }

    /// <summary>Gets the compiled user assembly, or <c>null</c> when compilation or loading failed.</summary>
    public Assembly? Assembly { get; init; }

    /// <summary>Gets the path of the compiled assembly, or an empty string.</summary>
    public string AssemblyPath { get; init; } = "";

    /// <summary>Gets the discovered routes.</summary>
    public IReadOnlyList<RouteEntry> Routes { get; init; } = [];

    /// <summary>Gets the service props injected into pages (e.g. <c>Query</c>).</summary>
    public IReadOnlyDictionary<string, object?> ServiceProps { get; init; } = new Dictionary<string, object?>();

    /// <summary>Gets the content collection query, or <c>null</c> when the project has no <see cref="IContentConfiguration"/>.</summary>
    public CollectionQuery? CollectionQuery { get; init; }

    /// <summary>Gets the content configuration with an absolute base directory, or <c>null</c>.</summary>
    public CollectionConfig? ContentConfig { get; init; }

    /// <summary>Gets the exit code describing why loading failed, or <see cref="ExitCodes.Success"/>.</summary>
    public int FailureExitCode { get; init; } = ExitCodes.Success;

    /// <summary>Gets whether the project compiled and its assembly loaded.</summary>
    public bool IsLoaded => Assembly is not null;

    /// <summary>Gets the collectible load context of an isolated load, or <c>null</c>.</summary>
    internal AssemblyLoadContext? LoadContext { get; init; }

    /// <summary>Gets the shadow-copy directory of an isolated load, or <c>null</c>.</summary>
    internal string? ShadowDirectory { get; init; }

    /// <summary>
    /// Unloads an isolated project (see <see cref="ProjectLoader.LoadAsync(string, BuildReporter, bool, CancellationToken)"/>)
    /// and deletes its shadow copy. Does nothing for non-isolated loads.
    /// </summary>
    public void Unload()
    {
        if (LoadContext is { IsCollectible: true } context)
        {
            context.Unload();
        }

        if (ShadowDirectory is { } directory)
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Still in use until the load context is collected; it lives under the temp directory.
            }
        }
    }

    /// <inheritdoc />
    public void Dispose() => Unload();
}

/// <summary>
/// Loads an Atoll project from disk: reads <c>atoll.json</c>, compiles the project with <c>dotnet build</c>,
/// loads the assembly into an isolated context, discovers routes and creates the content collection query.
/// Problems are reported as structured diagnostics rather than console output.
/// </summary>
public static partial class ProjectLoader
{
    /// <summary>
    /// Loads the project at <paramref name="projectRoot"/>.
    /// </summary>
    /// <param name="projectRoot">The project root directory.</param>
    /// <param name="diagnostics">Receives diagnostics (missing project, compiler errors, load failures, ...).</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The loaded project. Check <see cref="LoadedProject.IsLoaded"/> before using the assembly.</returns>
    public static Task<LoadedProject> LoadAsync(
        string projectRoot,
        BuildReporter diagnostics,
        CancellationToken cancellationToken) =>
        LoadAsync(projectRoot, diagnostics, isolated: false, cancellationToken);

    /// <summary>
    /// Loads the project at <paramref name="projectRoot"/>.
    /// </summary>
    /// <param name="projectRoot">The project root directory.</param>
    /// <param name="diagnostics">Receives diagnostics (missing project, compiler errors, load failures, ...).</param>
    /// <param name="isolated">
    /// When <c>true</c>, the compiled output is shadow-copied and loaded into a collectible context so the project can
    /// be rebuilt and reloaded by a long-running process (e.g. <c>atoll mcp</c>). Call <see cref="LoadedProject.Unload"/>
    /// when done.
    /// </param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The loaded project. Check <see cref="LoadedProject.IsLoaded"/> before using the assembly.</returns>
    public static async Task<LoadedProject> LoadAsync(
        string projectRoot,
        BuildReporter diagnostics,
        bool isolated,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(projectRoot);
        ArgumentNullException.ThrowIfNull(diagnostics);

        projectRoot = Path.GetFullPath(projectRoot);
        var config = await LoadConfigAsync(projectRoot, diagnostics, cancellationToken);

        var outputDir = AtollConfigLoader.ResolveOutputDirectory(config, projectRoot);
        var publicDir = AtollConfigLoader.ResolvePublicDirectory(config, projectRoot);
        var srcDir = AtollConfigLoader.ResolveSrcDirectory(config, projectRoot);
        var basePath = AtollConfigLoader.NormalizeBasePath(config.Base);

        LoadedProject Failed(int exitCode, string assemblyPath = "") => new()
        {
            Root = projectRoot,
            Config = config,
            OutputDirectory = outputDir,
            PublicDirectory = publicDir,
            SourceDirectory = srcDir,
            BasePath = basePath,
            AssemblyPath = assemblyPath,
            FailureExitCode = exitCode,
        };

        var csprojPath = FindProjectFile(projectRoot);
        if (csprojPath is null)
        {
            diagnostics.Report(BuildDiagnostic.Create(
                AtollDiagnostics.ProjectNotFound,
                $"No .csproj file found in '{projectRoot}'."));
            return Failed(ExitCodes.InvalidInput);
        }

        var compiled = await BuildProjectAsync(csprojPath, diagnostics, cancellationToken);
        if (!compiled)
        {
            diagnostics.Report(BuildDiagnostic.Create(
                AtollDiagnostics.ProjectBuildFailed,
                $"'dotnet build' failed for {Path.GetFileName(csprojPath)}.").WithLocation(csprojPath));
            return Failed(ExitCodes.CompilationFailed);
        }

        var assemblyPath = FindOutputAssembly(csprojPath);
        if (assemblyPath is null)
        {
            diagnostics.Report(BuildDiagnostic.Create(
                AtollDiagnostics.AssemblyNotFound,
                $"Could not locate {Path.GetFileNameWithoutExtension(csprojPath)}.dll under bin/Release or bin/Debug."));
            return Failed(ExitCodes.CompilationFailed);
        }

        Assembly assembly;
        AssemblyLoadContext? loadContext = null;
        string? shadowDirectory = null;
        try
        {
            if (isolated)
            {
                (assembly, loadContext, shadowDirectory) = LoadIsolatedAssembly(assemblyPath);
            }
            else
            {
                assembly = LoadAssembly(assemblyPath);
            }
        }
        catch (Exception ex)
        {
            diagnostics.Report(BuildDiagnostic.Create(
                AtollDiagnostics.AssemblyLoadFailed,
                $"Failed to load '{assemblyPath}': {ex.Message}"));
            return Failed(ExitCodes.CompilationFailed, assemblyPath);
        }

        var routes = DiscoverRoutes(assembly, srcDir, diagnostics);

        CollectionConfig? contentConfig = null;
        CollectionQuery? query = null;
        try
        {
            contentConfig = CreateContentConfig(assembly, projectRoot);
            if (contentConfig is not null)
            {
                var loader = new CollectionLoader(contentConfig, new PhysicalFileProvider());
                query = contentConfig.Markdown is { } markdown
                    ? new CollectionQuery(loader, markdown)
                    : new CollectionQuery(loader);
            }
        }
        catch (Exception ex)
        {
            diagnostics.Report(AtollDiagnostics.FromException(ex, AtollDiagnostics.ContentLoadFailed));
        }

        var serviceProps = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        if (query is not null)
        {
            serviceProps["Query"] = query;
        }

        return new LoadedProject
        {
            Root = projectRoot,
            Config = config,
            OutputDirectory = outputDir,
            PublicDirectory = publicDir,
            SourceDirectory = srcDir,
            BasePath = basePath,
            Assembly = assembly,
            AssemblyPath = assemblyPath,
            Routes = routes,
            ServiceProps = serviceProps,
            CollectionQuery = query,
            ContentConfig = contentConfig,
            LoadContext = loadContext,
            ShadowDirectory = shadowDirectory,
        };
    }

    /// <summary>
    /// Loads <c>atoll.json</c>, reporting <c>ATOLL1001</c> and falling back to defaults when it is invalid.
    /// </summary>
    internal static async Task<AtollConfig> LoadConfigAsync(string projectRoot, BuildReporter diagnostics, CancellationToken cancellationToken)
    {
        try
        {
            return await AtollConfigLoader.LoadAsync(projectRoot, cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            int? line = ex.InnerException is System.Text.Json.JsonException { LineNumber: { } lineNumber }
                ? (int)lineNumber + 1
                : null;
            diagnostics.Report(BuildDiagnostic
                .Create(AtollDiagnostics.ConfigInvalidJson, ex.Message)
                .WithLocation(Path.Combine(projectRoot, AtollConfigLoader.DefaultFileName), line));
            return new AtollConfig();
        }
    }

    /// <summary>
    /// Discovers routes using file-based discovery, falling back to type metadata when no pages directory exists.
    /// </summary>
    internal static IReadOnlyList<RouteEntry> DiscoverRoutes(Assembly assembly, string pagesDirectory, BuildReporter diagnostics)
    {
        var discovery = new RouteDiscovery(pagesDirectory);
        var routes = discovery.DiscoverRoutes([assembly]);

        if (routes.Count == 0)
        {
            routes = DiscoverRoutesFromTypes(assembly, diagnostics);
        }

        if (routes.Count == 0)
        {
            diagnostics.Report(BuildDiagnostic.Create(
                AtollDiagnostics.NoRoutes,
                $"No routable IAtollPage types found in {assembly.GetName().Name}."));
        }

        return routes;
    }

    /// <summary>
    /// Discovers routes by scanning the assembly for types that implement <see cref="IAtollPage"/>.
    /// Uses <see cref="PageRouteAttribute"/> if present, otherwise infers the route pattern from the type name.
    /// </summary>
    internal static IReadOnlyList<RouteEntry> DiscoverRoutesFromTypes(Assembly assembly, BuildReporter? diagnostics = null)
    {
        var entries = new List<RouteEntry>();

        foreach (var type in assembly.GetExportedTypes())
        {
            if (type.IsAbstract || type.IsInterface || !typeof(IAtollPage).IsAssignableFrom(type))
            {
                continue;
            }

            var routeAttr = type.GetCustomAttribute<PageRouteAttribute>();
            if (routeAttr is not null)
            {
                var pattern = routeAttr.Pattern.StartsWith('/')
                    ? routeAttr.Pattern
                    : "/" + routeAttr.Pattern;
                entries.Add(new RouteEntry(pattern, type, pattern));
                continue;
            }

            var inferredEntries = RouteDiscovery.DiscoverRoutesFromEntries([(InferFilePathFromType(type), type)]);
            entries.AddRange(inferredEntries);

            foreach (var inferred in inferredEntries)
            {
                diagnostics?.Report(BuildDiagnostic.Create(
                    AtollDiagnostics.PageWithoutRoute,
                    $"{type.FullName} has no [PageRoute]; using inferred route '{inferred.Pattern}'.",
                    inferred.Pattern));
            }
        }

        return entries;
    }

    /// <summary>
    /// Finds the <see cref="IContentConfiguration"/> implementation in the assembly and returns its configuration with
    /// the base directory resolved against the project root, or <c>null</c> if there is none.
    /// </summary>
    internal static CollectionConfig? CreateContentConfig(Assembly assembly, string projectRoot)
    {
        var configType = assembly.GetExportedTypes().FirstOrDefault(type =>
            !type.IsAbstract && !type.IsInterface && typeof(IContentConfiguration).IsAssignableFrom(type));
        if (configType is null)
        {
            return null;
        }

        var configInstance = (IContentConfiguration)Activator.CreateInstance(configType)!;
        var collectionConfig = configInstance.Configure();

        var resolvedBaseDir = Path.IsPathRooted(collectionConfig.BaseDirectory)
            ? collectionConfig.BaseDirectory
            : Path.GetFullPath(Path.Combine(projectRoot, collectionConfig.BaseDirectory));

        var resolvedConfig = new CollectionConfig(resolvedBaseDir) { Markdown = collectionConfig.Markdown };
        foreach (var kvp in collectionConfig.Collections)
        {
            resolvedConfig.AddCollection(kvp.Value);
        }

        return resolvedConfig;
    }

    /// <summary>
    /// Infers a route file path from a page type name using Atoll conventions.
    /// </summary>
    internal static string InferFilePathFromType(Type type)
    {
        var name = type.Name;

        if (name.EndsWith("Page", StringComparison.Ordinal))
        {
            name = name[..^4];
        }

        if (name.Equals("Index", StringComparison.OrdinalIgnoreCase))
        {
            return "index.cs";
        }

        if (name.EndsWith("Index", StringComparison.Ordinal))
        {
            return ToKebabCase(name[..^5]) + "/index.cs";
        }

        if (typeof(IStaticPathsProvider).IsAssignableFrom(type))
        {
            return ToKebabCase(name) + "/[slug].cs";
        }

        return ToKebabCase(name) + ".cs";
    }

    /// <summary>
    /// Converts a PascalCase name to kebab-case.
    /// </summary>
    internal static string ToKebabCase(string pascalCase)
    {
        if (pascalCase.Length == 0)
        {
            return pascalCase;
        }

        var chars = new List<char>(pascalCase.Length + 4);
        for (var i = 0; i < pascalCase.Length; i++)
        {
            var c = pascalCase[i];
            if (char.IsUpper(c) && i > 0)
            {
                chars.Add('-');
            }

            chars.Add(char.ToLowerInvariant(c));
        }

        return new string(chars.ToArray());
    }

    /// <summary>
    /// Finds the .csproj file in the project root directory (the first one alphabetically when there are several).
    /// </summary>
    internal static string? FindProjectFile(string projectRoot)
    {
        if (!Directory.Exists(projectRoot))
        {
            return null;
        }

        var csprojFiles = Directory.GetFiles(projectRoot, "*.csproj", SearchOption.TopDirectoryOnly);
        Array.Sort(csprojFiles, StringComparer.OrdinalIgnoreCase);
        return csprojFiles.Length == 0 ? null : csprojFiles[0];
    }

    /// <summary>
    /// Builds the project using <c>dotnet build</c> and reports compiler errors (and Atoll analyzer warnings) as
    /// diagnostics with file and line information.
    /// </summary>
    internal static async Task<bool> BuildProjectAsync(string csprojPath, BuildReporter diagnostics, CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "dotnet",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var arg in new[] { "build", csprojPath, "-c", "Release", "--nologo", "-v", "q", "-clp:NoSummary" })
        {
            psi.ArgumentList.Add(arg);
        }

        using var process = Process.Start(psi);
        if (process is null)
        {
            return false;
        }

        var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        var output = await stdoutTask + "\n" + await stderrTask;

        var succeeded = process.ExitCode == 0;
        var reportedErrors = 0;
        foreach (var diagnostic in ParseMSBuildOutput(output))
        {
            // Report all errors; otherwise only surface Atoll analyzer warnings to keep output focused.
            if (diagnostic.Severity == BuildDiagnosticSeverity.Error)
            {
                diagnostics.Report(diagnostic);
                reportedErrors++;
            }
            else if (diagnostic.Code?.StartsWith("ATOLL", StringComparison.Ordinal) == true)
            {
                diagnostics.Report(diagnostic);
            }
        }

        if (!succeeded && reportedErrors == 0 && output.Trim().Length > 0)
        {
            diagnostics.Error(output.Trim());
        }

        return succeeded;
    }

    /// <summary>
    /// Parses canonical MSBuild diagnostics (<c>file(line,col): error CODE: message [project]</c>), de-duplicating
    /// entries that are reported once per target framework.
    /// </summary>
    internal static IReadOnlyList<BuildDiagnostic> ParseMSBuildOutput(string output)
    {
        var results = new List<BuildDiagnostic>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var rawLine in output.Split('\n'))
        {
            var match = MSBuildDiagnosticRegex().Match(rawLine.Trim());
            if (!match.Success)
            {
                continue;
            }

            var file = match.Groups["file"].Value;
            var code = match.Groups["code"].Value;
            var message = match.Groups["msg"].Value.Trim();
            if (!seen.Add($"{file}|{match.Groups["line"].Value}|{match.Groups["col"].Value}|{code}|{message}"))
            {
                continue;
            }

            int? line = match.Groups["line"].Length > 0 ? int.Parse(match.Groups["line"].Value) : null;
            int? column = match.Groups["col"].Length > 0 ? int.Parse(match.Groups["col"].Value) : null;
            var severity = match.Groups["sev"].Value == "error" ? BuildDiagnosticSeverity.Error : BuildDiagnosticSeverity.Warning;
            var helpUrl = code.StartsWith("ATOLL", StringComparison.Ordinal)
                ? AtollDiagnostics.GetHelpUrl(code)
                : null;

            results.Add(new BuildDiagnostic(severity, message)
            {
                Code = code,
                File = file,
                Line = line,
                Column = column,
                HelpUrl = helpUrl,
            });
        }

        return results;
    }

    /// <summary>
    /// Finds the output assembly DLL for the project (Release first, then Debug).
    /// </summary>
    internal static string? FindOutputAssembly(string csprojPath)
    {
        var projectDir = Path.GetDirectoryName(csprojPath)!;
        var projectName = Path.GetFileNameWithoutExtension(csprojPath);

        foreach (var binDir in new[] { Path.Combine(projectDir, "bin", "Release"), Path.Combine(projectDir, "bin", "Debug") })
        {
            if (!Directory.Exists(binDir))
            {
                continue;
            }

            foreach (var tfmDir in Directory.GetDirectories(binDir))
            {
                var dllPath = Path.Combine(tfmDir, projectName + ".dll");
                if (File.Exists(dllPath))
                {
                    return dllPath;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Loads an assembly from the specified path using an isolated load context. Transitive NuGet dependencies are
    /// resolved from the project's <c>.deps.json</c>.
    /// </summary>
    internal static Assembly LoadAssembly(string assemblyPath)
    {
        var loadContext = new AssemblyLoadContext("AtollBuild", isCollectible: false);

        // AssemblyDependencyResolver does not work for class library projects (no .runtimeconfig.json),
        // so transitive NuGet dependencies are resolved from .deps.json and the NuGet cache instead.
        var resolver = Commands.DepsJsonAssemblyResolver.Create(assemblyPath);
        resolver?.Attach(loadContext);
        return loadContext.LoadFromAssemblyPath(Path.GetFullPath(assemblyPath));
    }

    /// <summary>
    /// Shadow-copies the output directory to a temp folder and loads the assembly from there into a collectible
    /// context, so <c>bin/</c> is never locked and the project can be rebuilt while loaded.
    /// </summary>
    internal static (Assembly Assembly, AssemblyLoadContext Context, string ShadowDirectory) LoadIsolatedAssembly(string assemblyPath)
    {
        var absolutePath = Path.GetFullPath(assemblyPath);
        var shadowDirectory = Path.Combine(
            Path.GetTempPath(), "atoll-shadow", $"pid-{Environment.ProcessId}", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(shadowDirectory);
        foreach (var file in Directory.EnumerateFiles(Path.GetDirectoryName(absolutePath)!))
        {
            File.Copy(file, Path.Combine(shadowDirectory, Path.GetFileName(file)), overwrite: true);
        }

        var shadowPath = Path.Combine(shadowDirectory, Path.GetFileName(absolutePath));
        var loadContext = new AssemblyLoadContext("AtollIsolated", isCollectible: true);
        Commands.DepsJsonAssemblyResolver.Create(shadowPath)?.Attach(loadContext);
        return (loadContext.LoadFromAssemblyPath(shadowPath), loadContext, shadowDirectory);
    }

    [GeneratedRegex(@"^(?<file>.+?)(?:\((?<line>\d+)(?:,(?<col>\d+))?(?:[,-]\d+)*\))?\s*:\s*(?<sev>error|warning)\s+(?<code>[A-Za-z]+\d+)\s*:\s*(?<msg>.*?)(?:\s+\[[^\]]+\])?$")]
    private static partial Regex MSBuildDiagnosticRegex();
}
