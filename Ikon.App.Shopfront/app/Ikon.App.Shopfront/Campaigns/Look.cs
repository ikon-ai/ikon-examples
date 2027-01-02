/// <summary>The typefaces a campaign can have. The files, and how each is set, are in frontend-node/src/lib/wall/fonts.css and type.ts.</summary>
public enum Typeface
{
    [Description("Friendly modern sans with character. Everyday things, food, home")] Bricolage,
    [Description("Soft old-style serif. Warm, homely, slow")] Fraunces,
    [Description("Tall narrow capitals. Loud, sporty, street")] Anton,
    [Description("Wide rounded. New, electric, for gadgets")] Unbounded,
    [Description("Thin elegant serif. Quiet, beautiful, grown-up")] Instrument,
    [Description("Brush handwriting. Handmade, market stall")] Brush,
    [Description("Round and bouncy. Playful, for children and sweets")] Baloo,
    [Description("Precise sans with technical details. Tools, design objects")] Space,
}

public enum Setting
{
    [Description("A very large headline stands behind the product")] Loud,
    [Description("A small headline above the product, with much space")] Calm,
    [Description("The headline is beside the product")] Side,
}

public enum Shape { Arch, Circle, Hill, Stripes, Tiles }

/// <summary>Four colours, as #RRGGBB.</summary>
/// <param name="Paper">Behind words.</param>
/// <param name="Ink">Words on paper.</param>
/// <param name="Accent">The strong colour of the banner and the film.</param>
/// <param name="Pop">Shapes and small things.</param>
public sealed record Palette(string Paper, string Ink, string Accent, string Pop)
{
    /// <summary>The least contrast between paper and ink, so that small words can be read.</summary>
    private const double LeastContrast = 7;

    // A shape in almost the same colour as what is behind it can't be seen
    private const double LeastDifference = 1.25;

    /// <summary>Puts colours in order that a model or a photo gave, and makes the ink darker or lighter until it can be read.</summary>
    /// <returns>Null when one of them is no colour.</returns>
    public static Palette? Of(string? paper, string? ink, string? accent, string? pop)
    {
        if (Colour.Read(paper) is not { } p || Colour.Read(ink) is not { } i || Colour.Read(accent) is not { } a || Colour.Read(pop) is not { } o)
        {
            return null;
        }

        var towards = p.Luminance > 0.18 ? new Colour(0, 0, 0) : new Colour(255, 255, 255);

        for (var step = 0; step < 20 && Colour.Contrast(p, i) < LeastContrast; step++)
        {
            i = i.Mix(towards, 0.15);
        }

        for (var step = 0; step < 10 && Colour.Contrast(a, o) < LeastDifference; step++)
        {
            o = o.Mix(a.Luminance > 0.4 ? new Colour(0, 0, 0) : new Colour(255, 255, 255), 0.12);
        }

        return new Palette(p.ToString(), i.ToString(), a.ToString(), o.ToString());
    }

    /// <summary>The first colours of a campaign, from the product itself, until the idea brings its own.</summary>
    public static Palette OfProduct(Colour product)
    {
        var white = new Colour(255, 255, 255);
        var black = new Colour(0, 0, 0);
        return Of(product.Mix(white, 0.86).ToString(), product.Mix(black, 0.8).ToString(), product.Mix(white, 0.35).ToString(), product.Mix(white, 0.62).ToString())!;
    }
}

public readonly record struct Colour(byte R, byte G, byte B)
{
    public double Luminance => 0.2126 * Linear(R) + 0.7152 * Linear(G) + 0.0722 * Linear(B);

    public static double Contrast(Colour a, Colour b) => (Math.Max(a.Luminance, b.Luminance) + 0.05) / (Math.Min(a.Luminance, b.Luminance) + 0.05);

    public static Colour? Read(string? hex) =>
        hex?.Trim().TrimStart('#') is { Length: 6 } six && int.TryParse(six, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb)
            ? new Colour((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)
            : null;

    public Colour Mix(Colour other, double part) => new(Between(R, other.R, part), Between(G, other.G, part), Between(B, other.B, part));

    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";

    private static byte Between(byte from, byte to, double part) => (byte)Math.Round(from + (to - from) * part);

    private static double Linear(byte channel)
    {
        var c = channel / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }
}

/// <summary>How a campaign looks, the same in every piece.</summary>
public sealed record Look(Typeface Typeface, Setting Setting, Shape Shape, Palette Palette);
