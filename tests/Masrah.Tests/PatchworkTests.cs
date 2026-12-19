using System.Diagnostics;
using Masrah.Examples;
using Masrah.Playground;
using Masrah.Testing;

namespace Masrah.Tests;

public class PatchworkTests
{
    [Fact]
    public void BatchedFileChangeAndFindUseTheNewPatch()
    {
        var ui = Open();
        ui.Render();
        ui.Render(new KeyInput(ConsoleKey.D2, '2'), new KeyInput(ConsoleKey.J, 'j'),
            new KeyInput(ConsoleKey.F, Modifiers: ConsoleModifiers.Control));
        ui.ExpectVisible("FIND IN PATCH");
        ui.ExpectVisible("AcceptsAnEmptyBuffer");
        ui.Key(ConsoleKey.Escape);
        ui.ExpectFocused("files");
    }

    private static StageTest Open() => StageTest.Create(new Gallery().Create(Options.Parse(["patchwork"]))).WithSize(120, 40);

    [Fact]
    public void RapidKeysFilterAnnotatePinAndRestoreThePreviousSelection()
    {
        var ui = Open();
        ui.Type("j");
        var review = Assert.IsType<Patchwork>(ui.Stage.CurrentScene);
        var id = review.Current!.Id;
        ui.Type("/silent");
        Assert.Equal(1, review.VisibleCount);
        ui.Key(ConsoleKey.Escape);
        Assert.Equal(id, review.Current!.Id);
        ui.Type("b ");
        ui.Type("aConfirm the resize path.");
        ui.Enter();
        ui.Type("p");
        Assert.Equal(1, review.VisibleCount);
        ui.ExpectVisible("NOTE   Confirm the resize path.");
        Assert.Contains("[x]", review.Report());
        Assert.Contains("Confirm the resize path.", review.Report());
        ui.Type("u");
        Assert.Equal(0, review.VisibleCount);
        ui.Key(ConsoleKey.Backspace);
        Assert.Equal(18, review.VisibleCount);
        ui.ExpectIdle();
    }

    [Fact]
    public void JumpDirectlyToHunksFilesAndLinesWithoutLosingFocusOnResize()
    {
        var ui = Open();
        ui.Type("n");
        var review = Assert.IsType<Patchwork>(ui.Stage.CurrentScene);
        Assert.True(review.TopLine > 0);
        ui.Key(ConsoleKey.N, modifiers: ConsoleModifiers.Shift);
        Assert.Equal(0, review.TopLine);
        ui.Type("ftests");
        ui.Enter();
        ui.ExpectFocused("patch");
        Assert.Equal("tests/WaveformTests.cs", review.CurrentFile!.Path);
        ui.WithSize(64, 20).Render();
        ui.ExpectVisible("AcceptsAnEmptyBuffer");
        ui.Key(ConsoleKey.F, modifiers: ConsoleModifiers.Control);
        ui.Type("Assert.Empty");
        ui.Enter();
        Assert.True(review.TopLine > 0);
        ui.ExpectVisible("Assert.Empty");
        ui.WithSize(120, 40).Click("files", 3);
        ui.ExpectVisible("Binary file");
        ui.Type("?");
        ui.ExpectVisible("KEYBOARD GUIDE");
        ui.Key(ConsoleKey.Escape);
        Assert.False(ui.Stage.QuitRequested);
    }

    [Fact]
    public async Task LocalHistoryHandlesLiteralFilenamesRootCommitsBinaryFilesAndSubdirectories()
    {
        var directory = Directory.CreateTempSubdirectory("masrah-patchwork-");
        try
        {
            var root = directory.FullName;
            void Git(params string[] args)
            {
                var start = new ProcessStartInfo("git") { WorkingDirectory = root, UseShellExecute = false, RedirectStandardError = true };
                foreach (var arg in new[] { "-c", "user.name=Studio Test", "-c", "user.email=test@example.invalid", "-c", "commit.gpgsign=false", "-c", "core.autocrlf=false" }) start.ArgumentList.Add(arg);
                foreach (var arg in args) start.ArgumentList.Add(arg);
                using var proc = Process.Start(start)!;
                var error = proc.StandardError.ReadToEnd();
                proc.WaitForExit();
                Assert.True(proc.ExitCode == 0, error);
            }
            Git("init", "-q");
            Directory.CreateDirectory(Path.Combine(root, "src"));
            const string name = "[test] 演算.cs";
            var path = Path.Combine(root, name);
            await File.WriteAllTextAsync(path, "first\n");
            await File.WriteAllTextAsync(Path.Combine(root, "src", "second.cs"), "other\n");
            await File.WriteAllBytesAsync(Path.Combine(root, "asset.bin"), [0, 0, 255, 1]);
            Git("add", ".");
            Git("commit", "-qm", "Initial project");
            await File.WriteAllTextAsync(path, "second\n");
            Git("commit", "-qam", "Update calculation");
            await File.WriteAllTextAsync(path, "local edits\n");
            var git = new GitRepository(Path.Combine(root, "src"));
            var history = await git.ReadAsync(default);
            Assert.Equal(2, history.Commits.Length);
            var first = await git.FilesAsync(history.Commits[1].Id, default);
            Assert.Equal(3, first.Length);
            Assert.Contains(first, item => item.Binary);
            var ui = StageTest.Create(Stage.Create().AddScene(await Patchwork.OpenAsync(git))).WithSize(120, 40);
            ui.Render();
            ui.ExpectVisible("Update calculation");
            ui.ExpectVisible("second");
            ui.ExpectVisible(name);
            Assert.DoesNotContain("local edits", ui.Text);
            Assert.Equal("local edits\n", await File.ReadAllTextAsync(path));
        }
        finally
        {
            // Git for Windows makes its loose object files read-only.
            if (OperatingSystem.IsWindows())
                foreach (var entry in directory.EnumerateFiles("*", SearchOption.AllDirectories)) entry.IsReadOnly = false;
            directory.Delete(recursive: true);
        }
    }
}
