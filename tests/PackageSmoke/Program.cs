using Masrah;
using Masrah.Imaging.Stb;
using Masrah.Testing;
using Masrah.Creative;
using Masrah.ThreeD;
using Masrah.Workspaces;
using Masrah.Export;
using Masrah.Globalization;
using Masrah.Charts;
using Masrah.Reactive;

// Each pair must come from the same new assembly, without retired package references.
if (typeof(Masrah.Documents.DiffView).Assembly != typeof(Masrah.Markdown.MarkdownReader).Assembly ||
    typeof(Masrah.Automation.AutomationSession).Assembly != typeof(StageTest).Assembly ||
    typeof(Masrah.Clipboard.ClipboardContent).Assembly != typeof(Masrah.Hosting.HeadlessDriver).Assembly ||
    typeof(Masrah.Elm.Application).Assembly != typeof(Masrah.Reactive.State).Assembly ||
    typeof(Masrah.Creative.Director).Assembly != typeof(Masrah.Export.GifWriter).Assembly)
    throw new Exception("Unexpected package split.");
var reader = new Masrah.Markdown.MarkdownReader("manual", "# Manual\n\nA **document**.");
StageTest.Create(f => f.Widget(reader, f.Bounds)).WithSize(60, 10).ExpectVisible("document");
var comparison = new Masrah.Documents.DiffView("compare", "hello", "world");
StageTest.Create(f => f.Widget(comparison, f.Bounds)).WithSize(90, 12).ExpectVisible("world");
var stamp = Masrah.Clipboard.ClipboardContent.FromImage(new RgbImage(1, 1, [30, 40, 50]));
if (new Masrah.Media.SkiaDecoder().Probe(stamp.Png!).Width != 1) throw new Exception("Packaged image codec failed.");

var display = new DisplayOptions(Ascii: true) { AsciiDecorationsOnly = true, AutomaticImages = ImageProtocols.Sixel };
var unicode = Stage.Create().WithDisplay(display).Draw(f =>
{
    var line = Bidi.Layout("180°C 界");
    line.Window(20, line.Length, false).Draw(f.Canvas, 0, 0, Rgb.White);
}).RenderAt(20, 1, TimeSpan.Zero);
if (!unicode.ToPlainText().Contains("180°C 界")) throw new Exception("ASCII decoration lost Unicode content.");
var badge = new AnsiText(ColorMode.Ansi16).Style(" READY ", Rgb.White, CellStyle.Bold, Rgb.Black);
if (!badge.Contains("\x1b[97m\x1b[40m", StringComparison.Ordinal)) throw new Exception("Wrong scrollback palette.");
if (RgbImage.FromSurface(new PixelSurface(4, 3)).Height != 12) throw new Exception("Lost surface resolution.");

var data = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAIAAAB7QOjdAAAAD0lEQVR4nGP4z8DA8J8BAAf/Af8Bf4mnAAAAAElFTkSuQmCC");
var photo = StbImage.TryDecode(data) ?? throw new Exception("PNG decode failed.");
var field = new TextField();
var result = "";
var app = StageTest.Create(f =>
{
#if CHECK_ANALYZER
    f.Button("go", f.Bounds, "Intentional duplicate");
#endif
    f.Field("name", new Rect(3, 1, 30, 4), field, "NAME");
    if (f.Button("go", new Rect(3, 6, 30, 3), "SUBMIT")) result = $"Hello {field.Text}";
    f.Text(f.Bounds.Row(11), result);
    f.Image(new Rect(40, 1, 10, 4), photo);
});
app.NativeImages = true;
app.Fill("name", "Ada");
app.Click("go");
app.ExpectVisible("Hello Ada");
app.Render();
if (app.Canvas.Images.Count != 1 || app.Stats.ImagesSent != 0) throw new Exception("Unstable image.");
var form = Form.Create("Screening").Text("url", "Video", required: true)
    .Select("mode", "Mode", ["Matinee", "Evening"]).Confirm("captions", "Captions").SubmitButton("Watch");
var test = StageTest.Create(f => f.Center(form));
test.Enter();
test.ExpectVisible("Video is required");
test.Fill("url", "https://example.org/video");
test.Tab();
test.Enter();
test.Key(ConsoleKey.DownArrow);
test.Enter();
test.Click("captions");
test.Click("submit");
if (form.Result?.Text("mode") != "Evening" || !form.Result.Flag("captions")) throw new Exception("Incorrect form submission.");
Console.WriteLine("Package-only consumer passed: PNG, native image diff, controls and validated form.");
var location = State.Create("Harbor");
using var caption = State.Compute(() => location.Value.ToUpperInvariant());
var map = new GeoMap();
var dashboard = MasrahApp.Create().Title("Map").PageView("coast", "Coast", (f, area) =>
{
    f.Text(area.Row(0), caption.Value);
    map.Draw(f.Canvas, area.Below(1), f.Theme.Background, f.Theme.Primary);
});
var ui = StageTest.Create(dashboard.Build());
ui.ExpectVisible("HARBOR");
Console.WriteLine("Package-only consumer passed: app shell, tracked state and embedded coastlines.");
var surface = new PixelSurface(32, 16);
var world = new World3D().Add(Mesh.Cube());
world.Draw(surface);
if (world.Pick(32, 32) == null) throw new Exception("3D picking failed.");
new EffectStack().Bloom().Apply(surface);
var slider = new Slider("intensity");
var workspace = StageTest.Create(f => f.Widget(slider, f.Bounds.Row(0)));
workspace.Key(ConsoleKey.End);
if (slider.Value != 1 || !workspace.Canvas.Svg().Contains("svg") || Bidi.Visual("مرحبا").Length == 0)
    throw new Exception("Extension integration failed.");
var counter = Masrah.Elm.Application.Create<int,int>(0).Update((m,delta)=>m+delta)
    .View((f,m,_)=>f.Widget(Text.Create($"Value: {m}"),f.Bounds.Row(0)));
var counted = false;
var driver = new Masrah.Hosting.HeadlessDriver([new(TimeSpan.Zero,40,3)],_=>counted=true);
await counter.CreateStage().WithDriver(driver).RunAsync();
if (!counted) throw new Exception("Headless app did not render.");
await using var session = new Masrah.Automation.AutomationSession(Stage.Create().Draw(f=>f.Button("submit", f.Bounds, "Review")));
if (!(await session.TreeAsync()).Contains("Review") || typeof(Masrah.Mcp.MasrahServer).Assembly == null) throw new Exception("Missing automation surface.");
