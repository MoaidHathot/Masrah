using Masrah.Testing;

namespace Masrah.Tests;

public sealed class ControlTests
{
    private sealed class Counter : IWidget, IControlInput
    {
        public int Width => 10;
        public int Height => 1;
        public int Count { get; private set; }
        public bool Handle(InputEvent input, ControlContext context)
        {
            if (input is not KeyInput { Key: ConsoleKey.UpArrow }) return false;
            Count++;
            return true;
        }
        public void Draw(Frame f, Rect area)
        {
            var state = f.Control("counter", area, this);
            if (state.Activated) Count++;
            f.Text(area, Count.ToString());
        }
    }

    [Fact]
    public void CustomWidgetsShareTabOrderWithFieldsAndConsumeOnlyTheirOwnEvents()
    {
        var count = new Counter();
        var input = TextInput.Create("input");
        var check = Checkbox.Create("option");
        var ui = StageTest.Create(Stage.Create().EnableDiagnostics().Draw(f => f.Center(Stack.Vertical(count, input, check))));
        ui.ExpectFocused("counter");
        ui.Key(ConsoleKey.UpArrow);
        Assert.Empty(ui.Stage.Input.Events);
        ui.Enter();
        ui.Render(new KeyInput(ConsoleKey.Tab), new KeyInput(ConsoleKey.X, 'x'), new KeyInput(ConsoleKey.F, 'f'));
        Assert.Equal("xf", input.Value);
        Assert.False(ui.Stage.Diagnostics.XRay);
        Assert.False(ui.Stage.Diagnostics.ShowStats);
        ui.Tab();
        ui.Key(ConsoleKey.Spacebar, ' ');
        Assert.True(check.Value);
        ui.Tab();
        ui.ExpectFocused("counter");
        ui.Click("counter");
        Assert.Equal(3, count.Count);
        check.Enabled = false;
        ui.Tab(reverse: true);
        ui.ExpectFocused("input");
        Assert.Throws<InvalidOperationException>(() => ui.Click("option"));
    }

    [Fact]
    public void BlinkingCursorPreservesTheFirstPlaceholderGrapheme()
    {
        var field = new TextField();
        var ui = StageTest.Create(f => f.Field("name", f.Bounds, field, "Name", "日本 and Seattle"));
        ui.ExpectVisible("日本 and Seattle");
        Assert.True(ui.Canvas[3, 2].IsContinuation);
        Assert.Equal(ui.Canvas[2, 2].Background, ui.Canvas[3, 2].Background);
        ui.Advance(500.Milliseconds());
        ui.ExpectVisible("日本 and Seattle");
        Assert.True(field.IsEmpty);
    }

    [Fact]
    public void PlacingAControlOverNativePixelsRemovesTheImageButPreservesTextAndHitTarget()
    {
        var photo = new RgbImage(1, 1, [100, 200, 250]);
        var option = Checkbox.Create("option").Label("Keep");
        var ui = StageTest.Create(f =>
        {
            f.Image(f.Bounds, photo);
            f.Widget(option, f.Bounds.Row(3));
        }).WithSize(20, 7);
        ui.NativeImages = true;
        ui.Click("option");
        ui.ExpectVisible("[x] Keep");
        Assert.Empty(ui.Canvas.Images);
    }

    [Fact]
    public void EditingUsesGraphemesAndSupportsSelectionReplacementAndUndo()
    {
        var editor = new TextField(6);
        var ui = StageTest.Create(f => f.Field("name", f.Bounds, editor, "Name"));
        ui.Paste("e\u0301日🍿AB");
        Assert.Equal("e\u0301日🍿A", editor.Text);
        ui.Key(ConsoleKey.LeftArrow);
        ui.Key(ConsoleKey.LeftArrow, modifiers: ConsoleModifiers.Shift);
        Assert.Equal(2, editor.SelectionLength);
        ui.Type("b");
        Assert.Equal("e\u0301日bA", editor.Text);
        ui.Key(ConsoleKey.Z, modifiers: ConsoleModifiers.Control);
        Assert.Equal("e\u0301日🍿A", editor.Text);
        ui.Key(ConsoleKey.Y, modifiers: ConsoleModifiers.Control);
        Assert.Equal("e\u0301日bA", editor.Text);
        ui.Key(ConsoleKey.Home);
        ui.Key(ConsoleKey.Backspace);
        ui.Key(ConsoleKey.Delete);
        Assert.Equal("日bA", editor.Text);
        ui.Fill("name", "12345🍿");
        Assert.Equal("12345", editor.Text);
    }

    [Fact]
    public void SplitConsoleSurrogatesNeverPublishHalfACharacter()
    {
        var emoji = "🍿";
        var input = TextInput.Create("emoji", maxLength: 3);
        var ui = StageTest.Create(f => f.Center(input));
        ui.Key(ConsoleKey.None, emoji[0]);
        Assert.Empty(input.Value);
        ui.Key(ConsoleKey.None, emoji[1]);
        Assert.Equal(emoji, input.Value);
        ui.Type(emoji);
        Assert.Equal(emoji, input.Value);
        ui.Paste("\ud800!");
        Assert.Equal("🍿!", input.Value);
    }

    [Fact]
    public void PasswordNeverAppearsInCellsCursorOrAnsi()
    {
        var secret = TextInput.Password("secret").Label("PIN");
        var ui = StageTest.Create(f => f.Center(secret));
        ui.Paste("beetle🍿");
        Assert.DoesNotContain("beetle", ui.Output);
        ui.Key(ConsoleKey.Home);
        ui.ExpectVisible("•••••••");
        Assert.DoesNotContain("b", ui.Text);
        Assert.DoesNotContain("🍿", ui.Output);
        ui.Key(ConsoleKey.Z, modifiers: ConsoleModifiers.Control);
        Assert.Equal("beetle🍿", secret.Value);
        ui.Stage.WithDisplay(new(Ascii: true));
        ui.Render();
        ui.ExpectVisible("*******");
    }

    [Fact]
    public void MultilineEditorScrollsAndMapsMouseAndVerticalCursorByDisplayWidth()
    {
        var notes = TextInput.Multiline("notes", 2);
        var ui = StageTest.Create(f => f.Render(notes)).WithSize(18, 5);
        ui.Paste("one\r\n日本X\n1234");
        Assert.DoesNotContain("one", ui.Text);
        ui.Key(ConsoleKey.UpArrow);
        ui.Type("!");
        Assert.Equal("one\n日本!X\n1234", notes.Value);
        ui.ClickAt(3, 3);
        ui.Enter();
        Assert.Equal("one\n日本!X\n1\n234", notes.Value);
        ui.Fill("notes", "first\nlast");
        Assert.Equal("first\nlast", notes.Value);
        ui.Fill("notes", "");
        Assert.Equal("", notes.Value);
    }

    [Fact]
    public void DropdownCommitsOrCancelsWithoutClickThroughOrExiting()
    {
        var select = Select.Create("mode").Options("One", "Two", "Three");
        var toggle = Toggle.Create("run");
        var ui = StageTest.Create(f => f.Center(Stack.Vertical(select, toggle)));
        ui.Enter();
        ui.Key(ConsoleKey.DownArrow);
        ui.Key(ConsoleKey.Escape);
        Assert.False(ui.Stage.QuitRequested);
        Assert.Equal("One", select.Value);
        ui.Click("mode");
        ui.Click("mode", 1);
        Assert.Equal("Two", select.Value);
        Assert.False(toggle.Value);
        ui.Render(new KeyInput(ConsoleKey.Enter), new KeyInput(ConsoleKey.DownArrow), new KeyInput(ConsoleKey.Enter));
        Assert.Equal("Three", select.Value);
        ui.Tab();
        ui.Enter();
        Assert.True(toggle.Value);
    }

    [Fact]
    public void RadioTabsMenuAndSelectionListSupportMouseKeyboardAndBinding()
    {
        string model = "Small";
        int clicked = 0;
        var group = RadioGroup.Create("model").Options("Small", "Big").Bind(() => model, v => model = v);
        var tabs = Tabs.Create("tabs").Options("First", "Last");
        var items = new SelectionList("items", ["A", "B", "C"], multiple: true);
        var menu = new Menu("menu", new Command("Action", () => clicked++));
        var ui = StageTest.Create(f => f.Center(Stack.Vertical(group, tabs, items, menu)));
        ui.Click("model", 1);
        Assert.Equal("Big", model);
        model = "Small";
        ui.Tab();
        Assert.Equal(0, group.SelectedIndex);
        ui.Key(ConsoleKey.RightArrow);
        Assert.Equal("Last", tabs.Value);
        ui.Click("items", 1);
        ui.Key(ConsoleKey.DownArrow);
        ui.Key(ConsoleKey.Spacebar, ' ');
        Assert.True(items.Marked.SetEquals([1, 2]));
        ui.Tab();
        ui.Enter();
        Assert.Equal(1, clicked);
    }

    [Fact]
    public void ModalCommandsOwnFocusAndRestorePreviousField()
    {
        var query = TextInput.Create("query");
        var dialog = new Dialog("dialog", "Close", "Are you sure?");
        var chosen = "";
        var palette = new CommandPalette("commands", new("Save", () => chosen = "save"), new("Open", () => chosen = "open"));
        var ui = StageTest.Create(f =>
        {
            f.Center(query);
            f.Center(dialog);
            f.Center(palette);
        });
        ui.Type("query");
        dialog.Open();
        ui.Render();
        ui.Tab();
        ui.ExpectFocused("dialog");
        ui.Enter();
        Assert.True(dialog.Result);
        ui.ExpectFocused("query");
        palette.Open();
        ui.Render();
        ui.Type("pen");
        ui.ExpectVisible("Open");
        Assert.DoesNotContain("Save", ui.Text);
        ui.Enter();
        Assert.Equal("open", chosen);
        Assert.Equal("query", query.Value);
        ui.ExpectFocused("query");
    }

    [Fact]
    public void TooltipAndNotificationRespectHitAreasAndElapsedTimeWhilePaused()
    {
        var ui = StageTest.Create(f =>
        {
            if (f.Control("info", new(4, 3, 2, 1)).Activated) f.Notify("Saved", 1.Seconds());
            f.Tooltip("info", "Click to save");
        });
        ui.Hover(4, 3);
        ui.ExpectVisible("Click to save");
        ui.Click("info");
        ui.Hover(0, 0);
        Assert.DoesNotContain("Click to save", ui.Text);
        ui.ExpectVisible("Saved");
        ui.Stage.Paused = true;
        ui.Advance(1.Seconds());
        Assert.DoesNotContain("Saved", ui.Text);
    }
}
