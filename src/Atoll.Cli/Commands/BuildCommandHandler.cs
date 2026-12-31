using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using Atoll.Build.Content.Collections;
using Atoll.Build.Content.Frontmatter;
using Atoll.Build.Diagnostics;
using Atoll.Build.Pipeline;
using Atoll.Build.Ssg;
using Atoll.Cli.Output;
using Atoll.Cli.Project;
using Atoll.Configuration;
using Atoll.Css;
using Atoll.Islands;
using Atoll.Redirects;
using Atoll.Routing;
using Atoll.Routing.FileSystem;

namespace Atoll.Cli.Commands;

/// <summary>
/// Handles the <c>atoll build</c> command. Runs the full SSG pipeline:
/// load config → build project → discover routes → render pages → process assets → post-process HTML → write manifest.
/// </summary>
public sealed class BuildCommandHandler
{
    /// <summary>
    /// Gets the destination for the <c>--json</c> report. Defaults to stdout; tests can capture it.
    /// </summary>
    internal TextWriter? JsonOutput { get; init; }

    /// <summary>
    /// Executes the build command.
    /// </summary>
    /// <param name="projectRoot">The project root directory.</param>
    /// <param name="noCache">When <c>true</c>, skips reading the incremental build cache and forces a full rebuild.</param>
    /// <param name="cancellationToken">A token to cancel the build operation.</param>
    /// <returns>The process exit code (see <see cref="ExitCodes"/>).</returns>
    public Task<int> ExecuteAsync(string projectRoot, bool noCache, CancellationToken cancellationToken)
        => ExecuteAsync(projectRoot, noCache, json: false, cancellationToken);

    /// <summary>
    /// Executes the build command.
    /// </summary>
    /// <param name="projectRoot">The project root directory.</param>
    /// <param name="noCache">When <c>true</c>, skips reading the incremental build cache and forces a full rebuild.</param>
    /// <param name="json">When <c>true</c>, writes a JSON report to stdout and human-readable progress to stderr.</param>
    /// <param name="cancellationToken">A token to cancel the build operation.</param>
    /// <returns>The process exit code (see <see cref="ExitCodes"/>).</returns>
    public async Task<int> ExecuteAsync(string projectRoot, bool noCache, bool json, CancellationToken cancellationToken)
    {
        using var output = new CliOutputScope(json, JsonOutput);
        var reporter = new BuildReporter();
        var startTime = DateTime.UtcNow;
        Console.WriteLine($"Atoll ({CliInfo.Version}) — building site...");

        // Phase 1: Config, Phase 2: Compile — load configuration, build the user project and discover routes
        var bar = new ConsoleProgressBar(
            ["Config", "Compile", "Content", "SSG", "CSS", "Assets", "Islands", "Core", "HTML", "Manifest", "Extras"]);
        bar.Advance();
        bar.Advance();
        var project = await ProjectLoader.LoadAsync(projectRoot, reporter, cancellationToken);
        projectRoot = project.Root;
        var config = project.Config;
        var outputDir = project.OutputDirectory;
        var publicDir = project.PublicDirectory;
        var basePath = project.BasePath;
        var basePathForAssets = basePath == "/" ? "" : basePath;

        if (!project.IsLoaded)
        {
            bar.Complete();
            return Finish(output, reporter, project.FailureExitCode, startTime, projectRoot, outputDir, null);
        }

        var routes = project.Routes;
        var assembly = project.Assembly!;
        var assemblyPath = project.AssemblyPath;

        // Resolve incremental build cache path and load previous cache (if eligible)
        var cachePath = BuildCacheReader.GetCachePath(projectRoot, outputDir);
        BuildCache? previousCache = null;
        if (!noCache && !config.Build.Clean)
        {
            previousCache = BuildCacheReader.TryLoad(cachePath, CliInfo.Version);
        }

        var assemblyHash = assemblyPath.Length > 0 ? InputHasher.HashAssembly(assemblyPath) : "";

        // Phase 3: Content — build service props (e.g. CollectionQuery)
        bar.Advance();
        var serviceProps = project.ServiceProps;
        var contentBaseDir = project.ContentConfig?.BaseDirectory ?? "";
        var contentHash = contentBaseDir.Length > 0 ? InputHasher.HashDirectory(contentBaseDir) : "";

        // SSG options
        var ssgOptions = new SsgOptions(outputDir)
        {
            BaseUrl = config.Site,
            BasePath = basePathForAssets,
            MaxConcurrency = config.Build.Concurrency,
            CleanOutputDirectory = config.Build.Clean,
        };

        // Phase 4: SSG — generate static site (with incremental cache)
        bar.Advance();
        ProjectChecks.ValidateRoutes(routes, reporter);
        if (reporter.HasErrors)
        {
            bar.Complete();
            return Finish(output, reporter, ExitCodes.DiagnosticErrors, startTime, projectRoot, outputDir, null);
        }

        var generator = new StaticSiteGenerator(ssgOptions, serviceProps);
        SsgResult ssgResult;
        try
        {
            ssgResult = await generator.GenerateAsync(routes, previousCache, assemblyHash, contentHash, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var inner = ex is TargetInvocationException { InnerException: { } e } ? e : ex;
            reporter.Report(BuildDiagnostic.Create(
                inner is FrontmatterValidationException or FrontmatterBindingException
                    ? AtollDiagnostics.ContentValidationFailed
                    : AtollDiagnostics.PageRenderFailed,
                inner.Message));
            bar.Complete();
            return Finish(output, reporter, ExitCodes.DiagnosticErrors, startTime, projectRoot, outputDir, null);
        }

        // Asset pipeline setup
        var pipelineOptions = new AssetPipelineOptions(outputDir)
        {
            BasePath = basePathForAssets,
            PublicDirectory = Directory.Exists(publicDir) ? publicDir : "",
            Minify = config.Build.Minify,
            Fingerprint = config.Build.Fingerprint,
        };

        var outputWriter = new OutputWriter(outputDir);
        var pipeline = new AssetPipeline(pipelineOptions, outputWriter);

        // Phase 5: CSS — discover global CSS types
        bar.Advance();
        var globalStyleTypes = DiscoverGlobalStyleTypes(assembly);

        // Phase 6: Assets — run asset pipeline
        bar.Advance();
        var assetResult = await pipeline.RunAsync(globalStyleTypes, Array.Empty<string>(), cancellationToken);

        // Phase 7: Islands — write island JS assets from library providers
        bar.Advance();
        await WriteIslandAssetsAsync(assembly, outputDir, cancellationToken);

        // Phase 8: Core — write core framework assets
        bar.Advance();
        await WriteCoreFrameworkAssetsAsync(assembly, outputDir, cancellationToken);

        // Phase 9: HTML — post-process HTML (inject CSS/JS refs)
        bar.Advance();
        var cssHref = assetResult.Css.HasContent
            ? "/" + assetResult.Css.OutputPath.Replace('\\', '/')
            : "";
        var jsHref = assetResult.Js.HasContent
            ? "/" + assetResult.Js.OutputPath.Replace('\\', '/')
            : "";

        if (cssHref.Length > 0 || jsHref.Length > 0 || basePathForAssets.Length > 0)
        {
            var postProcessorOptions = new HtmlPostProcessorOptions
            {
                CssHref = cssHref,
                JsHref = jsHref,
                BasePath = basePathForAssets,
                RemoveInlineStyles = true,
            };
            var postProcessor = new HtmlPostProcessor(postProcessorOptions);

            // Determine whether CSS/JS fingerprinted filenames changed vs. the previous build.
            // Skipped pages already have correct HTML on disk — only re-process them when
            // the asset URLs have changed (so <link> and <script> tags need updating).
            var cssFingerprintChanged = previousCache?.CssAsset?.FileName !=
                (assetResult.Css.HasContent ? assetResult.Css.FileName : null);
            var jsFingerprintChanged = previousCache?.JsAsset?.FileName !=
                (assetResult.Js.HasContent ? assetResult.Js.FileName : null);
            var assetsChanged = cssFingerprintChanged || jsFingerprintChanged;

            foreach (var pageResult in ssgResult.PageResults)
            {
                if (!pageResult.IsSuccess || pageResult.OutputPath.Length == 0)
                {
                    continue;
                }

                string htmlToProcess;
                if (pageResult.IsSkipped)
                {
                    // Only re-process skipped pages when asset URLs changed; otherwise the
                    // existing on-disk HTML already has the correct <link>/<script> tags.
                    if (!assetsChanged)
                    {
                        continue;
                    }

                    htmlToProcess = await File.ReadAllTextAsync(pageResult.OutputPath, cancellationToken);
                }
                else
                {
                    htmlToProcess = pageResult.Html;
                }

                var processedHtml = postProcessor.Process(htmlToProcess);
                await File.WriteAllTextAsync(pageResult.OutputPath, processedHtml, cancellationToken);
            }
        }

        // Phase 10: Manifest — write build manifest, redirects, and optional headers file
        bar.Advance();
        var manifestWriter = new BuildManifestWriter(outputDir);
        var manifest = BuildManifestWriter.BuildFrom(ssgResult, assetResult, ssgOptions);
        await manifestWriter.WriteAsync(manifest, cancellationToken);

        var redirectMap = BuildRedirectMapFromAssembly(assembly);
        var redirectsWriter = new RedirectsFileWriter(outputDir);
        await redirectsWriter.WriteAsync(redirectMap, cancellationToken);

        if (config.Build.Cache.GenerateHeadersFile)
        {
            var headersGenerator = new HeadersFileGenerator(config.Build.Cache);
            await headersGenerator.WriteAsync(outputDir, cancellationToken);
        }

        // Phase 11: Extras — optional Lagoon integrations (search, links, redirects, OG, LLMs)
        bar.Advance();
        bar.Complete();

        if (serviceProps.TryGetValue("Query", out var queryObj) && queryObj is CollectionQuery collectionQuery)
        {
            await GenerateSearchIndexAsync(assembly, collectionQuery, outputDir, cancellationToken);
            await ValidateLinksAsync(assembly, collectionQuery, reporter);
            await GenerateRedirectsAsync(assembly, collectionQuery, outputDir, cancellationToken);
            await GenerateOgImagesAsync(assembly, collectionQuery, outputDir, projectRoot, cancellationToken);
            await GenerateLlmsTxtAsync(assembly, collectionQuery, outputDir, basePathForAssets, cancellationToken);
        }

        // Write updated build cache (persists hashes for the next incremental build)
        var newCache = new BuildCache
        {
            AtollVersion = CliInfo.Version,
            AssemblyHash = assemblyHash,
            ContentHash = contentHash,
            CssAsset = assetResult.Css.HasContent
                ? new BuildCacheAsset { OutputPath = assetResult.Css.OutputPath, FileName = assetResult.Css.FileName, Hash = assetResult.Css.Hash }
                : null,
            JsAsset = assetResult.Js.HasContent
                ? new BuildCacheAsset { OutputPath = assetResult.Js.OutputPath, FileName = assetResult.Js.FileName, Hash = assetResult.Js.Hash }
                : null,
            Pages = ssgResult.PageResults
                .Where(r => r.IsSuccess && r.OutputPath.Length > 0)
                .ToDictionary(
                    r => r.Route.UrlPath,
                    r => new BuildCachePage
                    {
                        OutputPath = r.OutputPath,
                        IsDynamic = InputHasher.IsDynamicRoute(r.Route.ComponentType),
                    }),
        };
        await BuildCacheWriter.WriteAsync(newCache, cachePath, cancellationToken);

        // Report results
        var elapsed = DateTime.UtcNow - startTime;
        reporter.CollectFromSsgResult(ssgResult);
        reporter.CollectFromAssetResult(assetResult);

        Console.WriteLine($"  Output: {outputDir}");
        Console.WriteLine($"  Site:   {(config.Site.Length > 0 ? config.Site : "(not configured)")}");
        if (basePath != "/")
        {
            Console.WriteLine($"  Base:   {basePath}");
        }

        var summary = reporter.FormatSummary(ssgResult, assetResult, elapsed);
        Console.Write(summary);

        var timings = BuildReporter.FormatPageTimings(ssgResult);
        if (timings.Length > 0)
        {
            Console.Write(timings);
        }

        var exitCode = reporter.HasErrors ? ExitCodes.DiagnosticErrors : ExitCodes.Success;
        Console.WriteLine(exitCode == ExitCodes.Success
            ? $"  Done!   {outputDir}"
            : $"  Build completed with {reporter.ErrorCount} error(s). Output: {outputDir}");

        var pages = ssgResult.PageResults
            .Select(p => new PageReport(
                p.Route.UrlPath,
                !p.IsSuccess ? "failed" : p.IsSkipped ? "skipped" : "rendered",
                p.OutputPath.Length > 0 ? p.OutputPath : null,
                Math.Round(p.Elapsed.TotalMilliseconds, 1)))
            .ToList();

        // Human-readable diagnostics were already printed by the summary; only JSON needs the report.
        if (output.Json)
        {
            output.Complete(CreateReport(reporter, exitCode, startTime, projectRoot, outputDir, pages), reporter.Diagnostics);
        }

        return exitCode;
    }

    private static int Finish(
        CliOutputScope output,
        BuildReporter reporter,
        int exitCode,
        DateTime startTime,
        string projectRoot,
        string outputDir,
        IReadOnlyList<PageReport>? pages)
    {
        if (!output.Json)
        {
            Console.WriteLine("  Build failed:");
        }

        output.Complete(CreateReport(reporter, exitCode, startTime, projectRoot, outputDir, pages), reporter.Diagnostics);
        return exitCode;
    }

    private static CliReport CreateReport(
        BuildReporter reporter,
        int exitCode,
        DateTime startTime,
        string projectRoot,
        string outputDir,
        IReadOnlyList<PageReport>? pages) => new()
        {
            Command = "build",
            ExitCode = exitCode,
            DurationMs = (long)(DateTime.UtcNow - startTime).TotalMilliseconds,
            ProjectRoot = projectRoot,
            OutputDirectory = outputDir,
            Pages = pages,
            Summary = CliReport.Summarize(reporter.Diagnostics),
            Diagnostics = CliReport.ToReports(reporter.Diagnostics),
        };

    /// <summary>
    /// Resolves referenced assemblies by probing the output directory first, then falling back
    /// to the NuGet global packages cache via <see cref="DepsJsonAssemblyResolver"/>.
    /// This ensures assemblies from both <c>&lt;ProjectReference&gt;</c> (copied to output) and
    /// <c>&lt;PackageReference&gt;</c> (in the NuGet cache) are discovered.
    /// </summary>
    private static List<Assembly> ResolveReferencedAssemblies(Assembly assembly)
    {
        var result = new List<Assembly> { assembly };
        var assemblyDir = Path.GetDirectoryName(assembly.Location);
        var resolver = DepsJsonAssemblyResolver.Create(assembly.Location);

        foreach (var referencedName in assembly.GetReferencedAssemblies())
        {
            // Try output directory first (project references).
            var candidatePath = assemblyDir is not null
                ? Path.Combine(assemblyDir, referencedName.Name + ".dll")
                : null;

            string? resolvedPath = candidatePath is not null && File.Exists(candidatePath)
                ? candidatePath
                : resolver?.ResolveAssemblyToPath(referencedName);

            if (resolvedPath is null)
            {
                continue;
            }

            try
            {
                var referenced = Assembly.LoadFrom(resolvedPath);
                result.Add(referenced);
            }
            catch
            {
                // Ignore load failures for individual assemblies
            }
        }

        return result;
    }

    /// <summary>
    /// Discovers global CSS component types from the assembly and its referenced assemblies.
    /// Scans the assembly's output directory and NuGet cache for referenced DLLs and includes
    /// types decorated with both <see cref="GlobalStyleAttribute"/> and <see cref="StylesAttribute"/>.
    /// </summary>
    private static IReadOnlyList<Type> DiscoverGlobalStyleTypes(Assembly assembly)
    {
        var assembliesToScan = ResolveReferencedAssemblies(assembly);
        return GlobalStyleDiscovery.DiscoverGlobalStyles(assembliesToScan);
    }

    /// <summary>
    /// Discovers <see cref="IIslandAssetProvider"/> implementations from the assembly and its
    /// referenced assemblies, then writes all declared island JS assets to the output directory.
    /// </summary>
    private static async Task WriteIslandAssetsAsync(Assembly assembly, string outputDirectory, CancellationToken cancellationToken)
    {
        var assembliesToScan = ResolveReferencedAssemblies(assembly);

        var allAssets = new List<IslandAssetDescriptor>();

        foreach (var scannedAssembly in assembliesToScan)
        {
            IEnumerable<Type> types;
            try
            {
                types = scannedAssembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = ex.Types.Where(t => t is not null).Cast<Type>();
            }

            foreach (var type in types)
            {
                if (type.IsAbstract || type.IsInterface)
                {
                    continue;
                }

                if (!typeof(IIslandAssetProvider).IsAssignableFrom(type))
                {
                    continue;
                }

                try
                {
                    var provider = (IIslandAssetProvider)Activator.CreateInstance(type)!;
                    allAssets.AddRange(provider.GetAssets());
                }
                catch
                {
                    // Ignore providers that cannot be instantiated
                }
            }
        }

        if (allAssets.Count == 0)
        {
            return;
        }

        var writer = new IslandAssetWriter(outputDirectory);
        await writer.WriteAsync(allAssets, cancellationToken);
    }

    /// <summary>
    /// Validates internal links if the user's assembly implements
    /// <c>Atoll.Lagoon.Validation.ILinkValidationConfiguration</c>.
    /// Uses reflection to avoid a hard dependency on <c>Atoll.Lagoon</c>.
    /// </summary>
    private static async Task ValidateLinksAsync(
        Assembly assembly,
        CollectionQuery collectionQuery,
        BuildReporter reporter)
    {
        const string interfaceName = "Atoll.Lagoon.Validation.ILinkValidationConfiguration";
        const string validatorTypeName = "Atoll.Lagoon.Validation.LagoonLinkValidator";

        // Find an ILinkValidationConfiguration implementation in the user's assembly
        Type? configType = null;
        foreach (var type in assembly.GetTypes())
        {
            if (type.IsAbstract || type.IsInterface)
            {
                continue;
            }

            var iface = type.GetInterface(interfaceName);
            if (iface is not null)
            {
                configType = type;
                break;
            }
        }

        if (configType is null)
        {
            return;
        }

        // Resolve LagoonLinkValidator from the assembly's dependencies
        Type? validatorType = null;
        foreach (var referencedAssembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            validatorType = referencedAssembly.GetType(validatorTypeName);
            if (validatorType is not null)
            {
                break;
            }
        }

        // Also try to find it via the assembly directory
        if (validatorType is null)
        {
            var assemblyDir = Path.GetDirectoryName(assembly.Location);
            if (assemblyDir is not null)
            {
                var lagoonDll = Path.Combine(assemblyDir, "Atoll.Lagoon.dll");
                if (File.Exists(lagoonDll))
                {
                    try
                    {
                        var lagoonAssembly = Assembly.LoadFrom(lagoonDll);
                        validatorType = lagoonAssembly.GetType(validatorTypeName);
                    }
                    catch
                    {
                        // Ignore load failures
                    }
                }
            }
        }

        if (validatorType is null)
        {
            reporter.Report(BuildDiagnostic.Create(
                AtollDiagnostics.IntegrationUnavailable,
                $"{configType.FullName} implements ILinkValidationConfiguration but Atoll.Lagoon could not be loaded; links were not validated."));
            return;
        }

        // Create config and validator instances
        var configInstance = Activator.CreateInstance(configType)!;
        var validator = Activator.CreateInstance(validatorType)!;

        // Find Validate(CollectionQuery, ILinkValidationConfiguration) overload
        MethodInfo? validateMethod = null;
        foreach (var method in validatorType.GetMethods())
        {
            if (method.Name != "Validate")
            {
                continue;
            }

            var parameters = method.GetParameters();
            if (parameters.Length == 2
                && parameters[0].ParameterType == typeof(CollectionQuery))
            {
                validateMethod = method;
                break;
            }
        }

        if (validateMethod is null)
        {
            Console.WriteLine("  Warning: Could not find Validate method on LagoonLinkValidator.");
            return;
        }

        // Validate is synchronous — no Task wrapping needed
        var result = validateMethod.Invoke(validator, [collectionQuery, configInstance]);
        await Task.CompletedTask;

        if (result is null)
        {
            return;
        }

        // Read result properties via dynamic
        dynamic validationResult = result;
        int pagesScanned;
        int linksChecked;
        int errorCount;
        try
        {
            pagesScanned = (int)validationResult.PagesScanned;
            linksChecked = (int)validationResult.LinksChecked;
            errorCount = (int)validationResult.Errors.Count;
        }
        catch
        {
            return;
        }

        if (errorCount == 0)
        {
            Console.WriteLine($"  Links:   {linksChecked} checked across {pagesScanned} page(s) — all valid");
            return;
        }

        Console.WriteLine($"  Links:   {errorCount} broken link(s) found across {pagesScanned} page(s)");
        try
        {
            foreach (var error in validationResult.Errors)
            {
                reporter.Report(BuildDiagnostic.Create(
                    AtollDiagnostics.BrokenLink,
                    (string)error.Message,
                    (string)error.SourcePage));
            }
        }
        catch
        {
            reporter.Report(BuildDiagnostic.Create(
                AtollDiagnostics.BrokenLink,
                $"{errorCount} broken link(s) detected."));
        }
    }

    /// <summary>
    /// Writes core Atoll framework assets to the output directory:
    /// <c>_atoll/island.js</c>, <c>_atoll/directives.js</c>, and (if Atoll.Lagoon
    /// is referenced) <c>_atoll/logo.png</c>. These are embedded resources served
    /// dynamically by the dev server but must be written to disk for SSG output.
    /// </summary>
    private static async Task WriteCoreFrameworkAssetsAsync(Assembly? userAssembly, string outputDirectory, CancellationToken cancellationToken)
    {
        var atollDir = Path.Combine(outputDirectory, "_atoll");
        Directory.CreateDirectory(atollDir);

        var count = 0;

        // island.js
        var islandJs = IslandScriptProvider.GetIslandScript();
        await File.WriteAllTextAsync(Path.Combine(atollDir, "island.js"), islandJs, cancellationToken);
        count++;

        // directives.js
        var directivesJs = IslandScriptProvider.GetDirectivesScript();
        await File.WriteAllTextAsync(Path.Combine(atollDir, "directives.js"), directivesJs, cancellationToken);
        count++;

        // logo.png — loaded via reflection to avoid a hard dependency on Atoll.Lagoon
        var logoPng = GetLagoonLogoPng(userAssembly);
        if (logoPng is not null)
        {
            await File.WriteAllBytesAsync(Path.Combine(atollDir, "logo.png"), logoPng, cancellationToken);
            count++;
        }

    }

    /// <summary>
    /// Loads the Atoll logo PNG from the <c>Atoll.Lagoon</c> assembly via reflection.
    /// Returns <c>null</c> if the assembly is not referenced or the resource is missing.
    /// </summary>
    private static byte[]? GetLagoonLogoPng(Assembly? userAssembly)
    {
        // Try to find Atoll.Lagoon in already-loaded assemblies first
        var lagoonAssembly = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(a => a.GetName().Name == "Atoll.Lagoon");

        // If not found, try loading from the user assembly's output directory
        if (lagoonAssembly is null && userAssembly is not null)
        {
            var assemblyDir = Path.GetDirectoryName(userAssembly.Location);
            if (assemblyDir is not null)
            {
                var lagoonDll = Path.Combine(assemblyDir, "Atoll.Lagoon.dll");
                if (File.Exists(lagoonDll))
                {
                    try
                    {
                        lagoonAssembly = Assembly.LoadFrom(lagoonDll);
                    }
                    catch
                    {
                        // Ignore load failures
                    }
                }
            }
        }

        if (lagoonAssembly is null)
        {
            return null;
        }

        const string resourceName = "Atoll.Lagoon.Assets.logo.png";
        using var stream = lagoonAssembly.GetManifestResourceStream(resourceName);
        if (stream is null)
        {
            return null;
        }

        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    /// <summary>
    /// Generates OG images if the user's assembly implements
    /// <c>Atoll.Lagoon.OpenGraph.IOgImageConfiguration</c>.
    /// Uses reflection to avoid a hard dependency on <c>Atoll.Lagoon</c>.
    /// </summary>
    private static async Task GenerateOgImagesAsync(
        Assembly assembly,
        CollectionQuery collectionQuery,
        string outputDirectory,
        string projectRoot,
        CancellationToken cancellationToken)
    {
        const string interfaceName = "Atoll.Lagoon.OpenGraph.IOgImageConfiguration";
        const string generatorTypeName = "Atoll.Lagoon.OpenGraph.OgImageGenerator";

        // Find an IOgImageConfiguration implementation in the user's assembly
        Type? configType = null;
        foreach (var type in assembly.GetTypes())
        {
            if (type.IsAbstract || type.IsInterface)
            {
                continue;
            }

            var iface = type.GetInterface(interfaceName);
            if (iface is not null)
            {
                configType = type;
                break;
            }
        }

        if (configType is null)
        {
            return;
        }

        // Resolve OgImageGenerator from the assembly's dependencies
        Type? generatorType = null;
        foreach (var referencedAssembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            generatorType = referencedAssembly.GetType(generatorTypeName);
            if (generatorType is not null)
            {
                break;
            }
        }

        // Also try to find it via the assembly's output directory
        if (generatorType is null)
        {
            var assemblyDir = Path.GetDirectoryName(assembly.Location);
            if (assemblyDir is not null)
            {
                var lagoonDll = Path.Combine(assemblyDir, "Atoll.Lagoon.dll");
                if (File.Exists(lagoonDll))
                {
                    try
                    {
                        var lagoonAssembly = Assembly.LoadFrom(lagoonDll);
                        generatorType = lagoonAssembly.GetType(generatorTypeName);
                    }
                    catch
                    {
                        // Ignore load failures
                    }
                }
            }
        }

        if (generatorType is null)
        {
            Console.WriteLine("  Warning: IOgImageConfiguration found but Atoll.Lagoon assembly could not be loaded.");
            return;
        }

        // Create config instance
        var configInstance = Activator.CreateInstance(configType)!;

        // Create generator instance: new OgImageGenerator(outputDirectory, projectRoot)
        var generator = Activator.CreateInstance(generatorType, outputDirectory, projectRoot)!;

        // Find GenerateAsync(CollectionQuery, IOgImageConfiguration, CancellationToken) — the 3-parameter overload
        MethodInfo? generateMethod = null;
        foreach (var method in generatorType.GetMethods())
        {
            if (method.Name != "GenerateAsync")
            {
                continue;
            }

            var parameters = method.GetParameters();
            if (parameters.Length == 3
                && parameters[0].ParameterType == typeof(CollectionQuery)
                && parameters[2].ParameterType == typeof(CancellationToken))
            {
                generateMethod = method;
                break;
            }
        }

        if (generateMethod is null)
        {
            Console.WriteLine("  Warning: Could not find GenerateAsync method on OgImageGenerator.");
            return;
        }

        var task = (Task)generateMethod.Invoke(generator, [collectionQuery, configInstance, cancellationToken])!;
        await task;

        // Get result stats via dynamic to avoid reflection on Task<T>.Result
        dynamic taskResult = task;
        int imageCount;
        try
        {
            imageCount = (int)taskResult.Result.ImageCount;
        }
        catch
        {
            imageCount = 0;
        }

        Console.WriteLine($"  OG:     {imageCount} images generated");
    }

    /// <summary>
    /// Generates the search index if the user's assembly implements
    /// <c>Atoll.Lagoon.Search.ISearchIndexConfiguration</c>.
    /// Uses reflection to avoid a hard dependency on <c>Atoll.Lagoon</c>.
    /// </summary>
    private static async Task GenerateSearchIndexAsync(
        Assembly assembly,
        CollectionQuery collectionQuery,
        string outputDirectory,
        CancellationToken cancellationToken)
    {
        const string interfaceName = "Atoll.Lagoon.Search.ISearchIndexConfiguration";
        const string generatorTypeName = "Atoll.Lagoon.Search.LagoonSearchIndexGenerator";

        // Find an ISearchIndexConfiguration implementation in the user's assembly
        Type? configType = null;
        foreach (var type in assembly.GetTypes())
        {
            if (type.IsAbstract || type.IsInterface)
            {
                continue;
            }

            var iface = type.GetInterface(interfaceName);
            if (iface is not null)
            {
                configType = type;
                break;
            }
        }

        if (configType is null)
        {
            return;
        }

        // Resolve LagoonSearchIndexGenerator from the assembly's dependencies
        Type? generatorType = null;
        foreach (var referencedAssembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            generatorType = referencedAssembly.GetType(generatorTypeName);
            if (generatorType is not null)
            {
                break;
            }
        }

        // Also try to find it via the assembly load context
        if (generatorType is null)
        {
            var assemblyDir = Path.GetDirectoryName(assembly.Location);
            if (assemblyDir is not null)
            {
                var lagoonDll = Path.Combine(assemblyDir, "Atoll.Lagoon.dll");
                if (File.Exists(lagoonDll))
                {
                    try
                    {
                        var lagoonAssembly = Assembly.LoadFrom(lagoonDll);
                        generatorType = lagoonAssembly.GetType(generatorTypeName);
                    }
                    catch
                    {
                        // Ignore load failures
                    }
                }
            }
        }

        if (generatorType is null)
        {
            Console.WriteLine("  Warning: ISearchIndexConfiguration found but Atoll.Lagoon assembly could not be loaded.");
            return;
        }

        // Create config instance
        var configInstance = Activator.CreateInstance(configType)!;

        // Create generator instance: new LagoonSearchIndexGenerator(outputDirectory)
        var generator = Activator.CreateInstance(generatorType, outputDirectory)!;

        // Find GenerateAsync(CollectionQuery, ISearchIndexConfiguration, CancellationToken) by scanning methods
        MethodInfo? generateMethod = null;
        foreach (var method in generatorType.GetMethods())
        {
            if (method.Name != "GenerateAsync")
            {
                continue;
            }

            var parameters = method.GetParameters();
            if (parameters.Length == 3
                && parameters[0].ParameterType == typeof(CollectionQuery)
                && parameters[2].ParameterType == typeof(CancellationToken))
            {
                generateMethod = method;
                break;
            }
        }

        if (generateMethod is null)
        {
            Console.WriteLine("  Warning: Could not find GenerateAsync method on LagoonSearchIndexGenerator.");
            return;
        }

        var task = (Task)generateMethod.Invoke(generator, [collectionQuery, configInstance, cancellationToken])!;
        await task;

        // Get result stats via dynamic to avoid reflection on Task<T>.Result
        dynamic taskResult = task;
        int entryCount;
        try
        {
            entryCount = (int)taskResult.Result.EntryCount;
        }
        catch
        {
            entryCount = 0;
        }

        Console.WriteLine($"  Search:  {entryCount} entries indexed");
    }

    /// <summary>
    /// Generates the <c>_redirects</c> file if the user's assembly implements
    /// <c>Atoll.Lagoon.Redirects.IRedirectConfiguration</c>.
    /// Uses reflection to avoid a hard dependency on <c>Atoll.Lagoon</c>.
    /// </summary>
    private static async Task GenerateRedirectsAsync(
        Assembly assembly,
        CollectionQuery collectionQuery,
        string outputDirectory,
        CancellationToken cancellationToken)
    {
        const string interfaceName = "Atoll.Lagoon.Redirects.IRedirectConfiguration";
        const string generatorTypeName = "Atoll.Lagoon.Redirects.LagoonRedirectGenerator";

        // Find an IRedirectConfiguration implementation in the user's assembly
        Type? configType = null;
        foreach (var type in assembly.GetTypes())
        {
            if (type.IsAbstract || type.IsInterface)
            {
                continue;
            }

            var iface = type.GetInterface(interfaceName);
            if (iface is not null)
            {
                configType = type;
                break;
            }
        }

        if (configType is null)
        {
            return;
        }

        // Resolve LagoonRedirectGenerator from the assembly's dependencies
        Type? generatorType = null;
        foreach (var referencedAssembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            generatorType = referencedAssembly.GetType(generatorTypeName);
            if (generatorType is not null)
            {
                break;
            }
        }

        // Also try to find it via the assembly directory
        if (generatorType is null)
        {
            var assemblyDir = Path.GetDirectoryName(assembly.Location);
            if (assemblyDir is not null)
            {
                var lagoonDll = Path.Combine(assemblyDir, "Atoll.Lagoon.dll");
                if (File.Exists(lagoonDll))
                {
                    try
                    {
                        var lagoonAssembly = Assembly.LoadFrom(lagoonDll);
                        generatorType = lagoonAssembly.GetType(generatorTypeName);
                    }
                    catch
                    {
                        // Ignore load failures
                    }
                }
            }
        }

        if (generatorType is null)
        {
            Console.WriteLine("  Warning: IRedirectConfiguration found but Atoll.Lagoon assembly could not be loaded.");
            return;
        }

        // Create config instance
        var configInstance = Activator.CreateInstance(configType)!;

        // Create generator instance: new LagoonRedirectGenerator(outputDirectory)
        var generator = Activator.CreateInstance(generatorType, outputDirectory)!;

        // Find GenerateAsync(CollectionQuery, IRedirectConfiguration, CancellationToken) by scanning methods
        MethodInfo? generateMethod = null;
        foreach (var method in generatorType.GetMethods())
        {
            if (method.Name != "GenerateAsync")
            {
                continue;
            }

            var parameters = method.GetParameters();
            if (parameters.Length == 3
                && parameters[0].ParameterType == typeof(CollectionQuery)
                && parameters[2].ParameterType == typeof(CancellationToken))
            {
                generateMethod = method;
                break;
            }
        }

        if (generateMethod is null)
        {
            Console.WriteLine("  Warning: Could not find GenerateAsync method on LagoonRedirectGenerator.");
            return;
        }

        var task = (Task)generateMethod.Invoke(generator, [collectionQuery, configInstance, cancellationToken])!;
        await task;

        // Get result stats via dynamic to avoid reflection on Task<T>.Result
        dynamic taskResult = task;
        int ruleCount;
        try
        {
            ruleCount = (int)taskResult.Result.RuleCount;
        }
        catch
        {
            ruleCount = 0;
        }

        Console.WriteLine($"  Redirects: {ruleCount} rule(s) written to _redirects");
    }

    /// <summary>
    /// Scans the user assembly for an <c>ILlmsTxtConfiguration</c> implementation and, if found,
    /// generates <c>llms.txt</c> (and optionally <c>llms-full.txt</c>) via <c>LlmsTxtGenerator</c>.
    /// </summary>
    private static async Task GenerateLlmsTxtAsync(
        Assembly assembly,
        CollectionQuery collectionQuery,
        string outputDirectory,
        string basePath,
        CancellationToken cancellationToken)
    {
        const string interfaceName = "Atoll.Lagoon.LlmsTxt.ILlmsTxtConfiguration";
        const string generatorTypeName = "Atoll.Lagoon.LlmsTxt.LlmsTxtGenerator";

        // Find an ILlmsTxtConfiguration implementation in the user's assembly
        Type? configType = null;
        foreach (var type in assembly.GetTypes())
        {
            if (type.IsAbstract || type.IsInterface)
            {
                continue;
            }

            var iface = type.GetInterface(interfaceName);
            if (iface is not null)
            {
                configType = type;
                break;
            }
        }

        if (configType is null)
        {
            return;
        }

        // Resolve LlmsTxtGenerator from the assembly's dependencies
        Type? generatorType = null;
        foreach (var referencedAssembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            generatorType = referencedAssembly.GetType(generatorTypeName);
            if (generatorType is not null)
            {
                break;
            }
        }

        // Also try to find it via the assembly directory
        if (generatorType is null)
        {
            var assemblyDir = Path.GetDirectoryName(assembly.Location);
            if (assemblyDir is not null)
            {
                var lagoonDll = Path.Combine(assemblyDir, "Atoll.Lagoon.dll");
                if (File.Exists(lagoonDll))
                {
                    try
                    {
                        var lagoonAssembly = Assembly.LoadFrom(lagoonDll);
                        generatorType = lagoonAssembly.GetType(generatorTypeName);
                    }
                    catch
                    {
                        // Ignore load failures
                    }
                }
            }
        }

        if (generatorType is null)
        {
            Console.WriteLine("  Warning: ILlmsTxtConfiguration found but Atoll.Lagoon assembly could not be loaded.");
            return;
        }

        // Create config instance
        var configInstance = Activator.CreateInstance(configType)!;

        // Create generator instance: new LlmsTxtGenerator(outputDirectory)
        var generator = Activator.CreateInstance(generatorType, outputDirectory)!;
        generatorType.GetProperty("BasePath")?.SetValue(generator, basePath);

        // Find GenerateAsync(CollectionQuery, ILlmsTxtConfiguration, CancellationToken) by scanning methods
        MethodInfo? generateMethod = null;
        foreach (var method in generatorType.GetMethods())
        {
            if (method.Name != "GenerateAsync")
            {
                continue;
            }

            var parameters = method.GetParameters();
            if (parameters.Length == 3
                && parameters[0].ParameterType == typeof(CollectionQuery)
                && parameters[2].ParameterType == typeof(CancellationToken))
            {
                generateMethod = method;
                break;
            }
        }

        if (generateMethod is null)
        {
            Console.WriteLine("  Warning: Could not find GenerateAsync method on LlmsTxtGenerator.");
            return;
        }

        var task = (Task)generateMethod.Invoke(generator, [collectionQuery, configInstance, cancellationToken])!;
        await task;

        // Get result stats via dynamic to avoid reflection on Task<T>.Result
        dynamic taskResult = task;
        int documentCount;
        int markdownPageCount;
        try
        {
            documentCount = (int)taskResult.Result.DocumentCount;
            markdownPageCount = (int)taskResult.Result.MarkdownPageCount;
        }
        catch
        {
            documentCount = 0;
            markdownPageCount = 0;
        }

        Console.WriteLine($"  LLMs:    {documentCount} document(s) exported to llms.txt, {markdownPageCount} Markdown page(s)");
    }

    /// <summary>
    /// Attempts to build a <see cref="RedirectMap"/> from the loaded user assembly.
    /// If the assembly's types include an <c>IRedirectMapProvider</c> implementation,
    /// its <c>GetRedirectMap()</c> method is called via reflection. Otherwise,
    /// <see cref="RedirectMap.Empty"/> is returned so that a stable (empty)
    /// <c>redirects.json</c> is always written to the output directory.
    /// </summary>
    private static RedirectMap BuildRedirectMapFromAssembly(Assembly? assembly)
    {
        if (assembly is null)
        {
            return RedirectMap.Empty;
        }

        const string interfaceName = "Atoll.Redirects.IRedirectMapProvider";

        foreach (var type in assembly.GetExportedTypes())
        {
            if (type.IsAbstract || type.IsInterface)
            {
                continue;
            }

            var iface = type.GetInterface(interfaceName);
            if (iface is null)
            {
                continue;
            }

            try
            {
                var instance = Activator.CreateInstance(type)!;
                var method = type.GetMethod("GetRedirectMap");
                if (method is not null)
                {
                    var result = method.Invoke(instance, null);
                    if (result is RedirectMap map)
                    {
                        return map;
                    }
                }
            }
            catch
            {
                // If reflection-based loading fails, fall back to empty map
            }

            break;
        }

        return RedirectMap.Empty;
    }

}
