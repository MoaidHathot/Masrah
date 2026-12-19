using System.Collections.Immutable;
using Masrah.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Masrah.Tests;

public class AnalyzerTests
{
    private static Document Example(AdhocWorkspace workspace, string source)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Append(typeof(Frame).Assembly.Location).Append(typeof(Elm.Application).Assembly.Location)
            .Distinct(StringComparer.OrdinalIgnoreCase).Select(path => MetadataReference.CreateFromFile(path));
        var project = workspace.AddProject("Consumer", LanguageNames.CSharp)
            .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            .AddMetadataReferences(references);
        return project.AddDocument("View.cs", SourceText.From(source));
    }
    private static async Task<ImmutableArray<Diagnostic>> Analyze(Document document)
    {
        var compilation = (await document.Project.GetCompilationAsync())!;
        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        return await compilation.WithAnalyzers([new MasrahAnalyzer()]).GetAnalyzerDiagnosticsAsync();
    }
    [Fact]
    public async Task DetectsBorrowingBlockingTimingAndControlProblemsInRealConsumerCode()
    {
        using var workspace = new AdhocWorkspace();
        var document = Example(workspace, """
            using Masrah;
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            public sealed class Broken : Scene
            {
                Canvas stale;
                public override void Draw(Frame f)
                {
                    var editor = TextInput.Create("name");
                    f.Button("go", f.Bounds, "");
                    if (f.Button("go", f.Bounds, "Again")) return;
                    Thread.Sleep(10);
                    stale = f.Canvas;
                    Task.Run(()=> f.Text(f.Bounds, "wrong thread"));
                }
                void Animate(Frame f) { f.Text(f.Bounds, f.Seconds.ToString()); }
                public void Configure() => Masrah.Elm.Application.Create<int,int>(0).Update((m,d)=>m + DateTime.Now.Second);
            }
            """);
        var found = await Analyze(document);
        Assert.Equal(Enumerable.Range(1, 8).Select(n => $"MAS{n:D3}"), found.Select(d => d.Id).Order());
        foreach (var id in new[] { "MAS005", "MAS007" })
        {
            var actions = new List<CodeAction>();
            var diagnostic = found.Single(d => d.Id == id);
            await new MasrahFixes().RegisterCodeFixesAsync(new CodeFixContext(document, diagnostic, (action, _) => actions.Add(action), default));
            var change = (await Assert.Single(actions).GetOperationsAsync(default)).OfType<ApplyChangesOperation>().Single();
            var after = await Analyze(change.ChangedSolution.GetDocument(document.Id)!);
            Assert.DoesNotContain(after, d => d.Id == id);
        }
    }
    [Fact]
    public async Task CachedWidgetsPostedWorkAndIndependentDrawCallbacksAreSafe()
    {
        using var workspace = new AdhocWorkspace();
        var document = Example(workspace, """
            using Masrah;
            using System.Threading.Tasks;
            class Good {
                TextField name;
                void Run() {
                    var app=Stage.Create();
                    app.Draw(f=>{name ??= new TextField(); f.Field("name",f.Bounds,name,"Name");
                        var time=f.Seconds; Task.Run(()=>app.Post(time)); f.RequestNextFrame();});
                    app.Draw(f=>f.Button("name",f.Bounds,"Go"));
                }
            }
            """);
        Assert.Empty(await Analyze(document));
    }
}
