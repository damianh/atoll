using Atoll.Build.Diagnostics;
using Atoll.Cli.Output;
using Atoll.Cli.Project;

namespace Atoll.Cli.Commands;

/// <summary>
/// Handles the <c>atoll check</c> command: validates <c>atoll.json</c>, compiles the project, validates routes and
/// every content entry against its collection schema — without rendering or writing any output.
/// </summary>
public sealed class CheckCommandHandler
{
    /// <summary>
    /// Gets the destination for the <c>--json</c> report. Defaults to stdout; tests can capture it.
    /// </summary>
    internal TextWriter? JsonOutput { get; init; }

    /// <summary>
    /// Executes the check command.
    /// </summary>
    /// <param name="projectRoot">The project root directory.</param>
    /// <param name="json">When <c>true</c>, writes a JSON report to stdout and human-readable output to stderr.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The process exit code (see <see cref="ExitCodes"/>).</returns>
    public async Task<int> ExecuteAsync(string projectRoot, bool json, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(projectRoot);

        using var output = new CliOutputScope(json, JsonOutput);
        var startTime = DateTime.UtcNow;
        Console.WriteLine($"Atoll ({CliInfo.Version}) — checking project...");

        var result = await RunAsync(projectRoot, cancellationToken);

        if (!output.Json)
        {
            if (result.Routes is { } routes)
            {
                Console.WriteLine($"  Routes:      {routes.Count}");
            }

            if (result.Collections is { Count: > 0 } collections)
            {
                foreach (var collection in collections)
                {
                    Console.WriteLine($"  Collection:  {collection.Name} — {collection.Entries} entries"
                        + (collection.InvalidEntries > 0 ? $", {collection.InvalidEntries} invalid" : ""));
                }
            }

            Console.WriteLine(result.Summary.Errors == 0
                ? $"  ✓ No errors ({result.Summary.Warnings} warnings)"
                : $"  ✗ {result.Summary.Errors} errors, {result.Summary.Warnings} warnings");
        }

        var report = new CliReport
        {
            Command = "check",
            ExitCode = result.ExitCode,
            DurationMs = (long)(DateTime.UtcNow - startTime).TotalMilliseconds,
            ProjectRoot = result.ProjectRoot,
            Routes = result.Routes,
            Collections = result.Collections,
            Summary = result.Summary,
            Diagnostics = result.Diagnostics,
        };
        output.Complete(report, result.RawDiagnostics);
        return result.ExitCode;
    }

    /// <summary>
    /// Runs all checks and returns the results without writing anything. Used by <c>atoll check</c> and the MCP server.
    /// </summary>
    /// <param name="projectRoot">The project root directory.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The check results.</returns>
    public static async Task<CheckResult> RunAsync(string projectRoot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(projectRoot);

        var reporter = new BuildReporter();
        var project = await ProjectLoader.LoadAsync(projectRoot, reporter, cancellationToken);
        return Check(project, reporter);
    }

    /// <summary>
    /// Runs the checks against an already-loaded project.
    /// </summary>
    /// <param name="project">The loaded project (it may have failed to load).</param>
    /// <param name="reporter">The reporter that received the load diagnostics; check diagnostics are added to it.</param>
    /// <returns>The check results.</returns>
    public static CheckResult Check(LoadedProject project, BuildReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(reporter);

        ProjectChecks.ValidateConfigFile(project.Root, reporter);

        IReadOnlyList<RouteReport>? routes = null;
        IReadOnlyList<CollectionReport>? collections = null;
        var exitCode = project.FailureExitCode;
        if (project.IsLoaded)
        {
            routes = ProjectChecks.ValidateRoutes(project.Routes, reporter);
            if (project.ContentConfig is { } contentConfig)
            {
                collections = ProjectChecks.ValidateContent(contentConfig, reporter);
            }

            exitCode = reporter.HasErrors ? ExitCodes.DiagnosticErrors : ExitCodes.Success;
        }

        return new CheckResult(
            exitCode,
            project.Root,
            routes,
            collections,
            CliReport.Summarize(reporter.Diagnostics),
            CliReport.ToReports(reporter.Diagnostics),
            reporter.Diagnostics);
    }
}

/// <summary>
/// The outcome of <see cref="CheckCommandHandler.RunAsync"/>.
/// </summary>
/// <param name="ExitCode">The exit code (see <see cref="ExitCodes"/>).</param>
/// <param name="ProjectRoot">The absolute project root.</param>
/// <param name="Routes">The discovered routes, or <c>null</c> when the project could not be loaded.</param>
/// <param name="Collections">The content collections, or <c>null</c> when the project has none or could not be loaded.</param>
/// <param name="Summary">Diagnostic counts.</param>
/// <param name="Diagnostics">The serializable diagnostics, errors first.</param>
/// <param name="RawDiagnostics">The original diagnostics.</param>
public sealed record CheckResult(
    int ExitCode,
    string ProjectRoot,
    IReadOnlyList<RouteReport>? Routes,
    IReadOnlyList<CollectionReport>? Collections,
    DiagnosticSummary Summary,
    IReadOnlyList<DiagnosticReport> Diagnostics,
    IReadOnlyList<BuildDiagnostic> RawDiagnostics);
