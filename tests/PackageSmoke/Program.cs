using Masrah;
using Masrah.Imaging.Stb;
using Masrah.Testing;

var data = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAIAAAB7QOjdAAAAD0lEQVR4nGP4z8DA8J8BAAf/Af8Bf4mnAAAAAElFTkSuQmCC");
var photo = StbImage.TryDecode(data) ?? throw new Exception("PNG decode failed.");
var field = new TextField();
var result = "";
var app = StageTest.Create(f =>
{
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
Console.WriteLine("Package-only consumer passed: PNG -> widget interaction -> native image diff.");
