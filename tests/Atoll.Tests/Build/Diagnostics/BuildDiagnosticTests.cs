using Atoll.Build.Diagnostics;

namespace Atoll.Build.Tests.Diagnostics;

public sealed class BuildDiagnosticTests
{
    [Fact]
    public void ConstructorShouldSetSeverityAndMessage()
    {
        var diagnostic = new BuildDiagnostic(DiagnosticSeverity.Warning, "Something happened");

        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Warning);
        diagnostic.Message.ShouldBe("Something happened");
        diagnostic.Source.ShouldBeNull();
    }

    [Fact]
    public void ConstructorWithSourceShouldSetAllProperties()
    {
        var diagnostic = new BuildDiagnostic(DiagnosticSeverity.Error, "Render failed", "/about");

        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Error);
        diagnostic.Message.ShouldBe("Render failed");
        diagnostic.Source.ShouldBe("/about");
    }

    [Fact]
    public void ConstructorShouldThrowOnNullMessage()
    {
        Should.Throw<ArgumentNullException>(
            () => new BuildDiagnostic(DiagnosticSeverity.Info, null!));
    }

    [Fact]
    public void ConstructorWithSourceShouldThrowOnNullMessage()
    {
        Should.Throw<ArgumentNullException>(
            () => new BuildDiagnostic(DiagnosticSeverity.Info, null!, "/page"));
    }

    [Fact]
    public void ConstructorWithSourceShouldThrowOnNullSource()
    {
        Should.Throw<ArgumentNullException>(
            () => new BuildDiagnostic(DiagnosticSeverity.Info, "message", null!));
    }

    [Theory]
    [InlineData(DiagnosticSeverity.Info)]
    [InlineData(DiagnosticSeverity.Warning)]
    [InlineData(DiagnosticSeverity.Error)]
    public void ConstructorShouldAcceptAllSeverityLevels(DiagnosticSeverity severity)
    {
        var diagnostic = new BuildDiagnostic(severity, "test");

        diagnostic.Severity.ShouldBe(severity);
    }

    [Fact]
    public void CreateShouldCopyCodeHintAndHelpUrlFromDescriptor()
    {
        var diagnostic = BuildDiagnostic.Create(AtollDiagnostics.PageRenderFailed, "Boom", "/about")
            .WithLocation("Pages/About.cs", 12, 5);

        diagnostic.ShouldSatisfyAllConditions(
            () => diagnostic.Code.ShouldBe("ATOLL4001"),
            () => diagnostic.Severity.ShouldBe(DiagnosticSeverity.Error),
            () => diagnostic.Hint.ShouldBe(AtollDiagnostics.PageRenderFailed.Hint),
            () => diagnostic.HelpUrl.ShouldBe("https://damianh.github.io/atoll/error-codes/#atoll4001"),
            () => diagnostic.Source.ShouldBe("/about"),
            () => diagnostic.ToString().ShouldBe("Pages/About.cs(12,5): error ATOLL4001: Boom [/about]"));
    }

    [Fact]
    public void DiagnosticCodesShouldBeUnique()
    {
        AtollDiagnostics.All.Select(d => d.Code).ShouldBeUnique();
    }

    [Fact]
    public void FromExceptionShouldRecoverCodeFromFormattedInnerExceptionMessage()
    {
        var thrown = new InvalidOperationException(
            AtollDiagnostics.MissingRequiredParameter.Format("Required parameter 'Title' was not provided for component 'Card'."));
        var wrapped = new System.Reflection.TargetInvocationException(thrown);

        var diagnostic = AtollDiagnostics.FromException(wrapped, AtollDiagnostics.PageRenderFailed, "/");

        diagnostic.ShouldSatisfyAllConditions(
            () => diagnostic.Code.ShouldBe("ATOLL4003"),
            () => diagnostic.Message.ShouldBe("Required parameter 'Title' was not provided for component 'Card'."),
            () => diagnostic.Hint.ShouldBe(AtollDiagnostics.MissingRequiredParameter.Hint),
            () => diagnostic.Source.ShouldBe("/"));
    }

    [Fact]
    public void FromExceptionShouldUseFallbackForUncodedExceptions()
    {
        var diagnostic = AtollDiagnostics.FromException(new InvalidOperationException("Boom"), AtollDiagnostics.PageRenderFailed);

        diagnostic.Code.ShouldBe("ATOLL4001");
        diagnostic.Message.ShouldBe("Boom");
    }}
