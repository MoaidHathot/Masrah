using Masrah.Globalization;
using Masrah.Markdown;
using Masrah.Testing;

namespace Masrah.Tests;

public class DocumentScaleTests
{
    [Fact]
    public void RandomPieceSplitsKeepSnapshotLineIndexesAndUndoInSync()
    {
        var random = new Random(125);
        string model = string.Concat(Enumerable.Repeat("word\n", 1000));
        var buffer = new TextBuffer(model);
        var original = buffer.Snapshot;
        for (int i = 0; i < 2000; i++)
        {
            int pos = random.Next(model.Length + 1), removed = random.Next(Math.Min(21, model.Length - pos + 1));
            string added = i % 3 == 0 ? "\nabc\n\n" : "test for edits";
            string before = model;
            buffer.Replace(pos, removed, added);
            model = model.Remove(pos, removed).Insert(pos, added);
            if (i % 31 == 0)
            {
                Assert.True(buffer.Undo()); Assert.Equal(before, buffer.Text);
                Assert.True(buffer.Redo()); Assert.Equal(model, buffer.Text);
            }
            var snap = buffer.Snapshot;
            int offset = random.Next(model.Length + 1), line = model.AsSpan(0, offset).Count('\n');
            Assert.Equal(line, snap.LineAt(offset));
            Assert.Equal(model.Split('\n')[line], snap.GetLine(line));
            Assert.Equal(model.Count(c => c == '\n') + 1, snap.LineCount);
        }
        Assert.Equal(1001, original.LineCount);
        Assert.Equal("word", original.GetLine(987));
    }

    [Fact]
    public void TwoViewsAndUnicodeEditsDoNotSplitGraphemesOrMaterializeTheDocument()
    {
        var document = new TextBuffer(string.Concat(Enumerable.Repeat("مرحبا 👨‍👩‍👧‍👧\n", 100_000)));
        using var a = new MarkdownEditor(document, 1000);
        using var b = new MarkdownEditor(document, 90000);
        var saved = document.Snapshot;
        int first = document.Snapshot.LineStart(999);
        Assert.Throws<ArgumentException>(() => document.Insert(first + 7, "x"));
        a.Handle(new KeyInput(ConsoleKey.End));
        a.Handle(new KeyInput(ConsoleKey.Backspace));
        Assert.Equal("مرحبا ", document.Snapshot.GetLine(999));
        a.Handle(new PasteInput("x\r\ny"));
        Assert.Equal(90001, b.Line);
        Assert.True(document.Undo()); Assert.True(document.Undo());
        Assert.Same(saved, document.Snapshot); Assert.False(a.Modified);
        Assert.Equal(90000, b.Line);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 32; i++) a.Handle(new KeyInput(ConsoleKey.X, 'x'));
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 1_000_000);
    }

    [Fact]
    public void StyledWrappingUsesTheSameOffsetsForDrawingLinksAndSelection()
    {
        int draws = 0;
        var obj = new InlineObject(3, 2, (c, rect) => { draws++; c.Fill(rect, Rgb.Cyan); }, "photo");
        var layout = new TextLayout([new("Hello ", Rgb.White), new("👩‍💻界", Rgb.Cyan, Link: "photo"),
            new("\t\nمرحبا", Rgb.Purple), new("", default, Object: obj)], 8);
        int offset = layout.Find("👩‍💻界").Single();
        var bounds = layout.Bounds(offset, 5).Single();
        Assert.Equal(2, bounds.Width);
        Assert.Equal(offset, layout.HitTest(bounds.Right - 1, bounds.Y)?.Offset);
        Assert.Equal("photo", layout.HitTest(bounds.X, bounds.Y)?.Link);
        var canvas = new Canvas(10, 12);
        layout.Draw(canvas, canvas.Bounds, marks: [new(offset, 5, Rgb.Purple)]);
        Assert.Equal(Rgb.Purple, canvas[bounds.X, bounds.Y].Background);
        Assert.Equal(1, draws);
        var picture = layout.Bounds(layout.Text.Length - 1, 1).Single();
        Assert.Same(obj, layout.HitTest(picture.X, picture.Bottom - 1)?.Object);
    }

    [Fact]
    public void VariableHeightsPreserveAnAnchorAcrossRemeasurementAndLateLoads()
    {
        int calls = 0;
        var flow = new VirtualFlow<int>(100_000, i => i, (item, w) => { calls++; return item % 3 + w / 40 + 1; }, 2);
        flow.Measure(80, 30); flow.ScrollToItem(80_000); flow.Measure(80, 30);
        var anchor = flow.Capture(3);
        flow.UpdateHeight(42, 1000, 3);
        Assert.Equal(anchor, flow.Capture(3));
        flow.Measure(120, 30);
        Assert.Equal(80_000, flow.Capture().Index);
        Assert.True(calls < 100);
        flow.PinEnd = true; flow.ScrollTo(long.MaxValue);
        var end = flow.Measure(42, 40);
        Assert.Equal(99_999, end[^1].Index);
        Assert.Equal(40, end[^1].Y + end[^1].Height);
    }

    [Fact]
    public void BatchEditsMapIndependentCursorsAndUndoAsOneUnit()
    {
        var document = new TextBuffer("first and last");
        using var view = new DocumentCursor(document);
        view.MoveTo(7);
        document.Apply(new TextEdit(0, 5, "hello!"), new TextEdit(10, 4, "goodbye"));
        Assert.Equal(8, view.Cursor);
        Assert.True(document.Undo()); Assert.Equal(7, view.Cursor);
        Assert.Equal("first and last", document.Text);
    }

    [Fact]
    public void ScrollAnchorResolvesAfterPrependingItemsAndGrowingTheTarget()
    {
        var list = Enumerable.Range(1, 200).ToList();
        int height = 5;
        var flow = new VirtualFlow<int>(list.Count, i => list[i], (_, _) => height);
        flow.ScrollToItem(50); flow.Measure(80, 8);
        var anchor = flow.Capture(i => i, 2);
        list.InsertRange(0, [-2, -1]); height = 10;
        flow.Reset(list.Count);
        Assert.True(flow.Restore(anchor, list.IndexOf));
        flow.Measure(80, 8);
        Assert.Equal(anchor.Key, list[flow.Capture(2).Index]);
        Assert.Equal(5, flow.Capture(2).Row);
    }

    [Fact]
    public void TripleClickSelectsTheLogicalLineAndCopyDoesNotQuitTheApp()
    {
        var reader = new MarkdownReader("p", "one two three four five six seven eight nine.");
        string? copied = null;
        reader.CopyRequested += text => copied = text;
        var ui = StageTest.Create(f => f.Widget(reader, f.Bounds)).WithSize(20, 6);
        ui.Render();
        ui.Render(new MouseInput(MouseKind.Press, 0, 6, 0), new MouseInput(MouseKind.Release, 0, 6, 0));
        ui.Render(new MouseInput(MouseKind.Press, 0, 6, 0), new MouseInput(MouseKind.Release, 0, 6, 0));
        Assert.Equal("two", reader.Selection);
        ui.Render(new MouseInput(MouseKind.Press, 0, 6, 0), new MouseInput(MouseKind.Release, 0, 6, 0));
        ui.Key(ConsoleKey.C, 'c', ConsoleModifiers.Control);
        Assert.Equal(reader.Source, copied);
        Assert.False(ui.Stage.QuitRequested);
    }

    [Fact]
    public void LongDocumentMeasuresVisibleBlocksAndOnlyRunsRegisteredComponents()
    {
        var source = new MarkdownDocument(string.Concat(Enumerable.Repeat("One block.\n\n", 10_000)) +
            "# End\n\n```unknown\nraw\n```\n\n```masrah-form\nName\n```\n");
        int calls = 0;
        var components = new ComponentRegistry().Register("masrah-form", c => { calls++; return TextInput.Create($"field-{c.Index}").Placeholder(c.Body.Trim()); });
        using var view = new VirtualDocument("doc", source, components);
        var ui = StageTest.Create(f => f.Widget(view, f.Bounds)).WithSize(90, 20);
        ui.Render(); Assert.Equal(0, calls); Assert.InRange(view.Flow.MeasuredCount, 5, 20);
        Assert.True(view.JumpTo("#end")); ui.Render(); ui.Render();
        ui.ExpectVisible("raw"); ui.ExpectVisible("Name");
        Assert.Equal(1, calls); Assert.True(view.Flow.MeasuredCount < 50);
    }
}
