using System.Text.Json;
using Masrah.Documents;
using Masrah.Playground;
using Masrah.Testing;

namespace Masrah.Tests;

public class WorkbenchTests
{
    [Fact]
    public void EditorGroupsMultiCursorChangesPreservesReadOnlyAndJumpsOutOfFold()
    {
        using var editor = new CodeEditor("edit", "one\ntwo\nthree\nfour") { Minimap = true };
        var ui = StageTest.Create(f => f.Widget(editor, f.Bounds)).WithSize(48, 10);
        ui.Render(); editor.AddCaret(4); ui.Type("x");
        Assert.Equal("xone\nxtwo\nthree\nfour", editor.Buffer.Text);
        ui.Key(ConsoleKey.Z, 'z', ConsoleModifiers.Control);
        Assert.Equal("one\ntwo\nthree\nfour", editor.Buffer.Text);
        Assert.Equal(3, editor.ReplaceAll("o", "🍐"));
        Assert.Equal("🍐ne\ntw🍐\nthree\nf🍐ur", editor.Buffer.Text);
        ui.Key(ConsoleKey.Z, 'z', ConsoleModifiers.Control);
        editor.ToggleFold(new(0, 2)); ui.Render();
        Assert.DoesNotContain("two", ui.Text);
        Assert.True(editor.Find("two")); ui.Render(); ui.ExpectVisible("two");
        editor.ReadOnly = true; ui.Type("write"); ui.Paste("hello");
        Assert.Equal("one\ntwo\nthree\nfour", editor.Buffer.Text);
    }

    [Fact]
    public void VisualMovementFollowsWrappedGraphemesAndSupportsTabAndCopy()
    {
        using var editor = new CodeEditor("edit", "abc界defghij\nend");
        var stage = StageTest.Create(f => f.Widget(editor, f.Bounds)).WithSize(12, 8);
        stage.Render(); editor.GoTo(1);
        stage.Key(ConsoleKey.DownArrow);
        Assert.Equal(7, editor.Caret.Cursor);
        stage.Key(ConsoleKey.UpArrow); Assert.Equal(1, editor.Caret.Cursor);
        stage.Key(ConsoleKey.Tab, '\t'); Assert.Contains('\t', editor.Buffer.Text);
        string? copied = null; editor.CopyRequested += value => copied = value;
        stage.Key(ConsoleKey.A, 'a', ConsoleModifiers.Control);
        stage.Key(ConsoleKey.C, 'c', ConsoleModifiers.Control);
        Assert.Equal(editor.Buffer.Text, copied); Assert.False(stage.Stage.QuitRequested);
    }

    [Fact]
    public void DiffsAreReversibleForRandomInsertionsRepeatsAndUnicodeChanges()
    {
        var random = new Random(12);
        string[] Input() => Enumerable.Range(0, random.Next(1, 80)).Select(_ => $"line {random.Next(26)}").ToArray();
        for (int n = 0; n < 200; n++)
        {
            var a = Input(); var b = Input();
            var diff = Diff.Compare(string.Join('\n', a), string.Join('\n', b));
            Assert.Equal(a, diff.Where(r => r.Left != 0).Select(r => r.Before));
            Assert.Equal(b, diff.Where(r => r.Right != 0).Select(r => r.After));
            Assert.All(diff.Where(r => r.Kind == DiffKind.Equal), row => Assert.Equal(row.Before, row.After));
        }
        Assert.Equal((1, 5), Diff.ChangedRange("a👩‍💻b", "a👩‍🚀b"));
        var viewer = new DiffView("diff", "one\ntwo\nthree", "one\nTWO\nextra\nthree");
        var ui = StageTest.Create(f => f.Widget(viewer, f.Bounds)).WithSize(80, 12);
        ui.Render(); ui.ExpectVisible("BEFORE"); ui.ExpectVisible("AFTER");
        ui.Key(ConsoleKey.Spacebar, ' '); ui.ExpectVisible("CHANGES"); ui.ExpectVisible("TWO");
    }

    [Fact]
    public void StreamingChatPinsOnlyWhenAlreadyAtTheEnd()
    {
        var chat = new ChatView("chat");
        for (int i = 0; i < 60; i++) chat.Append(Speaker.User, $"question {i}");
        int reply = chat.Append(Speaker.Assistant, "first ");
        var ui = StageTest.Create(f => f.Widget(chat, f.Bounds)).WithSize(64, 13);
        ui.Render(); chat.AppendText(reply, "**answer**"); ui.Render(); ui.ExpectVisible("first answer");
        ui.Key(ConsoleKey.Home); ui.ExpectVisible("question 0");
        chat.AppendText(reply, "\n\n" + new string('x', 700)); ui.Render();
        ui.ExpectVisible("question 0");
        ui.Key(ConsoleKey.End); chat.ToolResult("sample", "finished"); ui.Render(); ui.ExpectVisible("finished");
    }

    [Fact]
    public async Task NotebookOnlyRunsRegisteredActionsAndRejectsAStaleResult()
    {
        using var note = new Notebook("book");
        var complete = new TaskCompletionSource<CellResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        note.Markdown("Intro", "```run\nuntrusted\n```");
        int index = note.CodeCell("Count", "abc", (_, _) => { calls++; return complete.Task; });
        var ui = StageTest.Create(f => f.Widget(note, f.Bounds)).WithSize(72, 32);
        ui.Render(); Assert.Equal(0, calls);
        var job = note.Run(index);
        note.Editor(index).Buffer.Insert(0, "1");
        complete.TrySetResult(new("obsolete"));
        try { await job; } catch (OperationCanceledException) { }
        ui.Render(); Assert.DoesNotContain("obsolete", ui.Text);
        await note.Run(index); ui.Render(); ui.ExpectVisible("obsolete");
    }

    [Fact]
    public void FieldDeskSupportsKeyboardAndNarrowRenderingOfAllTabs()
    {
        var ui = StageTest.Create(new Gallery().Create(Options.Parse(["desk"]))).WithSize(100, 38);
        ui.Render(); ui.ExpectVisible("FIELD DESK"); ui.ExpectVisible("Collect sample");
        ui.Key(ConsoleKey.F4); ui.ExpectVisible("BEFORE");
        ui.Key(ConsoleKey.F5); ui.ExpectVisible("Pier 62");
        ui.Key(ConsoleKey.F6); ui.ExpectVisible("Harbor Island");
        ui.Key(ConsoleKey.F7); ui.ExpectVisible("# Elliott Bay");
        ui.WithSize(32, 12);
        foreach (var k in new[] { ConsoleKey.F3, ConsoleKey.F4, ConsoleKey.F5, ConsoleKey.F6, ConsoleKey.F7 }) { ui.Key(k); ui.ExpectNoOverflow(); }
    }

    private sealed class Transport : ILspTransport
    {
        public List<string> Notifications { get; } = [];
        public ValueTask NotifyAsync(string method, JsonElement parameters, CancellationToken token)
        { Notifications.Add(method); return ValueTask.CompletedTask; }
        public ValueTask<JsonElement> RequestAsync(string method, JsonElement p, CancellationToken token)
        {
            if (method.EndsWith("completion", StringComparison.Ordinal)) Assert.Equal(4, p.GetProperty("position").GetProperty("character").GetInt32());
            string result = method switch
            {
                "textDocument/completion" => """[{"label":"read"},{"label":"replace()","insertTextFormat":2}]""",
                "textDocument/diagnostic" => """{"items":[{"message":"missing","range":{"start":{"line":0,"character":2},"end":{"line":0,"character":4}}}]}""",
                _ => """[{"startLine":0,"endLine":1}]"""
            };
            return new(JsonSerializer.Deserialize<JsonElement>(result));
        }
    }
    [Fact]
    public async Task LanguageServerUsesUtf16OffsetsAndNeverRunsSnippets()
    {
        var transport = new Transport(); var source = new TextBuffer("🙂re\nnext");
        await using (var service = new LanguageServer(transport, new("file:///note.cs"), "csharp"))
        {
            var result = await service.AnalyzeAsync(source.Snapshot, default);
            Assert.Equal(2, result.Diagnostics.Single().Offset);
            Assert.Equal(1, result.Folds.Single().LastLine);
            source.Insert(4, " ");
            Assert.Equal(["ad"], await service.CompleteAsync(source.Snapshot, 4, default));
        }
        Assert.Equal(["textDocument/didOpen", "textDocument/didChange", "textDocument/didClose"], transport.Notifications);
    }
}
