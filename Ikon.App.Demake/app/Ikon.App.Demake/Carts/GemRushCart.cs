namespace Ikon.App.Demake;

/// <summary>
/// Launch cart #1 (Mode S): a 60-second gem scramble for 1–4 pads. Run around
/// the arena, grab gems, most gems when the clock hits zero wins. All four
/// player colorways are ONE blob tile drawn through four palette banks.
/// </summary>
public sealed class GemRushCart : Cart
{
    private const int RoundTicks = 60 * Demake64.TicksPerSecond;
    private const int GemTarget = 5;
    private const float Speed = 1.6f;

    private static readonly byte[] PadColors = [Ink.Teal, Ink.Coral, Ink.Amber, Ink.Pink];

    private static readonly string[] Arena =
    [
        "########################",
        "#......................#",
        "#......................#",
        "#.....##........##.....#",
        "#......................#",
        "#......................#",
        "#..........##..........#",
        "#..........##..........#",
        "#......................#",
        "#......................#",
        "#.....##........##.....#",
        "#......................#",
        "#......................#",
        "########################"
    ];

    private readonly ushort _floorA;
    private readonly ushort _floorB;
    private readonly int _wall;
    private readonly int _gem;
    private readonly int _blob;
    private readonly int[] _playerBanks = new int[Demake64.MaxPads];
    private readonly ushort[] _map;
    private readonly PlayerState[] _players = new PlayerState[Demake64.MaxPads];
    private readonly List<(int X, int Y)> _gems = [];
    private readonly List<(int X, int Y, int Phase)> _sparks = [];
    private ushort _sparkFill;
    private readonly int[] _best = new int[Demake64.MaxPads];
    private readonly bool[] _bestLoaded = new bool[Demake64.MaxPads];
    private int _ticksLeft = RoundTicks;
    private bool _roundOver;
    private bool _saidGo;
    private int _blipFrames;

    public GemRushCart()
    {
        var envBank = AddBank(".123567");
        var gemBank = AddBank(".rpnm");
        // The pickup flash: an expanding hollow ring on a phase-aligned
        // 16-frame cycle — sparkle without a sprite sheet.
        _sparkFill = Material(gemBank,
            "t\nmul 3.7\nfrac\nmul 0.27\nst v3\n"
            + "rad\nmul 2\nst v1\n"
            + "ld v3\nmul 3\nadd 0.15\nsub v1\nabs\nmul -3.9\nadd 0.99\nst v2\n"
            + "ld v3\nmul -3.5\nadd 0.99\nmul v2\nramp ..pm dither 0.1 probes 1\n");
        _playerBanks[0] = AddBank(".7k0g");
        _playerBanks[1] = AddBank($".7{Ink.Char("#EA4F36")}0{Ink.Char("#AE2334")}");
        _playerBanks[2] = AddBank($".7{Ink.Char("#F9C22B")}0{Ink.Char("#F79617")}");
        _playerBanks[3] = AddBank($".7{Ink.Char("#ED8099")}0{Ink.Char("#CF657F")}");

        // The board is WOVEN: each checker square a soft felt evaluated at
        // world coordinates, so the cloth never repeats. The checker itself
        // survives — it is what makes distances readable mid-dash.
        var feltA = Ink.Ramp("#0F3D38", 4);
        var feltABank = AddBank("." + feltA);
        _floorA = Material(feltABank,
            "fbm 11 seed 3 oct 2 gain 0.5 period 13\nmul 0.2\nadd 0.55\n"
            + $"ramp {feltA} dither 0.35 probes 1\n");

        var feltB = Ink.Ramp("#165A4C", 4);
        var feltBBank = AddBank("." + feltB);
        _floorB = Material(feltBBank,
            "fbm 11 seed 8 oct 2 gain 0.5 period 13\nmul 0.2\nadd 0.55\n"
            + $"ramp {feltB} dither 0.35 probes 1\n");

        _wall = AddTile(envBank,
            "5555555555555555",
            "5666666666666667",
            "5666666666666667",
            "5666666666666667",
            "5666666666666667",
            "5666666666666667",
            "5666666666666667",
            "5666666666666667",
            "5666666666666667",
            "5666666666666667",
            "5666666666666667",
            "5666666666666667",
            "5666666666666667",
            "5666666666666667",
            "5666666666666667",
            "7777777777777777");

        _gem = AddTile(gemBank,
            "................",
            ".....rppppr.....",
            "....rpnnnnpr....",
            "...rpnnnnnnpr...",
            "..rpnnnnnnnnpr..",
            ".rpnnnmmmmnnnpr.",
            "rpnnnmmmmmmnnnpr",
            "rpnnmmmmmmmmnnpr",
            "rppnmmmmmmmmnppr",
            ".rppnmmmmmmnppr.",
            "..rppnmmmmnppr..",
            "...rppnmmnppr...",
            "....rppnmppr....",
            ".....rppppr.....",
            "......rppr......",
            ".......rr.......");

        _blob = AddTile(_playerBanks[0],
            "................",
            ".....777777.....",
            "....7kkkkkk7....",
            "...7kkkkkkkk7...",
            "..7kkkkkkkkkk7..",
            "..7kk07kk07kk7..",
            "..7kk07kk07kk7..",
            "..7kkkkkkkkkk7..",
            "..7kkgkkkkgkk7..",
            "..7kkkkkkkkkk7..",
            "..7kkkkkkkkkk7..",
            "...7kkkkkkkk7...",
            "....7kkkkkk7....",
            ".....777777.....",
            "....77....77....",
            "................");

        _map = new ushort[MapWidth * MapHeight];

        for (var y = 0; y < MapHeight; y++)
        {
            for (var x = 0; x < MapWidth; x++)
            {
                _map[y * MapWidth + x] = Arena[y][x] == '#'
                    ? (ushort)_wall
                    : (x + y) % 2 == 0 ? (ushort)_floorA : (ushort)_floorB;
            }
        }
    }

    public override string Id => "gemrush";

    public override string Title => "GEM RUSH";


    public override string Blurb => "SIXTY SECONDS. GRAB MORE GEMS THAN YOUR FRIENDS.";

    public override ushort[][] MapLayers => [_map];

    public override int MapWidth => 24;

    public override int MapHeight => 14;

    public override void Init(Chip chip)
    {
        (int X, int Y)[] corners = [(24, 24), (280, 24), (24, 140), (280, 140)];

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            _players[pad] = new PlayerState { X = corners[pad].X, Y = corners[pad].Y };
        }

        for (var i = 0; i < GemTarget; i++)
        {
            SpawnGem(chip);
        }
    }

    public override void Update(Chip chip)
    {
        if (chip.ConnectedPads == 0)
        {
            return;
        }

        if (!_saidGo)
        {
            _saidGo = true;
            chip.Say("READY GO");
        }

        // Pickup blip: a rising pulse arpeggio, re-asserted while it rings.
        if (_blipFrames > 0)
        {
            chip.Pulse(0, 900 + (8 - _blipFrames) * 140, 40 + _blipFrames * 12, duty: 1);
            _blipFrames--;
        }

        if (_roundOver)
        {
            for (var pad = 0; pad < Demake64.MaxPads; pad++)
            {
                if (chip.BtnP(pad, Pad.Start))
                {
                    ResetRound(chip);
                }
            }

            return;
        }

        _ticksLeft--;

        if (_ticksLeft <= 0)
        {
            _roundOver = true;
            chip.Say("TIME UP");

            // Scores post to the arcade table; a new personal best lands in the
            // player's 256 bytes of SRAM.
            for (var pad = 0; pad < Demake64.MaxPads; pad++)
            {
                if (!chip.IsConnected(pad) || _players[pad].Score <= 0)
                {
                    continue;
                }

                chip.PostScore(pad, _players[pad].Score);

                if (_players[pad].Score > _best[pad])
                {
                    _best[pad] = _players[pad].Score;
                    chip.Save(pad, [(byte)(_best[pad] & 0xFF), (byte)(_best[pad] >> 8)]);
                }
            }

            return;
        }

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            if (!chip.IsConnected(pad))
            {
                _bestLoaded[pad] = false;
                continue;
            }

            if (!_bestLoaded[pad])
            {
                var save = chip.Load(pad);
                _best[pad] = save[0] | save[1] << 8;
                _bestLoaded[pad] = true;
            }

            var player = _players[pad];
            var dx = (chip.Btn(pad, Pad.Right) ? Speed : 0) - (chip.Btn(pad, Pad.Left) ? Speed : 0);
            var dy = (chip.Btn(pad, Pad.Down) ? Speed : 0) - (chip.Btn(pad, Pad.Up) ? Speed : 0);

            if (dx != 0)
            {
                player.Facing = dx < 0;
            }

            MoveAxis(player, dx, 0);
            MoveAxis(player, 0, dy);

            for (var g = _gems.Count - 1; g >= 0; g--)
            {
                var (gx, gy) = _gems[g];
                var cx = gx * Demake64.TileSize + 8;
                var cy = gy * Demake64.TileSize + 8;

                if (Math.Abs(player.X - cx) < 11 && Math.Abs(player.Y - cy) < 11)
                {
                    _gems.RemoveAt(g);
                    player.Score++;
                    _blipFrames = 8;
                    _sparks.Add((cx - 12, cy - 12, -1));
                    SpawnGem(chip);
                }
            }
        }
    }

    public override void Draw(Chip chip)
    {
        chip.Cls(Ink.Night);
        chip.Layer(0);

        foreach (var (gx, gy) in _gems)
        {
            var bob = (int)(Math.Sin((chip.Frame + gx * 13 + gy * 7) * 0.1) * 2);
            chip.Spr(_gem, gx * Demake64.TileSize, gy * Demake64.TileSize + bob);
        }

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            if (!chip.IsConnected(pad))
            {
                continue;
            }

            var player = _players[pad];
            chip.Spr(_blob, (int)player.X - 8, (int)player.Y - 8, player.Facing, bank: _playerBanks[pad]);
        }

        // Sparks live one ring cycle (~17 frames) and are gone; the material
        // is phase-aligned to each pickup's moment. Phase packs the cycle
        // alignment in the high byte and the age in the low. Drawn after the
        // actors: a command before CLS is wiped the frame it is born.
        for (var i = _sparks.Count - 1; i >= 0; i--)
        {
            var spark = _sparks[i];

            if (spark.Phase < 0)
            {
                spark = (spark.X, spark.Y, (17 - chip.Frame % 17) % 17 << 8);
            }

            var age = (spark.Phase & 0xFF) + 1;

            if (age > 17)
            {
                _sparks.RemoveAt(i);
                continue;
            }

            _sparks[i] = (spark.X, spark.Y, spark.Phase & ~0xFF | age);
            chip.SprS(_sparkFill, spark.X, spark.Y, 24, spark.Phase >> 8, Blend.Add);
        }

        DrawHud(chip);

        if (chip.ConnectedPads == 0)
        {
            chip.PrintCentered("DEMAKE 64", 70, Ink.White);
            chip.PrintCentered("PRESS ANY BUTTON TO GRAB A PAD", 86, Ink.Sky);
        }
        else if (_roundOver)
        {
            // Centred for this screen, not the 320x180 the box was drawn on.
            var boxX = (Demake64.Width - 200) / 2;
            var boxY = (Demake64.Height - 46) / 2 - 6;
            chip.Rect(boxX, boxY, 200, 46, Ink.Night, fill: true);
            chip.Rect(boxX, boxY, 200, 46, Ink.Sun, fill: false);
            chip.PrintCentered(WinnerText(chip), boxY + 10, Ink.Sun);
            chip.PrintCentered("PRESS START", boxY + 28, Ink.White);

            var bests = new List<string>();

            for (var pad = 0; pad < Demake64.MaxPads; pad++)
            {
                if (chip.IsConnected(pad) && _best[pad] > 0)
                {
                    bests.Add($"P{pad + 1} BEST {_best[pad]}");
                }
            }

            if (bests.Count > 0)
            {
                chip.PrintCentered(string.Join("  ", bests), 118, Ink.Sky);
            }
        }
    }

    private void DrawHud(Chip chip)
    {
        var seconds = Math.Max(0, _ticksLeft / Demake64.TicksPerSecond);
        chip.Print($"{seconds,2}", 186, 3, seconds <= 10 ? Ink.Coral : Ink.White);

        // P1/P2 left of the centered clock, P3/P4 right of it.
        int[] hudX = [8, 62, 264, 318];

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            if (!chip.IsConnected(pad))
            {
                continue;
            }

            chip.Print($"P{pad + 1} {_players[pad].Score,2}", hudX[pad], 3, pad == 0 ? Ink.Mint : PadColors[pad]);
        }
    }

    private string WinnerText(Chip chip)
    {
        var best = -1;
        var bestPad = -1;
        var tie = false;

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            if (!chip.IsConnected(pad))
            {
                continue;
            }

            if (_players[pad].Score > best)
            {
                best = _players[pad].Score;
                bestPad = pad;
                tie = false;
            }
            else if (_players[pad].Score == best)
            {
                tie = true;
            }
        }

        if (bestPad < 0 || tie)
        {
            return "DRAW!";
        }

        return $"P{bestPad + 1} WINS WITH {best} {(best == 1 ? "GEM" : "GEMS")}!";
    }

    private void ResetRound(Chip chip)
    {
        _ticksLeft = RoundTicks;
        _roundOver = false;
        chip.Say("GO");
        _gems.Clear();

        foreach (var player in _players)
        {
            player.Score = 0;
        }

        Init(chip);
    }

    private void SpawnGem(Chip chip)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var x = chip.Rnd.Next(1, MapWidth - 1);
            var y = chip.Rnd.Next(1, MapHeight - 1);

            if (_map[y * MapWidth + x] == _wall || _gems.Contains((x, y)))
            {
                continue;
            }

            _gems.Add((x, y));
            return;
        }
    }

    private void MoveAxis(PlayerState player, float dx, float dy)
    {
        var nx = Math.Clamp(player.X + dx, 8, Demake64.Width - 8);
        var ny = Math.Clamp(player.Y + dy, 8, Demake64.Height - 8);

        if (!HitsWall(nx, ny))
        {
            player.X = nx;
            player.Y = ny;
        }
    }

    private bool HitsWall(float cx, float cy)
    {
        const int half = 6;
        int[] xs = [(int)(cx - half), (int)(cx + half)];
        int[] ys = [(int)(cy - half), (int)(cy + half)];

        foreach (var px in xs)
        {
            foreach (var py in ys)
            {
                var tx = px / Demake64.TileSize;
                var ty = py / Demake64.TileSize;

                if (tx < 0 || ty < 0 || tx >= MapWidth || ty >= MapHeight)
                {
                    return true;
                }

                if (_map[ty * MapWidth + tx] == _wall)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private sealed class PlayerState
    {
        public float X;
        public float Y;
        public int Score;
        public bool Facing;
    }
}
