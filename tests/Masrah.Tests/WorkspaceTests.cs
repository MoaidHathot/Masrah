using Masrah.Workspaces;
using Masrah.Testing;

namespace Masrah.Tests;

public class WorkspaceTests
{
    private sealed class Settings
    {
        public bool Night { get; set; }
        [System.ComponentModel.DataAnnotations.Range(0, 2)] public double Power { get; set; }
        public Rgb Color { get; set; }
        public int Count { get; set; } = 3;
        [System.ComponentModel.Browsable(false)] public string Internal { get; set; } = "hidden";
    }
    [Fact]
    public void PropertyInspectionChoosesTypedEditorsAndWritesToModel()
    {
        var settings = new Settings();
        var panel = PropertyGrid.For(settings);
        var app = StageTest.Create(f => f.Render(panel));
        app.Enter();
        Assert.True(settings.Night);
        app.Tab();
        app.Key(ConsoleKey.End);
        Assert.Equal(2, settings.Power);
        app.Tab();
        app.Paste("#204060");
        Assert.Equal(Rgb.Hex(0x204060), settings.Color);
        Assert.Equal(4, panel.Fields.Count);
        Assert.Equal(Rgb.Hex(0x00ff00), ColorPicker.FromHsv(1f / 3, 1, 1));
    }
    [Fact]
    public void DateSelectionAndTextEditingRespectLeapDaysWideGraphemesAndWrappedSelection()
    {
        var picker = new DatePicker("date", new(2024, 1, 31));
        var edit = new RichTextEditor("code");
        var app = StageTest.Create(f => { f.Widget(picker, f.Bounds.Row(0, 8)); f.Widget(edit, new(0, 8, 4, 4)); });
        app.Key(ConsoleKey.PageDown);
        Assert.Equal(new DateOnly(2024, 2, 29), picker.Value);
        app.Tab();
        app.Paste("大e\u0301xy");
        app.Drag(0, 8, 0, 9);
        app.Type("z");
        Assert.Equal("zy", edit.Buffer.Text);
        app.Key(ConsoleKey.Z, modifiers: ConsoleModifiers.Control);
        Assert.Equal("大e\u0301xy", edit.Buffer.Text);
    }
    [Fact]
    public void ReorderAndContextActionsWorkViaKeyboardAndMouse()
    {
        var items = new List<string> { "one", "two", "three" };
        var list = new ReorderList<string>("list", items, s => s);
        var menu = new ContextMenu("actions", new Command("Reverse", items.Reverse));
        var app = StageTest.Create(f => { f.Render(list); f.Render(menu); });
        app.Drag(1, 0, 1, 2);
        Assert.Equal("one", items[2]);
        app.Key(ConsoleKey.UpArrow, modifiers: ConsoleModifiers.Shift);
        Assert.Equal("one", items[1]);
        app.Render(new MouseInput(MouseKind.Press, 2, 99, 29));
        Assert.True(menu.IsOpen);
        app.Enter();
        Assert.Equal("three", items[0]);
        app.ExpectFocused("list");
    }
    [Fact]
    public void DragOutOfBoundsKeyboardAndFormValidationUseOneValue()
    {
        var rate = new Slider("rate", 2, 10, .5);
        var number = new NumberInput<byte>("size", 1, 255, 30, 250);
        var app = StageTest.Create(f => { f.Widget(rate, f.Bounds.Row(0)); f.Widget(number, f.Bounds.Row(2)); });
        app.Drag(20, 0, 99, 5);
        Assert.Equal(10, rate.Value);
        app.Key(ConsoleKey.LeftArrow);
        Assert.Equal(9.5, rate.Value);
        app.Tab();
        app.Key(ConsoleKey.UpArrow);
        Assert.Equal(255, number.Value);
        app.Enter();
        app.Type("400");
        app.Enter();
        Assert.True(number.Editing);
        app.Key(ConsoleKey.Escape);
        Assert.False(app.Stage.QuitRequested);
        app.Type("13");
        app.Enter();
        Assert.Equal(13, number.Value);
    }

    [Fact]
    public void ComboBoxRestoresBeforeSearchAndCommitsOnlyOnEnter()
    {
        using var combo = new ComboBox("route", ["Oslo", "Paris", "Porto"]) { Value = "Oslo" };
        var app = StageTest.Create(f => f.Render(combo));
        app.Type("po");
        app.Key(ConsoleKey.Escape);
        Assert.Equal("Oslo", combo.Value);
        app.Type("po");
        app.Enter();
        Assert.Equal("Porto", combo.Value);
        Assert.Null(app.Stage.Input.Modal);
    }

    private sealed class Row(int number) { public int Id => number; public string Name = "item"; }

    [Fact]
    public void HundredThousandRowGridFormatsOnlyVisibleCellsAndKeepsIdentityThroughEditSortAndFilter()
    {
        var reads = 0;
        var items = Enumerable.Range(0, 100000).Select(i => new Row(i)).ToArray();
        var grid = new DataGrid<Row>("grid", items,
            new("ID", 8, r => { reads++; return r.Id.ToString(); }, Compare: (x, y) => x.Id.CompareTo(y.Id)),
            new("Name", Track.Fill(), r => r.Name, (r, s) => r.Name = s))
        { Key = x => x.Id };
        var app = StageTest.Create(f => f.Render(grid)).WithSize(80, 12);
        app.Render();
        Assert.Equal(11, reads);
        app.Key(ConsoleKey.End);
        app.Key(ConsoleKey.RightArrow);
        app.Enter();
        app.Type("renamed");
        app.Enter();
        Assert.Equal("renamed", items[^1].Name);
        grid.Sort(0, true);
        Assert.Equal(0, grid.Row);
        grid.Filter(x => x.Id % 2 == 1);
        Assert.Equal(50000, grid.Count);
        Assert.Same(items[^1], grid.Selected);
        grid.SetItems(items.Reverse().ToArray());
        Assert.Equal(0, grid.SourceIndex);
        app.Render();
        app.ExpectVisible("renamed");
        Assert.True(reads < 150);
    }

    [Fact]
    public void StreamingLogWrapsWithFilteredEntriesAndPreservesScrolledSelection()
    {
        var log = new LogViewer("log", 4);
        foreach (var line in new[] { "old", "info", "warn 1", "warn 2" }) log.Append(line);
        log.Filter("warn");
        var app = StageTest.Create(f => f.Render(log));
        app.Key(ConsoleKey.UpArrow);
        log.Append("warn 3");
        log.Append("more");
        Assert.Equal("warn 1", log.Selected);
        log.Append("warn 4");
        Assert.Equal("warn 2", log.Selected);
        Assert.True(log.FindNext("4"));
        Assert.Equal("warn 4", log.Selected);
    }
}
