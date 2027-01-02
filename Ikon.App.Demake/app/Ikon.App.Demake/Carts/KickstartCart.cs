namespace Ikon.App.Demake;

/// <summary>
/// The shelf: the games on this console, drawn by the console. It is a game like
/// any other, in slot 0. It reads the list through <see cref="Chip.SlotAt"/> and
/// starts a game by setting <see cref="Chip.Slot"/>, which any game may do.
/// </summary>
public sealed class KickstartCart : Cart
{
    private const int Cols = 3;
    private const int CardW = 116;
    private const int CardH = 60;
    private const int GapX = 8;
    private const int GridX = 10;

    /// <summary>Row pitch, and the window the rows scroll inside.</summary>
    private const int Pitch = 68;
    private const int ViewTop = 36;
    private const int ViewH = 152;

    /// <summary>A card's two colours: the bright one when it is selected, and the darker one otherwise.</summary>
    private readonly record struct Family(byte Bright, byte Deep);

    private static readonly Family[] Families =
    [
        new(Ink.Of("#0B8A8F"), Ink.Of("#0B5E65")),
        new(Ink.Of("#CD683D"), Ink.Of("#9E4539")),
        new(Ink.Of("#4D65B4"), Ink.Of("#484A77")),
        new(Ink.Of("#239063"), Ink.Of("#165A4C")),
        new(Ink.Of("#905EA9"), Ink.Of("#6B3E75")),
        new(Ink.Of("#C32454"), Ink.Of("#753C54"))
    ];

    private readonly int[] _logo;
    private const string Wordmark = "DEMAKE64";

    private int _cursor;
    private int _moveCooldown;
    private int _launchAt = -1;
    private double _scroll;
    private VoxFxSlot _fx;

    public KickstartCart()
    {
        var logoBank = AddBank(".0");
        _logo = Wordmark.Select(glyph => AddTile(logoBank, BuildLogoTile(glyph))).ToArray();
    }

    public override string Id => "kickstart";

    public override string Title => "KICKSTART";


    public override string Blurb => "EVERY GAME ON THIS CONSOLE.";

    public override void Init(Chip chip)
    {
        // Land the cursor on whatever was played last, not always on slot 1.
        _cursor = Math.Max(1, chip.Slot);
        _scroll = (_cursor - 1) / Cols * Pitch;
    }

    public override void Update(Chip chip)
    {
        if (_launchAt >= 0)
        {
            // The insertion chime plays out before the bank switches, so the
            // swap reads as a machine doing something rather than a cut.
            if (chip.Frame >= _launchAt)
            {
                chip.Slot = _cursor;
            }

            _fx.Play(chip);
            return;
        }

        if (_moveCooldown > 0)
        {
            _moveCooldown--;
        }

        var count = Math.Max(1, chip.SlotCount);

        if (chip.Tapped(out var tapX, out var tapY) && CardAt(tapX, tapY, count) is var tapped and > 0)
        {
            _cursor = tapped;
            Launch(chip);
        }

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            if (!chip.IsConnected(pad))
            {
                continue;
            }

            var dx = (chip.Btn(pad, Pad.Right) ? 1 : 0) - (chip.Btn(pad, Pad.Left) ? 1 : 0);
            var dy = (chip.Btn(pad, Pad.Down) ? 1 : 0) - (chip.Btn(pad, Pad.Up) ? 1 : 0);

            if ((dx != 0 || dy != 0) && _moveCooldown == 0)
            {
                _moveCooldown = 9;
                var moved = _cursor + dx + dy * Cols;

                // Slot 0 is this ROM: you cannot insert the shelf into itself.
                _cursor = moved < 1 ? count - 1 : moved >= count ? 1 : moved;
                _fx.Fire(chip, VoxFxKind.Jump);
            }

            if (chip.BtnP(pad, Pad.A) || chip.BtnP(pad, Pad.Start))
            {
                Launch(chip);
            }
        }

        _fx.Play(chip);
        PlayTheme(chip);
    }

    private void Launch(Chip chip)
    {
        _launchAt = chip.Frame + 26;
        _fx.Fire(chip, VoxFxKind.PowerUp);
    }

    /// <summary>The game whose card is at a point, or 0 when there is none.</summary>
    private int CardAt(int x, int y, int count)
    {
        var column = (x - GridX) / (CardW + GapX);
        var down = y - ViewTop + (int)Math.Round(_scroll);

        if (x < GridX || y < ViewTop || y >= ViewTop + ViewH || column >= Cols || down % Pitch >= CardH)
        {
            return 0;
        }

        var slot = down / Pitch * Cols + column + 1;
        return slot < count ? slot : 0;
    }

    public override void Draw(Chip chip)
    {
        var count = Math.Max(2, chip.SlotCount);

        // Three flat zones, painted by the copper: the header, the field the
        // shelf scrolls in, and a seat for the detail strip. Colour blocking,
        // not a gradient — the copper paints whole scanlines, so a dithered
        // ramp comes out as bars rather than as a blend. All the colour on the
        // screen belongs to the carts; the chrome stays out of their way.
        chip.Copper(
        [
            ((byte)ViewTop, Ink.Night),
            ((byte)ViewH, Ink.Night),
            ((byte)(Demake64.Height - ViewTop - ViewH), Ink.Slate)
        ]);

        Scroll(count);
        var offset = (int)Math.Round(_scroll);

        for (var slot = 1; slot < count; slot++)
        {
            var row = (slot - 1) / Cols;
            var y = ViewTop + row * Pitch - offset;

            // The shelf is longer than the window: rows clipped by the header
            // and the detail strip are simply not drawn.
            if (y + CardH <= 0 || y >= ViewTop + ViewH)
            {
                continue;
            }

            if (slot != _cursor)
            {
                DrawCard(chip, slot, chip.SlotAt(slot), false, y);
            }
        }

        // The selected card is drawn last so it can stand a few pixels proud
        // of its neighbours without them painting over the overlap.
        DrawCard(chip, _cursor, chip.SlotAt(_cursor), true, ViewTop + (_cursor - 1) / Cols * Pitch - offset);

        DrawHeader(chip, count);
        DrawFooter(chip, chip.SlotAt(_cursor));
    }

    /// <summary>
    /// Keep the cursor's row inside the window, and ease rather than jump: a
    /// shelf that slides shows you it is longer than the screen, which a page
    /// flip never does. Rows below the fold stay half-visible on purpose.
    /// </summary>
    private void Scroll(int count)
    {
        var rows = (count - 2) / Cols + 1;
        var top = (_cursor - 1) / Cols * Pitch;
        var target = Math.Clamp(_scroll, top + CardH + 4 - ViewH, top);
        target = Math.Clamp(target, 0, Math.Max(0, rows * Pitch - ViewH));
        _scroll += (target - _scroll) * 0.35;
    }

    /// <summary>
    /// Painted after the shelf so rows slide under it, the way a fixed header
    /// works on any screen built this decade.
    /// </summary>
    private void DrawHeader(Chip chip, int count)
    {
        chip.Rect(0, 0, Demake64.Width, ViewTop, Ink.Night);
        DrawWordmark(chip);

        var label = $"{count - 1} GAMES";
        chip.PrintSmall(label, Demake64.Width - 12 - label.Length * 4, 15, Ink.Silver);
    }

    /// <summary>
    /// The wordmark: eight heavy tiles, set tight. The letterforms are drawn
    /// for this size rather than scaled up from the console's 5x7 hand — a
    /// doubled font glyph gives a two-pixel stem in a fourteen-pixel letter,
    /// which is a light face pretending to be a badge.
    /// </summary>
    private void DrawWordmark(Chip chip)
    {
        const int Spacing = 12;

        for (var i = 0; i < _logo.Length; i++)
        {
            // "DEMAKE" then a breath, then "64".
            chip.Spr(_logo[i], 10 + i * Spacing + (i >= 6 ? 7 : 0), 4);
        }
    }

    /// <summary>
    /// A card. The two flat tones — coloured art over a caption plate — are
    /// the whole structure, which is why it needs no frame.
    ///
    /// Selection has to survive being surrounded by six different hues, so it
    /// is deliberately not a hue change: a brighter amber next to a green is
    /// hard to find, while a white plate among coloured ones is not. The
    /// selected card also stands proud of the grid and everything else is
    /// dimmed to the dark end of its own ramp.
    /// </summary>
    private static void DrawCard(Chip chip, int slot, CartSlot info, bool selected, int y)
    {
        var lift = selected ? 3 : 0;
        var x = GridX + (slot - 1) % Cols * (CardW + GapX) - lift;
        var w = CardW + lift * 2;
        var h = CardH + lift * 2;
        var art = h - 17;
        var family = Families[slot % Families.Length];

        y -= lift;
        chip.Rect(x, y, w, art, selected ? family.Bright : family.Deep);
        chip.Rect(x, y + art, w, h - art, selected ? Ink.White : Ink.Night);

        DrawIcon(chip, info, x + w / 2, y + art / 2, selected ? Ink.White : Ink.Silver);

        var title = info.Title.Length > 17 ? info.Title[..17] : info.Title;
        chip.Print(title, x + 8 + lift, y + art + 6, selected ? Ink.Night : Ink.Paper);
    }

    /// <summary>
    /// The detail strip: what the grid cannot fit, for the one cart under the
    /// cursor.
    /// </summary>
    private static void DrawFooter(Chip chip, CartSlot info)
    {
        const int Top = ViewTop + ViewH;
        chip.Rect(0, Top, Demake64.Width, Demake64.Height - Top, Ink.Slate);

        var blurb = info.Blurb.Length > 62 ? info.Blurb[..62] : info.Blurb;
        chip.PrintSmall(blurb, 12, Top + 6, Ink.Paper);

        if (info.BestScore > 0)
        {
            chip.PrintSmall(string.IsNullOrEmpty(info.BestBy) ? $"BEST {info.BestScore}" : $"BEST {info.BestScore} - {info.BestBy}", 12, Top + 15, Ink.Silver);
        }

        chip.Rect(288, Top + 4, 84, 20, Ink.Sun);
        chip.Print("PRESS A", 309, Top + 10, Ink.Night);
    }

    /// <summary>
    /// The wordmark's letterforms: eleven wide, fourteen tall, three-pixel
    /// stems, square corners. Heavy and geometric rather than soft — the
    /// bevels, haloes and drop shadows this hardware can play all read as a
    /// nineteen-nineties demo intro, and a badge is a shape, not an effect.
    /// </summary>
    private static readonly Dictionary<char, string[]> LogoGlyphs = new()
    {
        ['D'] =
        [
            "########...",
            "########...",
            "###########",
            "###.....###",
            "###.....###",
            "###.....###",
            "###.....###",
            "###.....###",
            "###.....###",
            "###.....###",
            "###.....###",
            "###########",
            "########...",
            "########..."
        ],
        ['E'] =
        [
            "###########",
            "###########",
            "###########",
            "###........",
            "###........",
            "###........",
            "#########..",
            "#########..",
            "#########..",
            "###........",
            "###........",
            "###########",
            "###########",
            "###########"
        ],
        ['M'] =
        [
            "###.....###",
            "####...####",
            "#####.#####",
            "###.###.###",
            "###..#..###",
            "###.....###",
            "###.....###",
            "###.....###",
            "###.....###",
            "###.....###",
            "###.....###",
            "###.....###",
            "###.....###",
            "###.....###"
        ],
        ['A'] =
        [
            ".#########.",
            "###########",
            "###########",
            "###.....###",
            "###.....###",
            "###.....###",
            "###########",
            "###########",
            "###########",
            "###.....###",
            "###.....###",
            "###.....###",
            "###.....###",
            "###.....###"
        ],
        ['K'] =
        [
            "###.....###",
            "###....###.",
            "###...###..",
            "###..###...",
            "###.###....",
            "######.....",
            "######.....",
            "######.....",
            "###.###....",
            "###..###...",
            "###...###..",
            "###....###.",
            "###.....###",
            "###.....###"
        ],
        ['6'] =
        [
            ".#########.",
            "###########",
            "###........",
            "###........",
            "###........",
            "##########.",
            "###########",
            "###.....###",
            "###.....###",
            "###.....###",
            "###.....###",
            "###########",
            "##########.",
            ".#########."
        ],
        ['4'] =
        [
            "......###..",
            ".....####..",
            "....#####..",
            "...######..",
            "..###.###..",
            ".###..###..",
            "###...###..",
            "###########",
            "###########",
            "###########",
            "......###..",
            "......###..",
            "......###..",
            "......###.."
        ]
    };

    /// <summary>Lay one letterform into a 16x16 tile, one colour, no softening.</summary>
    private static string[] BuildLogoTile(char glyph)
    {
        var art = LogoGlyphs[glyph];
        var rows = new string[Demake64.TileSize];

        for (var y = 0; y < Demake64.TileSize; y++)
        {
            var line = new char[Demake64.TileSize];

            for (var x = 0; x < Demake64.TileSize; x++)
            {
                var col = x - 2;
                var row = y - 1;
                var lit = row >= 0 && row < art.Length && col >= 0 && col < art[row].Length && art[row][col] == '#';
                line[x] = lit ? '0' : '.';
            }

            rows[y] = new string(line);
        }

        return rows;
    }

    /// <summary>One 12x12 picture for each game. A game someone made shows the last picture.</summary>
    private static readonly Dictionary<string, string[]> Icons = new()
    {
        ["beacon"] =
        [
            "....####....",
            "...######...",
            "....####....",
            "....#..#....",
            "....####....",
            "...######...",
            "...##..##...",
            "...######...",
            "..########..",
            "..###..###..",
            "..###..###..",
            ".##########."
        ],
        ["ikaro"] =
        [
            ".....##.....",
            ".....##.....",
            "....####....",
            "....####....",
            "#...####...#",
            "#..######..#",
            "##.######.##",
            "############",
            "############",
            ".###.##.###.",
            "..#..##..#..",
            ".....##....."
        ],
        ["blast"] =
        [
            "........##..",
            ".......#..#.",
            "......##....",
            "...######...",
            "..########..",
            ".##..######.",
            ".#..#######.",
            ".#.########.",
            ".##########.",
            ".##########.",
            "..########..",
            "...######..."
        ],
        ["rockfall"] =
        [
            "....#####...",
            "..########..",
            ".####.#####.",
            "############",
            "##.#########",
            "#######.####",
            "############",
            "######.#####",
            ".##########.",
            ".###.######.",
            "..########..",
            "....####...."
        ],
        ["trails"] =
        [
            "##########..",
            "##########..",
            ".........#..",
            ".........#..",
            "..########..",
            "..#.........",
            "..#.........",
            "..#######...",
            "........##..",
            "........##..",
            ".......####.",
            ".......####."
        ],
        ["gemrush"] =
        [
            "............",
            "..########..",
            ".#..#..#..#.",
            "#...#..#...#",
            "############",
            ".#...##...#.",
            ".##..##..##.",
            "..#..##..#..",
            "...#.##.#...",
            "....####....",
            ".....##.....",
            "............"
        ],
        ["rising"] =
        [
            "#####.######",
            "#####.######",
            "............",
            "###.#####.##",
            "###.#####.##",
            "............",
            ".....##.....",
            "....####....",
            ".....##.....",
            "............",
            "..########..",
            "..########.."
        ],
        ["gallery"] =
        [
            "############",
            "#..........#",
            "#.......##.#",
            "#.......##.#",
            "#..........#",
            "#...#......#",
            "#..###..#..#",
            "#.########.#",
            "#.########.#",
            "#..........#",
            "############",
            "............"
        ],
        ["soundstage"] =
        [
            "....########",
            "....########",
            "....#......#",
            "....#......#",
            "....#......#",
            "....#......#",
            "....#......#",
            ".####...####",
            "#####..#####",
            "#####..#####",
            ".###....###.",
            "............"
        ],
    };

    private static readonly string[] MadeIcon =
    [
        "...##..##...",
        "...##..##...",
        "..########..",
        ".##########.",
        ".##########.",
        ".##########.",
        "..########..",
        "...######...",
        ".....##.....",
        ".....##.....",
        "......##....",
        ".......####."
    ];

    private static void DrawIcon(Chip chip, CartSlot info, int cx, int cy, byte color)
    {
        const int Scale = 2;
        var rows = Icons.GetValueOrDefault(info.Id, MadeIcon);

        for (var y = 0; y < rows.Length; y++)
        {
            var row = rows[y];
            var x = 0;

            while (x < row.Length)
            {
                var end = x;

                while (end < row.Length && row[end] == '#')
                {
                    end++;
                }

                if (end > x)
                {
                    chip.Rect(cx + (x - row.Length / 2) * Scale, cy + (y - rows.Length / 2) * Scale, (end - x) * Scale, Scale, color);
                }

                x = end + 1;
            }
        }
    }

    /// <summary>
    /// A boot theme that keeps going: the shelf is somewhere you sit for a
    /// while, so it breathes rather than looping a four-bar sting.
    ///
    /// This is the airy lead with every part of the chip pulling the same way.
    /// The lead's own two oscillators sit eleven cents apart, which is the
    /// slow beat you hear as width and which one oscillator cannot make at
    /// all. Under it the triangle holds the root, and the two are placed on
    /// opposite sides so the plate has something to spread. The lead runs
    /// through the filter and the bass does not: a lowpass drifting across a
    /// detuned pair is the movement, and the same sweep on the root would only
    /// make the bottom end wobble.
    /// </summary>
    private static void PlayTheme(Chip chip)
    {
        var t = chip.Frame / 60.0;
        double[] bed = [110, 138.6, 164.8, 138.6];
        double[] air = [329.6, 415.3, 493.9, 415.3];
        var step = (int)(t / 2) % bed.Length;

        chip.Triangle(bed[step], 88, env: Adsr.Pad);

        // Slow enough that it never reads as a note change, only as breathing.
        var lead = air[step] * Math.Pow(2, 6 * Math.Sin(2 * Math.PI * 0.09 * t) / 1200.0);
        chip.Vox(0, VoxWave.Pulse, lead, 150,
            shape: 128 + (int)(46 * Math.Sin(2 * Math.PI * 0.3 * t)),
            env: Adsr.Pad,
            detuneCents: 11);

        // A long plate with the tail carried by the chorus, and the filter
        // opening and closing across a minute rather than a bar.
        chip.Filter(900 + (int)(1500 * (0.5 + 0.5 * Math.Sin(2 * Math.PI * t / 24))), 90, VoxFilter.Low);
        chip.Reverb(VoxReverb.Hall2, wet: 165);
        chip.Chorus(VoxChorus.Chorus2, wet: 150);

        chip.Mix(0, pan: -26, level: 210, filter: 255, reverb: 225, chorus: 235);
        chip.Mix(2, pan: 14, level: 235, filter: 0, reverb: 105, chorus: 30);
    }
}
