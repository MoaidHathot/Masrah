using Masrah.Testing;

namespace Masrah.Tests;

public sealed class DataViewTests
{
    [Fact]
    public void VirtualListsOnlyDrawVisibleRowsEvenAtTheEndOfAHugeSource()
    {
        var seen = new List<int>();
        var list = new VirtualList("logs", int.MaxValue, (f, row, i, _) =>
        {
            seen.Add(i);
            f.Text(row, $"Event {i}");
            f.Canvas.Set(row.X, row.Y + 1, '!', Rgb.White);
        });
        var ui = StageTest.Create(f => f.Render(list)).WithSize(24, 4);
        ui.Render();
        Assert.Equal([0, 1, 2, 3], seen);
        seen.Clear();
        ui.Key(ConsoleKey.End);
        Assert.Equal(4, seen.Count);
        Assert.Equal(int.MaxValue - 1, list.SelectedIndex);
        Assert.DoesNotContain("!", ui.Text);
        ui.Wheel(1, 1, down: false);
        Assert.Equal(int.MaxValue - 4, list.SelectedIndex);
        list.Resize(2);
        ui.Render();
        Assert.Equal(1, list.SelectedIndex);
        Assert.Equal(0, list.Offset);
        list.Resize(0);
        ui.Render();
        Assert.Empty(ui.Canvas.Hotspots);
        Assert.Null(ui.Stage.Input.Focused);
    }

    [Fact]
    public void TableKeepsHeaderFixedClipsColumnsAndRoutesMouseToDataIndex()
    {
        var calls = 0;
        var table = new Table("departures", 100000, [new("City", Track.Fill()), new("Gate", 5)], (row, col) =>
        {
            calls++;
            return col == 0 ? "Seattle station" : $"{row}";
        });
        var ui = StageTest.Create(f => f.Render(table)).WithSize(16, 4);
        ui.Render();
        Assert.Equal(6, calls);
        ui.Key(ConsoleKey.End);
        ui.ExpectVisible("City");
        ui.ExpectVisible("99999");
        ui.ClickAt(2, 1);
        Assert.Equal(99997, table.SelectedIndex);
        Assert.Equal(18, calls);
    }

    [Fact]
    public void TreeExpandsCollapsesAndNavigatesToParent()
    {
        var tree = new TreeView("tree", new TreeNode("root", new TreeNode("child")), new TreeNode("other"));
        var ui = StageTest.Create(f => f.Render(tree));
        Assert.DoesNotContain("child", ui.Text);
        ui.Key(ConsoleKey.RightArrow);
        ui.ExpectVisible("child");
        ui.Key(ConsoleKey.RightArrow);
        Assert.Equal("child", tree.Selected!.Label);
        ui.Key(ConsoleKey.LeftArrow);
        Assert.Equal("root", tree.Selected!.Label);
        ui.Click("tree", 0);
        Assert.DoesNotContain("child", ui.Text);
    }

    [Fact]
    public void FileBrowserNavigatesAndKeepsItsPreviousListingOnFailure()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var nested = dir.CreateSubdirectory("Trips");
            var file = Path.Combine(nested.FullName, "ticket.txt");
            File.WriteAllText(file, "first class");
            var browser = new FileBrowser("files", dir.FullName);
            var ui = StageTest.Create(f => f.Render(browser));
            string? picked = null;
            browser.FileSelected += path => picked = path;
            ui.Click("files", 1);
            ui.ExpectVisible("ticket.txt");
            ui.Click("files", 1);
            Assert.Equal(file, picked);
            Assert.False(browser.Navigate(Path.Combine(nested.FullName, "Missing")));
            Assert.NotNull(browser.Error);
            Assert.Equal(file, browser.SelectedPath);
            ui.Key(ConsoleKey.Backspace);
            Assert.Equal(dir.FullName, browser.DirectoryPath);
            Assert.Null(browser.Error);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void MarkdownWrapsScrollsAndUsesOnlyWebLinks()
    {
        var doc = new MarkdownView("read", "# News\n**Today** `code`\n[web](https://example.org/) [disk](file:///tmp)\n- More 日本\n> Last");
        var ui = StageTest.Create(f => f.Render(doc)).WithSize(20, 3);
        ui.ExpectVisible("Today code");
        Assert.Equal(CellStyle.Bold, ui.Canvas[0, 1].Style);
        Assert.Equal("https://example.org/", ui.Canvas[0, 2].Link);
        Assert.Null(ui.Canvas[5, 2].Link);
        ui.Key(ConsoleKey.End);
        ui.ExpectVisible("> Last");
        ui.WithSize(7, 3).Render();
        Assert.True(doc.LineCount > 5);
        doc.Source = "Small";
        ui.Render();
        ui.ExpectVisible("Small");
        Assert.Equal(0, doc.Offset);
    }

    [Fact]
    public void ChartSupportsSignedValuesGapsAndAscii()
    {
        double[] data = [-1, double.NaN, 1];
        var bars = Chart.Bars(data);
        var spark = Chart.Sparkline(data);
        var ui = StageTest.Create(Stage.Create().WithDisplay(new(Ascii: true)).Draw(f =>
        {
            f.Widget(bars, f.Bounds.Row(0, 2));
            f.Widget(spark, f.Bounds.Row(2));
        })).WithSize(3, 3);
        Assert.Equal("  #\n#  \n. @\n", ui.Text);
        data[0] = data[1] = data[2] = double.PositiveInfinity;
        ui.Render();
        Assert.True(string.IsNullOrWhiteSpace(ui.Text));
    }
}
