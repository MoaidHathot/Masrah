using System.Reflection;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using Masrah;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

// An independent, disposable WASM worker. Nothing here runs on the site server.
[System.Runtime.Versioning.SupportedOSPlatform("browser")]
public static partial class CodeLab
{
    public static void Main() { }

    private static readonly Lazy<MetadataReference[]> References = new(() =>
    {
        var assembly = typeof(CodeLab).Assembly;
        return assembly.GetManifestResourceNames().Where(n => n.StartsWith("Lab.", StringComparison.Ordinal)).Select(name =>
        {
            using var file = assembly.GetManifestResourceStream(name)!;
            return MetadataReference.CreateFromStream(file);
        }).ToArray();
    });

    [JSExport]
    public static string Render(string source, int columns, int rows, int value, int themeIndex)
    {
        if (source.Length > 16000) throw new ArgumentException("Limit the drawing to 16,000 characters.");
        var text = """
            using System;
            using System.Linq;
            using System.Collections.Generic;
            using System.Numerics;
            using Masrah;
            using Masrah.Charts;
            public static class Drawing {
                public static void Paint(Frame f, int value) {
                    var c = f.Canvas;
                    var theme = f.Theme;
                    var body = c.Bounds.Inset(2, 1);
                    c.Clear(theme.Background);
                    c.Box(c.Bounds, theme.Primary);
            #line 1 "Drawing.cs"
            """ + "\n" + source + "\n} }";
        var compilation = CSharpCompilation.Create("Drawing", [CSharpSyntaxTree.ParseText(text)], References.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, concurrentBuild: false));
        using var image = new MemoryStream();
        var result = compilation.Emit(image);
        if (!result.Success)
            return JsonSerializer.Serialize(new { error = string.Join('\n', result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)) });
        var paint = Assembly.Load(image.ToArray()).GetType("Drawing")!.GetMethod("Paint")!.CreateDelegate<Action<Frame,int>>();
        var stage = Stage.Create().WithTheme(Theme.All[themeIndex]).Draw(f => paint(f, value));
        var canvas = stage.RenderAt(columns, rows, TimeSpan.Zero, snapshot:true);
        return JsonSerializer.Serialize(new { cells = canvas.Cells.Select(cell => new[] {
            cell.IsContinuation ? "" : cell.Cluster ?? cell.Glyph.ToString(),
            $"#{cell.Foreground.R:X2}{cell.Foreground.G:X2}{cell.Foreground.B:X2}",
            $"#{cell.Background.R:X2}{cell.Background.G:X2}{cell.Background.B:X2}" }) });
    }
}
