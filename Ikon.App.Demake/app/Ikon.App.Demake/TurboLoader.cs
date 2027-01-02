namespace Ikon.App.Demake;

/// <summary>
/// The boot ROM's turbo loader — the copper stripes that play while a cart
/// comes off the shelf. It is a ROM routine, not a cart, but it holds no
/// privileges: it runs on the console CPU and draws through exactly the same
/// <see cref="Chip"/> surface a cart is given, so every pixel and every blip
/// leaves on the ordinary frame bus under the ordinary hardware limits. There
/// is no client-side loader path and no private opcode — if a cart could not
/// draw this, neither could the ROM.
/// </summary>
internal static class TurboLoader
{
    /// <summary>How long the ritual runs, in 60 Hz ticks.</summary>
    public const int Frames = 100;

    /// <summary>
    /// The tick the cart's Init runs at, hidden inside the ritual. Shared so a
    /// replaying console initialises at exactly the referee's tick — the seed
    /// stream has been consumed identically up to that point or not at all.
    /// </summary>
    public const int InitAtFrame = 8;

    /// <summary>
    /// Few colors, brightly spaced — a block decoding is two or three colors
    /// moving, not a rainbow.
    /// </summary>
    private static readonly byte[] Stripes = [Ink.Coral, Ink.Sun, Ink.Teal, Ink.Lime, Ink.Magenta, Ink.Sky];

    public static void Draw(Chip chip, int frame, string title)
    {
        var progress = Math.Clamp(frame / (double)Frames, 0.0, 1.0);
        var decoded = (int)(Demake64.Height * progress);

        DrawStripes(chip, frame, decoded);
        DrawPanel(chip, frame, title, progress);
        Sing(chip, frame, progress);
    }

    /// <summary>
    /// The stripe field SCROLLS rather than re-rolling its colors each tick.
    /// A full-screen field re-colored at 30-60 Hz is a photosensitivity hazard
    /// and the reason is worth stating: scrolling keeps the tape-motion read
    /// and the copper-bar heritage while holding total screen luminance steady.
    /// </summary>
    private static void DrawStripes(Chip chip, int frame, int decoded)
    {
        var bands = new List<(byte Height, byte Color)>();
        var y = 0;

        while (y < Demake64.Height)
        {
            var height = 2 + (int)(Mix(y, 0) % 3);

            if (y + height > Demake64.Height)
            {
                height = Demake64.Height - y;
            }

            // Above the decode line the data has landed and the stripes rest.
            var color = y < decoded
                ? (byte)(y % 8 < 4 ? Ink.Night : Ink.Slate)
                : Stripes[(int)(Mix(y - frame * 2, 1) % (uint)Stripes.Length)];

            bands.Add(((byte)height, color));
            y += height;
        }

        chip.Copper([.. bands]);
    }

    private static void DrawPanel(Chip chip, int frame, string title, double progress)
    {
        const int panelWidth = 216;
        var left = (Demake64.Width - panelWidth) / 2;
        var top = Demake64.Height / 2 - 27;

        chip.Rect(left, top, panelWidth, 54, Ink.Night);
        chip.Rect(left, top, panelWidth, 54, Ink.Cream, fill: false);
        chip.Rect(left + 2, top + 2, panelWidth - 4, 50, Ink.Slate, fill: false);

        var shown = title.Length > 32 ? title[..32] : title;
        chip.PrintCentered(shown.ToUpperInvariant(), top + 9, Ink.Cream);

        chip.PrintCentered($"LOADING", top + 21, Ink.Sun);

        var barLeft = left + 14;
        var barWidth = panelWidth - 28;
        chip.Rect(barLeft, top + 36, barWidth, 7, Ink.Slate);
        chip.Rect(barLeft, top + 36, (int)(barWidth * progress), 7, Ink.Coral);
        chip.Rect(barLeft, top + 36, barWidth, 7, Ink.Cream, fill: false);
    }

    /// <summary>
    /// The loader carrier: a stepping pulse over tape hiss. Immediate-mode like
    /// all VOX state, so it is re-asserted every tick and dies on its own the
    /// moment the cart takes over.
    /// </summary>
    private static void Sing(Chip chip, int frame, double progress)
    {
        if (progress >= 1.0)
        {
            return;
        }

        var block = frame / 6;
        chip.Pulse(0, 196 + (int)(Mix(block, 2) % 6) * 84, 34, duty: 0);
        chip.Noise(9, pitch: 3);
    }

    /// <summary>Deterministic per-line scatter — carts are pure, and so is the ROM.</summary>
    private static uint Mix(int value, uint salt)
    {
        var hash = (uint)value * 2654435761u + salt * 40503u;
        hash ^= hash >> 15;
        hash *= 2246822519u;
        hash ^= hash >> 13;
        return hash;
    }
}
