using System.Globalization;

namespace Ikon.App.Demake;

/// <summary>
/// IKARO — a polarity shooter, and the cart the surface unit was built to justify.
///
/// TIMES OF LORE proves a material can cover ground. This proves it can cover
/// an OBJECT IN MOTION, which is the harder half:
///
/// - The hull is woven, not drawn. Eight phases of one material are baked at
///   world positions an eighth of a pixel apart and the ship cycles them as it
///   flies, so the metal crawls while the silhouette holds still. That is
///   "the unit sees between pixels" made playable rather than measured.
/// - Every explosion and every flame frame is one listing: a ring of burning
///   cells whose first ramp slot is transparent, so the material carves its
///   own hole.
/// - Two starfields at different periods and scroll rates, both woven.
/// - A hit flashes by swapping the BANK for four frames. The tile never
///   changes; only what colours it.
///
/// A material cannot describe an ARROW, so the ship's silhouette is authored
/// and the surface woven inside it. Shape by hand where it is drawn, shape by
/// chip where it is geometry.
///
/// The game is Ikaruga's bargain: your own colour feeds you, the other kills
/// you, and your shots hurt the opposite colour twice as hard. Three kills of
/// one colour in a row pays triple, so the greedy line and the safe line are
/// different lines.
/// </summary>
public sealed class IkaroCart : Cart
{
    private const int Cols = 24;
    private const int Rows = 28;
    private const int Cell = 16;
    private const int ScreenW = 384;
    private const int ScreenH = 216;

    /// <summary>Sub-pixel phases of the hull. Eight is where the crawl reads without costing tiles.</summary>
    private const int Phases = 8;

    private const int BurstFrames = 8;

    /// <summary>Absorbed shots needed for a release.</summary>
    private const int ReleaseAt = 12;

    /// <summary>Kills of one colour that close a chain.</summary>
    private const int ChainLength = 3;

    private const int RespawnTicks = 100;
    private const int MercyTicks = 120;

    private enum State { Attract, Play, Dying, Over }

    private enum Kind { Drone, Weaver, Turret, Boss }

    private sealed class Foe
    {
        public Kind Kind;
        public double X;
        public double Y;
        public double Vx;
        public double Home;
        public int Polarity;
        public int Health;
        public int MaxHealth;
        public int Fire;
        public int Age;
        public int Flash;
        public bool Alive;
    }

    private sealed class Shot
    {
        public double X;
        public double Y;
        public double Vx;
        public double Vy;
        public int Polarity;
        public bool FromPlayer;
        public bool Alive;
    }

    private sealed class Burst
    {
        public int X;
        public int Y;
        public int Frame;
        public int Phase;
        public bool Big;
        public bool Alive;
    }

    private sealed class Pop
    {
        public int X;
        public int Y;
        public int Life;
        public int Value;
        public bool Alive;
    }

    /// <summary>One entry of a wave: what, where, when, and which colour.</summary>
    private readonly record struct Order(Kind Kind, int Column, int Delay, int Polarity);

    private readonly ushort[] _far = new ushort[Cols * Rows];
    private readonly ushort[] _near = new ushort[Cols * Rows];

    private readonly int _hotBank;
    private readonly int _coldBank;
    private readonly int _fireBank;
    private readonly int _flashBank;
    private readonly int _skyBank;

    private readonly ushort[] _hull = new ushort[Phases];
    private readonly ushort[] _flame = new ushort[4];
    private readonly ushort[] _burst = new ushort[BurstFrames];
    private readonly ushort[] _bigBurst = new ushort[BurstFrames];
    private readonly ushort _droneTile;
    private readonly ushort _weaverTile;
    private readonly ushort _turretTile;
    private readonly ushort _bossTile;
    private readonly ushort _bolt;

    private readonly Foe[] _foes = new Foe[24];
    private readonly Shot[] _shots = new Shot[128];
    private readonly Burst[] _bursts = new Burst[12];
    private ushort _burstFill;
    private readonly Pop[] _pops = new Pop[8];

    private readonly VoxTracker _music = VoxTracker.Parse(Song);

    private State _state = State.Attract;
    private double _shipX = ScreenW / 2.0 - 8;
    private double _shipY = ScreenH - 40;
    private int _polarity;
    private int _charge;
    private int _lives = 3;
    private int _score;
    private int _best;
    private int _wave;
    private int _waveStep;
    private int _waveTimer = 60;
    private int _chainColour = -1;
    private int _chainCount;
    private int _chainsMade;
    private int _chainGlow;
    private int _cooldown;
    private int _dyingFor;
    private int _mercy;
    private int _shake;
    private int _releaseBeam;
    private uint _rng = 0x1A2B3C4D;

    /// <summary>Frames since a sound was triggered; -1 is silent.</summary>
    private int _sfxShot = -1;
    private int _sfxHit = -1;
    private int _sfxAbsorb = -1;
    private int _sfxChain = -1;

    public override string Id => "ikaro";

    public override string Title => "IKARO";


    public override string Blurb => "SWAP COLOURS. SOAK UP SHOTS THAT MATCH, DODGE THE REST.";

    public override LayerSpec[] Layers =>
    [
        LayerSpec.Surface(_farFill),
        LayerSpec.Surface(_nearFill),
    ];

    private ushort _farFill;
    private ushort _nearFill;

    public override int MapWidth => Cols;

    public override int MapHeight => Rows;

    private static readonly string[] Ship =
    [
        ".......XX.......",
        ".......XX.......",
        "......XXXX......",
        "......XXXX......",
        ".....XXXXXX.....",
        "....XXXXXXXX....",
        "...XXXXXXXXXX...",
        "..XXXXXXXXXXXX..",
        ".XXXXXXXXXXXXXX.",
        "XXXXXXXXXXXXXXXX",
        "XXX.XXXXXXXX.XXX",
        "XX...XXXXXX...XX",
        ".......XX.......",
        "......XXXX......",
        ".....XX..XX.....",
        "....XX....XX....",
    ];

    private static readonly string[] DroneShape =
    [
        "....XXXXXXXX....",
        "..XXXXXXXXXXXX..",
        ".XXXXXXXXXXXXXX.",
        "XXXXX.XXXX.XXXXX",
        "XXXX...XX...XXXX",
        "XXXXXXXXXXXXXXXX",
        ".XXXXXXXXXXXXXX.",
        "..XXXXXXXXXXXX..",
        "...XXXXXXXXXX...",
        "....XXXXXXXX....",
        ".....XXXXXX.....",
        "......XXXX......",
        ".....XX..XX.....",
        "....XX....XX....",
        "................",
        "................",
    ];

    private static readonly string[] WeaverShape =
    [
        "................",
        "..XX........XX..",
        ".XXXX......XXXX.",
        ".XXXXX....XXXXX.",
        "..XXXXXXXXXXXX..",
        "...XXXXXXXXXX...",
        "..XXXXXXXXXXXX..",
        ".XXXXX.XX.XXXXX.",
        "XXXXX..XX..XXXXX",
        "XXXX........XXXX",
        ".XX..........XX.",
        "....XXXXXXXX....",
        ".....XXXXXX.....",
        "......XXXX......",
        "................",
        "................",
    ];

    private static readonly string[] TurretShape =
    [
        "................",
        "....XXXXXXXX....",
        "..XXXXXXXXXXXX..",
        ".XXXXXXXXXXXXXX.",
        ".XXX.XXXXXX.XXX.",
        "XXX...XXXX...XXX",
        "XXX..XXXXXX..XXX",
        "XXXXXXXXXXXXXXXX",
        "XXXXXXXXXXXXXXXX",
        "XXX..XXXXXX..XXX",
        "XXX...XXXX...XXX",
        ".XXX.XXXXXX.XXX.",
        ".XXXXXXXXXXXXXX.",
        "..XXXXXXXXXXXX..",
        "....XXXXXXXX....",
        "................",
    ];

    /// <summary>One quarter of the boss, mirrored into four sprites.</summary>
    private static readonly string[] BossShape =
    [
        "..........XXXXXX",
        "........XXXXXXXX",
        "......XXXXXXXXXX",
        ".....XXXXXXXXXXX",
        "....XXXXXXXXXXXX",
        "...XXXXXXX...XXX",
        "..XXXXXXX.....XX",
        "..XXXXXX.......X",
        ".XXXXXXX.......X",
        ".XXXXXXXX.....XX",
        "XXXXXXXXXX...XXX",
        "XXXXXXXXXXXXXXXX",
        "XXXXXXXXXXXXXXXX",
        "XXXXXXXXXXXXXXXX",
        ".XXXXXXXXXXXXXXX",
        "..XXXXXXXXXXXXXX",
    ];

    /// <summary>
    /// Waves are written, not rolled. A shooter's difficulty is a designed
    /// shape — pressure, a breath, then more pressure — and a random spawner
    /// cannot make one. Column is in sixteenths of the screen.
    /// </summary>
    private static readonly Order[][] Waves =
    [
        // Colours come in RUNS. A wave that alternates every ship makes a
        // three-chain impossible, which quietly deletes the scoring mechanic —
        // the first draft did exactly that and never paid a bonus once.
        [new(Kind.Drone, 4, 0, 0), new(Kind.Drone, 7, 26, 0), new(Kind.Drone, 10, 26, 0),
         new(Kind.Drone, 6, 70, 1), new(Kind.Drone, 9, 26, 1), new(Kind.Drone, 12, 26, 1)],

        [new(Kind.Drone, 2, 0, 1), new(Kind.Drone, 5, 20, 1), new(Kind.Drone, 8, 20, 1), new(Kind.Drone, 11, 20, 1),
         new(Kind.Weaver, 7, 70, 0), new(Kind.Weaver, 11, 24, 0), new(Kind.Weaver, 3, 24, 0)],

        [new(Kind.Weaver, 4, 0, 0), new(Kind.Weaver, 8, 22, 0), new(Kind.Weaver, 12, 22, 0),
         new(Kind.Drone, 3, 80, 1), new(Kind.Drone, 8, 20, 1), new(Kind.Drone, 13, 20, 1)],

        [new(Kind.Turret, 8, 0, 0), new(Kind.Drone, 3, 70, 0), new(Kind.Drone, 13, 22, 0), new(Kind.Drone, 8, 22, 0),
         new(Kind.Drone, 5, 60, 1), new(Kind.Drone, 11, 22, 1), new(Kind.Drone, 8, 22, 1)],

        [new(Kind.Weaver, 3, 0, 1), new(Kind.Weaver, 7, 22, 1), new(Kind.Weaver, 11, 22, 1), new(Kind.Weaver, 14, 22, 1),
         new(Kind.Drone, 8, 70, 0), new(Kind.Drone, 5, 20, 0), new(Kind.Drone, 11, 20, 0)],

        [new(Kind.Turret, 4, 0, 1), new(Kind.Turret, 12, 26, 1),
         new(Kind.Drone, 8, 90, 0), new(Kind.Drone, 4, 20, 0), new(Kind.Drone, 12, 20, 0),
         new(Kind.Weaver, 8, 60, 0)],

        [new(Kind.Drone, 1, 0, 0), new(Kind.Drone, 4, 16, 0), new(Kind.Drone, 7, 16, 0), new(Kind.Drone, 10, 16, 0),
         new(Kind.Weaver, 13, 60, 1), new(Kind.Weaver, 9, 22, 1), new(Kind.Weaver, 5, 22, 1),
         new(Kind.Turret, 8, 90, 0)],

        [new(Kind.Boss, 8, 0, 0)],
    ];

    private const string Song = """
        tempo = 150
        order = "AABAABCB"
        p1 = lead
        p2 = pluck
        tri = softbass
        saw = bass

        [A]
        p1  = "A4 . E5 . A5 - G5 . | E5 . D5 . E5 - - ."
        p2  = ". A3 . C4 . E4 . D4 | . A3 . C4 . B3 . ."
        tri = "A2 - - - A2 - - - | G2 - - - G2 - - -"
        saw = "A1 . . A1 . . A1 . | G1 . . G1 . . G1 ."
        noi = "x . h . x . h h | x . h . s . h ."

        [B]
        p1  = "C5 . G5 . C6 - B5 . | G5 . F5 . G5 - - ."
        p2  = ". C4 . E4 . G4 . F4 | . C4 . E4 . D4 . ."
        tri = "C3 - - - C3 - - - | F2 - - - G2 - - -"
        saw = "C2 . . C2 . . C2 . | F1 . . F1 . . G1 ."
        noi = "x . h . x . h h | x . h . s . o ."

        [C]
        p1  = "E5 F5 G5 A5 B5 - - . | A5 G5 F5 E5 D5 - - ."
        p2  = "A3 - - - E4 - - - | D4 - - - A3 - - -"
        tri = "A2 - - - A2 - - - | D2 - - - E2 - - -"
        saw = "A1 A1 . A1 . A1 . . | D1 D1 . D1 . E1 . ."
        noi = "x x h . x . h h | x . h h s . o o"
        """;

    public IkaroCart()
    {
        // Two banks with the SAME slot layout, so one woven tile is either
        // polarity — CHOMP draws four ghosts from one tile the same way.
        _hotBank = AddBank(".RTPO");
        _coldBank = AddBank(".xstm");
        _fireBank = AddBank(".7LKJQO");
        // White-hot, and a separate bank because the one above owns the
        // explosion art. A flash has to read as an EVENT: the old one was a
        // second warm ramp against an already-warm ship, so a hit registered
        // as a wobble rather than as a hit.
        _flashBank = AddBank(".QO10");
        // Stars want to be brighter than the sky is dark, so the bank
        // reaches past the greys into the near-whites.
        _skyBank = AddBank(".7654310");
        // The LIVE burst: one material, every explosion its own — a ring
        // growing on its phase-aligned clock, torn by cells, never stored.
        // The cycle is ~22 frames; Boom aligns the phase so a life sees
        // exactly one bloom.
        _burstFill = Material(_fireBank,
            "t\nmul 2.7\nfrac\nmul 0.37\nst v3\n"
            + "ld v3\nmul 1.5\nadd 0.2\nst v2\n"
            + "ld v3\nmul 2.3\nsub 0.3\nst v0\n"
            + "rad\nmul 2\nst v1\n"
            + "ld v2\nsub v1\nstep 0\nst v2\n"
            + "ld v1\nsub v0\nstep 0\nmul v2\nst v2\n"
            + "cells 6 seed 40 jitter 1.4 period 1\nmul 0.7\nadd 0.4\nmul v2\n"
            + "ramp .7LKJQO dither 0.2 probes 1\n");

        BuildSky();

        var hull = Surface.Compile("""
            warp 0.06 by
            fbm 3 seed 101 oct 1
            do
            x
            mul 10
            st v0
            y
            mul 2
            add v0
            sin
            end
            mul 0.55
            add 0.22
            ramp RTPO dither 0.25
            """);

        for (var i = 0; i < Phases; i++)
        {
            // One pixel is 1/Cell of a tile, so this walks an eighth of a pixel
            // at a time and the whole cycle covers exactly one.
            _hull[i] = Raw(_hotBank, Cut(hull.WeaveAt(Cell, i / (double)(Cell * Phases), 0), Ship));
        }

        _droneTile = Raw(_hotBank, Cut(hull.WeaveAt(Cell, 0.5, 0.5), DroneShape));
        _weaverTile = Raw(_hotBank, Cut(hull.WeaveAt(Cell, 0.2, 0.8), WeaverShape));
        _turretTile = Raw(_hotBank, Cut(hull.WeaveAt(Cell, 0.7, 0.3), TurretShape));
        _bossTile = Raw(_hotBank, Cut(hull.WeaveAt(Cell, 0.35, 0.15), BossShape));
        _bolt = Raw(_hotBank, Bolt());

        BuildFire();

        for (var i = 0; i < _foes.Length; i++)
        {
            _foes[i] = new Foe();
        }

        for (var i = 0; i < _shots.Length; i++)
        {
            _shots[i] = new Shot();
        }

        for (var i = 0; i < _bursts.Length; i++)
        {
            _bursts[i] = new Burst();
        }

        for (var i = 0; i < _pops.Length; i++)
        {
            _pops[i] = new Pop();
        }
    }

    /// <summary>
    /// Two starfields. Deep space is mostly nothing, so the field is mostly
    /// nothing: over nine tenths of it lands on the darkest slot. Stars are
    /// Worley centres cut to a small radius; the nebula under them never rises
    /// past a fifth.
    ///
    /// Their brightness varies for free, and that is the sub-pixel machinery
    /// showing through: a star core smaller than a pixel averages to a DIMMER
    /// pixel instead of vanishing, so a binary threshold arrives as a range.
    ///
    /// The two layers ask for different probe counts, and that is a depth cue
    /// rather than a setting: the far field takes two, so a star core smaller
    /// than a pixel averages DIMMER instead of vanishing, and the near field
    /// takes one and stays hard-edged. Distance softens; proximity does not.
    ///
    /// A period of 14 tiles means the two layers share a couple of hundred
    /// tiles rather than 672 — a field that repeats produces tiles that repeat,
    /// which is the trade weave mode makes and shade mode would not have to.
    /// </summary>
    // `cells` puts a centre in EVERY cell, so thresholding its distance gives one
    // star per cell however tight the threshold — a lattice, not a sky. Stars
    // want thresholded NOISE, which picks a random subset of pixels instead.
    private const string SkyFar = "noise 224 seed 77 period 14\nstep 0.9\nst v0\nfbm 42 seed 41 oct 3 gain 0.5 period 14\nmul 0.62\nmax v0\nramp 77766530 dither 0.85\n";

    private const string SkyNear = "noise 224 seed 23 period 14\nstep 0.92\nramp ...50 dither 0 probes 1\n";

    /// <summary>
    /// Authoring-time only: IKARO's own surfaces, for the contact sheet. The
    /// corpus covers Times of Lore and covered nothing else, so this cart's art
    /// went unlooked-at through a palette change.
    /// </summary>
    public static (string Name, string Listing)[] Surfaces =>
    [
        ("sky far", SkyFar),
        ("sky near", SkyNear),
        ("hull", "warp 0.06 by\nfbm 3 seed 101 oct 1\ndo\nx\nmul 10\nst v0\ny\nmul 2\nadd v0\nsin\nend\nmul 0.55\nadd 0.22\nramp RTPO dither 0.25\n"),
        ("blast young", Blast("0.28", "0", 40, "0.6", "1.6", ".JQO")),
        ("blast mid", Blast("0.72", "0.13", 92, "1.32", "1.2", ".KJQ")),
        ("blast old", Blast("0.95", "0.52", 144, "2.04", "0.8", ".7LK")),
        ("flame", Blast("0.34", "0", 7, "1.2", "1.4", ".LKJQ")),
    ];

    private void BuildSky()
    {
        _farFill = Material(_skyBank, SkyFar);

        _nearFill = Material(_skyBank, SkyNear);
    }

    /// <summary>
    /// Fill a sky layer with a material the CONSOLE weaves.
    ///
    /// Baked, this deduplicated woven tiles into a dictionary and the sky
    /// repeated as soon as two cells happened to agree — which for a starfield
    /// is most of them, because most of a starfield is empty. Woven at each
    /// cell's world coordinate there is nothing to deduplicate: every cell of
    /// sky is its own.
    /// </summary>
    private void Paint(ushort[] map, string listing)
    {
        var cell = Material(_skyBank, listing);

        for (var i = 0; i < map.Length; i++)
        {
            map[i] = cell;
        }
    }

    /// <summary>
    /// Thrust and explosions, all from the same shape: a ring between two radii
    /// with burning cells inside it and a transparent first slot. The flame
    /// flickers because each frame samples the material somewhere else.
    /// </summary>
    private void BuildFire()
    {
        for (var i = 0; i < _flame.Length; i++)
        {
            _flame[i] = Raw(_fireBank, Fireball(
                Invariant(0.34 + i * 0.04), "0", 7 + i * 31,
                Invariant(1.2 + i * 0.1), "1.4", ".LKJQ", i * 0.41, i * 0.13));
        }

        for (var f = 0; f < BurstFrames; f++)
        {
            var contrast = Invariant(1.6 - f * 0.1);
            var ramp = f < 3 ? ".JQO" : f < 6 ? ".KJQ" : ".7LK";

            _burst[f] = Raw(_fireBank, Fireball(
                Invariant(Math.Min(0.95, 0.28 + f * 0.11)),
                Invariant(Math.Max(0, (f - 3) * 0.13)),
                40 + f * 13, Invariant(0.6 + f * 0.18), contrast, ramp, f * 0.37, f * 0.21));

            // The big one starts wider and hollows later, so a boss dies in
            // fire rather than in a smoke ring.
            _bigBurst[f] = Raw(_fireBank, Fireball(
                Invariant(Math.Min(0.99, 0.5 + f * 0.07)),
                Invariant(Math.Max(0, (f - 5) * 0.09)),
                90 + f * 17, Invariant(0.9 + f * 0.14), contrast, ramp, f * 0.19, f * 0.63));
        }
    }

    private string[] Fireball(string outer, string inner, int seed, string jitter,
        string contrast, string ramp, double wx, double wy)
        => Surface.Compile(Blast(outer, inner, seed, jitter, contrast, ramp)).WeaveAt(Cell, wx, wy);

    /// <summary>An explosion's listing: a disc, hollowed from the middle, broken by cells.</summary>
    private static string Blast(string outer, string inner, int seed, string jitter,
        string contrast, string ramp)
        => $"""
            rad
            mul 2
            step {outer}
            mul -1
            add 1
            st v0
            rad
            mul 2
            step {inner}
            mul v0
            st v0
            cells 3 seed {seed} jitter {jitter}
            mul -1
            add 1
            mul {contrast}
            add {Offset(contrast)}
            mul v0
            ramp {ramp} dither 0.4
            """;

    /// <summary>
    /// What `contrast k` used to fold in for free: the offset that keeps a
    /// scaling centred on a half rather than on zero. The chip stopped knowing
    /// it, so the cart works it out.
    /// </summary>
    private static string Offset(string contrast) =>
        (0.5 - 0.5 * double.Parse(contrast, CultureInfo.InvariantCulture))
            .ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>
    /// A listing is an ABI, so numbers written into one are formatted
    /// invariantly. A Finnish decimal comma reaches the assembler as "1,6" and
    /// it is right to refuse that rather than guess.
    /// </summary>
    private static string Invariant(double value)
        => value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

    private ushort Raw(int bank, params string[] rows) => (ushort)AddTile(bank, rows);

    /// <summary>Keep the woven surface only where the mask says hull.</summary>
    private static string[] Cut(string[] art, string[] mask)
    {
        var rows = new string[art.Length];

        for (var y = 0; y < art.Length; y++)
        {
            var row = new char[art[y].Length];

            for (var x = 0; x < row.Length; x++)
            {
                row[x] = mask[y][x] == 'X' ? art[y][x] : '.';
            }

            rows[y] = new string(row);
        }

        return rows;
    }

    private static string[] Bolt()
    {
        var rows = new string[Cell];

        for (var y = 0; y < Cell; y++)
        {
            rows[y] = y switch
            {
                >= 5 and <= 10 => "......PPPP......",
                4 or 11 => ".......TT.......",
                3 or 12 => ".......TT.......",
                _ => "................"
            };
        }

        return rows;
    }

    public override void Init(Chip chip)
    {
        chip.Layer(0, 0, 0);
        chip.Layer(1, 0, 0);
    }

    public override void Update(Chip chip)
    {
        _music.Play(chip);
        Advance(chip);

        switch (_state)
        {
            case State.Attract:
                if (chip.BtnP(0, Pad.A) || chip.BtnP(0, Pad.Start))
                {
                    Begin();
                }

                break;

            case State.Play:
                Fly(chip);
                RunWave();
                break;

            case State.Dying:
                if (++_dyingFor > RespawnTicks)
                {
                    if (_lives > 0)
                    {
                        Respawn();
                    }
                    else
                    {
                        _best = Math.Max(_best, _score);
                        chip.PostScore(0, _score);
                        _state = State.Over;
                    }
                }

                break;

            case State.Over:
                if (chip.BtnP(0, Pad.A) || chip.BtnP(0, Pad.Start))
                {
                    _state = State.Attract;
                    Clear();
                }

                break;
        }
    }

    private void Begin()
    {
        _score = 0;
        _lives = 3;
        _wave = 0;
        _waveStep = 0;
        _waveTimer = 60;
        _charge = 0;
        _polarity = 0;
        _chainColour = -1;
        _chainCount = 0;
        _chainsMade = 0;
        Clear();
        Respawn();
    }

    private void Clear()
    {
        foreach (var foe in _foes)
        {
            foe.Alive = false;
        }

        foreach (var shot in _shots)
        {
            shot.Alive = false;
        }
    }

    private void Respawn()
    {
        _state = State.Play;
        _shipX = ScreenW / 2.0 - 8;
        _shipY = ScreenH - 40;
        _dyingFor = 0;
        _mercy = MercyTicks;

        foreach (var shot in _shots)
        {
            if (!shot.FromPlayer)
            {
                shot.Alive = false;
            }
        }
    }

    /// <summary>Everything that moves whether or not the player is alive.</summary>
    private void Advance(Chip chip)
    {
        if (_shake > 0)
        {
            _shake--;
        }

        if (_mercy > 0)
        {
            _mercy--;
        }

        if (_chainGlow > 0)
        {
            _chainGlow--;
        }

        if (_releaseBeam > 0)
        {
            _releaseBeam--;
        }

        foreach (var shot in _shots)
        {
            if (!shot.Alive)
            {
                continue;
            }

            shot.X += shot.Vx;
            shot.Y += shot.Vy;

            if (shot.Y < -16 || shot.Y > ScreenH + 16 || shot.X < -16 || shot.X > ScreenW + 16)
            {
                shot.Alive = false;
            }
        }

        foreach (var foe in _foes)
        {
            if (foe.Alive)
            {
                Steer(foe);
            }
        }

        foreach (var burst in _bursts)
        {
            if (burst.Alive && ++burst.Frame >= BurstFrames * 3)
            {
                burst.Alive = false;
            }
        }

        foreach (var pop in _pops)
        {
            if (pop.Alive && --pop.Life <= 0)
            {
                pop.Alive = false;
            }
        }

        if (_sfxShot >= 0 && !VoxFx.Laser(chip, _sfxShot++))
        {
            _sfxShot = -1;
        }

        if (_sfxHit >= 0 && !VoxFx.Explode(chip, _sfxHit++))
        {
            _sfxHit = -1;
        }

        if (_sfxAbsorb >= 0 && !VoxFx.Coin(chip, _sfxAbsorb++, voice: 2))
        {
            _sfxAbsorb = -1;
        }

        if (_sfxChain >= 0 && !VoxFx.PowerUp(chip, _sfxChain++, voice: 2))
        {
            _sfxChain = -1;
        }
    }

    private void Steer(Foe foe)
    {
        foe.Age++;

        if (foe.Flash > 0)
        {
            foe.Flash--;
        }

        switch (foe.Kind)
        {
            case Kind.Drone:
                foe.Y += 0.85;
                foe.X += foe.Vx;

                if (foe.X < 4 || foe.X > ScreenW - 20)
                {
                    foe.Vx = -foe.Vx;
                }

                break;

            case Kind.Weaver:
                foe.Y += 0.7;
                foe.X = Math.Clamp(foe.Home + Sway(foe.Age, 70) * 46, 0, ScreenW - 16);
                break;

            case Kind.Turret:
                // Enters, plants itself in the upper third, fires, then leaves.
                foe.Y += foe.Age < 90 ? 1.1 : foe.Age > 260 ? 1.4 : 0;
                break;

            case Kind.Boss:
                foe.Y += foe.Age < 130 ? 0.35 : 0;
                foe.X = Math.Clamp(foe.Home + Sway(foe.Age, 150) * 110, 8, ScreenW - 40);
                break;
        }

        if (foe.Y > ScreenH + 24)
        {
            foe.Alive = false;
            return;
        }

        if (_state != State.Play || --foe.Fire > 0)
        {
            return;
        }

        Shoot(foe);
    }

    /// <summary>
    /// A triangle wave eased into an S, in -1..1. The console has a sine and
    /// this does not need it: an enemy path wants a shape, not a spectrum.
    /// </summary>
    private static double Sway(int age, int period)
    {
        var t = age % (period * 2) / (double)period;
        var tri = t < 1 ? t : 2 - t;
        return tri * tri * (3 - 2 * tri) * 2 - 1;
    }

    private void Shoot(Foe foe)
    {
        var cx = foe.X + 8;
        var cy = foe.Y + 12;

        // Later laps fire faster rather than only sturdier. Health alone makes
        // a lap longer; rate makes it harder, and dodging alone stops being
        // enough once the gaps close.
        var lap = Math.Min(6, _wave / Waves.Length);
        var rate = 100 - lap * 9;
        int Beat(int frames) => Math.Max(14, frames * rate / 100);

        switch (foe.Kind)
        {
            case Kind.Drone:
                foe.Fire = Beat(110 + (int)Roll(80));
                Aim(cx, cy, 1.6, foe.Polarity);
                break;

            case Kind.Weaver:
                foe.Fire = Beat(150 + (int)Roll(70));

                for (var i = -1; i <= 1; i++)
                {
                    Fire(cx, cy, i * 0.8, 1.7, foe.Polarity, false);
                }

                break;

            case Kind.Turret:
                foe.Fire = Beat(64);

                // A volley is ONE colour and the colour alternates between
                // volleys. Mixing colours inside a volley reads as noise: no
                // polarity can absorb it, so the only answer is to dodge and
                // the whole mechanic collapses into a bullet-dodging game.
                // One colour per volley is what makes reading it worth doing.
                var volley = foe.Age / 64 % 2;

                var arms = 5 + Math.Min(2, lap);

                for (var i = 0; i < arms; i++)
                {
                    Fire(cx, cy, (i - (arms - 1) / 2.0) * 0.7, 1.4, volley, false);
                }

                break;

            case Kind.Boss:
                var half = foe.Health < foe.MaxHealth / 2;
                foe.Fire = Beat(half ? 30 : 44);
                var spread = half ? 5 : 3;
                var wave = foe.Age / 44 % 2;

                for (var i = 0; i < spread; i++)
                {
                    Fire(cx, cy, (i - (spread - 1) / 2.0) * 0.75, 1.8, wave, false);
                }

                if (half && foe.Age % 100 < 2)
                {
                    Aim(cx, cy, 2.6, foe.Polarity);
                }

                break;
        }
    }

    private void Aim(double x, double y, double speed, int polarity)
    {
        var dx = _shipX + 8 - x;
        var dy = _shipY + 8 - y;
        var len = Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
        Fire(x, y, dx / len * speed, dy / len * speed, polarity, false);
    }

    private void RunWave()
    {
        if (--_waveTimer > 0)
        {
            return;
        }

        var script = Waves[_wave % Waves.Length];

        if (_waveStep >= script.Length)
        {
            // A wave ends when its last ship is gone, so the screen breathes
            // between them instead of the next arriving on a timer.
            if (_foes.Any(f => f.Alive))
            {
                _waveTimer = 20;
                return;
            }

            _wave++;
            _waveStep = 0;
            _waveTimer = 90;
            return;
        }

        Spawn(script[_waveStep++]);
        _waveTimer = _waveStep < script.Length ? Math.Max(8, script[_waveStep].Delay) : 40;
    }

    private void Spawn(Order order)
    {
        var foe = _foes.FirstOrDefault(f => !f.Alive);

        if (foe == null)
        {
            return;
        }

        var lap = _wave / Waves.Length;
        foe.Alive = true;
        foe.Kind = order.Kind;
        foe.Home = order.Column * (ScreenW / 16.0) - 8;
        foe.X = Math.Clamp(foe.Home, 0, ScreenW - 16);
        foe.Y = order.Kind == Kind.Boss ? -44 : -20;
        foe.Vx = order.Kind == Kind.Drone ? (Roll(2) == 0 ? -0.35 : 0.35) : 0;
        foe.Polarity = order.Polarity;
        foe.Age = 0;
        foe.Flash = 0;

        foe.MaxHealth = order.Kind switch
        {
            Kind.Drone => 2 + lap,
            Kind.Weaver => 3 + lap,
            Kind.Turret => 6 + lap * 2,
            _ => 60 + lap * 30
        };

        foe.Health = foe.MaxHealth;
        foe.Fire = order.Kind == Kind.Boss ? 100 : 50 + (int)Roll(40);
    }

    private void Fly(Chip chip)
    {
        const double Speed = 2.5;

        if (chip.Btn(0, Pad.Left))
        {
            _shipX -= Speed;
        }

        if (chip.Btn(0, Pad.Right))
        {
            _shipX += Speed;
        }

        if (chip.Btn(0, Pad.Up))
        {
            _shipY -= Speed;
        }

        if (chip.Btn(0, Pad.Down))
        {
            _shipY += Speed;
        }

        _shipX = Math.Clamp(_shipX, 0, ScreenW - 16);
        _shipY = Math.Clamp(_shipY, 0, ScreenH - 16);

        if (chip.BtnP(0, Pad.B))
        {
            _polarity ^= 1;
        }

        if (chip.Btn(0, Pad.A) && --_cooldown <= 0)
        {
            _cooldown = 6;
            Fire(_shipX + 6, _shipY - 4, 0, -4.6, _polarity, true);
            _sfxShot = 0;
        }

        if (_charge >= ReleaseAt && chip.BtnP(0, Pad.Start))
        {
            Release();
        }

        Collide();
    }

    private void Release()
    {
        _charge = 0;
        _releaseBeam = 24;
        _shake = 12;

        foreach (var foe in _foes)
        {
            if (!foe.Alive)
            {
                continue;
            }

            foe.Health -= 12;
            foe.Flash = 6;

            if (foe.Health <= 0)
            {
                Kill(foe);
            }
        }

        _sfxHit = 0;
    }

    private void Fire(double x, double y, double vx, double vy, int polarity, bool fromPlayer)
    {
        var shot = _shots.FirstOrDefault(s => !s.Alive);

        if (shot == null)
        {
            return;
        }

        shot.Alive = true;
        shot.X = x;
        shot.Y = y;
        shot.Vx = vx;
        shot.Vy = vy;
        shot.Polarity = polarity;
        shot.FromPlayer = fromPlayer;
    }

    private void Collide()
    {
        foreach (var shot in _shots)
        {
            if (!shot.Alive)
            {
                continue;
            }

            if (shot.FromPlayer)
            {
                foreach (var foe in _foes)
                {
                    if (!foe.Alive || !Near(shot.X, shot.Y, foe.X + 8, foe.Y + 8, foe.Kind == Kind.Boss ? 17 : 11))
                    {
                        continue;
                    }

                    shot.Alive = false;
                    foe.Flash = 4;

                    // The bargain: the wrong colour hurts twice as hard, so the
                    // safe polarity and the fast one are rarely the same.
                    foe.Health -= shot.Polarity == foe.Polarity ? 1 : 2;

                    if (foe.Health <= 0)
                    {
                        Kill(foe);
                    }

                    break;
                }

                continue;
            }

            if (_mercy > 0 || !Near(shot.X, shot.Y, _shipX + 8, _shipY + 8, 4))
            {
                continue;
            }

            shot.Alive = false;

            if (shot.Polarity == _polarity)
            {
                _charge = Math.Min(ReleaseAt, _charge + 1);
                Score(10, (int)_shipX, (int)_shipY - 6);
                _sfxAbsorb = 0;
            }
            else
            {
                Die();
            }
        }
    }

    private void Die()
    {
        Boom((int)_shipX, (int)_shipY, true);
        _lives--;
        _state = State.Dying;
        _dyingFor = 0;
        _shake = 20;
        _chainColour = -1;
        _chainCount = 0;
        _sfxHit = 0;
    }

    private void Kill(Foe foe)
    {
        foe.Alive = false;
        Boom((int)foe.X, (int)foe.Y, foe.Kind == Kind.Boss);
        _shake = foe.Kind == Kind.Boss ? 18 : 4;
        _sfxHit = 0;

        var value = foe.Kind switch
        {
            Kind.Drone => 100,
            Kind.Weaver => 150,
            Kind.Turret => 300,
            _ => 5000
        };

        // The chain: three of one colour in a row pays, and the count resets
        // the moment you take the easy shot at the other one.
        if (foe.Polarity == _chainColour)
        {
            _chainCount++;
        }
        else
        {
            _chainColour = foe.Polarity;
            _chainCount = 1;
        }

        if (_chainCount >= ChainLength)
        {
            value *= 3;
            _chainsMade++;
            _chainGlow = 40;
            _chainCount = 0;
            _sfxChain = 0;
        }

        Score(value, (int)foe.X, (int)foe.Y);
    }

    private void Score(int value, int x, int y)
    {
        _score += value;
        var pop = _pops.FirstOrDefault(p => !p.Alive);

        if (pop == null)
        {
            return;
        }

        pop.Alive = true;
        pop.X = Math.Clamp(x, 2, ScreenW - 34);
        pop.Y = Math.Clamp(y, 14, ScreenH - 10);
        pop.Life = 40;
        pop.Value = value;
    }

    private void Boom(int x, int y, bool big)
    {
        var burst = _bursts.FirstOrDefault(b => !b.Alive) ?? _bursts[0];
        burst.Alive = true;
        burst.X = x;
        burst.Y = y;
        burst.Frame = 0;
        burst.Big = big;
        burst.Phase = -1;
    }

    private static bool Near(double ax, double ay, double bx, double by, double r)
    {
        var dx = ax + 8 - bx;
        var dy = ay + 8 - by;
        return dx * dx + dy * dy < r * r;
    }

    private uint Roll(uint bound)
    {
        _rng ^= _rng << 13;
        _rng ^= _rng >> 17;
        _rng ^= _rng << 5;
        return bound == 0 ? 0 : (_rng >> 8) % bound;
    }

    public override void Draw(Chip chip)
    {
        // The cart's shake is a CAMERA register: bend 0 is every layer's
        // default, so the whole sky staggers on one write. A register is
        // read by the layers that FOLLOW it in the stream, so it is stated
        // before them — stated after, only the host's surface pass would
        // see it and the raster would hold still.
        if (_shake > 0)
        {
            var s = Math.Min(_shake, 5);
            chip.Bend(0, chip.Rnd.Next(-s, s + 1), chip.Rnd.Next(-s, s + 1));
        }

        // Two rates: the far field creeps, the near one runs. Parallax from two
        // materials and two scroll registers, no extra art.
        //
        // The camera climbs, so the sky falls. Raising scrollY walks the camera
        // DOWN the map and drifts the stars upward, which reads as flying
        // backwards — the ship is heading into enemies that come from the top.
        // The far field IS the sky — a nebula the surface unit dithers between
        // palette entries, which is the gradient the copper's flat bands could
        // never be. The near field is transparent behind its stars and ADDS, so
        // they light the nebula instead of punching holes in it.
        chip.LayerBlend(1, Blend.Add);
        chip.Layer(0, 0, Drift(chip.Frame, 0.35));
        chip.Layer(1, 0, Drift(chip.Frame, 0.95));

        if (_releaseBeam > 0)
        {
            var height = _releaseBeam * 9;
            chip.Rect(0, ScreenH / 2 - height / 2, ScreenW, height, _polarity == 0 ? (byte)29 : (byte)49);
        }

        foreach (var foe in _foes)
        {
            if (!foe.Alive)
            {
                continue;
            }

            // A hit flashes by swapping the BANK for four frames, which costs
            // nothing: the tile never changes, only what colours it.
            var bank = foe.Flash > 0 ? _flashBank : foe.Polarity == 0 ? _hotBank : _coldBank;

            if (foe.Kind == Kind.Boss)
            {
                for (var y = 0; y < 2; y++)
                {
                    for (var x = 0; x < 2; x++)
                    {
                        // The quarter is drawn with its rounded corner at the
                        // TOP LEFT, so each quadrant flips AWAY from centre to
                        // put that corner on the outside. Flipping toward centre
                        // — which this did — turns every rounded corner inward,
                        // they cancel, and the boss comes out a solid square
                        // with a decorative hole in it.
                        chip.Spr(_bossTile, (int)foe.X + x * 16 - 8, (int)foe.Y + y * 16 - 8,
                            flipX: x == 1, flipY: y == 1, bank: bank);
                    }
                }

                continue;
            }

            var tile = foe.Kind switch
            {
                Kind.Drone => _droneTile,
                Kind.Weaver => _weaverTile,
                _ => _turretTile
            };

            chip.Spr(tile, (int)foe.X, (int)foe.Y, bank: bank);
        }

        foreach (var shot in _shots)
        {
            if (shot.Alive)
            {
                chip.Spr(_bolt, (int)shot.X, (int)shot.Y, bank: shot.Polarity == 0 ? _hotBank : _coldBank,
                    blend: Blend.Add);
            }
        }

        if (_state == State.Play && (_mercy == 0 || chip.Frame % 8 < 5))
        {
            chip.Spr(_flame[chip.Frame / 3 % _flame.Length], (int)_shipX, (int)_shipY + 11, blend: Blend.Add);

            // The phase advances every frame while the ship's POSITION moves in
            // whole pixels — the surface crawls an eighth of a pixel at a time
            // under a silhouette that does not.
            chip.Spr(_hull[chip.Frame % Phases], (int)_shipX, (int)_shipY,
                bank: _polarity == 0 ? _hotBank : _coldBank);
        }

        foreach (var burst in _bursts)
        {
            if (burst.Alive)
            {
                // An explosion EMITS, and now it also COMPUTES: one material,
                // phase-aligned to the burst's birth, torn differently at
                // every position and moment. Nothing here was ever stored.
                // The material's cycle is ~22 frames; the phase pins the
                // cycle's start to the frame this burst was born.
                if (burst.Phase < 0)
                {
                    burst.Phase = (22 - chip.Frame % 22) % 22;
                }

                var side = burst.Big ? 48 : 28;
                chip.SprS(_burstFill, burst.X + 8 - side / 2, burst.Y + 8 - side / 2, side,
                    burst.Phase, Blend.Add);
            }
        }

        DrawHud(chip);
    }

    /// <summary>Scroll offset for a layer climbing at <paramref name="rate"/> pixels a frame.</summary>
    private static int Drift(int frame, double rate)
    {
        var span = Rows * Cell;
        return (span - (int)(frame * rate) % span) % span;
    }

    private void DrawHud(Chip chip)
    {
        foreach (var pop in _pops)
        {
            if (pop.Alive)
            {
                chip.PrintSmall(pop.Value.ToString(), pop.X, pop.Y - (40 - pop.Life) / 4,
                    (byte)(pop.Value >= 300 ? 30 : 3));
            }
        }

        // The panel belongs to a game in progress. Leaving it up over the
        // attract screen makes a title card look like a paused match.
        if (_state is State.Play or State.Dying)
        {
            chip.PrintSmall($"SCORE {_score,7}", 4, 22, 1);
            chip.PrintSmall($"BEST  {Math.Max(_best, _score),7}", 4, 30, 3);

            for (var i = 0; i < _lives; i++)
            {
                chip.Rect(6 + i * 8, 40, 5, 5, 24);
            }

            var bar = _charge * 60 / ReleaseAt;
            chip.Rect(ScreenW - 68, 23, 62, 6, 6, fill: false);

            if (bar > 0)
            {
                chip.Rect(ScreenW - 67, 24, bar, 4, _polarity == 0 ? (byte)29 : (byte)49);
            }

            chip.PrintSmall(_polarity == 0 ? "HOT" : "COLD", ScreenW - 34, 32,
                _polarity == 0 ? (byte)24 : (byte)48);

            if (_charge >= ReleaseAt)
            {
                chip.PrintSmall("START RELEASES", ScreenW - 92, 40, (byte)(chip.Frame % 20 < 10 ? 30 : 5));
            }
        }

        if (_state == State.Play && (_chainCount > 0 || _chainGlow > 0))
        {
            var colour = _chainGlow > 0 ? (byte)30 : _chainColour == 0 ? (byte)24 : (byte)48;
            var label = _chainGlow > 0 ? "CHAIN!" : $"CHAIN {_chainCount}/{ChainLength}";
            chip.PrintSmall(label, ScreenW / 2 - 26, 22, colour);

            if (_chainsMade > 0)
            {
                chip.PrintSmall($"x{_chainsMade}", ScreenW / 2 + 26, 22, 30);
            }
        }

        switch (_state)
        {
            case State.Attract:
                chip.PrintCentered("IKARO", 52, 24);
                chip.PrintSmallCentered("YOUR COLOUR FEEDS YOU. THE OTHER KILLS.", 82, 1);
                chip.PrintSmallCentered("SHOOT THE OPPOSITE COLOUR FOR DOUBLE DAMAGE", 96, 3);
                chip.PrintSmallCentered("THREE KILLS OF ONE COLOUR PAYS TRIPLE", 106, 3);
                chip.PrintSmallCentered("A FIRES    B SWAPS    START RELEASES", 124, 1);
                chip.PrintSmallCentered("THE HULL IS WOVEN, NOT DRAWN", 146, 49);
                chip.PrintSmallCentered("PRESS A", 166, (byte)(chip.Frame % 40 < 24 ? 30 : 6));
                break;

            case State.Dying:
                if (_dyingFor > 40)
                {
                    chip.PrintSmallCentered(_lives > 0 ? "SHIP LOST" : "NO SHIPS LEFT", 100, 19);
                }

                break;

            case State.Over:
                chip.PrintCentered("GAME OVER", 84, 19);
                chip.PrintSmallCentered($"SCORE {_score}", 108, 1);
                chip.PrintSmallCentered($"WAVE {_wave + 1}   CHAINS {_chainsMade}", 118, 3);
                chip.PrintSmallCentered("PRESS A", 142, (byte)(chip.Frame % 40 < 24 ? 30 : 6));
                break;
        }
    }
}
