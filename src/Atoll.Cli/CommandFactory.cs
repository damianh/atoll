using System.CommandLine;

namespace Atoll.Cli;

/// <summary>
/// Creates the Atoll CLI command tree. Separating command construction from
/// execution allows integration tests to verify parsing and structure
/// without spawning a child process.
/// </summary>
public static class CommandFactory
{
    /// <summary>
    /// Creates the root option for specifying the project root directory.
    /// This option is recursive (available on all subcommands).
    /// </summary>
    public static Option<string> CreateRootOption()
    {
        return new Option<string>("--root")
        {
            Description = "The project root directory (defaults to current directory)",
            DefaultValueFactory = _ => Directory.GetCurrentDirectory(),
            Recursive = true,
        };
    }

    /// <summary>
    /// Creates the <c>build</c> subcommand for static site generation.
    /// </summary>
    public static Command CreateBuildCommand()
    {
        var noCacheOption = new Option<bool>("--no-cache")
        {
            Description = "Skip the incremental build cache and force a full rebuild",
            DefaultValueFactory = _ => false,
        };

        var command = new Command("build", "Build the site for production (static site generation)");
        command.Add(noCacheOption);
        var jsonOption = CreateJsonOption();
        command.Add(jsonOption);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var root = parseResult.GetValue<string>("--root")!;
            var noCache = parseResult.GetValue(noCacheOption);
            var json = parseResult.GetValue(jsonOption);
            var handler = new Commands.BuildCommandHandler();
            return await handler.ExecuteAsync(root, noCache, json, cancellationToken);
        });

        return command;
    }

    /// <summary>
    /// Creates the <c>check</c> subcommand: validate configuration, routes and content without writing output.
    /// </summary>
    public static Command CreateCheckCommand()
    {
        var command = new Command("check", "Validate atoll.json, routes and content collections without building");
        var jsonOption = CreateJsonOption();
        command.Add(jsonOption);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var root = parseResult.GetValue<string>("--root")!;
            var handler = new Commands.CheckCommandHandler();
            return await handler.ExecuteAsync(root, parseResult.GetValue(jsonOption), cancellationToken);
        });

        return command;
    }

    /// <summary>
    /// Creates the <c>mcp</c> subcommand: run a Model Context Protocol server over stdio for AI agents.
    /// </summary>
    public static Command CreateMcpCommand()
    {
        var command = new Command("mcp", "Run a Model Context Protocol (MCP) server over stdio for AI coding agents");
        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var root = parseResult.GetValue<string>("--root")!;
            return await Mcp.AtollMcpServer.RunAsync(root, cancellationToken);
        });

        return command;
    }

    /// <summary>
    /// Creates the <c>--json</c> option: write a machine-readable report to stdout and human-readable output to stderr.
    /// </summary>
    public static Option<bool> CreateJsonOption()
    {
        return new Option<bool>("--json")
        {
            Description = "Write a machine-readable JSON report to stdout (progress goes to stderr)",
            DefaultValueFactory = _ => false,
        };
    }

    /// <summary>
    /// Creates the <c>dev</c> subcommand for starting the development server.
    /// </summary>
    public static Command CreateDevCommand()
    {
        var portOption = CreatePortOption();
        var writeDistOption = CreateWriteDistOption();

        var command = new Command("dev", "Start the development server with live reload");
        command.Add(portOption);
        command.Add(writeDistOption);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var root = parseResult.GetValue<string>("--root")!;
            var port = parseResult.GetValue(portOption);
            var writeDist = parseResult.GetValue(writeDistOption);
            var handler = new Commands.DevCommandHandler();
            await handler.ExecuteAsync(root, port, writeDist, cancellationToken);
        });

        return command;
    }

    /// <summary>
    /// Creates the <c>--write-dist</c> option for the <c>dev</c> command.
    /// </summary>
    public static Option<bool> CreateWriteDistOption()
    {
        return new Option<bool>("--write-dist")
        {
            Description = "Write all pages and assets to the output directory after each rebuild (useful for AppHost or external static file servers)",
            DefaultValueFactory = _ => false,
        };
    }

    /// <summary>
    /// Creates the <c>preview</c> subcommand for previewing the built site.
    /// </summary>
    public static Command CreatePreviewCommand()
    {
        var portOption = CreatePortOption();

        var command = new Command("preview", "Preview the built site locally");
        command.Add(portOption);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var root = parseResult.GetValue<string>("--root")!;
            var port = parseResult.GetValue(portOption);
            var handler = new Commands.PreviewCommandHandler();
            await handler.ExecuteAsync(root, port, cancellationToken);
        });

        return command;
    }

    /// <summary>
    /// Creates the <c>new</c> subcommand for scaffolding a new Atoll project.
    /// </summary>
    public static Command CreateNewCommand()
    {
        var nameArgument = new Argument<string>("name")
        {
            Description = "The name of the new project (also used as the directory name)",
        };

        var templateOption = new Option<string>("--template")
        {
            Description = "The template to use: empty, starter, blog, or portfolio (defaults to starter)",
            DefaultValueFactory = _ => "starter",
        };
        templateOption.Aliases.Add("-t");
        templateOption.AcceptOnlyFromAmong("empty", "starter", "blog", "portfolio");

        var frameworkOption = new Option<string>("--framework")
        {
            Description = "The target framework for the new project",
            DefaultValueFactory = _ => "net10.0",
        };
        frameworkOption.AcceptOnlyFromAmong("net10.0", "net11.0");

        var command = new Command("new", "Create a new Atoll project from a template");
        command.Add(nameArgument);
        command.Add(templateOption);
        command.Add(frameworkOption);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var root = parseResult.GetValue<string>("--root")!;
            var name = parseResult.GetRequiredValue(nameArgument);
            var template = parseResult.GetValue(templateOption)!;
            var framework = parseResult.GetValue(frameworkOption)!;
            var handler = new Commands.NewCommandHandler();
            return await handler.ExecuteAsync(name, root, template, framework);
        });

        return command;
    }

    /// <summary>
    /// Builds the complete root command with all subcommands registered.
    /// </summary>
    public static RootCommand CreateRootCommand()
    {
        var rootOption = CreateRootOption();

        var rootCommand = new RootCommand("Atoll — the .NET-native Astro-inspired framework");
        rootCommand.Add(rootOption);
        rootCommand.Add(CreateBuildCommand());
        rootCommand.Add(CreateCheckCommand());
        rootCommand.Add(CreateDevCommand());
        rootCommand.Add(CreatePreviewCommand());
        rootCommand.Add(CreateNewCommand());
        rootCommand.Add(CreateExportCommand());
        rootCommand.Add(CreateAgentCommand());
        rootCommand.Add(CreateMcpCommand());

        return rootCommand;
    }

    /// <summary>
    /// Creates the <c>agent</c> command group with the <c>init</c> subcommand, which writes AI agent guidance
    /// (<c>AGENTS.md</c> and the Atoll skill) into the project.
    /// </summary>
    public static Command CreateAgentCommand()
    {
        var forceOption = new Option<bool>("--force")
        {
            Description = "Overwrite an existing AGENTS.md (the Atoll skill file is always refreshed)",
            DefaultValueFactory = _ => false,
        };

        var init = new Command("init", "Write AGENTS.md and the Atoll agent skill (.github/skills/atoll/SKILL.md) into the project");
        init.Add(forceOption);
        init.SetAction(async (parseResult, cancellationToken) =>
        {
            var root = parseResult.GetValue<string>("--root")!;
            var force = parseResult.GetValue(forceOption);
            var written = await Agent.AgentFiles.WriteAsync(root, force, cancellationToken);
            foreach (var path in written)
            {
                Console.WriteLine($"  wrote {path}");
            }

            if (!written.Contains(Agent.AgentFiles.AgentsFileName))
            {
                Console.WriteLine($"  kept existing {Agent.AgentFiles.AgentsFileName} (use --force to overwrite)");
            }

            return ExitCodes.Success;
        });

        var command = new Command("agent", "Configure the project for AI coding agents");
        command.Add(init);
        return command;
    }

    private static Option<int> CreatePortOption()
    {
        return new Option<int>("--port")
        {
            Description = "The port to listen on (0 = use config or default 4321)",
            DefaultValueFactory = _ => 0,
        };
    }

    /// <summary>
    /// Creates the <c>export</c> subcommand for exporting a Swell slide deck.
    /// </summary>
    public static Command CreateExportCommand()
    {
        var formatOption = new Option<string>("--format")
        {
            Description = "The export format: pdf, pptx, or odp",
            DefaultValueFactory = _ => "pdf",
        };
        formatOption.Aliases.Add("-f");
        formatOption.AcceptOnlyFromAmong("pdf", "pptx", "odp");

        var outputOption = new Option<string>("--output")
        {
            Description = "The output file path (without extension)",
            DefaultValueFactory = _ => "dist/slides",
        };
        outputOption.Aliases.Add("-o");

        var baseUrlOption = new Option<string>("--base-url")
        {
            Description = "The base URL of the running Atoll server (e.g. http://localhost:4321)",
            DefaultValueFactory = _ => "http://localhost:4321",
        };

        var slidePathOption = new Option<string>("--slide-path")
        {
            Description = "The URL path of the slide deck route",
            DefaultValueFactory = _ => "/",
        };

        var slideCountOption = new Option<int>("--slide-count")
        {
            Description = "Total number of slides in the deck",
            DefaultValueFactory = _ => 0,
        };

        var aspectRatioOption = new Option<string>("--aspect-ratio")
        {
            Description = "CSS aspect-ratio (e.g. 16/9, 4/3)",
            DefaultValueFactory = _ => "16/9",
        };

        var command = new Command("export", "Export a Swell slide deck to PDF, PPTX, or ODP");
        command.Add(formatOption);
        command.Add(outputOption);
        command.Add(baseUrlOption);
        command.Add(slidePathOption);
        command.Add(slideCountOption);
        command.Add(aspectRatioOption);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var format = parseResult.GetValue(formatOption)!;
            var output = parseResult.GetValue(outputOption)!;
            var baseUrl = parseResult.GetValue(baseUrlOption)!;
            var slidePath = parseResult.GetValue(slidePathOption)!;
            var slideCount = parseResult.GetValue(slideCountOption);
            var aspectRatio = parseResult.GetValue(aspectRatioOption)!;

            var handler = new Commands.ExportCommandHandler();
            await handler.ExecuteAsync(format, output, baseUrl, slidePath, slideCount, aspectRatio, cancellationToken);
        });

        return command;
    }
}
