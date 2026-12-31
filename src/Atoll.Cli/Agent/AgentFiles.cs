namespace Atoll.Cli.Agent;

/// <summary>
/// Writes AI agent guidance (an <c>AGENTS.md</c> and the Atoll agent skill) into an Atoll project.
/// The content is embedded from the repository's <c>skills/atoll</c> directory at build time.
/// </summary>
public static class AgentFiles
{
    /// <summary>
    /// The project-relative path of the agent instructions file.
    /// </summary>
    public const string AgentsFileName = "AGENTS.md";

    /// <summary>
    /// Gets the project-relative path the Atoll skill is written to.
    /// </summary>
    public static string SkillRelativePath { get; } = Path.Combine(".github", "skills", "atoll", "SKILL.md");

    /// <summary>
    /// Gets the embedded Atoll skill (<c>SKILL.md</c>) content.
    /// </summary>
    public static string Skill => ReadResource("Atoll.Cli.Agent.SKILL.md");

    /// <summary>
    /// Gets the embedded project <c>AGENTS.md</c> content.
    /// </summary>
    public static string Agents => ReadResource("Atoll.Cli.Agent.AGENTS.md");

    /// <summary>
    /// Writes the agent files into <paramref name="projectRoot"/>. The skill is always refreshed because Atoll owns it;
    /// an existing <c>AGENTS.md</c> is user-owned and only replaced when <paramref name="force"/> is <c>true</c>.
    /// </summary>
    /// <param name="projectRoot">The project root directory.</param>
    /// <param name="force">Whether to overwrite an existing <c>AGENTS.md</c>.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The project-relative paths that were written.</returns>
    public static async Task<IReadOnlyList<string>> WriteAsync(string projectRoot, bool force, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(projectRoot);

        var written = new List<string>();

        var skillPath = Path.Combine(projectRoot, SkillRelativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(skillPath)!);
        await File.WriteAllTextAsync(skillPath, Skill, cancellationToken);
        written.Add(SkillRelativePath);

        var agentsPath = Path.Combine(projectRoot, AgentsFileName);
        if (force || !File.Exists(agentsPath))
        {
            await File.WriteAllTextAsync(agentsPath, Agents, cancellationToken);
            written.Add(AgentsFileName);
        }

        return written;
    }

    private static string ReadResource(string name)
    {
        using var stream = typeof(AgentFiles).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Embedded resource '{name}' not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
