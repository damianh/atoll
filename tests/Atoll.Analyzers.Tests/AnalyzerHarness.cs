using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Atoll.Analyzers.Tests;

internal static class AnalyzerHarness
{
    private static readonly Lazy<ImmutableArray<MetadataReference>> References = new(() =>
    {
        var platform = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path));
        var atoll = new[]
        {
            typeof(Atoll.Components.AtollComponent).Assembly.Location,
            typeof(RazorSlices.RazorSlice).Assembly.Location,
        }.Select(path => (MetadataReference)MetadataReference.CreateFromFile(path));
        return [.. platform, .. atoll];
    });

    private static readonly ImmutableArray<DiagnosticAnalyzer> Analyzers =
    [
        new PageRouteAnalyzer(),
        new ClientDirectiveAnalyzer(),
        new LayoutAnalyzer(),
        new UnencodedParameterAnalyzer(),
    ];

    private const string Usings = """
        using System.Threading.Tasks;
        using Atoll.Components;
        using Atoll.Islands;
        using Atoll.Routing;

        """;

    public static async Task<ImmutableArray<Diagnostic>> GetDiagnosticsAsync(string source)
    {
        var compilation = CreateCompilation(Usings + source);
        var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        errors.ShouldBeEmpty(string.Join(Environment.NewLine, errors));

        var diagnostics = await compilation.WithAnalyzers(Analyzers).GetAnalyzerDiagnosticsAsync();
        return [.. diagnostics.OrderBy(d => d.Location.SourceSpan.Start)];
    }

    public static async Task<string> ApplyFixAsync(string source, CodeFixProvider fix, string diagnosticId)
    {
        using var workspace = new AdhocWorkspace();
        var project = workspace.AddProject("Test", LanguageNames.CSharp)
            .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable))
            .WithMetadataReferences(References.Value);
        var document = project.AddDocument("Test.cs", SourceText.From(Usings + source));

        var compilation = (await document.Project.GetCompilationAsync())!;
        var diagnostic = (await compilation.WithAnalyzers(Analyzers).GetAnalyzerDiagnosticsAsync())
            .First(d => d.Id == diagnosticId);

        CodeAction? action = null;
        var context = new CodeFixContext(document, diagnostic, (a, _) => action ??= a, CancellationToken.None);
        await fix.RegisterCodeFixesAsync(context);
        action.ShouldNotBeNull();

        var operations = await action.GetOperationsAsync(CancellationToken.None);
        var changed = operations.OfType<ApplyChangesOperation>().Single().ChangedSolution;
        var text = await changed.GetDocument(document.Id)!.GetTextAsync();
        return text.ToString().Replace("\r\n", "\n");
    }

    private static CSharpCompilation CreateCompilation(string source) =>
        CSharpCompilation.Create(
            "Test",
            [CSharpSyntaxTree.ParseText(source)],
            References.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
}
