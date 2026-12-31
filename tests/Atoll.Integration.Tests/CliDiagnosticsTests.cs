using System.Text.Json;
using Atoll.Build.Diagnostics;
using Atoll.Cli;
using Atoll.Cli.Commands;
using Atoll.Cli.Project;
using Atoll.Routing;

namespace Atoll.Integration.Tests;

public sealed class CliDiagnosticsTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "atoll-diag-" + Guid.NewGuid().ToString("N")[..8]);

    public CliDiagnosticsTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void ParseMSBuildOutputShouldExtractLocatedDiagnosticsAndDeduplicate()
    {
        const string output = """
            C:\site\Pages\Index.cs(12,17): error CS0103: The name 'foo' does not exist in the current context [C:\site\Site.csproj]
            C:\site\Pages\Index.cs(12,17): error CS0103: The name 'foo' does not exist in the current context [C:\site\Site.csproj]
            C:\site\Pages\About.cs(3,1): warning ATOLL0001: Page 'About' has no [PageRoute] [C:\site\Site.csproj]
            Build FAILED.
            """;

        var diagnostics = ProjectLoader.ParseMSBuildOutput(output);

        diagnostics.Count.ShouldBe(2);
        var error = diagnostics[0];
        error.ShouldSatisfyAllConditions(
            () => error.Severity.ShouldBe(DiagnosticSeverity.Error),
            () => error.Code.ShouldBe("CS0103"),
            () => error.File.ShouldBe(@"C:\site\Pages\Index.cs"),
            () => error.Line.ShouldBe(12),
            () => error.Column.ShouldBe(17),
            () => error.Message.ShouldBe("The name 'foo' does not exist in the current context"));
        diagnostics[1].HelpUrl.ShouldBe("https://damianh.github.io/atoll/error-codes/#atoll0001");
    }

    [Fact]
    public async Task BuildWithJsonShouldReportMissingProjectOnStdoutWithInvalidInputExitCode()
    {
        var json = new StringWriter();
        var handler = new BuildCommandHandler { JsonOutput = json };

        var exitCode = await handler.ExecuteAsync(_tempDir, noCache: true, json: true, TestContext.Current.CancellationToken);

        exitCode.ShouldBe(ExitCodes.InvalidInput);
        using var report = JsonDocument.Parse(json.ToString());
        var root = report.RootElement;
        root.GetProperty("command").GetString().ShouldBe("build");
        root.GetProperty("success").GetBoolean().ShouldBeFalse();
        root.GetProperty("exitCode").GetInt32().ShouldBe(ExitCodes.InvalidInput);
        var diagnostic = root.GetProperty("diagnostics")[0];
        diagnostic.GetProperty("code").GetString().ShouldBe("ATOLL1101");
        diagnostic.GetProperty("severity").GetString().ShouldBe("error");
        diagnostic.GetProperty("hint").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task ErrorCodesPageShouldDocumentEveryDiagnosticCode()
    {
        var page = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "docs", "Docs", "Content", "docs", "error-codes.md"));
        var content = (await File.ReadAllTextAsync(page, TestContext.Current.CancellationToken)).Replace("\r\n", "\n");

        foreach (var descriptor in AtollDiagnostics.All)
        {
            content.ShouldContain($"### {descriptor.Code}\n", customMessage: $"{descriptor.Code} is not documented");
        }
    }

    [Fact]
    public void ValidateConfigFileShouldReportUnknownKeysWrongTypesAndRelativeBase()
    {
        File.WriteAllText(Path.Combine(_tempDir, "atoll.json"), """
            {
              "$schema": "https://example.com/schema.json",
              "base": "docs",
              "outDirectory": "out",
              "server": { "port": "4321" },
              // comments are allowed
            }
            """);
        var reporter = new BuildReporter();

        ProjectChecks.ValidateConfigFile(_tempDir, reporter);

        var messages = reporter.Diagnostics.Select(d => d.Message).ToList();
        reporter.Diagnostics.ShouldAllBe(d => d.Code == "ATOLL1002");
        messages.ShouldContain(m => m.Contains("Unknown key 'outDirectory'"));
        messages.ShouldContain(m => m.Contains("'server.port' must be an integer"));
        messages.ShouldContain(m => m.Contains("'base' must start with '/'"));
        messages.Count.ShouldBe(3);
        reporter.Diagnostics.First(d => d.Message.Contains("outDirectory")).Line.ShouldBe(4);
    }

    [Fact]
    public void ValidateRoutesShouldReportDuplicatesAndDynamicPagesWithoutStaticPaths()
    {
        var reporter = new BuildReporter();
        RouteEntry[] routes =
        [
            new("/about", typeof(StaticPage), ""),
            new("/about/", typeof(OtherPage), ""),
            new("/blog/[slug]", typeof(StaticPage), ""),
        ];

        var reports = ProjectChecks.ValidateRoutes(routes, reporter);

        reports.Count.ShouldBe(3);
        reporter.Diagnostics.Select(d => d.Code).ShouldBe(["ATOLL2001", "ATOLL2002"], ignoreOrder: true);
    }

    [Fact]
    public void ValidateEntryShouldReportMissingRequiredFrontmatterKey()
    {
        var problems = ProjectChecks.ValidateEntry("---\ndescription: x\n---\n# Hi", typeof(PostSchema));

        problems.ShouldHaveSingleItem().ShouldContain("frontmatter key 'title'");
        ProjectChecks.ValidateEntry("---\ntitle: Hello\n---\n# Hi", typeof(PostSchema)).ShouldBeEmpty();
    }

    [Fact]
    public async Task CheckWithJsonShouldReportMissingProject()
    {
        var json = new StringWriter();
        var handler = new CheckCommandHandler { JsonOutput = json };

        var exitCode = await handler.ExecuteAsync(_tempDir, json: true, TestContext.Current.CancellationToken);

        exitCode.ShouldBe(ExitCodes.InvalidInput);
        using var report = JsonDocument.Parse(json.ToString());
        report.RootElement.GetProperty("command").GetString().ShouldBe("check");
        report.RootElement.GetProperty("diagnostics")[0].GetProperty("code").GetString().ShouldBe("ATOLL1101");
    }

    public sealed class StaticPage;

    public sealed class OtherPage;

    public sealed class PostSchema
    {
        [System.ComponentModel.DataAnnotations.Required]
        public string Title { get; set; } = "";

        public string Description { get; set; } = "";
    }}
