using Masrah.Markdown;
using Masrah.Playground;
using Masrah.Testing;

namespace Masrah.Tests;

public class MarkdownTests
{
    private const string Gallery = """
        # Plates

        | [First](one.md) | Second |
        | :--- | ---: |
        | [![One](a.png)](one.md) | ![Two](b.png) |
        """;

    [Theory]
    [InlineData(120, true)]
    [InlineData(40, false)]
    public void GalleryIsResponsiveAndRetainsLinkTargets(int width, bool together)
    {
        var page = new MarkdownDocument(Gallery).Layout(width);
        var placements = page.Rows.SelectMany((r, i) => r.Media.Where(m => m.Area.Y == 0).Select(m => (m, i))).ToArray();
        Assert.Equal(2, placements.Length);
        Assert.Equal(together, placements[0].i == placements[1].i);
        Assert.Equal("one.md", placements[0].m.Image.Link);
        Assert.Equal("Two", placements[1].m.Image.Alt);
        Assert.All(page.Rows, row => Assert.InRange(row.Offset + DisplayText.Width(row.Text), 0, width));
        Assert.DoesNotContain(page.Rows, row => row.Text.Contains(".png"));
    }

    [Fact]
    public void OnlyPureGalleryPairsPackAndTheirSourcesAndLinksStillFollowThePicture()
    {
        var gallery = Gallery + "\n| Three | Four |\n| ![Three](c.png) | [![Four](d.png)](four.md) |\n" +
            "| Five | Six |\n| ![Five](e.png) | ![Six](f.png) |";
        var doc = new MarkdownDocument(gallery);
        var page = doc.Layout(261);
        var rows = page.Rows.Where(r => r.Media.Any(p => p.Area.Y == 0)).ToArray();
        Assert.Equal([4, 2], rows.Select(r => r.Media.Count));
        Assert.Equal(["a.png", "b.png", "c.png", "d.png", "e.png", "f.png"], rows.SelectMany(r => r.Media.Select(p => p.Image.Source)));
        Assert.Equal("four.md", rows[0].Media[3].Image.Link);
        Assert.Equal((rows[0].Media[2].Area.X, 7), rows[0].JoinedSource);
        var large = doc.Layout(261, new MarkdownOptions { MaximumImageRows = 46 });
        Assert.Equal(3, large.Rows.Count(r => r.Media.Any(p => p.Area.Y == 0)));
        Assert.All(large.Rows.SelectMany(r => r.Media), p => Assert.InRange(p.Area.Height, 40, 46));
        var mixed = new MarkdownDocument(gallery.Replace("![Three](c.png)", "Value ![Three](c.png)"));
        var table = mixed.Layout(261);
        Assert.DoesNotContain(table.Rows, r => r.Media.Count > 2 || r.JoinedSource != null);
        Assert.Contains(table.Rows, r => r.Text.Contains("Value"));
    }

    [Fact]
    public void SourceWindowsLinkContinuationRowsToTheOriginalLine()
    {
        var window = new SourceWindow("# Test\n\n1234567👩‍💻abc\nend");
        var visible = window.Measure(3, 8, 5);
        Assert.Equal(new SourcePiece(3, "1234567", false), visible[2]);
        Assert.Equal(new SourcePiece(3, "👩‍💻abc", true), visible[3]);
        Assert.Equal(4, visible[4].Number);
    }

    [Fact]
    public void UltrawideFolioUsesTheWholePaneAndHonorsUserCapsForEveryBlock()
    {
        var wide = StageTest.Create(new Gallery().Create(Options.Parse(["markdown"]))).WithSize(270, 70);
        wide.NativeImages = true;
        wide.Render();
        var first = wide.Tree.Nodes.First(n => n.Role == Role.Image);
        Assert.InRange(first.Bounds.Width, 52, 66);
        Assert.Equal(18, first.Bounds.Height);
        Assert.Equal(4, wide.Tree.Nodes.Count(n => n.Role == Role.Image && n.Bounds.Y == first.Bounds.Y));
        wide.Key(ConsoleKey.W, 'w');
        Assert.True(wide.Tree.Nodes.First(n => n.Role == Role.Image).Bounds.Width < 51);
        wide.Key(ConsoleKey.W, 'w');
        Assert.Equal(first.Bounds, wide.Tree.Nodes.First(n => n.Role == Role.Image).Bounds);

        var page = new MarkdownDocument(Gallery + "\n\n```text\nwide\n```").Layout(270,
            new MarkdownOptions { ReadingWidth = 80, MaximumImageRows = 10 });
        Assert.All(page.Rows.Where(r => r.Width > 0), row =>
        {
            Assert.Equal(95, row.Offset);
            Assert.True(row.Width <= 80);
            Assert.All(row.Media, m => Assert.InRange(m.Area.Height, 1, 10));
        });
    }

    [Fact]
    public void ClippedGalleryRendersOnlyVisibleImagesAndRoutesClicks()
    {
        var image = new RgbImage(8, 4, new byte[96]);
        var reader = new MarkdownReader("page", Gallery + "\n\n" + new string('x', 1800) + "\n\n![end](offscreen.png)")
        { ResolveImage = i => { Assert.NotEqual("offscreen.png", i.Source); return image; } };
        string? target = null;
        reader.LinkClicked += url => target = url;
        var ui = StageTest.Create(f => f.Widget(reader, f.Bounds)).WithSize(90, 15);
        ui.NativeImages = true;
        ui.Render();
        Assert.Equal(2, ui.Canvas.Images.Count);
        var first = ui.Canvas.Images[0].Bounds;
        ui.Render(new MouseInput(MouseKind.Press, 0, first.X, first.Y));
        Assert.Equal("one.md", target);
        reader.ScrollTo(first.Y + 1);
        ui.Render();
        Assert.Equal(2, ui.Canvas.Images.Count);
        ui.Render();
        Assert.Equal(0, ui.Stats.BytesWritten);
    }

    [Fact]
    public void NativeTextSelectionAndSearchSurviveSoftWrapping()
    {
        var reader = new MarkdownReader("page", "The **interactive terminal** is here.\n\nThe end.");
        var ui = StageTest.Create(f => f.Widget(reader, f.Bounds)).WithSize(17, 10);
        ui.Render();
        reader.Find("interactive terminal");
        Assert.Equal(1, reader.MatchCount);
        ui.Drag(4, 0, 8, 1);
        Assert.Equal("interactive terminal", reader.Selection);
        ui.WithSize(42, 10).Render();
        Assert.Equal("interactive terminal", reader.Selection);
        ui.ExpectNoOverflow();
    }

    [Fact]
    public void MarkdigExtensionsKeepAccessibleTextAndNavigableContents()
    {
        const string source = "# Manual\n\n[[_TOC_]]\n\n## A second heading\n\nAn HTML example.\n\n*[HTML]: HyperText Markup Language";
        var page = new MarkdownDocument(source).Layout(60);
        Assert.Contains(page.Rows, row => row.Text == "Contents");
        Assert.Contains(page.Rows, row => row.Runs.Any(run => run.Link == "#a-second-heading"));
        Assert.Contains(page.Rows, row => row.Text == "An HTML example.");
        Assert.Equal(page.Headings[1], page.FindAnchor("#a-second-heading"));
    }

    [Fact]
    public void OfflineFallbackKeepsAltTextAndCodeButReservesNoMissingImage()
    {
        var page = new MarkdownDocument("![Unavailable](missing.png)\n\n```text\nlong token: 日本語🏳️‍🌈\n```\n").Layout(18,
            new MarkdownOptions { AspectRatio = _ => 0 });
        Assert.Equal("Unavailable", page.Rows[0].Text);
        Assert.DoesNotContain(page.Rows, line => line.Media.Count > 0);
        Assert.All(page.Rows, row => Assert.InRange(DisplayText.Width(row.Text), 0, 18));
        Assert.Contains(page.Rows, row => row.Code == "long token: 日本語🏳️‍🌈");
    }

    [Fact]
    public void SampleContainsAllGalleryPlatesAndMixedWidthText()
    {
        var ui = StageTest.Create<Folio>().WithSize(120, 40);
        ui.NativeImages = true;
        ui.Render();
        ui.ExpectVisible("Field notes");
        Assert.Contains(ui.Tree.Nodes, node => node.Role == Role.Image && node.Label == "Reflective spheres");
        Assert.NotEmpty(ui.Canvas.Images);
        ui.Key(ConsoleKey.V, 'V');
        ui.ExpectVisible("# Field notes");
        ui.Key(ConsoleKey.End);
        ui.ExpectVisible("Edition");
    }
}
