namespace Atoll.Cli;

/// <summary>
/// Process exit codes returned by the <c>atoll</c> CLI. These values are a stable contract for scripts and AI agents.
/// </summary>
public static class ExitCodes
{
    /// <summary>The command completed without errors (warnings may still be reported).</summary>
    public const int Success = 0;

    /// <summary>The command ran but reported one or more error diagnostics (e.g. failed pages, broken links, invalid content).</summary>
    public const int DiagnosticErrors = 1;

    /// <summary>The command could not run because of invalid input (missing project, unreadable configuration, bad arguments).</summary>
    public const int InvalidInput = 2;

    /// <summary>The user project failed to compile (<c>dotnet build</c> returned a non-zero exit code).</summary>
    public const int CompilationFailed = 3;

    /// <summary>The command was cancelled (e.g. Ctrl+C).</summary>
    public const int Cancelled = 130;
}
