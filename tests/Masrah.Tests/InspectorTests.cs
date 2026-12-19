using System.Text;
using Masrah.Testing;

namespace Masrah.Tests;

public class InspectorTests
{
    [Fact]
    public void ReplayRecordsInputAtArrivalAndRedactsNewFocusInsideBatch()
    {
        static StageTest Example()
        {
            var name = new TextField();
            var password = new TextField { Masked = true };
            return StageTest.Create(f =>
            {
                f.Field("name", f.Bounds.Row(0, 4), name, "name");
                f.Field("pass", f.Bounds.Row(4, 4), password, "password");
            });
        }
        var first = Example();
        var recording = new Replay { Seed = 31, RedactText = false };
        first.Stage.Observer = recording;
        first.Type("Ada");
        first.Render(new KeyInput(ConsoleKey.Tab), new PasteInput("private-password"));
        first.WithSize(80, 20).Advance(2.Seconds());
        using var file = new MemoryStream();
        recording.Save(file);
        Assert.DoesNotContain("private-password", Encoding.UTF8.GetString(file.ToArray()));
        file.Position = 0;
        var second = Example();
        Replay.Load(file).Play(second, () => new PasteInput("replace-password"));
        second.ExpectFocused("pass");
        Assert.Equal(first.Canvas.Cells, second.Canvas.Cells);
    }

    [Fact]
    public void PickingDoesNotActivateButtonAndInspectorReportsAnimationCause()
    {
        var pressed = false;
        var app = StageTest.Create(Stage.Create().EnableDiagnostics().Draw(f => pressed |= f.Button("start", new(0, 0, 20, 3), "Go")));
        app.Key(ConsoleKey.F12);
        app.ClickAt(2, 1);
        app.ExpectVisible("INSPECT");
        Assert.False(pressed);
        Assert.Equal("start", app.Stage.Diagnostics.Selection);
        Assert.Contains("start", app.Stage.Diagnostics.ActiveAnimations);
        app.Key(ConsoleKey.F12);
        app.Click("start");
        Assert.True(pressed);
    }

    [Fact]
    public void SnapshotsDetectColorOnlyChangesAndWriteADifferenceImage()
    {
        var color = Rgb.Cyan;
        var app = StageTest.Create(f => f.Text(f.Bounds, "Title 大", color));
        var path = Path.GetTempFileName();
        try
        {
            app.ExpectIdle();
            app.ExpectNoOverflow();
            app.ExpectSnapshot(path, update: true);
            app.ExpectSnapshot(path);
            color = Rgb.Purple;
            app.Render();
            Assert.Throws<InvalidOperationException>(() => app.ExpectSnapshot(path));
            Assert.True(File.Exists(path + ".diff.png"));
        }
        finally { File.Delete(path); File.Delete(path + ".diff.png"); }
    }
}
