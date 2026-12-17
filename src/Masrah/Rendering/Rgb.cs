using System.Numerics;

namespace Masrah;

public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static readonly Rgb Black = new(0, 0, 0);
    public static readonly Rgb White = new(255, 255, 255);
    public static readonly Rgb Cyan = Hex(0x5ef0ff);
    public static readonly Rgb Purple = Hex(0xad71ff);
    public int Brightness => R + G + B;
    public static Rgb Hex(int hex) => new((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex);

    public static Rgb Lerp(Rgb a, Rgb b, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return new((byte)(a.R + (b.R - a.R) * amount),
            (byte)(a.G + (b.G - a.G) * amount), (byte)(a.B + (b.B - a.B) * amount));
    }

    public static Rgb FromVector(Vector3 color)
    {
        static byte Channel(float value) => (byte)Math.Clamp((int)MathF.Round(value * 255f), 0, 255);
        return new Rgb(Channel(color.X), Channel(color.Y), Channel(color.Z));
    }

    public Vector3 ToVector() => new(R / 255f, G / 255f, B / 255f);

    public Rgb Scale(double amount) => Lerp(default, this, amount);

    public Rgb Brighten(double amount) => Lerp(this, new Rgb(255, 255, 255), amount);

    public double Luminance => (0.2126 * R + 0.7152 * G + 0.0722 * B) / 255.0;
}
