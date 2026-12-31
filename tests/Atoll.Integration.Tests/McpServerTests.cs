using System.IO.Pipelines;
using Atoll.Cli.Mcp;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Atoll.Integration.Tests;

public sealed class McpServerTests
{
    [Fact]
    public void EmbeddedDocsShouldIncludeReferencePages()
    {
        DocsIndex.Embedded.Find("cheat-sheet").ShouldNotBeNull();
        DocsIndex.Embedded.Find("https://damianh.github.io/atoll/error-codes/").ShouldNotBeNull();
    }

    [Fact]
    public void SearchShouldRankMatchingSectionFirst()
    {
        var index = DocsIndex.Create(
        [
            ("routing", "---\ntitle: Routing\n---\n\n## Dynamic routes\n\nImplement IStaticPathsProvider to list paths.\n\n## Other\n\nUnrelated."),
            ("styling", "---\ntitle: Styling\n---\n\nScoped CSS for components."),
        ]);

        var results = index.Search("IStaticPathsProvider");

        results.ShouldNotBeEmpty();
        results[0].Slug.ShouldBe("routing");
        results[0].Section.ShouldBe("Dynamic routes");
        results.ShouldNotContain(r => r.Slug == "styling");
    }

    [Theory]
    [InlineData("/", "/")]
    [InlineData("", "/")]
    [InlineData("/index.html", "/")]
    [InlineData("index.html", "/")]
    [InlineData("/blog/", "/blog")]
    [InlineData("/blog/index.html", "/blog")]
    [InlineData("/blog/Index.HTML?x=1#top", "/blog")]
    [InlineData("/docs/notindex.html", "/docs/notindex.html")]
    [InlineData("/notindex.html", "/notindex.html")]
    public void NormalizePathShouldOnlyStripIndexHtmlSegment(string path, string expected)
    {
        AtollMcpTools.NormalizePath(path).ShouldBe(expected);
    }

    [Fact]
    public void GetDocShouldFailWithAvailablePagesForUnknownSlug()
    {
        var ex = Should.Throw<McpException>(() => AtollMcpTools.GetDoc("does-not-exist"));

        ex.Message.ShouldContain("cheat-sheet");
    }

    [Fact]
    public async Task ShouldServeToolsOverStreams()
    {
        var ct = TestContext.Current.CancellationToken;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var clientToServer = new Pipe();
        var serverToClient = new Pipe();
        var serverTask = AtollMcpServer.RunAsync(
            Path.GetTempPath(), clientToServer.Reader.AsStream(), serverToClient.Writer.AsStream(), cts.Token);

        await using (var client = await McpClient.CreateAsync(
            new StreamClientTransport(clientToServer.Writer.AsStream(), serverToClient.Reader.AsStream()),
            cancellationToken: ct))
        {
            client.ServerInfo!.Name.ShouldBe("atoll");
            client.ServerInstructions.ShouldNotBeNullOrEmpty();

            var tools = await client.ListToolsAsync(cancellationToken: ct);
            tools.Select(t => t.Name).ShouldBe(
                ["check", "build", "list_routes", "list_collections", "get_collection_schema", "list_entries", "render_page", "search_docs", "get_doc"],
                ignoreOrder: true);

            var result = await client.CallToolAsync(
                "search_docs", new Dictionary<string, object?> { ["query"] = "client directive" }, cancellationToken: ct);
            result.IsError.ShouldNotBe(true);
            result.Content.OfType<TextContentBlock>().Single().Text.ShouldContain("islands");
        }

        cts.Cancel();
        (await serverTask).ShouldBe(0);
    }
}
