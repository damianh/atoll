using Microsoft.CodeAnalysis;

namespace Atoll.Analyzers.Tests;

public sealed class AnalyzerTests
{
    private static async Task<string[]> IdsAsync(string source) =>
        [.. (await AnalyzerHarness.GetDiagnosticsAsync(source)).Select(d => d.Id)];

    // ── ATOLL0001 / ATOLL0002 ──

    [Fact]
    public async Task PageWithoutRouteShouldReportInfo()
    {
        var diagnostics = await AnalyzerHarness.GetDiagnosticsAsync("""
            public sealed class AboutPage : AtollComponent, IAtollPage
            {
                protected override Task RenderCoreAsync(RenderContext context) => Task.CompletedTask;
            }
            """);

        var diagnostic = diagnostics.ShouldHaveSingleItem();
        diagnostic.Id.ShouldBe("ATOLL0001");
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Info);
    }

    [Fact]
    public async Task PageWithRouteShouldNotReport()
    {
        (await IdsAsync("""
            [PageRoute("/about")]
            public sealed class AboutPage : AtollComponent, IAtollPage
            {
                protected override Task RenderCoreAsync(RenderContext context) => Task.CompletedTask;
            }
            """)).ShouldBeEmpty();
    }

    [Fact]
    public async Task RouteOnNonRoutableTypeShouldReport()
    {
        (await IdsAsync("""
            [PageRoute("/settings")]
            public sealed class Settings;
            """)).ShouldBe(["ATOLL0002"]);
    }

    [Fact]
    public async Task RouteOnComponentWithoutIAtollPageShouldNotReport()
    {
        (await IdsAsync("""
            [PageRoute("/card")]
            public sealed class Card : AtollComponent
            {
                protected override Task RenderCoreAsync(RenderContext context) => Task.CompletedTask;
            }
            """)).ShouldBeEmpty();
    }

    [Fact]
    public async Task RouteOnEndpointShouldNotReport()
    {
        (await IdsAsync("""
            [PageRoute("/api/items")]
            public sealed class ItemsEndpoint : IAtollEndpoint;
            """)).ShouldBeEmpty();
    }

    // ── ATOLL0003 / ATOLL0004 ──

    [Fact]
    public async Task IslandWithoutDirectiveShouldReport()
    {
        (await IdsAsync("""
            public sealed class Counter : VanillaJsIsland
            {
                public override string ClientModuleUrl => "/counter.js";
                protected override Task RenderCoreAsync(RenderContext context) => Task.CompletedTask;
            }
            """)).ShouldBe(["ATOLL0003"]);
    }

    [Fact]
    public async Task IslandWithOneDirectiveShouldNotReport()
    {
        (await IdsAsync("""
            [ClientVisible]
            public sealed class Counter : VanillaJsIsland
            {
                public override string ClientModuleUrl => "/counter.js";
                protected override Task RenderCoreAsync(RenderContext context) => Task.CompletedTask;
            }

            public abstract class IslandBase : VanillaJsIsland;
            """)).ShouldBeEmpty();
    }

    [Fact]
    public async Task IslandWithTwoDirectivesShouldReport()
    {
        (await IdsAsync("""
            [ClientLoad]
            [ClientIdle]
            public sealed class Counter : VanillaJsIsland
            {
                public override string ClientModuleUrl => "/counter.js";
                protected override Task RenderCoreAsync(RenderContext context) => Task.CompletedTask;
            }
            """)).ShouldBe(["ATOLL0004"]);
    }

    // ── ATOLL0005 ──

    [Fact]
    public async Task LayoutThatIsNotAComponentShouldReport()
    {
        (await IdsAsync("""
            public sealed class NotALayout;

            [Layout(typeof(NotALayout))]
            public sealed class Card : AtollComponent
            {
                protected override Task RenderCoreAsync(RenderContext context) => Task.CompletedTask;
            }

            [Layout(typeof(Card))]
            public sealed class Other : AtollComponent
            {
                protected override Task RenderCoreAsync(RenderContext context) => Task.CompletedTask;
            }
            """)).ShouldBe(["ATOLL0005"]);
    }

    // ── ATOLL0006 ──

    [Fact]
    public async Task ParameterWrittenAsHtmlShouldReportDirectAndInterpolatedUses()
    {
        (await IdsAsync("""
            public sealed class Card : AtollComponent
            {
                [Parameter] public string Title { get; set; } = "";
                [Parameter] public int Count { get; set; }
                public string Trusted { get; set; } = "";

                protected override Task RenderCoreAsync(RenderContext context)
                {
                    WriteHtml(Title);
                    WriteHtml($"<h1>{Title}</h1><span>{Count}</span>{Trusted}");
                    WriteHtml($"<h1>{Atoll.Rendering.HtmlEncoder.Encode(Title)}</h1>");
                    WriteText(Title);
                    context.WriteHtml(Title);
                    return Task.CompletedTask;
                }
            }
            """)).ShouldBe(["ATOLL0006", "ATOLL0006", "ATOLL0006"]);
    }

    // ── Code fixes ──

    [Fact]
    public async Task AddPageRouteFixShouldAddKebabCaseRoute()
    {
        var fixedSource = await AnalyzerHarness.ApplyFixAsync("""
            namespace Site;

            /// <summary>Archive.</summary>
            public sealed class BlogArchivePage : AtollComponent, IAtollPage
            {
                protected override Task RenderCoreAsync(RenderContext context) => Task.CompletedTask;
            }
            """, new AddPageRouteCodeFix(), "ATOLL0001");

        fixedSource.ShouldContain("""
            /// <summary>Archive.</summary>
            [PageRoute("/blog-archive")]
            public sealed class BlogArchivePage
            """.Replace("\r\n", "\n"));
    }

    [Theory]
    [InlineData("IndexPage", "/")]
    [InlineData("AboutPage", "/about")]
    [InlineData("RSSFeedPage", "/rss-feed")]
    [InlineData("Contact", "/contact")]
    public void ToRouteShouldProduceKebabCase(string typeName, string expected) =>
        AddPageRouteCodeFix.ToRoute(typeName).ShouldBe(expected);

    [Fact]
    public async Task EncodeFixShouldUseWriteTextForDirectArgument()
    {
        var fixedSource = await AnalyzerHarness.ApplyFixAsync("""
            public sealed class Card : AtollComponent
            {
                [Parameter] public string Title { get; set; } = "";
                protected override Task RenderCoreAsync(RenderContext context)
                {
                    WriteHtml(Title);
                    return Task.CompletedTask;
                }
            }
            """, new EncodeParameterCodeFix(), "ATOLL0006");

        fixedSource.ShouldContain("WriteText(Title);");
        fixedSource.ShouldNotContain("WriteHtml");
    }

    [Theory]
    [InlineData("", "Atoll.Rendering.HtmlEncoder.Encode(Title)")]
    [InlineData("using Atoll.Rendering;", "HtmlEncoder.Encode(Title)")]
    public async Task EncodeFixShouldWrapInterpolationHole(string extraUsing, string expectedHole)
    {
        var fixedSource = await AnalyzerHarness.ApplyFixAsync(extraUsing + """

            public sealed class Card : AtollComponent
            {
                [Parameter] public string Title { get; set; } = "";
                protected override Task RenderCoreAsync(RenderContext context)
                {
                    WriteHtml($"<h1>{Title}</h1>");
                    return Task.CompletedTask;
                }
            }
            """, new EncodeParameterCodeFix(), "ATOLL0006");

        fixedSource.ShouldContain($"WriteHtml($\"<h1>{{{expectedHole}}}</h1>\");", Case.Sensitive, customMessage: fixedSource);
    }
}
