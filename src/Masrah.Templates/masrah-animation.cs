using Masrah;

return await Starter.Run(args, f =>
{
    f.Shader(f.Bounds, px => Rgb.Lerp(Rgb.Cyan, Rgb.Purple, .5 + .5 * Math.Sin(px.UV.X * 9 + px.Time * 2)));
    f.Text(f.Bounds, "MasrahExample  /  X inspect    Esc exit");
});
