using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;

namespace Masrah.Analyzers;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(MasrahFixes)), Shared]
public sealed class MasrahFixes : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create("MAS005", "MAS007");
    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root == null) return;
        var diagnostic = context.Diagnostics.First();
        var site = root.FindNode(context.Span, getInnermostNodeForTie: true);
        void Offer(string name, SyntaxNode from, SyntaxNode to) => context.RegisterCodeFix(CodeAction.Create(name,
            _ => Task.FromResult(context.Document.WithSyntaxRoot(root.ReplaceNode(from, to.WithTriviaFrom(from).WithAdditionalAnnotations(Formatter.Annotation)))), diagnostic.Id), diagnostic);
        if (diagnostic.Id == "MAS007" && site is LiteralExpressionSyntax literal && literal.Parent?.Parent?.Parent is InvocationExpressionSyntax call)
        {
            if (call.ArgumentList.Arguments.FirstOrDefault()?.Expression is LiteralExpressionSyntax id && !string.IsNullOrWhiteSpace(id.Token.ValueText))
                Offer("Use the control ID as the label", literal, SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(id.Token.ValueText)));
        }
        if (diagnostic.Id == "MAS005" && site is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax receiver } &&
            site.FirstAncestorOrSelf<BlockSyntax>() is { } block && block.Parent is MethodDeclarationSyntax or AnonymousFunctionExpressionSyntax)
        {
            var semanticModel = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
            if (semanticModel?.GetSymbolInfo(receiver, context.CancellationToken).Symbol is not IParameterSymbol) return;
            var statement = SyntaxFactory.ParseStatement($"{receiver}.RequestNextFrame();");
            Offer("Request an animation frame", block, block.WithStatements(block.Statements.Insert(0, statement)));
        }
    }
}
