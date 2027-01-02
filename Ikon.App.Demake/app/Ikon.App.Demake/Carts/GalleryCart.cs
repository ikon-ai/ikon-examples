namespace Ikon.App.Demake;

/// <summary>
/// GALLERY: ten pictures, one per thing only THIS machine does.
///
/// The style lab proves mechanisms side by side; this cart proves the look —
/// the living print. Every scene is a full composition: continuous fields
/// blended in true colour, turned into the console's 64 colours once at the glass, with the
/// dither weave as the grain. Nothing here is a texture and nothing repeats;
/// a scene is seven registers pointed at seven programs, which is why LEFT
/// and RIGHT can rewire the whole picture in one frame.
/// </summary>
public sealed class GalleryCart : Cart
{
    private const int Cols = 24;
    private const int Rows = 14;

    public override string Id => "gallery";

    public override string Title => "GALLERY";

    public override string Blurb => "TEN MOVING PICTURES. LEFT AND RIGHT TURN THE PAGE.";

    public override int MapWidth => Cols;

    public override int MapHeight => Rows;

    public override LayerSpec[] Layers
    {
        get
        {
            var scene = _scenes[_scene];
            var specs = new LayerSpec[8];
            specs[0] = LayerSpec.Region(_coast);

            for (var i = 1; i < 8; i++)
            {
                specs[i] = i - 1 < scene.Fills.Length ? scene.Fills[i - 1] : LayerSpec.Tiles([]);
            }

            return specs;
        }
    }

    /// <summary>One picture: layers 1..7, their blends, their drift per frame.</summary>
    private sealed record Scene(
        string Name,
        byte Clear,
        LayerSpec[] Fills,
        Blend[] Blends,
        (double X, double Y)[] Drift);

    private readonly ushort[] _coast = new ushort[Cols * Rows];
    private readonly List<Scene> _scenes = [];
    private int _scene;
    private ushort _sunFill;
    private ushort _planetFill;
    private ushort _kelpFill;
    private ushort _rainFill;
    private ushort _cloudFill;

    public GalleryCart()
    {
        PaintCoastRegion();
        BakeAurora();
        BakeDunes();
        BakeLava();
        BakeNebula();
        BakeKelp();
        BakeGlass();
        BakeStormCoast();
        BakeMistForest();
        BakeCityRain();
        BakeMorningHills();
    }

    public override void Init(Chip chip)
    {
    }

    public override void Update(Chip chip)
    {
        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            if (chip.BtnP(pad, Pad.Right) || chip.BtnP(pad, Pad.A))
            {
                _scene = (_scene + 1) % _scenes.Count;
            }
            else if (chip.BtnP(pad, Pad.Left) || chip.BtnP(pad, Pad.B))
            {
                _scene = (_scene + _scenes.Count - 1) % _scenes.Count;
            }
        }
    }

    public override void Draw(Chip chip)
    {
        var scene = _scenes[_scene];
        chip.Cls(scene.Clear);

        // Registers are re-asserted EVERY frame, like scroll and blend: a
        // frame is allowed to drop, and the next one must fully restate the
        // picture. Sending meta only on change left a scene switch at the
        // mercy of one datagram.
        var specs = Layers;

        for (var i = 1; i < 8; i++)
        {
            chip.LayerMeta(i, specs[i]);
            // Trim is its own register set; the scene that wants a dressed
            // edge restates it below.
            chip.LayerTrim(i, 0, 0);
        }

        for (var i = 0; i < scene.Fills.Length; i++)
        {
            if (scene.Fills[i].Kind != 1)
            {
                continue;
            }

            var drift = i < scene.Drift.Length ? scene.Drift[i] : (X: 0.0, Y: 0.0);
            chip.LayerBlend(i + 1, i < scene.Blends.Length ? scene.Blends[i] : Blend.Opaque);
            chip.Layer(i + 1, (int)(chip.Frame * drift.X), (int)(chip.Frame * drift.Y));
        }

        // BEND demos — one camera register drives the hills' three depths;
        // the nebula breathes by scale; the window turns by angle. All of it
        // is registers: the materials never change.
        if (scene.Name == "MORNING HILLS")
        {
            chip.Bend(0, chip.Frame * 0.6, 0);
            chip.Bend(1, 0, 0, ratio: 0.15, derived: true);
            chip.Bend(2, 0, 0, ratio: 0.35, derived: true);
            chip.Bend(3, 0, 0, ratio: 1, derived: true);
            // One cloud lives in the WORLD, at the sky's depth: its anchor
            // goes through bend 1's inverse, so the camera carries it past
            // while its siblings drift on their own clocks.
            chip.SprS(_cloudFill, 300, 16, 56, 2800, Blend.Opaque, bend: 1);
        }
        else if (scene.Name == "NEBULA")
        {
            chip.Bend(0, 0, 0, scale: 1 + Math.Sin(chip.Frame * 0.01) * 0.06);
        }
        else if (scene.Name == "STAINED GLASS")
        {
            chip.Bend(0, 0, 0, angle: chip.Frame * 0.0003);
        }

        if (scene.Name == "STORM COAST")
        {
            // The goal-piece: surf as TRIM — an ink band breathing along the
            // region's curved coastline, its width pulsing with the sea.
            var surf = (int)(30 + Math.Sin(chip.Frame * 0.06) * 10);
            chip.LayerTrim(2, surf, 6, orn: 30, period: 2);
            // And the FORMS proof: a depth charge. A subtract disc expands
            // through sea, land and rain — the crater is a register, its rim
            // is a boundary, and TRIM dresses it white as it grows.
            var pulse = chip.Frame % 240 / 240.0;
            chip.Form(0, FormShape.Disc, FormOp.Subtract, 150, 110, r: 10 + pulse * 90,
                layers: (1 << 1) | (1 << 2) | (1 << 4));
            chip.LayerTrim(1, 22, 6);
        }

        DrawSprites(chip);

        chip.Rect(0, Demake64.Height - 15, Demake64.Width, 15, Ink.Night);
        chip.PrintSmall($"{scene.Name}  {_scene + 1}/{_scenes.Count}", 4, Demake64.Height - 10, Ink.Paper);
        chip.PrintSmall("LEFT RIGHT CHANGES PICTURE", 184, Demake64.Height - 10, Ink.Grey);
    }

    private void DrawSprites(Chip chip)
    {
        foreach (var sprite in SceneSprites(chip.Frame / 60.0) ?? [])
        {
            chip.SprS(sprite.Fill, sprite.X, sprite.Y, sprite.Size, sprite.Phase, sprite.Blend);
        }
    }

    private readonly record struct Drifter(ushort Fill, int X, int Y, int Size, int Phase, Blend Blend);

    /// <summary>The scene's computed sprites at a moment.</summary>
    private Drifter[]? SceneSprites(double time) => _scenes[_scene].Name switch
    {
        "DUNES AT DUSK" => [new Drifter(_sunFill, 250, 84, 64, 0, Blend.Add)],
        "NEBULA" => [new Drifter(_planetFill, 268, 34, 64, 0, Blend.Opaque)],
        // Clouds are OBJECTS, not sky texture: wide local-frame puffs adrift
        // on their own clocks, wrapping the screen.
        "MORNING HILLS" =>
        [
            new Drifter(_cloudFill, (int)(time * 5) % 448 - 64, 18, 64, 0, Blend.Opaque),
            new Drifter(_cloudFill, (int)(time * 3.4 + 170) % 448 - 64, 44, 56, 700, Blend.Opaque),
            new Drifter(_cloudFill, (int)(time * 4.2 + 320) % 448 - 64, 8, 48, 1400, Blend.Opaque),
        ],
        "KELP FOREST" =>
        [
            new Drifter(_kelpFill, 34, 118, 60, 0, Blend.Opaque),
            new Drifter(_kelpFill, 70, 140, 44, 900, Blend.Opaque),
            new Drifter(_kelpFill, 128, 112, 64, 300, Blend.Opaque),
            new Drifter(_kelpFill, 206, 132, 52, 1500, Blend.Opaque),
            new Drifter(_kelpFill, 292, 116, 62, 600, Blend.Opaque),
            new Drifter(_kelpFill, 330, 146, 40, 2100, Blend.Opaque),
        ],
        _ => null,
    };

    /// <summary>
    /// The one region map every scene shares: a curved coastline, sea to the
    /// north-west. Only STORM COAST reads it; a region layer costs nothing to
    /// the scenes that ignore it.
    /// </summary>
    private void PaintCoastRegion()
    {
        for (var y = 0; y < Rows; y++)
        {
            for (var x = 0; x < Cols; x++)
            {
                var nx = x / (double)Cols;
                var ny = y / (double)Rows;
                var d = nx * 0.62 + ny * 0.55
                    + Math.Sin(nx * Math.Tau * 1.1) * 0.10
                    + Math.Sin(ny * Math.Tau * 1.6 + 1.7) * 0.07;
                _coast[y * Cols + x] = (ushort)(d < 0.58 ? 0 : d < 0.72 ? 1 : 2);
            }
        }
    }

    /// <summary>Indigo night, sparse stars, curtains of light on Add.</summary>
    private void BakeAurora()
    {
        var bank = AddBank(".7rxs6tvgkhc0m2e");
        var sky = Material(bank,
            "cells 12 seed 9 jitter 1 period 30\nmul -3.9\nmul 3.9\nmul 2.6\nadd 0.99\nstep 0.55\nmul 0.9\nst v1\n"
            + "y\nmul 0.0625\nmul 0.375\nadd 0.05\nmax v1\nramp 77rrxxs0 dither 0.18\n");
        var curtain = Material(bank,
            "t\nmul 0.05\nst v0\n"
            + "y\nmul 0.008\nadd v0\nst v0\n"
            + "t\nmul 0.09\ndx\n"
            + "fbm 6 seed 11 oct 2 gain 0.5 period 30\nmul 0.12\nadd v0\nst v0\n"
            + "x\nmul 0.06\nadd v0\nsin\nabs\nmul -1\nadd 0.99\nst v1\n"
            + "ld v1\nmul v1\nmul v1\nst v1\n"
            + "y\nmul 0.0625\nmul -1.6\nadd 0.99\nmul v1\nramp ..ggkkhv dither 0.25\n");
        var ground = Material(bank,
            "x\nmul 0.05\nsin\nmul 0.03\nst v1\n"
            + "x\nmul 0.21\nsin\nmul 0.011\nadd v1\nst v1\n"
            + "y\nmul 0.0625\nsub v1\nsub 0.72\nst v2\n"
            + "ld v2\nstep 0.002\nst v3\n"
            + "ld v2\nmul 3.9\nmul 2\nadd 0.3\nmul v3\nramp .x777 dither 0.1\n");
        _scenes.Add(new Scene(
            "AURORA NIGHT",
            Ink.Night,
            [LayerSpec.Surface(sky), LayerSpec.Surface(curtain), LayerSpec.Surface(ground)],
            [Blend.Opaque, Blend.Add, Blend.Opaque],
            [(0, 0), (0, 0), (0, 0)]));
    }

    /// <summary>Stacked sine ridges at dusk; the sun is a computed sprite.</summary>
    private void BakeDunes()
    {
        var bank = AddBank(".+/FTPWVB4EKy9O0");
        var sky = Material(bank,
            "y\nmul 0.0625\nmul 1.56\nramp +++///FFTTPP dither 0.35\n");
        var far = Material(bank,
            "x\nmul 0.045\nsin\nmul 0.06\nst v1\n"
            + "x\nmul 0.11\nsin\nmul 0.03\nadd v1\nst v1\n"
            + "y\nmul 0.0625\nsub v1\nsub 0.55\nst v2\n"
            + "ld v2\nstep 0.002\nst v3\n"
            + "ld v2\nmul 3.9\nmul 2\nadd 0.2\nmul v3\nramp .VB444 dither 0.15\n");
        var near = Material(bank,
            "x\nmul 0.03\nsin\nmul 0.09\nst v1\n"
            + "x\nmul 0.13\nsin\nmul 0.02\nadd v1\nst v1\n"
            + "y\nmul 0.0625\nsub v1\nsub 0.72\nst v2\n"
            + "ld v2\nstep 0.002\nst v3\n"
            + "x\nmul 0.4\nsin\nmul 0.02\nadd 0.16\nadd v2\nadd v2\nadd v2\nmul v3\nramp .9EKyy dither 0.18\n");
        _sunFill = Material(bank,
            "rad\nmul 2\nmul -0.9\nadd 0.99\nmul 0.9\nramp .TTPWW0 dither 0.15 probes 1\n");
        _scenes.Add(new Scene(
            "DUNES AT DUSK",
            Ink.Night,
            [LayerSpec.Surface(sky), LayerSpec.Surface(far), LayerSpec.Surface(near)],
            [Blend.Opaque, Blend.Opaque, Blend.Opaque],
            [(0.05, 0), (0.15, 0), (0.4, 0)]));
    }

    /// <summary>Black crust, glowing cracks from the same lattice, creeping.</summary>
    private void BakeLava()
    {
        var bank = AddBank(".q76DLRQFUTWK0J8");
        var crust = Material(bank,
            "t\nmul 0.04\ndx\n"
            + "fbm 4 seed 9 oct 3 gain 0.5 period 26\nsub 0.5\nabs\nmul -3.9\nmul 1.8\nadd 0.99\nst v1\n"
            + "ld v1\nmul v1\nmul v1\nst v1\n"
            + "fbm 2 seed 30 oct 2 gain 0.5 period 26\nmul 0.2\nadd v1\n"
            + "ramp qqqq66666DDRQUW dither 0.15\n");
        var glow = Material(bank,
            "t\nmul 0.11\nsin\nmul 0.09\nadd 0.85\nst v3\n"
            + "t\nmul 0.04\ndx\n"
            + "fbm 4 seed 9 oct 3 gain 0.5 period 26\nsub 0.5\nabs\nmul -3.9\nmul 1.8\nadd 0.99\nst v1\n"
            + "ld v1\nmul v1\nmul v1\nmul v3\n"
            + "ramp ..........DQF dither 0.2\n");
        _scenes.Add(new Scene(
            "LAVA SEA",
            Ink.Night,
            [LayerSpec.Surface(crust), LayerSpec.Surface(glow)],
            [Blend.Opaque, Blend.Add],
            [(0, 0), (0, 0)]));
    }

    /// <summary>Warped fbm clouds, two star scales, a level-set planet.</summary>
    private void BakeNebula()
    {
        var bank = AddBank(".7qrxz+vwm0t2sy1");
        var field = Material(bank,
            "t\nmul 0.02\ndx\n"
            + "warp 1.6 by\nfbm 2 seed 4 oct 2 gain 0.5 period 26\ndo\n"
            + "fbm 3 seed 8 oct 3 gain 0.55 period 20\nend\n"
            + "sub 0.22\nmul 1.7\nramp 7777qqrxz+vm0 dither 0.28\n");
        var stars = Material(bank,
            "cells 8 seed 3 jitter 1 period 26\nmul -3.9\nmul 3.9\nmul 2\nadd 0.99\nst v1\n"
            + "cells 14 seed 12 jitter 1 period 26\nmul -3.9\nmul 3.9\nmul 3\nadd 0.99\nmax v1\n"
            + "step 0.55\nmul 0.85\nramp ....2m0 dither 0\n");
        _planetFill = Material(bank,
            "rad\nmul 2\nmul -1\nadd 0.95\nstep 0.002\nst v0\n"
            + "y\nmul 3.9\nsin\nmul 0.09\nadd 0.42\nst v2\n"
            + "x\nmul 0.7\nadd 0.4\nmul v2\nmul v0\nmul 2\nramp .rxx+vv1 dither 0.15 probes 1\n");
        _scenes.Add(new Scene(
            "NEBULA",
            Ink.Night,
            [LayerSpec.Surface(field), LayerSpec.Surface(stars)],
            [Blend.Opaque, Blend.Add],
            [(0, 0), (0, 0)]));
    }

    /// <summary>Depth gradient, light shafts on Add, kelp as computed sprites.</summary>
    private void BakeKelp()
    {
        var bank = AddBank(".pbogihckldnjqe0");
        var water = Material(bank,
            "y\nmul 0.0625\nst v0\n"
            + "ld v0\nsub 0.74\nstep 0.002\nst v3\n"
            + "ld v0\nmul 1.1\nadd 0.12\nst v1\n"
            + "noise 40 seed 21 period 26\nmul 0.07\nadd 0.75\nst v2\n"
            + "ld v3\nmul -1\nadd 0.99\nmul v1\nst v1\n"
            + "ld v2\nmul v3\nadd v1\nramp llkkggoppbqnje dither 0.3\n");
        var shafts = Material(bank,
            "t\nmul 0.05\ndx\n"
            + "x\nmul 0.09\nsin\nabs\nmul -1\nadd 0.99\nst v1\n"
            + "ld v1\nmul v1\nst v1\n"
            + "y\nmul 0.0625\nmul -1.1\nadd 0.99\nmul v1\nmul 0.55\nramp ...ggggk dither 0.5\n");
        _kelpFill = Material(bank,
            "t\nmul 0.4\nsin\nmul 0.06\nst v3\n"
            + "y\nmul 1.5\nadd v3\nsin\nmul 0.08\nadd 0.5\nst v2\n"
            + "x\nsub v2\nabs\nmul -3\nadd 0.99\nst v1\n"
            + "y\nmul 0.3\nadd 0.55\nmul v1\nst v1\n"
            + "ld v1\nstep 0.45\nmul v1\nramp ..bbihcc dither 0.15 probes 1\n");
        _scenes.Add(new Scene(
            "KELP FOREST",
            Ink.Night,
            [LayerSpec.Surface(water), LayerSpec.Surface(shafts)],
            [Blend.Opaque, Blend.Add],
            [(0, 0), (0.1, 0)]));
    }

    /// <summary>Posterized jewel patches, warped leading, one beam on Screen.</summary>
    private void BakeGlass()
    {
        var bank = AddBank(".q7JNs+gUdIzRW02");
        var jewel = Material(bank,
            "x\nmul 0.5\nfrac\nmul 2\nmul -1\ndx\n"
            + "y\nmul 0.5\nfrac\nmul 2\nmul -1\ndy\n"
            + "noise 12 seed 6 period 24\nramp JNs+gUdIzR dither 0\n");
        var leading = Material(bank,
            "warp 0.5 by\nfbm 6 seed 6 oct 2 gain 0.5 period 24\ndo\n"
            + "x\nmul 0.5\nfrac\nsub 0.5\nabs\nst v1\n"
            + "y\nmul 0.5\nfrac\nsub 0.5\nabs\nmax v1\nend\n"
            + "step 0.4\nmul 0.9\nramp .q dither 0\n");
        // The beam reads the SCREEN, not the world: when the window turns
        // beneath it, the light stays where the sun put it.
        var beam = Material(bank,
            "sx\nmul 0.04\nst v0\n"
            + "sy\nmul 0.0625\nmul 0.6\nadd v0\nfrac\nsub 0.5\nabs\nmul -3\nadd 0.99\nst v1\n"
            + "ld v1\nstep 0.78\nmul v1\nmul 0.35\nramp ..2W0 dither 0.2\n");
        _scenes.Add(new Scene(
            "STAINED GLASS",
            Ink.Night,
            [LayerSpec.Surface(jewel), LayerSpec.Surface(leading), LayerSpec.Surface(beam)],
            [Blend.Opaque, Blend.Opaque, Blend.Screen],
            [(0, 0), (0, 0), (0, 0)]));
    }

    /// <summary>The region put to work: swell, masked land, foam at the shore line, rain.</summary>
    private void BakeStormCoast()
    {
        var bank = AddBank(".rxs2t0mekgnpqOY");
        var sea = Material(bank,
            "t\nmul 0.25\ndx\n"
            + "y\nmul 0.55\nst v0\n"
            + "t\nmul 0.15\nadd v0\nst v0\n"
            + "cells 3 seed 7 jitter 1.4 period 26\nmul 1.9\nadd v0\nsin\nmul 0.4\nadd 0.38\nramp rrxxsss2t0 dither 0.25\n");
        // The wet band: the land darkens toward its own boundary — `edge`
        // is the coordinate, no second mask needed.
        var land = Material(bank,
            "edge\nmul -0.3\nadd 0.3\nst v1\n"
            + "fbm 8 seed 21 oct 2 gain 0.5 period 26\nmul 0.3\nadd 0.3\nsub v1\nramp nnqY dither 0.25\n");
        // Surf that TRAVELS: a wave in `along`, phased by t, fading with
        // `edge` — ornament flowing down the coastline, the boundary pair
        // doing what world-space waves never could.
        var foam = Material(bank,
            "t\nmul 0.7\nst v0\n"
            + "along\nmul 1.2\nsub v0\nsin\nmul 0.5\nadd 0.5\nst v1\n"
            + "edge\nmul -3.9\nadd 0.99\nmul v1\nstep 0.55\nmul 0.85\n"
            + "ramp ...e0 dither 0.3\n");
        var rain = Material(bank,
            "t\nmul 3.9\nst v0\n"
            + "x\nmul 2.2\nst v1\n"
            + "y\nmul 0.7\nadd v1\nadd v0\nfrac\nstep 0.96\nmul 0.8\nramp ..2 dither 0\n");
        _rainFill = rain;
        _scenes.Add(new Scene(
            "STORM COAST",
            Ink.Night,
            [
                LayerSpec.Surface(sea),
                LayerSpec.Surface(land, maskLayer: 0, maskSet: 1 << 2),
                LayerSpec.Surface(foam, maskLayer: 0, maskSet: 1 << 1),
                LayerSpec.Surface(rain),
            ],
            [Blend.Opaque, Blend.Opaque, Blend.Add, Blend.Screen],
            [(0, 0), (0, 0), (0, 0), (0, 0)]));
    }

    /// <summary>One stalk material, three parallax depths, fog by blend.</summary>
    private void BakeMistForest()
    {
        var bank = AddBank(".e2ufjZn7q64cmd0");
        var sky = Material(bank,
            "y\nmul 0.0625\nmul 0.9\nramp eeee2222uu dither 0.3\n");
        var stalks = Material(bank,
            "x\nmul 0.16\nfrac\nsub 0.5\nabs\nst v1\n"
            + "noise 10 seed 8 period 26\nmul 0.03\nst v2\n"
            + "ld v1\nmul -1\nadd 0.5\nsub v2\nst v1\n"
            + "ld v1\nstep 0.42\nst v3\n"
            + "ld v1\nmul 3.9\nadd 0.16\nmul v3\nramp .ZZjjnn77 dither 0.25\n");
        var mist = Material(bank,
            "t\nmul 0.07\ndx\n"
            + "fbm 3 seed 3 oct 2 gain 0.55 period 26\nmul 1.3\nadd 0.05\nst v1\n"
            + "y\nmul 0.0625\nsub 0.45\nabs\nmul -1.6\nadd 0.9\nmul v1\nramp ...ee dither 0.35\n");
        _scenes.Add(new Scene(
            "MIST FOREST",
            Ink.Night,
            [
                LayerSpec.Surface(sky),
                LayerSpec.Surface(stalks),
                LayerSpec.Surface(stalks),
                LayerSpec.Surface(stalks),
                LayerSpec.Surface(mist),
            ],
            [Blend.Opaque, Blend.Mix, Blend.Mix, Blend.Opaque, Blend.Screen],
            [(0, 0), (0.1, 0), (0.3, 0), (0.7, 0), (0.15, 0)]));
    }

    /// <summary>Quantized skyline, lit windows, neon smears in the wet street.</summary>
    private void BakeCityRain()
    {
        var bank = AddBank(".yz7NUTqQsxrmMG0");
        var sky = Material(bank,
            "y\nmul 0.0625\nmul 1.4\nramp 777yyyzzN dither 0.3\n");
        var skyline = Material(bank,
            "x\nmul 2\nfrac\nstep 0.72\nst v2\n"
            + "y\nmul 1.5\nfrac\nstep 0.76\nmul v2\nst v2\n"
            + "y\nmul 0.0625\nst v3\n"
            + "x\nfloor\nst v0\n"
            + "x\nsub v0\nmul -1\ndx\n"
            + "y\nmul -1\ndy\n"
            + "noise 24 seed 17 period 24\nmul 0.45\nadd 0.28\nst v1\n"
            + "ld v3\nadd v1\nstep 0.99\nst v0\n"
            + "ld v2\nmul v1\nmul 0.9\nadd 0.3\nmul v0\nramp .7777UU dither 0\n");
        var smear = Material(bank,
            "t\nmul 0.3\nst v2\n"
            + "y\nmul 2.9\nadd v2\nsin\nmul 0.2\nadd 0.8\nst v2\n"
            + "y\nmul 0.0625\nst v3\n"
            + "x\nfloor\nst v0\n"
            + "x\nsub v0\nmul -1\ndx\n"
            + "y\nmul -1\ndy\n"
            + "noise 24 seed 17 period 24\nst v1\n"
            + "ld v3\nsub 0.72\nmul 3.9\nmul v1\nmul v2\nramp ...UTMG dither 0.35\n");
        _scenes.Add(new Scene(
            "CITY RAIN",
            Ink.Night,
            [
                LayerSpec.Surface(sky),
                LayerSpec.Surface(skyline),
                LayerSpec.Surface(smear),
                LayerSpec.Surface(_rainFill),
            ],
            [Blend.Opaque, Blend.Opaque, Blend.Add, Blend.Screen],
            [(0.08, 0), (0.25, 0), (0.25, 0), (0, 0)]));
    }

    /// <summary>This console's reading of a platformer hillside — not a tile in sight.</summary>
    private void BakeMorningHills()
    {
        var bank = AddBank(".mte0cdhibsWU2Zj");
        var sky = Material(bank,
            "y\nmul 0.0625\nmul 0.5\nadd 0.06\nramp ttttmmm2 dither 0.3\n");
        _cloudFill = Material(bank,
            "x\nsub 0.5\nabs\nmul -1.4\nadd 0.99\nst v0\n"
            + "y\nsub 0.52\nabs\nmul -2.6\nadd 0.99\nmin v0\nst v0\n"
            + "t\nmul 0.03\ndx\n"
            + "fbm 4 seed 12 oct 2 gain 0.5 period 1\nmul 0.45\nadd v0\nsub 0.5\n"
            + "ramp ..ee000 dither 0.2 probes 1\n");
        var sea = Material(bank,
            "t\nmul 0.5\ndx\n"
            + "y\nmul 0.0625\nsub 0.40\nst v2\n"
            + "ld v2\nstep 0.002\nst v3\n"
            + "noise 80 seed 6 period 26\nstep 0.85\nmul 0.3\nst v1\n"
            + "ld v2\nmul 1.4\nadd 0.25\nadd v1\nmul v3\nramp .ttsss0 dither 0.2\n");
        var hill = Material(bank,
            "x\nmul 0.04\nsin\nmul 0.09\nst v1\n"
            + "x\nmul 0.09\nsin\nmul 0.04\nadd v1\nst v1\n"
            + "y\nmul 0.0625\nsub v1\nsub 0.62\nst v2\n"
            + "ld v2\nstep 0.002\nst v3\n"
            + "ld v2\nmul 3.9\nadd 0.15\nmul v3\nramp .iddchhiibb dither 0.12\n");
        _scenes.Add(new Scene(
            "MORNING HILLS",
            Ink.Night,
            [
                LayerSpec.Surface(sky, bend: 1),
                LayerSpec.Surface(sea, bend: 2),
                LayerSpec.Surface(hill, bend: 3),
            ],
            [Blend.Opaque, Blend.Opaque, Blend.Opaque],
            [(0, 0), (0, 0), (0, 0)]));
    }
}
