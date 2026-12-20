using Masrah.Reactive;
using Masrah.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Masrah.Tests;

public class ApplicationTests
{
    [Fact]
    public void InspectionHidesProtectedRegionsAndSuppressesTheirSiblings()
    {
        var stage = Stage.Create().Draw(f =>
        {
            using var region = f.Region("private", "Token", f.Bounds, state:SemanticState.Sensitive);
            f.Text(f.Bounds, "not for the inspector");
        }).WithSemantics();
        var canvas = stage.RenderAt(80,24,TimeSpan.Zero);
        Assert.True(stage.Input.Semantics!.HasSensitiveContent);
        var sample = Inspection.Capture(stage.Input.Semantics, canvas, stage.Diagnostics, 0, 0);
        Assert.True(sample.Protected);
        Assert.Empty(sample.Elements);
        Assert.Empty(sample.Rows);
    }

    [Fact]
    public void ShellRestoresNavigationAndKeepsCommandsOnNarrowScreens()
    {
        string? saved = null;
        var app = MasrahApp.Create().Title("Desk")
            .PageView("home", "Home", (f, a) => f.Text(a, "Inbox"))
            .PageView("notes", "Notes", (f, a) => f.Text(a, "Notebook"))
            .RememberNavigation(() => "notes", id => saved = id);
        var stage = app.Build();
        Assert.Contains("Notebook", stage.RenderAt(100, 20, TimeSpan.Zero).ToPlainText());
        Assert.Contains("Inbox", stage.RenderAt(40, 16, TimeSpan.FromSeconds(1), [new KeyInput(ConsoleKey.F6)]).ToPlainText());
        Assert.Equal("home", saved);
        Assert.Contains("Commands", stage.RenderAt(80, 24, TimeSpan.FromSeconds(2), [new KeyInput(ConsoleKey.F1)]).ToPlainText());
    }

    [Fact]
    public void ComputationSwitchesDependenciesAndFlushesOncePerBatch()
    {
        var a = State.Create(1, history: 2);
        var b = State.Create(2);
        var choose = State.Create(true);
        using var sum = State.Compute(() => choose.Value ? a.Value : b.Value);
        var updates = 0;
        using var observation = new Observation(() => updates++);
        observation.Track(() => Assert.Equal(1, sum.Value));
        State.Batch(() => { a.Value++; Assert.Equal(2, sum.Value); a.Value++; });
        Assert.Equal(1, updates);
        Assert.True(a.Undo());
        Assert.Equal(2, sum.Value);
        choose.Value = false;
        Assert.Equal(2, sum.Value);
        Assert.True(a.Redo());
        Assert.Equal(2, updates);
        b.Value++;
        Assert.Equal(3, updates);
    }

    [Fact]
    public void HostBindsConfigurationAndOptionsToOneStage()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { ["Masrah:Fps"] = "30" }).Build();
        using var provider = new ServiceCollection().AddSingleton<IConfiguration>(config)
            .AddMasrah(_ => MasrahApp.Create().PageView("main", "Main", (_, _) => { }), o => o.Mouse = true)
            .BuildServiceProvider();
        var stage = provider.GetRequiredService<Stage>();
        Assert.Equal(30, stage.Display.Fps);
        Assert.False(stage.Display.NoMouse);
        Assert.Same(stage, provider.GetRequiredService<MasrahApp>().Build());
    }

    [Fact]
    public void ExplicitDecisionRejectsNavigationAndSyntheticConfirmation()
    {
        var dialog = new Dialog("choice", "Confirm", "Continue?") { ExplicitConfirmKey = ConsoleKey.Y, RejectKey = ConsoleKey.N };
        dialog.Open();
        InputEvent[] events = [new PasteInput("Y"), new KeyInput(ConsoleKey.Y) { Kind = KeyEventKind.Release },
            new KeyInput(ConsoleKey.Y) { Kind = KeyEventKind.Repeat }, new KeyInput(ConsoleKey.Tab), new KeyInput(ConsoleKey.RightArrow)];
        foreach (var input in events) dialog.Handle(input, default);
        Assert.True(dialog.IsOpen);
        dialog.Handle(new KeyInput(ConsoleKey.Enter), default);
        Assert.False(dialog.Result);
        dialog.Open();
        dialog.Handle(new KeyInput(ConsoleKey.Y), default);
        Assert.True(dialog.Result);
    }
}
