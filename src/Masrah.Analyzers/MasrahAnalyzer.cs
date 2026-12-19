using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Masrah.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class MasrahAnalyzer : DiagnosticAnalyzer
{
    private static DiagnosticDescriptor Rule(string id, string title, string message, DiagnosticSeverity severity = DiagnosticSeverity.Warning)
        => new(id, title, message, "Masrah", severity, true);

    private static readonly DiagnosticDescriptor Allocation = Rule("MAS001", "Retain stateful controls", "Construct '{0}' outside Draw so it keeps its state");
    private static readonly DiagnosticDescriptor Duplicate = Rule("MAS002", "Control IDs must be unique", "Control ID '{0}' was already used in this block");
    private static readonly DiagnosticDescriptor Blocking = Rule("MAS003", "Keep the UI loop responsive", "'{0}' may block drawing; move it to an operation");
    private static readonly DiagnosticDescriptor Escaped = Rule("MAS004", "Respect borrowed frame lifetime", "Do not retain the borrowed {0} beyond this draw");
    private static readonly DiagnosticDescriptor Motion = Rule("MAS005", "Check animation invalidation", "This draw reads the animation clock without scheduling a redraw", DiagnosticSeverity.Info);
    private static readonly DiagnosticDescriptor Clock = Rule("MAS006", "Use deterministic model inputs", "Inject '{0}' as a message so the reducer can replay");
    private static readonly DiagnosticDescriptor Label = Rule("MAS007", "Supply an accessible label", "Provide a non-empty label for '{0}'");
    private static readonly DiagnosticDescriptor Worker = Rule("MAS008", "Do not capture the UI on a worker", "Worker captures '{0}'; pass immutable data and post results instead");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Allocation, Duplicate, Blocking, Escaped, Motion, Clock, Label, Worker);
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(start =>
        {
            var frame = start.Compilation.GetTypeByMetadataName("Masrah.Frame");
            if (frame == null) return;
            start.RegisterSyntaxNodeAction(c => Analyze(c, frame), SyntaxKind.MethodDeclaration, SyntaxKind.LocalFunctionStatement,
                SyntaxKind.SimpleLambdaExpression, SyntaxKind.ParenthesizedLambdaExpression, SyntaxKind.AnonymousMethodExpression);
        });
    }
    private static bool Library(ITypeSymbol? type) => type?.ContainingNamespace?.ToDisplayString() is "Masrah" or "Masrah.Workspaces" or "Masrah.Elm" or "Masrah.ThreeD";
    private static bool Stateful(ITypeSymbol? type)
    {
        for (; type != null; type = type.BaseType)
            if (Library(type) && type.Name is "Control" or "Form" or "TextField" or "ScrollState") return true;
        return false;
    }
    private static bool Owned(ITypeSymbol? type) => Library(type) && type!.Name is "Frame" or "PixelSurface" or "Canvas" or "FrameInput";

    private static void Analyze(SyntaxNodeAnalysisContext context, INamedTypeSymbol frame)
    {
        var model = context.SemanticModel;
        var token = context.CancellationToken;
        var body = context.Node;
        ISymbol? Symbol(SyntaxNode expr) => model.GetSymbolInfo(expr, token).Symbol;
        ITypeSymbol? Type(SyntaxNode expr) => model.GetTypeInfo(expr, token).Type;
        var signature = body is AnonymousFunctionExpressionSyntax ? Symbol(body) as IMethodSymbol : model.GetDeclaredSymbol(body, token) as IMethodSymbol;
        if (signature == null) return;
        var draw = signature.Parameters.FirstOrDefault(p => SymbolEqualityComparer.Default.Equals(p.Type, frame));
        var reducer = body.Parent?.Parent?.Parent is InvocationExpressionSyntax call && Symbol(call) is IMethodSymbol { Name: "Update" } method
            && method.ContainingType?.ContainingNamespace?.ToDisplayString() == "Masrah.Elm";
        if (draw == null && !reducer) return;
        var ids = new HashSet<(int, string)>();
        var borrowed = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        SyntaxNode? time = null;
        var redraw = false;
        void Report(DiagnosticDescriptor rule, SyntaxNode where, params object[] args) => context.ReportDiagnostic(Diagnostic.Create(rule, where.GetLocation(), args));
        bool Borrowed(ExpressionSyntax expr) => expr switch
        {
            IdentifierNameSyntax name => Symbol(name) is { } symbol && (SymbolEqualityComparer.Default.Equals(symbol, draw) || borrowed.Contains(symbol)),
            MemberAccessExpressionSyntax member => Borrowed(member.Expression) && Owned(Type(member)),
            InvocationExpressionSyntax invocation => Symbol(invocation) is IMethodSymbol { Name: "Surface" or "Layer" } m && SymbolEqualityComparer.Default.Equals(m.ContainingType, frame),
            ParenthesizedExpressionSyntax paren => Borrowed(paren.Expression),
            _ => false
        };
        foreach (var node in body.DescendantNodes(n => n == body || n is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax)))
        {
            token.ThrowIfCancellationRequested();
            if (reducer)
            {
                if (node is MemberAccessExpressionSyntax access && Symbol(access) is { } member &&
                    (member.ContainingType?.ToDisplayString(), member.Name) is ("System.DateTime" or "System.DateTimeOffset", "Now" or "UtcNow" or "Today")
                        or ("System.Environment", "TickCount" or "TickCount64") or ("System.Random", "Shared") or ("System.Guid", "NewGuid")) Report(Clock, node, access.Name.ToString());
                if (node is BaseObjectCreationExpressionSyntax random && Type(random)?.ToDisplayString() == "System.Random" && random.ArgumentList?.Arguments.Count == 0) Report(Clock, node, "Random");
            }
            if (draw == null) continue;
            switch (node)
            {
                case VariableDeclaratorSyntax { Initializer: { } init } variable when Borrowed(init.Value):
                    if (model.GetDeclaredSymbol(variable, token) is { } local) borrowed.Add(local);
                    break;
                case AssignmentExpressionSyntax assign when Symbol(assign.Left) is IFieldSymbol or IPropertySymbol:
                    if (Borrowed(assign.Right)) Report(Escaped, assign.Right, Type(assign.Right)?.Name ?? "frame");
                    break;
                case MemberAccessExpressionSyntax ma when Symbol(ma) is IPropertySymbol prop:
                    if (SymbolEqualityComparer.Default.Equals(prop.ContainingType, frame) && prop.Name is "Seconds" or "Time" or "Delta") time ??= ma;
                    if (prop.Name == "Result" && prop.ContainingType.OriginalDefinition.ToDisplayString() is "System.Threading.Tasks.Task<TResult>" or "System.Threading.Tasks.ValueTask<TResult>") Report(Blocking, ma, prop.Name);
                    break;
                case BaseObjectCreationExpressionSyntax create when Stateful(Type(create)) && !Cached(create):
                    Report(Allocation, create, Type(create)!.Name); break;
                case InvocationExpressionSyntax invocation when Symbol(invocation) is IMethodSymbol target:
                    var owner = target.ContainingType?.ToDisplayString();
                    if ((owner, target.Name) is ("System.Threading.Thread", "Sleep") or ("System.Console", "Read" or "ReadLine" or "ReadKey")
                        or ("System.Threading.Tasks.Task", "Wait" or "WaitAll" or "WaitAny") || owner == "System.IO.File" && !target.Name.EndsWith("Async", StringComparison.Ordinal))
                        Report(Blocking, invocation, target.Name);
                    if (target.Name is "Run" or "For" or "ForEach" or "QueueUserWorkItem" or "ParallelShader" &&
                        (owner is "System.Threading.Tasks.Task" or "System.Threading.Tasks.Parallel" or "System.Threading.ThreadPool" or "Masrah.PixelSurface" or "Masrah.Frame"))
                    {
                        foreach (var worker in invocation.ArgumentList.Arguments.Select(a => a.Expression).OfType<AnonymousFunctionExpressionSyntax>())
                        {
                            var use = worker.DescendantNodes().OfType<IdentifierNameSyntax>().FirstOrDefault(n =>
                                Symbol(n) is ILocalSymbol or IParameterSymbol or IFieldSymbol && Owned(Type(n)) &&
                                Symbol(n)!.Locations.All(loc => loc.SourceTree != worker.SyntaxTree || !worker.Span.Contains(loc.SourceSpan)));
                            if (use != null) Report(Worker, use, use.Identifier.ValueText);
                        }
                    }
                    if (!Library(target.ContainingType)) break;
                    if (target.Name is "RequestNextFrame" or "RedrawAfter" or "Shader" or "ParallelShader" or "Sample" or "Actor" or "Progress" or "Button") redraw = true;
                    if (target.Name is "Create" or "Multiline" or "Password" or "Primary" && Stateful(target.ReturnType) && !Cached(invocation)) Report(Allocation, invocation, target.ReturnType.Name);
                    if (model.GetOperation(invocation, token) is not Microsoft.CodeAnalysis.Operations.IInvocationOperation op) break;
                    var idArg = op.Arguments.FirstOrDefault(a => a.Parameter?.Name == "id");
                    var id = idArg?.Value.ConstantValue is { HasValue: true, Value: string key } ? key : null;
                    if (id != null && owner == "Masrah.Frame" && target.Name is "Field" or "Button" or "Control" &&
                        invocation.Ancestors().FirstOrDefault(n => n is BlockSyntax or ConditionalExpressionSyntax ||
                            n is IfStatementSyntax branch && !branch.Condition.Span.Contains(invocation.Span)) is BlockSyntax block &&
                        !ids.Add((block.SpanStart, id))) Report(Duplicate, idArg!.Syntax, id);
                    var label = op.Arguments.FirstOrDefault(a => a.Parameter?.Name is "label" or "caption" && !a.IsImplicit);
                    if (label != null && label.Value.ConstantValue.HasValue && string.IsNullOrWhiteSpace(label.Value.ConstantValue.Value as string))
                        Report(Label, label.Value.Syntax, id ?? "control");
                    break;
            }
        }
        if (time != null && !redraw) Report(Motion, time);
    }
    private static bool Cached(SyntaxNode site) => site.Ancestors().TakeWhile(n => n is not StatementSyntax).Any(n => n.IsKind(SyntaxKind.CoalesceAssignmentExpression));
}
