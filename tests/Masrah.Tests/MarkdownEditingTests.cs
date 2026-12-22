using System.Text;
using Masrah.Markdown;
using Masrah.Playground;
using Masrah.Testing;

namespace Masrah.Tests;

public class MarkdownEditingTests
{
    [Fact]
    public void SourceColorsLeaveVisibleMarkupIntactAndKnowWhenASectionIsInsideAFence()
    {
        var theme = MarkdownThemes.GitHubDark;
        var canvas = new Canvas(60, 10);
        var source = new SourceWindow("# Title\n**bold** [label](target) `hello`\n```csharp\nvar item = 42;\n# Inside\n```\n# Outside");
        source.Paint(canvas, canvas.Bounds, theme, 1);
        string text = canvas.ToPlainText();
        Assert.Contains("**bold** [label](target) `hello`", text);
        Assert.Equal(theme.Accent, canvas[6, 0].Foreground);
        Assert.Equal(theme.Primary, canvas[8, 0].Foreground);
        Assert.True(canvas[6, 1].Style.HasFlag(CellStyle.Bold));
        Assert.True(canvas[15, 1].Style.HasFlag(CellStyle.Underline));
        Assert.Equal(theme.Secondary, canvas[6, 3].Foreground);
        Assert.Equal(theme.Muted, canvas[6, 4].Foreground);
        Assert.Equal(theme.Accent, canvas[6, 6].Foreground);
    }

    [Fact]
    public void WrappedEditorProtectsGraphemesAndLiteralTabsThroughUndo()
    {
        var editor = new MarkdownEditor("a\t👩‍💻中文\nnext");
        var canvas = new Canvas(14, 5);
        editor.Draw(canvas, canvas.Bounds, MarkdownThemes.GitHubDark);
        editor.Handle(new KeyInput(ConsoleKey.RightArrow));
        editor.Handle(new KeyInput(ConsoleKey.RightArrow));
        editor.Handle(new KeyInput(ConsoleKey.Delete));
        Assert.Equal("a\t中文\nnext", editor.Text);
        editor.Handle(new KeyInput(ConsoleKey.Z, 'z', ConsoleModifiers.Control));
        Assert.False(editor.Modified);
        editor.Handle(new KeyInput(ConsoleKey.End));
        editor.Handle(new KeyInput(ConsoleKey.Enter));
        editor.Handle(new PasteInput("# Example\r\n\tcode"));
        Assert.Equal("a\t👩‍💻中文\n# Example\n\tcode\nnext", editor.Text);
    }

    [Fact]
    public void FolioEditsOnlyItsOpenedDocumentAndNavigatesGalleryPictures()
    {
        var ui = StageTest.Create(new Gallery().Create(Options.Parse(["markdown"]))).WithSize(120, 40);
        ui.Render();
        ui.Key(ConsoleKey.V, 'v');
        ui.ExpectVisible("1/8");
        ui.Key(ConsoleKey.N, 'n');
        ui.ExpectVisible("2/8");
        ui.Key(ConsoleKey.Escape);
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(dir.FullName, "sample.md");
            File.WriteAllText(path, "# Article");
            ui = StageTest.Create(new Gallery().Create(Options.Parse(["markdown", "--document", path]))).WithSize(110, 18);
            ui.Render();
            ui.Key(ConsoleKey.I, 'i');
            ui.Key(ConsoleKey.End);
            ui.Type(" **live**");
            ui.ExpectVisible("Article live");
            ui.ExpectVisible("# Article **live**");
            Assert.Equal("# Article", File.ReadAllText(path));
            ui.Key(ConsoleKey.S, 's', ConsoleModifiers.Control);
            Assert.Equal("# Article **live**", File.ReadAllText(path));
            ui.Key(ConsoleKey.Escape);
            ui.ExpectVisible("Article live");
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void EditTargetMustBeInsideTheRootAndStillMatchTheDisplayedVersion()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            string file = Path.Combine(dir.FullName, "document.md");
            File.WriteAllText(file, "current");
            Assert.Throws<IOException>(() => MarkdownFile.Open(file, dir.FullName, "old"));
            Assert.Throws<IOException>(() => MarkdownFile.Open(file, dir.CreateSubdirectory("child").FullName, "current"));
            Assert.Throws<ArgumentException>(() => new MarkdownEditor("unrepresentable\0text"));
            if (!OperatingSystem.IsWindows())
            {
                var link = Path.Combine(dir.FullName, "link.md");
                File.CreateSymbolicLink(link, file);
                Assert.Throws<IOException>(() => MarkdownFile.Open(link, dir.FullName, "current"));
            }
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void SafeSavePreservesBomCrLfAndTabsAndRejectsAStaleRevision()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            string path = Path.Combine(root.FullName, "article.md");
            const string original = "# Title\r\n\tunchanged\r\n";
            var encoding = new UTF8Encoding(true);
            File.WriteAllText(path, original, encoding);
            var file = MarkdownFile.Open(path, root.FullName, original);
            file.Save("# New\n\tunchanged\n");
            Assert.Equal(encoding.GetPreamble().Concat(encoding.GetBytes("# New\r\n\tunchanged\r\n")), File.ReadAllBytes(path));
            File.WriteAllText(path, "external change");
            Assert.Throws<IOException>(() => file.Save("replace"));
            Assert.Equal("external change", File.ReadAllText(path));
            Assert.Single(root.GetFiles());
        }
        finally { root.Delete(true); }
    }
}
