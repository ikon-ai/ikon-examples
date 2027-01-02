using System.Text.RegularExpressions;

namespace Ikon.App.Demake;

/// <summary>
/// The Demake 64 hardware constants: display geometry, the fixed 64-color master
/// palette, and the pad button layout. The palette is the model number — carts
/// cannot change it, only pick from it.
/// </summary>
public static class Demake64
{
    public const int Width = 384;
    public const int Height = 216;
    public const int TicksPerSecond = 60;
    public const int TileSize = 16;
    public const int MaxPads = 4;

    /// <summary>Save memory per player per cart, in bytes — the SRAM rule.</summary>
    public const int SaveBytes = 256;

    /// <summary>Palette index meaning "no pixel" in sprite sheets.</summary>
    public const byte Transparent = 0xFF;

    /// <summary>Tile id meaning "empty cell" in map layers.</summary>
    public const ushort EmptyTile = 0xFFFF;

    /// <summary>
    /// A map cell with this bit set names a SURFACE and a bank rather than a
    /// tile, and IRIS weaves it at that cell's own world coordinate. Low five
    /// bits are the surface, the next five the bank.
    /// </summary>
    public const ushort ProceduralCell = 0x8000;

    /// <summary>Material programs a cart holds at once — 32 × 64 bytes is 2 KB.</summary>
    public const int MaxSurfaces = 32;

    /// <summary>
    /// Characters used in sprite text art, one per palette index (base64-style order).
    /// '.' is transparent.
    /// </summary>
    public const string ArtCharset = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz+/";

    /// <summary>
    /// Master palette v0.2 — row-major 8×8: neutrals, earth, then hue ramps.
    /// The darkest color on the console is a blue-slate, never black (the daylight rule).
    /// The silicon holds the same table; indices are the only color language on the wire.
    ///
    /// Each family sits in the lightness band where ITS hue can hold the most
    /// color rather than in one band shared by all eight. sRGB carries the most
    /// chroma for yellow-green around L* 0.93 and for red around 0.65, so a
    /// single band either bleaches the reds or turns the yellows to mud — a dark
    /// yellow is not a dark yellow, it is a brown. v0.1 put twenty-eight of the
    /// sixty-four above L* 0.78, where the gamut has almost no color left to
    /// give, which is why the console read chalky.
    /// </summary>
    public static readonly string[] PaletteHex =
    [
        "#FFFFFF", "#EAADED", "#9BABB2", "#966C6C", "#694F62", "#625565", "#3E3546", "#2E222F",
        "#ED8099", "#E6904E", "#A24B6F", "#753C54", "#4C3E24", "#9E4539", "#CD683D", "#F57D4A",
        "#F68181", "#EA4F36", "#E83B3B", "#AE2334", "#7A3045", "#6E2727", "#F04F78", "#C32454",
        "#FDCBB0", "#FBB954", "#FB6B1D", "#B33831", "#676633", "#F79617", "#F9C22B", "#FCA790",
        "#FBFF86", "#CDDF6C", "#AB947A", "#92A984", "#A2A947", "#165A4C", "#91DB69", "#D5E04B",
        "#C7DCD0", "#B2BA90", "#0EAF9B", "#1EBC73", "#239063", "#547E64", "#30E1B9", "#8FF8E2",
        "#8FD3FF", "#374E4A", "#0B8A8F", "#0B5E65", "#313638", "#323353", "#4D65B4", "#4D9BE6",
        "#7F708A", "#A884F3", "#6B3E75", "#484A77", "#45293F", "#831C5D", "#905EA9", "#CF657F",
        // 64..127: the SHADOW half — chosen, not derived. Each entry is its
        // partner's colour in shade: darker by a real step, chroma held, hue
        // cooled along the shorter arc. The old half-brite bit (| 0x40) lands
        // exactly here, so every legacy index keeps meaning what it meant —
        // only the mechanical rgb>>1, which made muddy olives, is gone.
        "#A8A8A8", "#9C6AA9", "#5F6E78", "#653F48", "#432D42", "#3D3243", "#241C2E", "#1A0F1D",
        "#A34570", "#A94B32", "#6D2251", "#4D1C3B", "#361F0D", "#6F192B", "#942E2D", "#B23939",
        "#AD435F", "#A70034", "#9E003C", "#720030", "#520F32", "#4B051D", "#A7075F", "#7F0045",
        "#B27D73", "#BF6627", "#B81E25", "#7D002B", "#513803", "#BB4804", "#BE6D05", "#B26163",
        "#71B65E", "#4D9F51", "#78594A", "#48725A", "#3B7833", "#003636", "#039663", "#47A23D",
        "#78928D", "#607E5F", "#056F72", "#067766", "#035A50", "#185348", "#0A918D", "#2DA6A8",
        "#5288B7", "#163031", "#005664", "#013845", "#1A1E21", "#1C1A39", "#2D3984", "#255FA9",
        "#51445E", "#6E4BB2", "#451E54", "#2A2954", "#2A122A", "#540045", "#5E337A", "#8E325E"
    ];

    /// <summary>
    /// Colors the chip can put on screen: the sixty-four above, and each of them
    /// again at half brightness.
    /// </summary>
    public const int MasterColors = 128;

    /// <summary>
    /// The bit that means "this color, at half brightness" — the shadow-partner
    /// offset: index | 0x40 is that colour in shade. One flat table of 128;
    /// nothing is derived at runtime.
    /// </summary>
    public const byte HalfBrite = 0x40;

    /// <summary>
    /// The same instruction in a TILE PIXEL rather than a color: bit four asks
    /// for that slot's color halved. A sheet already spends a whole byte on a
    /// four-bit slot, so this costs nothing — and it means fifteen slots carry
    /// fifteen colors AND their fifteen shadows, without a second bank.
    /// </summary>
    public const byte PixelHalfBrite = 0x10;

    /// <summary>
    /// The same color with its brightness halved — the extra-half-brite half of
    /// the palette, and the reason there are 128 colors without anyone having
    /// authored 128. Every color gets a shadow in its own hue for free, which is
    /// what tile art actually wants and what a hand-picked second sixty-four
    /// would spend its entries failing to provide.
    /// </summary>
    public static byte Half(byte color) => (byte)(color | HalfBrite);

    public static byte ArtIndex(char c)
    {
        var index = ArtCharset.IndexOf(c);

        if (index < 0)
        {
            throw new ArgumentException($"'{c}' is not a Demake 64 art charset character");
        }

        return (byte)index;
    }
}

/// <summary>Named palette indices for the colors carts reach for most.</summary>
public static class Ink
{
    /// <summary>
    /// The master colour nearest a true colour, as a palette index.
    ///
    /// Every name below is anchored to the colour it MEANS rather than to an
    /// index, because an index is a promise the palette can break. It broke
    /// one: after the master palette was replaced, `Paper` was #EAADED — light
    /// pink — and it is what every cart draws its text with. `Sand` was pink,
    /// `Tan` magenta, `Lime` tan, `Sky` a dark green-grey. Nothing failed,
    /// because a wrong colour still draws.
    /// </summary>
    public static byte Of(string hex) => Of(hex, Demake64.PaletteHex.Length);

    /// <summary>The nearest colour within the first <paramref name="limit"/> palette entries.</summary>
    public static byte Of(string hex, int limit)
    {
        var want = Oklab(hex);
        var best = (byte)0;
        var closest = double.MaxValue;

        for (var i = 0; i < limit && i < Demake64.PaletteHex.Length; i++)
        {
            var at = Oklab(Demake64.PaletteHex[i]);
            var d = (at.L - want.L) * (at.L - want.L)
                + (at.A - want.A) * (at.A - want.A)
                + (at.B - want.B) * (at.B - want.B);

            if (d < closest)
            {
                closest = d;
                best = (byte)i;
            }
        }

        return best;
    }

    /// <summary>
    /// The art-charset character for a true colour — what a ramp is written
    /// in. The charset spells only the palette's first 64 entries, so the
    /// search must not wander into the upper half it cannot write.
    /// </summary>
    public static char Char(string hex) => Demake64.ArtCharset[Of(hex, Demake64.ArtCharset.Length)];

    /// <summary>
    /// A shading ramp around a colour: <paramref name="steps"/> characters,
    /// darkest first, climbing evenly in lightness and staying near one hue.
    ///
    /// Write ramps with this, never by remembering indices. This palette is
    /// ordered by hue FAMILY, so a run of adjacent indices is not a run of
    /// adjacent lightnesses — "76543" reads as a grey ramp and is a purple
    /// turning rose, and one hand-written wood ramp ran olive, wine, pink.
    ///
    /// Shadows cool and highlights warm by a few degrees, which is the oldest
    /// rule in the medium: a ramp holding one hue from dark to light reads as
    /// a machine tinting a grey.
    /// </summary>
    public static string Ramp(string hex, int steps, double dark = 0.0, double light = 1.0)
    {
        var seed = Oklab(hex);
        var hue = Math.Atan2(seed.B, seed.A) * 180 / Math.PI;
        var chroma = Math.Sqrt(seed.A * seed.A + seed.B * seed.B);
        // Reach further down than up: a ramp needs more room to shade than to
        // highlight, and hues converge on white at the top.
        var lo = dark > 0 ? dark : Math.Max(0.24, seed.L - 0.30);
        var hi = light < 1 ? light : Math.Min(0.95, seed.L + 0.20);
        var taken = new List<int>();

        for (var step = 0; step < steps; step++)
        {
            var t = steps == 1 ? 0.5 : (double)step / (steps - 1);
            var wantL = lo + (hi - lo) * t;
            // Shadows cool toward violet, highlights warm toward yellow, each
            // along the SHORTER arc. Written as `hue + 25 * (t - 0.5)` the turn
            // always increases, so a green warmed into cyan — the drift ran the
            // wrong way for every hue above yellow.
            var aim = t < 0.5
                ? Toward(hue, 300, 0.24 * (1 - t * 2))
                : Toward(hue, 85, 0.18 * (t - 0.5) * 2);
            var best = -1;
            var score = double.MaxValue;

            // A ramp is written in the art charset, which spells only the
            // palette's first 64 entries — an index past it has no glyph.
            for (var i = 0; i < Demake64.ArtCharset.Length && i < Demake64.PaletteHex.Length; i++)
            {
                if (taken.Contains(i))
                {
                    continue;
                }

                var at = Oklab(Demake64.PaletteHex[i]);
                var c = Math.Sqrt(at.A * at.A + at.B * at.B);

                // A neutral seed must stay neutral, and a saturated one must
                // not fade to grey halfway down.
                // A neutral seed must stay neutral; a saturated one must not
                // fade to grey halfway down; and a MUTED one must not pick a
                // vivid entry, which is how a sand ramp began on a fire red.
                if (chroma < 0.05 ? c > 0.075 : c < chroma * 0.35 || c > chroma * 1.6 + 0.02)
                {
                    continue;
                }

                var turn = Math.Abs(((Math.Atan2(at.B, at.A) * 180 / Math.PI - aim + 180) % 360 + 360) % 360 - 180);

                if (chroma >= 0.05 && turn > 42)
                {
                    continue;
                }

                // Lightness is the ramp, but hue has to be able to outvote it.
                // Weighted as a tiebreak the search bought a good lightness
                // step with a forty-degree turn, and a wood ramp went through
                // wine on its way down.
                var d = Math.Abs(at.L - wantL) * 3 + turn / 90;

                if (d < score)
                {
                    score = d;
                    best = i;
                }
            }

            if (best >= 0)
            {
                taken.Add(best);
            }
        }

        taken.Sort((a, b) => Oklab(Demake64.PaletteHex[a]).L.CompareTo(Oklab(Demake64.PaletteHex[b]).L));
        return string.Concat(taken.Select(i => Demake64.ArtCharset[i]));
    }

    private static double Toward(double from, double to, double amount)
    {
        var delta = ((to - from + 180) % 360 + 360) % 360 - 180;
        return from + delta * amount;
    }

    private static (double L, double A, double B) Oklab(string hex)
    {
        var at = hex[0] == '#' ? 1 : 0;
        var r = Linear(Convert.ToInt32(hex.Substring(at, 2), 16));
        var g = Linear(Convert.ToInt32(hex.Substring(at + 2, 2), 16));
        var b = Linear(Convert.ToInt32(hex.Substring(at + 4, 2), 16));
        var l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
        var m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
        var s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);

        return (0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
                1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
                0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s);
    }

    private static double Linear(int channel)
    {
        var c = channel / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    public static readonly byte White = Of("#FFFFFF");
    public static readonly byte Paper = Of("#EDE8DC");
    public static readonly byte Silver = Of("#B8BEC4");
    public static readonly byte Grey = Of("#7A7A80");
    public static readonly byte Slate = Of("#45454F");
    public static readonly byte Night = Of("#2E222F");
    public static readonly byte Sand = Of("#E3C08A");
    public static readonly byte Tan = Of("#B08A5E");
    public static readonly byte Brown = Of("#6B4A2A");
    public static readonly byte Rose = Of("#E88FA0");
    public static readonly byte Coral = Of("#F0765A");
    public static readonly byte Red = Of("#D62828");
    public static readonly byte DeepRed = Of("#8E1B1B");
    public static readonly byte Pink = Of("#F07AA8");
    public static readonly byte Magenta = Of("#C0247A");
    public static readonly byte Gold = Of("#E0A320");
    public static readonly byte Amber = Of("#F0930F");
    public static readonly byte Sun = Of("#FBD84A");
    public static readonly byte Cream = Of("#FBE3C0");
    public static readonly byte Lime = Of("#A8D848");
    public static readonly byte Green = Of("#3FA85E");
    public static readonly byte Forest = Of("#1E6B48");
    public static readonly byte Mint = Of("#8FE8C8");
    public static readonly byte Teal = Of("#14868F");
    public static readonly byte Sky = Of("#6FB8E8");
    public static readonly byte Ice = Of("#C8E8FF");
    public static readonly byte Sea = Of("#1F5F86");
    public static readonly byte Blue = Of("#3A5BC8");
    public static readonly byte Lavender = Of("#A88AE8");
    public static readonly byte Purple = Of("#7A3F96");
}

/// <summary>A FORM's shape.</summary>
public enum FormShape
{
    Disc = 0,
    Box = 1,
    Capsule = 2,
}

/// <summary>How a FORM meets a layer's coverage.</summary>
public enum FormOp
{
    /// <summary>Carve it out: craters, doorways, bites.</summary>
    Subtract = 0,

    /// <summary>Keep only inside it: light wells, reveals, iris wipes.</summary>
    Intersect = 1,

    /// <summary>Add it: floods, growths, platforms.</summary>
    Union = 2,
}

/// <summary>
/// How a sprite or a layer combines with what is already on screen.
///
/// The raster composites in full colour and meets the palette once, at the
/// glass — so a blend reaches shades nobody authored while every pixel on
/// screen is still one of the console's own.
/// </summary>
public enum Blend
{
    /// <summary>Replaces what is under it.</summary>
    Opaque = 0,

    /// <summary>Light adds. Explosions, lasers, glow — anything that emits.</summary>
    Add = 1,

    /// <summary>Half of each: glass, water, ghosts.</summary>
    Mix = 2,

    /// <summary>Darkens what is under it. Shadow, smoke, depth.</summary>
    Sub = 3,

    /// <summary>
    /// Each channel scales the one under it: a true tint. Layers only — the
    /// sprite wire carries two bits of blend.
    /// </summary>
    Multiply = 4,

    /// <summary>Multiply's dual: brightens the way Multiply darkens. Layers only.</summary>
    Screen = 5
}

[Flags]
public enum Pad : uint
{
    None = 0,
    Up = 1 << 0,
    Down = 1 << 1,
    Left = 1 << 2,
    Right = 1 << 3,
    A = 1 << 4,
    B = 1 << 5,
    Start = 1 << 6
}
