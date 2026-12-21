using System.Numerics;
using static System.MathF;

namespace Masrah.Examples;

// A tile follows the active sample density, independently of cell hit testing. Paint
// its material, optics and beam halos once per circuit change. Only the packets,
// moving mirror and short bursts of light need to be animated on subsequent frames.
internal sealed class BenchArt
{
    private readonly PixelSurface image;
    private readonly Vector3[] plate;
    private readonly int dx, dy;
    private readonly float unit;
    private RelayBoard? cached;
    private int orientation;

    private static readonly Vector3[] Light =
    [
        Vector3.Zero, new(1,.055f,.19f), new(.04f,1,.42f), new(1,.83f,.08f),
        new(.085f,.48f,1), new(1,.07f,.85f), new(0,1,1), new(1,1,.96f)
    ];

    public static Rgb Ink(int spectrum) => Rgb.FromVector(Light[spectrum] + new Vector3(.16f));

    private BenchArt(int columns, int rows, int dx, int dy)
    {
        image = new PixelSurface(columns, rows);
        plate = new Vector3[image.Pixels.Length];
        this.dx = dx;
        this.dy = dy;
        unit = Min(dx, dy);
    }

    public static void Draw(ref BenchArt? art, ArtworkLayer layer, int tileWidth, int tileHeight,
        RelayBoard board, float time, int turned, float elapsed)
    {
        int dx = tileWidth * layer.Samples.Width, dy = tileHeight * layer.Samples.Height;
        if (art == null || art.dx != dx || art.dy != dy) art = new(layer.Columns, layer.Rows, dx, dy);
        art.Paint(board, time, turned, elapsed);
        layer.Present(art.image);
    }

    private void Paint(RelayBoard board, float time, int turned, float elapsed)
    {
        if (board != cached || orientation != board.Orientation)
        {
            for (var i = 0; i < RelayBoard.Rows * RelayBoard.Columns; i++) PaintTile(board, i, 0);
            image.Pixels.CopyTo(plate, 0);
            cached = board;
            orientation = board.Orientation;
        }
        else plate.CopyTo(image.Pixels, 0);
        if (turned >= 0 && elapsed is >= 0 and < .16f)
        {
            var left = 1 - elapsed / .16f;
            PaintTile(board, turned, PI * .5f * left * left);
        }
        if (!board.Solved) Packets(board, time);
        if (elapsed is >= 0 and < 1.35f)
        {
            if (turned >= 0) Sparks(turned, new(1, .67f, .17f), elapsed * 3, 1.1f);
            if (board.Solved)
                foreach (var sink in board.Targets)
                    Sparks(sink, Light[board.Target(sink)], elapsed / 1.35f, 3.6f);
        }
    }

    private void PaintTile(RelayBoard board, int index, float rotation)
    {
        var left = index % RelayBoard.Columns * dx;
        var top = index / RelayBoard.Columns * dy;
        var type = board.Tile(index);
        var emitter = type is 'R' or 'G' or 'B';
        var receiver = char.IsAsciiLetterLower(type);
        var splitter = type is 'S' or 'Z';
        var channel = emitter ? board.Beam(index, 0) : receiver ? board.Target(index) : 0;
        var online = receiver && board.Received(index) == channel;
        var angle = (type is '/' or 'S' ? -PI / 4 : PI / 4) + rotation;
        var (sine, cosine) = SinCos(angle);
        Span<Vector3> arms = stackalloc Vector3[4];
        for (var d = 0; d < 4; d++) arms[d] = Light[board.Arm(index, d)];

        for (var j = 0; j < dy; j++)
        {
            var row = image.Row(top + j);
            var y = (2 * j + 1f) / dy - 1;
            for (var i = 0; i < dx; i++)
            {
                var x = (2 * i + 1f) / dx - 1;
                var ax = Abs(x);
                var ay = Abs(y);
                var radius = Sqrt(x * x + y * y);
                var tile = Max(Max(ax, ay), .57f * (ax + ay));
                var color = tile > .92f ? new Vector3(.026f, .044f, .10f)
                    : new Vector3(.055f, .096f, .18f) * (1.12f - y * .14f);
                if (ax + ay < .16f) color += new Vector3(.08f, .12f, .17f);
                if (ax + ay > 1.8f) color = new(.13f, .23f, .33f);

                color += Stripe(arms[x < 0 ? 2 : 0], ay, ax, dy);
                color += Stripe(arms[y < 0 ? 3 : 1], ax, ay, dx);
                if (type == '#')
                {
                    if (tile < .78f) color = tile > .64f ? new(.20f, .28f, .42f) : new(.095f, .14f, .23f);
                    if (tile < .5f && ((i + j) % 6) < 3) color *= .5f;
                }
                else if (emitter || receiver)
                {
                    var light = Light[channel];
                    var dist = emitter ? Max(Max(ax, ay), (ax + ay) * .62f) : radius;
                    var power = online || emitter ? 1f : .45f;
                    color += light * (.36f * power * Exp(-7 * Abs(dist - .78f)));
                    if (dist < .82f) color = light * (dist > .62f ? power : .08f);
                    if (dist < .48f && (online || emitter)) color = light * (.85f - y * .35f);
                    if (online && dist is > .64f and < .74f) color += new Vector3(.54f);
                    if (emitter && x > .55f && ay < .32f) color = light + new Vector3(.55f);
                }
                else if (type == '+')
                {
                    var prism = ax + ay;
                    if (prism < .9f)
                    {
                        var facet = y < -ax ? Light[1] : x < 0 ? Light[4] : Light[2];
                        color = prism > .74f ? Vector3.One : facet * (.8f - .36f * y);
                        if (prism < .43f) color = new(.04f, .08f, .14f);
                    }
                }
                else if (splitter || type is '/' or '\\')
                {
                    // A silver mirror is a single bevel, a splitter has two
                    // independently readable parallel plates and a purple mount.
                    var edge = splitter ? new Vector3(.85f, .4f, 1) : new Vector3(.38f, .84f, 1);
                    if (radius is > .74f and < .85f) color += edge * .28f;
                    var u = x * cosine + y * sine;
                    var v = -x * sine + y * cosine;
                    if (splitter) v = Abs(v) - .19f;
                    var gap = Abs(v);
                    if (Abs(u) < .82f && gap < (splitter ? .12f : .20f))
                        color = gap < .065f ? new(1, 1, 1) : edge * (v < 0 ? 1.10f : .72f);
                    if (Abs(u) is > .78f and < .93f && ay < .9f && gap < .23f) color = edge * .57f;
                }
                row[left + i] = color;
            }
        }
    }

    private static Vector3 Stripe(Vector3 channel, float distance, float along, int samples)
    {
        if (channel == Vector3.Zero || distance > along + .06f) return default;
        var core = Max(.084f, 1.08f / samples);
        if (distance < core) return channel + new Vector3(.36f);
        return channel * (.84f * Exp(-5.6f * (distance - core)));
    }

    private Vector2 Center(int i) => new((i % RelayBoard.Columns + .5f) * dx, (i / RelayBoard.Columns + .5f) * dy);

    private void Packets(RelayBoard board, float time)
    {
        for (var i = 0; i < RelayBoard.Rows * RelayBoard.Columns; i++)
            for (var d = 0; d < 4; d++)
            {
                var ray = board.Beam(i, d);
                if (ray == 0) continue;
                var t = (time * 4 + 300 - board.Distance(i, d)) % 3;
                if (t > 1) continue;
                var offset = d switch { 0 => new Vector2(dx, 0), 1 => new(0, dy), 2 => new(-dx, 0), _ => new(0, -dy) };
                var center = Center(i) + offset * t;
                image.Glow(center.X, center.Y, Light[ray], unit * .21f, .73f);
                image.Glow(center.X, center.Y, Vector3.One, unit * .088f, 1.15f);
            }
    }

    private void Sparks(int position, Vector3 color, float t, float range)
    {
        if (t >= 1) return;
        var start = Center(position);
        for (var j = 0; j < 32; j++)
        {
            var (s, c) = SinCos(j * 2.4f + position);
            var at = start + new Vector2(c, s) * (unit * range * (1 - (1 - t) * (1 - t)) * (.54f + j * 17 % 25 * .021f));
            image.Glow(at.X, at.Y, color, Max(.8f, unit * .053f), 1.55f * (1 - t));
        }
    }
}
