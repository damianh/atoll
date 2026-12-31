namespace Atoll.Build.Diagnostics;

/// <summary>
/// Represents the severity level of a build diagnostic.
/// </summary>
public enum DiagnosticSeverity
{
    /// <summary>
    /// Informational message about build progress.
    /// </summary>
    Info,

    /// <summary>
    /// Warning that does not prevent the build from completing.
    /// </summary>
    Warning,

    /// <summary>
    /// Error that indicates a build failure.
    /// </summary>
    Error,
}

/// <summary>
/// Represents a single diagnostic message emitted during the build process.
/// </summary>
public sealed class BuildDiagnostic
{
    /// <summary>
    /// Initializes a new <see cref="BuildDiagnostic"/>.
    /// </summary>
    /// <param name="severity">The diagnostic severity.</param>
    /// <param name="message">The diagnostic message.</param>
    public BuildDiagnostic(DiagnosticSeverity severity, string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        Severity = severity;
        Message = message;
    }

    /// <summary>
    /// Initializes a new <see cref="BuildDiagnostic"/> with source context.
    /// </summary>
    /// <param name="severity">The diagnostic severity.</param>
    /// <param name="message">The diagnostic message.</param>
    /// <param name="source">The source file or route that produced this diagnostic.</param>
    public BuildDiagnostic(DiagnosticSeverity severity, string message, string source)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(source);
        Severity = severity;
        Message = message;
        Source = source;
    }

    /// <summary>
    /// Gets the diagnostic severity level.
    /// </summary>
    public DiagnosticSeverity Severity { get; }

    /// <summary>
    /// Gets the diagnostic message text.
    /// </summary>
    public string Message { get; }

    /// <summary>
    /// Gets the source file or route that produced this diagnostic, or <c>null</c> if not applicable.
    /// </summary>
    public string? Source { get; }

    /// <summary>
    /// Gets the stable diagnostic code (e.g. <c>ATOLL4001</c>, or a compiler code such as <c>CS0103</c>), if any.
    /// </summary>
    public string? Code { get; init; }

    /// <summary>
    /// Gets the file the diagnostic refers to, if known.
    /// </summary>
    public string? File { get; init; }

    /// <summary>
    /// Gets the 1-based line in <see cref="File"/>, if known.
    /// </summary>
    public int? Line { get; init; }

    /// <summary>
    /// Gets the 1-based column in <see cref="File"/>, if known.
    /// </summary>
    public int? Column { get; init; }

    /// <summary>
    /// Gets an actionable suggestion for fixing the problem, if any.
    /// </summary>
    public string? Hint { get; init; }

    /// <summary>
    /// Gets a documentation URL describing the diagnostic, if any.
    /// </summary>
    public string? HelpUrl { get; init; }

    /// <summary>
    /// Creates a diagnostic from a catalogued <see cref="DiagnosticDescriptor"/>.
    /// </summary>
    /// <param name="descriptor">The descriptor that supplies the code, severity, hint and help URL.</param>
    /// <param name="message">The specific message for this occurrence.</param>
    /// <param name="source">The route or source that produced the diagnostic, if any.</param>
    /// <returns>A new <see cref="BuildDiagnostic"/>.</returns>
    public static BuildDiagnostic Create(DiagnosticDescriptor descriptor, string message, string? source = null)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(message);

        var diagnostic = source is null
            ? new BuildDiagnostic(descriptor.DefaultSeverity, message) { Code = descriptor.Code, Hint = descriptor.Hint, HelpUrl = descriptor.HelpUrl }
            : new BuildDiagnostic(descriptor.DefaultSeverity, message, source) { Code = descriptor.Code, Hint = descriptor.Hint, HelpUrl = descriptor.HelpUrl };
        return diagnostic;
    }

    /// <summary>
    /// Returns a copy of this diagnostic pointing at the given file location.
    /// </summary>
    /// <param name="file">The file the diagnostic refers to.</param>
    /// <param name="line">The 1-based line, if known.</param>
    /// <param name="column">The 1-based column, if known.</param>
    /// <returns>A new <see cref="BuildDiagnostic"/> with the location set.</returns>
    public BuildDiagnostic WithLocation(string? file, int? line = null, int? column = null) =>
        Source is null
            ? new BuildDiagnostic(Severity, Message) { Code = Code, Hint = Hint, HelpUrl = HelpUrl, File = file, Line = line, Column = column }
            : new BuildDiagnostic(Severity, Message, Source) { Code = Code, Hint = Hint, HelpUrl = HelpUrl, File = file, Line = line, Column = column };

    /// <inheritdoc />
    public override string ToString()
    {
        var severity = Severity switch
        {
            DiagnosticSeverity.Error => "error",
            DiagnosticSeverity.Warning => "warning",
            _ => "info",
        };
        var code = Code is null ? "" : " " + Code;
        var location = File is null ? "" : Line is null ? $"{File}: " : $"{File}({Line}{(Column is null ? "" : "," + Column)}): ";
        var source = Source is null ? "" : $" [{Source}]";
        return $"{location}{severity}{code}: {Message}{source}";
    }
}
