using Masrah.Testing;

namespace Masrah.Tests;

public class SemanticTests
{
    [Fact]
    public void SensitiveAncestorsProtectValuesAndCaptureEvenWithTextOptIn()
    {
        var field = new TextField();
        var app = StageTest.Create(f =>
        {
            using var group = f.Region("hidden", "Private", f.Bounds, state: SemanticState.Sensitive);
            f.Field("raw", f.Bounds.Row(0, 4), field, "Private text");
            f.Announce("echo", f.Bounds.Row(5), field.Text);
        }).WithValues();
        var recorder = new Replay { RedactText = false };
        app.Stage.Observer = recorder;
        app.Paste("hidden words");
        Assert.Null(app.Tree.Find("raw")!.Value);
        Assert.DoesNotContain("hidden words", app.Tree.Outline(true));
        Assert.Equal("redacted", recorder.Steps[^1].Events.Single().Kind);
    }

    [Fact]
    public void TreeBranchesNestOnlyWhenVisible()
    {
        var view = new TreeView("routes", new TreeNode("Coast", new TreeNode("Harbor")));
        var app = StageTest.Create(f => f.Render(view));
        var branch = app.GetByRole(Role.TreeItem, "Coast");
        branch.Click();
        branch.ExpectState(SemanticState.Expanded);
        branch.GetByRole(Role.TreeItem, "Harbor").ExpectVisible();
        branch.Click();
        app.GetByRole(Role.TreeItem, "Harbor").ExpectHidden();
    }
    [Fact]
    public void FailureArtifactsAreExplicitAndSuppressedForProtectedForms()
    {
        var directory = Directory.CreateTempSubdirectory("masrah-artifacts-");
        try
        {
            var app = StageTest.Create(f => f.Announce("ready", f.Bounds, "Waiting")).CaptureFailures(directory.FullName);
            app.Timeout = TimeSpan.Zero;
            Assert.Throws<InvalidOperationException>(() => app.GetByLabel("Done").ExpectVisible());
            Assert.Equal(2, directory.GetFiles().Length);
            var protectedForm = Form.Create("Login").Password("secret", "Passcode");
            var second = StageTest.Create(f => f.Center(protectedForm)).CaptureFailures(directory.FullName);
            second.Timeout = TimeSpan.Zero;
            Assert.Throws<InvalidOperationException>(() => second.GetByLabel("Done").ExpectVisible());
            Assert.Equal(2, directory.GetFiles().Length);
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void ReviewDeskSupportsRealScopedWorkflowWithoutScreenCoordinates()
    {
        var app = StageTest.Create<Examples.Patchwork>().WithSize(120, 40);
        var history = app.GetByRole(Role.List, "Commit history");
        var revision = history.GetByRole(Role.ListItem, "feat: stream waveform previews");
        var reviewed = revision.GetByRole(Role.Checkbox, "Reviewed");
        reviewed.Check(); reviewed.Check();
        Assert.Equal(1, Assert.IsType<Examples.Patchwork>(app.Stage.CurrentScene).ReviewCount);
        var files = app.GetByRole(Role.Table, "Changed files");
        files.GetByRole(Role.Row, "tests/WaveformTests.cs").Select();
        app.ExpectVisible("AcceptsAnEmptyBuffer");
        app.WithSize(110, 35);
        reviewed.Uncheck();
        app.Tree.Validate();
    }

    [Fact]
    public void SelectorsFollowReflowRespectModalAndNeverLeakPasswords()
    {
        var input = TextInput.Create("name").Label("Customer name");
        var secret = TextInput.Password("private").Label("Password");
        var confirm = new Dialog("confirm", "Submit order", "Proceed?");
        var approved = false;
        confirm.Closed += ok => approved = ok;
        var app = StageTest.Create(f =>
        {
            using (var region = f.Region("order", "Order", f.Bounds, Role.Form))
            {
                f.Widget(input, f.Bounds.Row(0, 4));
                f.Widget(secret, f.Bounds.Row(4, 4));
                if (f.Button("save", f.Bounds.Row(9, 3).Center(24, 3), "Save", input.Value.Length > 0)) confirm.Open();
            }
            f.Center(confirm);
        }).WithValues();
        var order = app.GetByRole(Role.Form, "Order");
        var save = order.GetByRole(Role.Button, "Save");
        save.ExpectState(SemanticState.Disabled);
        app.GetByLabel("Customer name").Fill("Mira");
        app.GetByLabel("Password").Fill("private-entry");
        app.GetById("name").ExpectText("Mira");
        Assert.DoesNotContain("private-entry", app.Tree.Outline(true));
        app.WithSize(72, 24);
        save.Click();
        save.ExpectHidden();
        app.GetByRole(Role.Dialog, "Submit order").GetByRole(Role.Button, "OK").Click();
        Assert.True(approved);
        save.ExpectEnabled();
    }
    [Fact]
    public void SemanticRowsUseOnlyVisibleDataAndIdempotentActions()
    {
        var reads = 0;
        var table = new Table("table", 100000, [new("Code", 10), new("Name", Track.Fill())], (r, c) => { reads++; return c == 0 ? $"R{r}" : "name"; });
        var tabs = Tabs.Create("tabs").Options("Home", "Journal");
        var flag = Checkbox.Create("flag").Label("Updates");
        var select = Select.Create("theme").Options("Dark", "Light");
        var app = StageTest.Create(f => { f.Widget(table, f.Bounds.Row(0, 6)); f.Widget(tabs, f.Bounds.Row(6)); f.Widget(flag, f.Bounds.Row(7)); f.Widget(select, f.Bounds.Row(8, 2)); });
        app.GetByRole(Role.Row).ExpectCount(5);
        Assert.Equal(10, reads);
        app.GetByRole(Role.Table).GetByRole(Role.Row, "R3").Select();
        Assert.Equal(3, table.SelectedIndex);
        Assert.Throws<InvalidOperationException>(() => app.GetByRole(Role.Cell, "name").Click());
        app.GetByRole(Role.Row).Nth(-1).GetByRole(Role.Cell, "name").ExpectVisible();
        app.GetByRole(Role.TabList).Select("Journal");
        Assert.Equal("Journal", tabs.Value);
        app.GetByRole(Role.Checkbox).Check(); app.GetByRole(Role.Checkbox).Check();
        Assert.True(flag.Value);
        app.GetByRole(Role.Checkbox).Uncheck(); Assert.False(flag.Value);
        app.GetById("theme").Select("Light"); Assert.Equal("Light", select.Value);
        app.Tree.Validate();
    }
    [Fact]
    public async Task AssertionsDriveVirtualTimeAndWaitForExternalMessages()
    {
        var ready = false;
        var app = StageTest.Create(f =>
        {
            if (f.Seconds >= .1) f.Semantics?.Add("counter", Role.Status, "Ready", f.Bounds.Row(0));
            if (f.Messages.Count > 0) ready = true;
            if (ready) f.Widget(Text.Create("Done").Bold(), f.Bounds.Row(2).SplitLeft(4).Left);
        });
        app.GetByRole(Role.Status, "Ready").ExpectVisible();
        Assert.True(app.Elapsed.TotalMilliseconds >= 100);
        app.Stage.Post("result");
        await app.GetByText("Done").WaitForAsync();
        app.GetByText("Done").ExpectStyle(CellStyle.Bold);
    }
}
