using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Atoll.Build.Diagnostics;
using Atoll.Cli.Commands;
using Atoll.Cli.Project;

namespace Atoll.Cli.Mcp;

/// <summary>
/// Holds the project loaded by <c>atoll mcp</c>. The project is compiled and loaded on first use and reloaded by the
/// <c>check</c> and <c>build</c> tools; it is loaded in an isolated context so it can be rebuilt while the server runs.
/// All access is serialized because rendering and builds share process-wide state (e.g. console output).
/// </summary>
public sealed class AtollMcpSession : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private LoadedProject? _project;
    private CheckResult? _lastCheck;

    /// <summary>
    /// Initializes a new session for the project at <paramref name="projectRoot"/>.
    /// </summary>
    /// <param name="projectRoot">The project root directory.</param>
    public AtollMcpSession(string projectRoot)
    {
        ArgumentNullException.ThrowIfNull(projectRoot);
        ProjectRoot = Path.GetFullPath(projectRoot);
    }

    /// <summary>Gets the absolute project root.</summary>
    public string ProjectRoot { get; }

    /// <summary>Gets the JSON options used for tool results: camelCase, nulls omitted.</summary>
    internal static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReferenceHandler = ReferenceHandler.IgnoreCycles,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>
    /// Runs <paramref name="action"/> with exclusive access to the session.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="action">The action.</param>
    /// <param name="cancellationToken">A token to cancel waiting for access.</param>
    /// <returns>The action's result.</returns>
    public async Task<T> RunExclusiveAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await action();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Returns the loaded project, compiling and loading it on first use. Must be called inside
    /// <see cref="RunExclusiveAsync{T}"/>.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The project and the result of checking it.</returns>
    internal async Task<(LoadedProject Project, CheckResult Check)> GetProjectAsync(CancellationToken cancellationToken)
    {
        if (_project is null || _lastCheck is null)
        {
            await ReloadAsync(cancellationToken);
        }

        return (_project!, _lastCheck!);
    }

    /// <summary>
    /// Recompiles and reloads the project and runs all checks. Must be called inside <see cref="RunExclusiveAsync{T}"/>.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The check result.</returns>
    internal async Task<CheckResult> ReloadAsync(CancellationToken cancellationToken)
    {
        var reporter = new BuildReporter();
        var project = await ProjectLoader.LoadAsync(ProjectRoot, reporter, isolated: true, cancellationToken);
        var check = CheckCommandHandler.Check(project, reporter);

        _project?.Unload();
        _project = project;
        _lastCheck = check;
        return check;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _project?.Unload();
        _project = null;
        _gate.Dispose();
        try
        {
            var shadowRoot = Path.Combine(Path.GetTempPath(), "atoll-shadow", $"pid-{Environment.ProcessId}");
            if (Directory.Exists(shadowRoot))
            {
                Directory.Delete(shadowRoot, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: files may still be mapped until the process exits.
        }
    }
}
