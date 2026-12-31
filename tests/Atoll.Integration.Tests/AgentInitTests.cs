using Atoll.Cli;
using Atoll.Cli.Agent;

namespace Atoll.Integration.Tests;

public sealed class AgentInitTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "atoll-agent-init-" + Guid.NewGuid().ToString("N"));

    public AgentInitTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public async Task ShouldWriteSkillAndAgentsFile()
    {
        var exitCode = await CommandFactory.CreateRootCommand().Parse(["agent", "init", "--root", _dir]).InvokeAsync();

        exitCode.ShouldBe(ExitCodes.Success);
        (await File.ReadAllTextAsync(Path.Combine(_dir, AgentFiles.SkillRelativePath))).ShouldContain("name: atoll");
        (await File.ReadAllTextAsync(Path.Combine(_dir, "AGENTS.md"))).ShouldContain("Atoll");
    }

    [Fact]
    public async Task ShouldKeepExistingAgentsFileUnlessForced()
    {
        var agentsPath = Path.Combine(_dir, "AGENTS.md");
        await File.WriteAllTextAsync(agentsPath, "mine");

        var written = await AgentFiles.WriteAsync(_dir, force: false, CancellationToken.None);
        written.ShouldNotContain("AGENTS.md");
        (await File.ReadAllTextAsync(agentsPath)).ShouldBe("mine");

        await AgentFiles.WriteAsync(_dir, force: true, CancellationToken.None);
        (await File.ReadAllTextAsync(agentsPath)).ShouldBe(AgentFiles.Agents);
    }
}
