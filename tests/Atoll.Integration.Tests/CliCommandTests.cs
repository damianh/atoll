using Atoll.Cli;

namespace Atoll.Integration.Tests;

public sealed class CliCommandTests
{
    // ── Root command structure ──

    [Fact]
    public void ShouldCreateRootCommandWithDescription()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        rootCommand.Description.ShouldNotBeNull();
        rootCommand.Description.ShouldContain("Atoll");
    }

    [Fact]
    public void ShouldHaveAllSubcommands()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        rootCommand.Subcommands.Select(c => c.Name).ShouldBe(
            ["build", "check", "dev", "preview", "new", "export", "agent", "mcp"], ignoreOrder: true);
    }

    [Fact]
    public void ShouldHaveBuildSubcommand()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        rootCommand.Subcommands.ShouldContain(c => c.Name == "build");
    }

    [Fact]
    public void ShouldHaveDevSubcommand()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        rootCommand.Subcommands.ShouldContain(c => c.Name == "dev");
    }

    [Fact]
    public void ShouldHavePreviewSubcommand()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        rootCommand.Subcommands.ShouldContain(c => c.Name == "preview");
    }

    [Fact]
    public void ShouldHaveNewSubcommand()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        rootCommand.Subcommands.ShouldContain(c => c.Name == "new");
    }

    // ── Root option ──

    [Fact]
    public void ShouldHaveRecursiveRootOption()
    {
        var rootOption = CommandFactory.CreateRootOption();
        rootOption.Name.ShouldBe("--root");
        rootOption.Recursive.ShouldBeTrue();
    }

    [Fact]
    public void ShouldHaveRootOptionWithDefaultValue()
    {
        var rootOption = CommandFactory.CreateRootOption();
        rootOption.HasDefaultValue.ShouldBeTrue();
    }

    [Fact]
    public void ShouldHaveRootOptionOnRootCommand()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        rootCommand.Options.ShouldContain(o => o.Name == "--root");
    }

    // ── Build command ──

    [Fact]
    public void ShouldCreateBuildCommandWithDescription()
    {
        var command = CommandFactory.CreateBuildCommand();
        command.Name.ShouldBe("build");
        command.Description.ShouldNotBeNull();
        command.Description!.ShouldContain("production");
    }

    [Fact]
    public void ShouldCreateBuildCommandWithAction()
    {
        var command = CommandFactory.CreateBuildCommand();
        command.Action.ShouldNotBeNull();
    }

    // ── Dev command ──

    [Fact]
    public void ShouldCreateDevCommandWithDescription()
    {
        var command = CommandFactory.CreateDevCommand();
        command.Name.ShouldBe("dev");
        command.Description.ShouldNotBeNull();
        command.Description!.ShouldContain("development");
    }

    [Fact]
    public void ShouldCreateDevCommandWithPortOption()
    {
        var command = CommandFactory.CreateDevCommand();
        command.Options.ShouldContain(o => o.Name == "--port");
    }

    [Fact]
    public void ShouldCreateDevCommandWithAction()
    {
        var command = CommandFactory.CreateDevCommand();
        command.Action.ShouldNotBeNull();
    }

    // ── Preview command ──

    [Fact]
    public void ShouldCreatePreviewCommandWithDescription()
    {
        var command = CommandFactory.CreatePreviewCommand();
        command.Name.ShouldBe("preview");
        command.Description.ShouldNotBeNull();
        command.Description!.ShouldContain("Preview");
    }

    [Fact]
    public void ShouldCreatePreviewCommandWithPortOption()
    {
        var command = CommandFactory.CreatePreviewCommand();
        command.Options.ShouldContain(o => o.Name == "--port");
    }

    [Fact]
    public void ShouldCreatePreviewCommandWithAction()
    {
        var command = CommandFactory.CreatePreviewCommand();
        command.Action.ShouldNotBeNull();
    }

    // ── Parsing ──

    [Fact]
    public void ShouldParseBuildCommand()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("build");

        result.Errors.Count.ShouldBe(0);
        result.CommandResult.Command.Name.ShouldBe("build");
    }

    [Fact]
    public void ShouldParseDevCommand()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("dev");

        result.Errors.Count.ShouldBe(0);
        result.CommandResult.Command.Name.ShouldBe("dev");
    }

    [Fact]
    public void ShouldParsePreviewCommand()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("preview");

        result.Errors.Count.ShouldBe(0);
        result.CommandResult.Command.Name.ShouldBe("preview");
    }

    [Fact]
    public void ShouldParseRootOptionOnBuildCommand()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("build --root /my/project");

        result.Errors.Count.ShouldBe(0);
        result.GetValue<string>("--root").ShouldBe("/my/project");
    }

    [Fact]
    public void ShouldParseRootOptionBeforeSubcommand()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("--root /my/project build");

        result.Errors.Count.ShouldBe(0);
        result.GetValue<string>("--root").ShouldBe("/my/project");
        result.CommandResult.Command.Name.ShouldBe("build");
    }

    [Fact]
    public void ShouldParseDevPortOption()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("dev --port 8080");

        result.Errors.Count.ShouldBe(0);
        result.GetValue<int>("--port").ShouldBe(8080);
    }

    [Fact]
    public void ShouldParsePreviewPortOption()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("preview --port 3000");

        result.Errors.Count.ShouldBe(0);
        result.GetValue<int>("--port").ShouldBe(3000);
    }

    [Fact]
    public void ShouldParseNewCommandFrameworkOption()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("new my-site --framework net11.0");

        result.Errors.Count.ShouldBe(0);
        result.GetValue<string>("--framework").ShouldBe("net11.0");
    }

    [Fact]
    public void ShouldRejectUnsupportedNewCommandFramework()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("new my-site --framework net9.0");

        result.Errors.Count.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void ShouldDefaultNewCommandFrameworkToNet10()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("new my-site");

        result.Errors.Count.ShouldBe(0);
        result.GetValue<string>("--framework").ShouldBe("net10.0");
    }

    [Fact]
    public void ShouldParseDevWithRootAndPort()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("dev --root /project --port 5000");

        result.Errors.Count.ShouldBe(0);
        result.CommandResult.Command.Name.ShouldBe("dev");
        result.GetValue<string>("--root").ShouldBe("/project");
        result.GetValue<int>("--port").ShouldBe(5000);
    }

    [Fact]
    public void ShouldReportErrorForUnknownCommand()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("unknown");

        result.Errors.Count.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void ShouldUseDefaultRootWhenNotSpecified()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("build");

        // Should use the current directory as default
        var rootValue = result.GetValue<string>("--root");
        rootValue.ShouldNotBeNullOrEmpty();
        rootValue.ShouldBe(Directory.GetCurrentDirectory());
    }

    [Fact]
    public void ShouldUseDefaultPortWhenNotSpecified()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("dev");

        result.GetValue<int>("--port").ShouldBe(0);
    }

    [Fact]
    public void ShouldCreateDevCommandWithWriteDistOption()
    {
        var command = CommandFactory.CreateDevCommand();
        command.Options.ShouldContain(o => o.Name == "--write-dist");
    }

    [Fact]
    public void ShouldParseDevWriteDistFlag()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("dev --write-dist");

        result.Errors.Count.ShouldBe(0);
        result.GetValue<bool>("--write-dist").ShouldBeTrue();
    }

    [Fact]
    public void ShouldDefaultWriteDistToFalse()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("dev");

        result.Errors.Count.ShouldBe(0);
        result.GetValue<bool>("--write-dist").ShouldBeFalse();
    }

    [Fact]
    public void ShouldParseDevWithPortAndWriteDist()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("dev --port 4321 --write-dist");

        result.Errors.Count.ShouldBe(0);
        result.GetValue<int>("--port").ShouldBe(4321);
        result.GetValue<bool>("--write-dist").ShouldBeTrue();
    }

    [Fact]
    public void ShouldNotHaveWriteDistOptionOnBuildCommand()
    {
        var command = CommandFactory.CreateBuildCommand();
        command.Options.ShouldNotContain(o => o.Name == "--write-dist");
    }

    [Fact]
    public void ShouldNotHaveWriteDistOptionOnPreviewCommand()
    {
        var command = CommandFactory.CreatePreviewCommand();
        command.Options.ShouldNotContain(o => o.Name == "--write-dist");
    }

    [Fact]
    public void ShouldCreateWriteDistOptionWithDescription()
    {
        var option = CommandFactory.CreateWriteDistOption();
        option.Description.ShouldNotBeNullOrWhiteSpace();
    }

    // ── Port option on build should not exist ──

    [Fact]
    public void ShouldNotHavePortOptionOnBuildCommand()
    {
        var command = CommandFactory.CreateBuildCommand();
        command.Options.ShouldNotContain(o => o.Name == "--port");
    }

    // ── Export command ──

    [Fact]
    public void ShouldCreateExportCommandWithDescription()
    {
        var command = CommandFactory.CreateExportCommand();
        command.Name.ShouldBe("export");
        command.Description.ShouldNotBeNull();
    }

    [Fact]
    public void ShouldHaveExportSubcommand()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        rootCommand.Subcommands.ShouldContain(c => c.Name == "export");
    }

    [Fact]
    public void ShouldCreateExportCommandWithFormatOption()
    {
        var command = CommandFactory.CreateExportCommand();
        command.Options.ShouldContain(o => o.Name == "--format");
    }

    [Fact]
    public void ShouldCreateExportCommandWithFormatShortAlias()
    {
        var command = CommandFactory.CreateExportCommand();
        var formatOption = command.Options.FirstOrDefault(o => o.Name == "--format");
        formatOption.ShouldNotBeNull();
        formatOption!.Aliases.ShouldContain("-f");
    }

    [Fact]
    public void ShouldCreateExportCommandWithOutputOption()
    {
        var command = CommandFactory.CreateExportCommand();
        command.Options.ShouldContain(o => o.Name == "--output");
    }

    [Fact]
    public void ShouldCreateExportCommandWithSlideCountOption()
    {
        var command = CommandFactory.CreateExportCommand();
        command.Options.ShouldContain(o => o.Name == "--slide-count");
    }

    [Fact]
    public void ShouldCreateExportCommandWithBaseUrlOption()
    {
        var command = CommandFactory.CreateExportCommand();
        command.Options.ShouldContain(o => o.Name == "--base-url");
    }

    [Fact]
    public void ShouldCreateExportCommandWithAspectRatioOption()
    {
        var command = CommandFactory.CreateExportCommand();
        command.Options.ShouldContain(o => o.Name == "--aspect-ratio");
    }

    [Fact]
    public void ShouldParseExportCommand()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("export --format pdf --slide-count 5");

        result.Errors.Count.ShouldBe(0);
        result.CommandResult.Command.Name.ShouldBe("export");
    }

    [Fact]
    public void ShouldDefaultExportFormatToPdf()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("export");

        result.GetValue<string>("--format").ShouldBe("pdf");
    }

    [Fact]
    public void ShouldDefaultExportAspectRatioTo16x9()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("export");

        result.GetValue<string>("--aspect-ratio").ShouldBe("16/9");
    }

    [Fact]
    public void ShouldRejectInvalidExportFormat()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("export --format docx");

        result.Errors.Count.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void ShouldParseExportPptxFormat()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("export --format pptx");

        result.Errors.Count.ShouldBe(0);
        result.GetValue<string>("--format").ShouldBe("pptx");
    }

    [Fact]
    public void ShouldParseExportOdpFormat()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("export --format odp");

        result.Errors.Count.ShouldBe(0);
        result.GetValue<string>("--format").ShouldBe("odp");
    }

    // ── Description content ──

    [Fact]
    public void ShouldHaveBuildDescriptionAboutStaticSiteGeneration()
    {
        var command = CommandFactory.CreateBuildCommand();
        command.Description!.ShouldContain("static site generation", Case.Insensitive);
    }

    [Fact]
    public void ShouldHaveDevDescriptionAboutDevelopment()
    {
        var command = CommandFactory.CreateDevCommand();
        command.Description!.ShouldContain("development", Case.Insensitive);
    }

    [Fact]
    public void ShouldHavePreviewDescriptionAboutPreview()
    {
        var command = CommandFactory.CreatePreviewCommand();
        command.Description!.ShouldContain("preview", Case.Insensitive);
    }

    // ── New command ──

    [Fact]
    public void ShouldCreateNewCommandWithDescription()
    {
        var command = CommandFactory.CreateNewCommand();
        command.Name.ShouldBe("new");
        command.Description.ShouldNotBeNull();
        command.Description!.ShouldContain("new", Case.Insensitive);
    }

    [Fact]
    public void ShouldCreateNewCommandWithNameArgument()
    {
        var command = CommandFactory.CreateNewCommand();
        command.Arguments.ShouldContain(a => a.Name == "name");
    }

    [Fact]
    public void ShouldCreateNewCommandWithAction()
    {
        var command = CommandFactory.CreateNewCommand();
        command.Action.ShouldNotBeNull();
    }

    [Fact]
    public void ShouldParseNewCommand()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("new my-project");

        result.Errors.Count.ShouldBe(0);
        result.CommandResult.Command.Name.ShouldBe("new");
    }

    [Fact]
    public void ShouldParseNewCommandWithNameArgument()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("new my-site");

        result.Errors.Count.ShouldBe(0);
        result.GetValue<string>("name").ShouldBe("my-site");
    }

    [Fact]
    public void ShouldReportErrorForNewCommandWithoutName()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("new");

        result.Errors.Count.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void ShouldParseNewCommandWithRootOption()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("new my-project --root /projects");

        result.Errors.Count.ShouldBe(0);
        result.GetValue<string>("name").ShouldBe("my-project");
        result.GetValue<string>("--root").ShouldBe("/projects");
    }

    [Fact]
    public void ShouldNotHavePortOptionOnNewCommand()
    {
        var command = CommandFactory.CreateNewCommand();
        command.Options.ShouldNotContain(o => o.Name == "--port");
    }

    // ── New command --template option ──

    [Fact]
    public void ShouldCreateNewCommandWithTemplateOption()
    {
        var command = CommandFactory.CreateNewCommand();
        command.Options.ShouldContain(o => o.Name == "--template");
    }

    [Fact]
    public void ShouldCreateNewCommandWithTemplateShortAlias()
    {
        var command = CommandFactory.CreateNewCommand();
        var templateOption = command.Options.FirstOrDefault(o => o.Name == "--template");
        templateOption.ShouldNotBeNull();
        templateOption!.Aliases.ShouldContain("-t");
    }

    [Fact]
    public void ShouldParseNewCommandWithTemplateOption()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("new my-project --template blog");

        result.Errors.Count.ShouldBe(0);
        result.GetValue<string>("--template").ShouldBe("blog");
    }

    [Fact]
    public void ShouldParseNewCommandWithTemplateShortAlias()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("new my-project -t portfolio");

        result.Errors.Count.ShouldBe(0);
        result.GetValue<string>("--template").ShouldBe("portfolio");
    }

    [Fact]
    public void ShouldDefaultTemplateToStarter()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("new my-project");

        result.Errors.Count.ShouldBe(0);
        result.GetValue<string>("--template").ShouldBe("starter");
    }

    [Fact]
    public void ShouldParseNewCommandWithEmptyTemplate()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("new my-project --template empty");

        result.Errors.Count.ShouldBe(0);
        result.GetValue<string>("--template").ShouldBe("empty");
    }

    [Fact]
    public void ShouldParseNewCommandWithStarterTemplate()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("new my-project --template starter");

        result.Errors.Count.ShouldBe(0);
        result.GetValue<string>("--template").ShouldBe("starter");
    }

    [Fact]
    public void ShouldRejectUnknownTemplateValue()
    {
        var rootCommand = CommandFactory.CreateRootCommand();
        var result = rootCommand.Parse("new my-project --template unknown-template");

        result.Errors.Count.ShouldBeGreaterThan(0);
    }
}
