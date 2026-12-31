using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;

namespace Atoll.Cli.Mcp;

/// <summary>
/// Hosts the Atoll Model Context Protocol server over stdio (<c>atoll mcp</c>).
/// </summary>
public static class AtollMcpServer
{
    /// <summary>The instructions sent to MCP clients when they connect.</summary>
    internal const string Instructions =
        "Tools for an Atoll site (a .NET, Astro-inspired static site framework). "
        + "Use search_docs/get_doc for Atoll APIs (get_doc \"cheat-sheet\" is a one-page reference). "
        + "After editing pages, components or content, call check to recompile and validate; it reports diagnostics "
        + "with ATOLL codes, file/line, a hint and a docs link. Use list_routes, list_collections, get_collection_schema "
        + "and list_entries to inspect the site, render_page to see a page's HTML, and build to produce the static output.";

    /// <summary>
    /// Runs the server until stdin closes or <paramref name="cancellationToken"/> is cancelled.
    /// </summary>
    /// <param name="projectRoot">The project root directory.</param>
    /// <param name="cancellationToken">A token to stop the server.</param>
    /// <returns>The process exit code.</returns>
    public static async Task<int> RunAsync(string projectRoot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(projectRoot);

        // stdout carries the protocol. Capture it, then send all other console output (build progress, logging) to stderr.
        var stdout = Console.OpenStandardOutput();
        var stdin = Console.OpenStandardInput();
        var originalOut = Console.Out;
        Console.SetOut(Console.Error);
        try
        {
            Console.Error.WriteLine($"Atoll MCP server ({CliInfo.Version}) for {Path.GetFullPath(projectRoot)}");
            return await RunAsync(projectRoot, stdin, stdout, cancellationToken);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    internal static async Task<int> RunAsync(string projectRoot, Stream input, Stream output, CancellationToken cancellationToken)
    {
        using var session = new AtollMcpSession(projectRoot);
        try
        {
            var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
            {
                ContentRootPath = session.ProjectRoot,
                DisableDefaults = true,
            });
            builder.Logging.ClearProviders();
            builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
            builder.Logging.SetMinimumLevel(LogLevel.Warning);
            // Tool failures are reported to the client as tool errors; don't also dump their stack traces to stderr.
            builder.Logging.AddFilter("ModelContextProtocol.Server.McpServer", LogLevel.Critical);

            builder.Services.AddSingleton(session);
            builder.Services
                .AddMcpServer(options =>
                {
                    options.ServerInfo = new Implementation { Name = "atoll", Version = CliInfo.Version };
                    options.ServerInstructions = Instructions;
                })
                .WithStreamServerTransport(input, output)
                .WithTools<AtollMcpTools>();

            using var host = builder.Build();
            await host.RunAsync(cancellationToken);
            return ExitCodes.Success;
        }
        catch (OperationCanceledException)
        {
            return ExitCodes.Success;
        }
    }
}
