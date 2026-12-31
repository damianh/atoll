using System.Collections.Immutable;
using System.Composition;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Simplification;

namespace Atoll.Analyzers;

/// <summary>
/// Adds <c>[PageRoute("/kebab-case-name")]</c> to a page without a route (ATOLL0001).
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(AddPageRouteCodeFix))]
[Shared]
public sealed class AddPageRouteCodeFix : CodeFixProvider
{
    /// <inheritdoc />
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        ImmutableArray.Create(AtollAnalyzerDiagnostics.PageWithoutRoute.Id);

    /// <inheritdoc />
    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    /// <inheritdoc />
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root?.FindToken(context.Span.Start).Parent?.FirstAncestorOrSelf<ClassDeclarationSyntax>() is not { } declaration)
        {
            return;
        }

        var route = ToRoute(declaration.Identifier.ValueText);
        context.RegisterCodeFix(
            CodeAction.Create(
                $"Add [PageRoute(\"{route}\")]",
                ct => AddRouteAsync(context.Document, declaration, route, ct),
                equivalenceKey: nameof(AddPageRouteCodeFix)),
            context.Diagnostics);
    }

    /// <summary>
    /// Derives a route from a page type name: <c>IndexPage</c> → <c>/</c>, <c>BlogArchivePage</c> → <c>/blog-archive</c>.
    /// </summary>
    /// <param name="typeName">The page type name.</param>
    /// <returns>The route.</returns>
    public static string ToRoute(string typeName)
    {
        var name = typeName.EndsWith("Page", StringComparison.Ordinal) && typeName.Length > 4
            ? typeName.Substring(0, typeName.Length - 4)
            : typeName;
        if (name is "Index" or "Home")
        {
            return "/";
        }

        var builder = new StringBuilder("/");
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c) && i > 0 && (char.IsLower(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]))))
            {
                builder.Append('-');
            }

            builder.Append(char.ToLowerInvariant(c));
        }

        return builder.ToString();
    }

    private static async Task<Document> AddRouteAsync(
        Document document,
        ClassDeclarationSyntax declaration,
        string route,
        CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        var attribute = SyntaxFactory.Attribute(
                SyntaxFactory.ParseName("global::Atoll.Routing.PageRoute")
                    .WithAdditionalAnnotations(Simplifier.Annotation, Simplifier.AddImportsAnnotation),
                SyntaxFactory.ParseAttributeArgumentList($"(\"{route}\")"));
        var list = SyntaxFactory.AttributeList(SyntaxFactory.SingletonSeparatedList(attribute));

        ClassDeclarationSyntax updated;
        if (declaration.AttributeLists.Count > 0)
        {
            updated = declaration.WithAttributeLists(declaration.AttributeLists.Insert(0,
                list.WithTriviaFrom(declaration.AttributeLists[0]).WithTrailingTrivia(SyntaxFactory.ElasticCarriageReturnLineFeed)));
        }
        else
        {
            var leading = declaration.GetLeadingTrivia();
            updated = declaration
                .WithoutLeadingTrivia()
                .WithAttributeLists(SyntaxFactory.SingletonList(
                    list.WithLeadingTrivia(leading).WithTrailingTrivia(SyntaxFactory.ElasticCarriageReturnLineFeed)));
        }

        return document.WithSyntaxRoot(root!.ReplaceNode(declaration, updated));
    }
}
