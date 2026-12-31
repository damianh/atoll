using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Simplification;

namespace Atoll.Analyzers;

/// <summary>
/// Fixes ATOLL0006: replaces <c>WriteHtml(Param)</c> with <c>WriteText(Param)</c>, or wraps an interpolation hole in
/// <c>HtmlEncoder.Encode(...)</c>.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(EncodeParameterCodeFix))]
[Shared]
public sealed class EncodeParameterCodeFix : CodeFixProvider
{
    /// <inheritdoc />
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        ImmutableArray.Create(AtollAnalyzerDiagnostics.UnencodedParameter.Id);

    /// <inheritdoc />
    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    /// <inheritdoc />
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return;
        }

        foreach (var diagnostic in context.Diagnostics)
        {
            var node = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);
            var expression = node as ExpressionSyntax ?? node.FirstAncestorOrSelf<ExpressionSyntax>();
            if (expression is null)
            {
                continue;
            }

            diagnostic.Properties.TryGetValue(UnencodedParameterAnalyzer.KindProperty, out var kind);
            if (kind == UnencodedParameterAnalyzer.DirectKind
                && expression.FirstAncestorOrSelf<InvocationExpressionSyntax>() is { } invocation
                && GetMethodName(invocation) is { } methodName)
            {
                context.RegisterCodeFix(
                    CodeAction.Create(
                        "Use WriteText (HTML-encodes the value)",
                        _ => Task.FromResult(context.Document.WithSyntaxRoot(root.ReplaceNode(
                            methodName,
                            SyntaxFactory.IdentifierName("WriteText").WithTriviaFrom(methodName)))),
                        equivalenceKey: "UseWriteText"),
                    diagnostic);
            }
            else if (kind == UnencodedParameterAnalyzer.HoleKind)
            {
                var encoded = SyntaxFactory.InvocationExpression(
                        // Qualified rather than adding a using: System.Text.Encodings.Web.HtmlEncoder is commonly imported.
                        SyntaxFactory.ParseExpression("global::Atoll.Rendering.HtmlEncoder.Encode")
                            .WithAdditionalAnnotations(Simplifier.Annotation),
                        SyntaxFactory.ArgumentList(SyntaxFactory.SingletonSeparatedList(
                            SyntaxFactory.Argument(expression.WithoutTrivia()))))
                    .WithTriviaFrom(expression);
                context.RegisterCodeFix(
                    CodeAction.Create(
                        "Wrap in HtmlEncoder.Encode",
                        _ => Task.FromResult(context.Document.WithSyntaxRoot(root.ReplaceNode(expression, encoded))),
                        equivalenceKey: "WrapInHtmlEncoderEncode"),
                    diagnostic);
            }
        }
    }

    private static SimpleNameSyntax? GetMethodName(InvocationExpressionSyntax invocation) => invocation.Expression switch
    {
        IdentifierNameSyntax identifier => identifier,
        MemberAccessExpressionSyntax memberAccess => memberAccess.Name,
        _ => null,
    };
}
