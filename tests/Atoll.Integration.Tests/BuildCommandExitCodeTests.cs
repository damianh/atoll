using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security;
using Atoll.Build.Content.Collections;
using Atoll.Cli;
using Atoll.Lagoon.Validation;

namespace Atoll.Integration.Tests;

public sealed class BuildCommandExitCodeTests
{
    [Fact]
    public async Task CompilationFailureStopsBeforeGeneratingOutput()
    {
        var (exitCode, output, hasOutputDirectory) = await BuildSiteAsync("#error Broken site fixture");

        exitCode.ShouldNotBe(0);
        output.ShouldContain("Broken site fixture");
        output.ShouldContain("Build failed: Project build failed.");
        output.ShouldNotContain("Done!");
        hasOutputDirectory.ShouldBeFalse();
    }

    [Theory]
    [InlineData(false, false, false, null)]
    [InlineData(true, false, false, "1 page(s) failed to render")]
    [InlineData(false, true, false, "1 broken link(s)")]
    [InlineData(false, true, true, null)]
    [InlineData(true, true, false, "1 page(s) failed to render, 1 broken link(s)")]
    public async Task BuildExitCodeMatchesBlockingFailures(
        bool renderFails, bool hasBrokenLink, bool warnOnly, string? failureSummary)
    {
        var renderBody = renderFails
            ? """throw new InvalidOperationException("Broken page fixture");"""
            : """WriteHtml("<p>Test page</p>"); return Task.CompletedTask;""";
        var href = hasBrokenLink ? "/missing/" : "/";
        // Strict cases exercise the default interface options instead of overriding them.
        var options = warnOnly
            ? "LinkValidationOptions ILinkValidationConfiguration.Options => new(true, [], false);"
            : "";

        var (exitCode, output, _) = await BuildSiteAsync($$"""
            using Atoll.Build.Content.Collections;
            using Atoll.Components;
            using Atoll.Lagoon.Validation;
            using Atoll.Routing;

            [PageRoute("/")]
            public sealed class IndexPage : AtollComponent, IAtollPage
            {
                protected override Task RenderCoreAsync(RenderContext context)
                {
                    {{renderBody}}
                }
            }

            public sealed class ContentConfig : IContentConfiguration
            {
                public CollectionConfig Configure() => new(".");
            }

            public sealed class LinkConfig : ILinkValidationConfiguration
            {
                {{options}}

                public IEnumerable<LinkValidationInput> GetPages(CollectionQuery query) =>
                    [new("/", [], "<a href=\"{{href}}\">Test link</a>")];
            }
            """);

        if (failureSummary is null)
        {
            exitCode.ShouldBe(0, output);
            output.ShouldContain("Done!");
            output.ShouldNotContain("Build failed:");
        }
        else
        {
            exitCode.ShouldNotBe(0);
            output.ShouldContain($"Build failed: {failureSummary}.");
            output.ShouldNotContain("Done!");
        }

        if (renderFails)
        {
            output.ShouldContain("Failed to render: Broken page fixture");
        }

        if (hasBrokenLink)
        {
            output.ShouldContain("Broken link: '/missing/'");
        }

        if (warnOnly)
        {
            output.ShouldContain("Warning: Link validation found 1 broken link(s).");
        }

        if (!hasBrokenLink)
        {
            output.ShouldContain("all valid");
        }
    }

    private static async Task<(int ExitCode, string Output, bool HasOutputDirectory)> BuildSiteAsync(string source)
    {
        var root = Directory.CreateTempSubdirectory("atoll-build-test-");
        var cancellationToken = TestContext.Current.CancellationToken;
        try
        {
            var framework = new FrameworkName(AppContext.TargetFrameworkName!).Version;
            var atoll = SecurityElement.Escape(typeof(CollectionQuery).Assembly.Location);
            var lagoon = SecurityElement.Escape(typeof(ILinkValidationConfiguration).Assembly.Location);
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "TestSite.csproj"), $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net{framework.Major}.{framework.Minor}</TargetFramework>
                    <ImplicitUsings>enable</ImplicitUsings>
                  </PropertyGroup>
                  <ItemGroup>
                    <Reference Include="Atoll" HintPath="{atoll}" Private="false" />
                    <Reference Include="Atoll.Lagoon" HintPath="{lagoon}" Private="false" />
                  </ItemGroup>
                </Project>
                """, cancellationToken);
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "Site.cs"), source, cancellationToken);

            var testAssembly = typeof(BuildCommandExitCodeTests).Assembly.Location;
            var startInfo = new ProcessStartInfo
            {
                FileName = "dotnet",
                WorkingDirectory = AppContext.BaseDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                ArgumentList =
                {
                    "exec",
                    "--runtimeconfig", Path.Combine(AppContext.BaseDirectory, "Atoll.Cli.runtimeconfig.json"),
                    "--depsfile", Path.ChangeExtension(testAssembly, ".deps.json"),
                    typeof(CommandFactory).Assembly.Location,
                    "build", "--root", root.FullName,
                },
            };

            using var process = Process.Start(startInfo)!;
            var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderr = process.StandardError.ReadToEndAsync(cancellationToken);
            try
            {
                await process.WaitForExitAsync(cancellationToken);
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync();
                }
            }

            return (process.ExitCode, (await stdout) + (await stderr),
                Directory.Exists(Path.Combine(root.FullName, "dist")));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
