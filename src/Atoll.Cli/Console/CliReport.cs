using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Atoll.Build.Diagnostics;

namespace Atoll.Cli.Output;

/// <summary>
/// A machine-readable command report written to stdout by <c>--json</c>. The shape is versioned via
/// <see cref="Version"/>; fields are only ever added within a version.
/// </summary>
public sealed class CliReport
{
    /// <summary>Gets the report schema version.</summary>
    public int Version { get; init; } = 1;

    /// <summary>Gets the command that produced the report (<c>build</c>, <c>check</c>, ...).</summary>
    public required string Command { get; init; }

    /// <summary>Gets whether the command succeeded (no error diagnostics).</summary>
    public bool Success => ExitCode == ExitCodes.Success;

    /// <summary>Gets the process exit code.</summary>
    public required int ExitCode { get; init; }

    /// <summary>Gets the wall-clock duration in milliseconds.</summary>
    public long DurationMs { get; init; }

    /// <summary>Gets the absolute project root.</summary>
    public string? ProjectRoot { get; init; }

    /// <summary>Gets the absolute output directory (build only).</summary>
    public string? OutputDirectory { get; init; }

    /// <summary>Gets the per-page results (build only).</summary>
    public IReadOnlyList<PageReport>? Pages { get; init; }

    /// <summary>Gets the discovered routes (check only).</summary>
    public IReadOnlyList<RouteReport>? Routes { get; init; }

    /// <summary>Gets the content collections (check only).</summary>
    public IReadOnlyList<CollectionReport>? Collections { get; init; }

    /// <summary>Gets error and warning counts.</summary>
    public required DiagnosticSummary Summary { get; init; }

    /// <summary>Gets all diagnostics, errors first.</summary>
    public required IReadOnlyList<DiagnosticReport> Diagnostics { get; init; }

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>
    /// Serializes the report as indented camelCase JSON.
    /// </summary>
    /// <returns>The JSON text.</returns>
    public string ToJson() => JsonSerializer.Serialize(this, SerializerOptions);

    /// <summary>
    /// Converts diagnostics into their serializable form, errors first.
    /// </summary>
    /// <param name="diagnostics">The collected diagnostics.</param>
    /// <returns>The serializable diagnostics.</returns>
    public static IReadOnlyList<DiagnosticReport> ToReports(IEnumerable<BuildDiagnostic> diagnostics) =>
        diagnostics
            .OrderByDescending(d => d.Severity)
            .Select(DiagnosticReport.From)
            .ToList();

    /// <summary>
    /// Computes the summary counts for a set of diagnostics.
    /// </summary>
    /// <param name="diagnostics">The diagnostics.</param>
    /// <returns>The error, warning and info counts.</returns>
    public static DiagnosticSummary Summarize(IEnumerable<BuildDiagnostic> diagnostics)
    {
        var list = diagnostics.ToList();
        return new DiagnosticSummary(
            list.Count(d => d.Severity == DiagnosticSeverity.Error),
            list.Count(d => d.Severity == DiagnosticSeverity.Warning),
            list.Count(d => d.Severity == DiagnosticSeverity.Info));
    }
}

/// <summary>Diagnostic counts by severity.</summary>
/// <param name="Errors">The number of errors.</param>
/// <param name="Warnings">The number of warnings.</param>
/// <param name="Infos">The number of informational diagnostics.</param>
public sealed record DiagnosticSummary(int Errors, int Warnings, int Infos);

/// <summary>A serializable diagnostic.</summary>
public sealed class DiagnosticReport
{
    /// <summary>Gets the diagnostic code (e.g. <c>ATOLL4001</c> or <c>CS0103</c>).</summary>
    public string? Code { get; init; }

    /// <summary>Gets the severity: <c>error</c>, <c>warning</c> or <c>info</c>.</summary>
    public required string Severity { get; init; }

    /// <summary>Gets the message.</summary>
    public required string Message { get; init; }

    /// <summary>Gets the file, if known.</summary>
    public string? File { get; init; }

    /// <summary>Gets the 1-based line, if known.</summary>
    public int? Line { get; init; }

    /// <summary>Gets the 1-based column, if known.</summary>
    public int? Column { get; init; }

    /// <summary>Gets the route or other source, if any.</summary>
    public string? Source { get; init; }

    /// <summary>Gets a fix suggestion, if any.</summary>
    public string? Hint { get; init; }

    /// <summary>Gets a documentation URL, if any.</summary>
    public string? HelpUrl { get; init; }

    /// <summary>
    /// Converts a <see cref="BuildDiagnostic"/> into its serializable form.
    /// </summary>
    /// <param name="diagnostic">The diagnostic.</param>
    /// <returns>The report.</returns>
    public static DiagnosticReport From(BuildDiagnostic diagnostic) => new()
    {
        Code = diagnostic.Code,
        Severity = diagnostic.Severity switch
        {
            DiagnosticSeverity.Error => "error",
            DiagnosticSeverity.Warning => "warning",
            _ => "info",
        },
        Message = diagnostic.Message,
        File = diagnostic.File,
        Line = diagnostic.Line,
        Column = diagnostic.Column,
        Source = diagnostic.Source,
        Hint = diagnostic.Hint,
        HelpUrl = diagnostic.HelpUrl,
    };
}

/// <summary>A built page.</summary>
/// <param name="Route">The URL path.</param>
/// <param name="Status"><c>rendered</c>, <c>skipped</c> (incremental cache) or <c>failed</c>.</param>
/// <param name="OutputPath">The written file, if any.</param>
/// <param name="DurationMs">Render time in milliseconds.</param>
public sealed record PageReport(string Route, string Status, string? OutputPath, double DurationMs);

/// <summary>A discovered route.</summary>
/// <param name="Pattern">The route pattern (e.g. <c>/blog/[slug]</c>).</param>
/// <param name="Type">The full name of the page or endpoint type.</param>
/// <param name="Kind"><c>page</c> or <c>endpoint</c>.</param>
/// <param name="Dynamic">Whether the pattern has parameters.</param>
/// <param name="Layout">The full name of the layout type, if any.</param>
/// <param name="StaticPaths">The number of static paths (dynamic pages with <c>IStaticPathsProvider</c>), if enumerated.</param>
public sealed record RouteReport(string Pattern, string Type, string Kind, bool Dynamic, string? Layout, int? StaticPaths);

/// <summary>A content collection.</summary>
/// <param name="Name">The collection name.</param>
/// <param name="Schema">The full name of the frontmatter schema type.</param>
/// <param name="Directory">The absolute content directory.</param>
/// <param name="Entries">The number of Markdown entries.</param>
/// <param name="InvalidEntries">The number of entries whose frontmatter failed validation.</param>
public sealed record CollectionReport(string Name, string Schema, string Directory, int Entries, int InvalidEntries);
