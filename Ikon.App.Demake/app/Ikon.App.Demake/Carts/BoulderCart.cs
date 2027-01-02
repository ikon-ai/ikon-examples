namespace Ikon.App.Demake;

/// <summary>
/// ROCKFALL — a full cave game: dig, drop boulders on things, collect the
/// quota before the clock runs out, reach the exit. Twelve caves, each
/// introducing one idea and then combining it with the last.
///
/// The cave is destructible, and a cart's tile map is static, so the world
/// cannot live in a map layer. Dirt is drawn with rects, which carry no budget,
/// and only the things that move take sprites — around eighty in a dense cave,
/// comfortably under the 128 IRIS will draw.
/// </summary>
public sealed class BoulderCart : Cart
{
    private const int CaveW = 40;
    private const int CaveH = 18;
    // Derived, not written down: these were 20x10 because the raster used to be
    // 320x180, and a hardcoded viewport silently shrinks the game the next time
    // the screen changes.
    private const int ViewCols = Demake64.Width / Tile;
    private const int ViewRows = (Demake64.Height - HudHeight) / Tile;
    private const int HudHeight = 20;
    private const int Tile = Demake64.TileSize;

    /// <summary>Frames between world updates — the slow, readable tick these games ran at.</summary>
    private const int TicksPerStep = 7;

    private const int DiamondScore = 25;
    private const int TimeBonus = 2;

    private enum Cell : byte
    {
        Empty,
        Dirt,
        Wall,
        Steel,
        Magic,
        Rock,
        Diamond,
        Exit,
        Player,
        Firefly,
        Butterfly,
        Boom,
        Amoeba,
    }

    private enum Phase
    {
        Title,
        Intro,
        Playing,
        Dying,
        Cleared,
        GameOver,
    }

    private readonly int _rockTile;
    private readonly int _diamondTile;
    private readonly int _wallTile;
    private readonly int _steelTile;
    private readonly int _playerTile;
    private readonly int _bugTile;
    private readonly int _exitTile;
    private readonly int _boomTile;

    private readonly int _rockBank;
    private readonly int _gemBank;
    private readonly int _wallBank;
    private readonly int _steelBank;
    private readonly int _playerBank;
    private readonly int _fireBank;
    private readonly int _flutterBank;
    private readonly int _exitBank;

    private readonly Cell[] _grid = new Cell[CaveW * CaveH];
    private readonly bool[] _falling = new bool[CaveW * CaveH];
    private int _shake;
    private readonly bool[] _moved = new bool[CaveW * CaveH];
    private readonly int[] _boomAge = new int[CaveW * CaveH];
    private readonly int[] _bugDir = new int[CaveW * CaveH];

    // The static world lives on a map layer: woven dirt, walls, the magic
    // wall and the door. The map is what the camera bend reads, so the thud
    // shake finally reaches the picture — sprites are only what moves.
    private readonly ushort[] _worldMap = MakeEmptyMap();
    private readonly ushort[] _mapShadow = new ushort[CaveW * CaveH];

    private static ushort[] MakeEmptyMap()
    {
        var map = new ushort[CaveW * CaveH];
        Array.Fill(map, (ushort)0xFFFF);
        return map;
    }
    private readonly ushort[] _dirtFills = new ushort[4];
    private readonly ushort _magicFill;
    private readonly ushort _magicIdleFill;
    private readonly ushort _amoebaFill;
    private readonly ushort _dustFill;
    private readonly ushort _sparkFill;
    private readonly List<(int X, int Y, int Kind, int Phase)> _pops = [];
    private readonly byte[][] _rockThemes = new byte[4][];
    private readonly byte[][] _wallThemes = new byte[4][];
    private int _amoebaSteps;

    private static readonly (int Dx, int Dy)[] Compass = [(0, -1), (1, 0), (0, 1), (-1, 0)];

    public override int MapWidth => CaveW;

    public override int MapHeight => CaveH;

    public override LayerSpec[] Layers => [LayerSpec.Tiles(_worldMap)];

    private Phase _phase = Phase.Title;
    private int _cave;
    private int _highestCave;
    private int _score;
    private int _bestScore;
    private int _lives;
    private int _collected;
    private int _quota;
    private int _timeLeft;
    private int _stepTick;
    private int _phaseTick;
    private int _playerX;
    private int _playerY;
    private int _facing = 1;
    private int _cameraX;
    private int _cameraY;
    private bool _exitOpen;
    private bool _magicActive;
    private int _magicTicks;
    private bool _saveLoaded;

    public BoulderCart()
    {
        ValidateCaves();
        _rockBank = AddBank(".3567");
        _gemBank = AddBank(".0mnp7");
        _wallBank = AddBank(".8AC7");
        _steelBank = AddBank(".35670");
        _playerBank = AddBank(".JV0K7");
        _fireBank = AddBank(".UQK07");
        _flutterBank = AddBank(".z+V07");
        _exitBank = AddBank(".YZf07");

        _rockTile = AddTile(_rockBank,
            "................",
            "....77777777....",
            "..776655556677..",
            ".76633333355667.",
            "7663333333355667",
            "7633333333335567",
            "7633333333355567",
            "7633333333555567",
            "7653333335555567",
            "7655333355555567",
            "7665533555555667",
            "7666555555556667",
            ".76665555556667.",
            "..776666666677..",
            "....77777777....",
            "................");

        _diamondTile = AddTile(_gemBank,
            "................",
            "......7777......",
            ".....700007.....",
            "....700mm007....",
            "...700mmnn007...",
            "..700mmnnnn007..",
            ".700mmnnnnnn007.",
            "700mmnnpppnnm007",
            "700mnnppppnnm007",
            ".70mmnnppppnm07.",
            "..70mmnnppnm07..",
            "...70mmnnpm07...",
            "....70mmnm07....",
            ".....70mm07.....",
            "......7007......",
            ".......77.......");

        _wallTile = AddTile(_wallBank,
            "7777777777777777",
            "7888888878888887",
            "78AAAAA87AAAAA87",
            "78AAAAA87AAAAA87",
            "7AAAAAAA7AAAAAA7",
            "7777777777777777",
            "8887888888887888",
            "AA878AAAAAA878AA",
            "AA878AAAAAA878AA",
            "AAA78AAAAAAA78AA",
            "7777777777777777",
            "7888888878888887",
            "78AAAAA87AAAAA87",
            "78AAAAA87AAAAA87",
            "7AAAAAAA7AAAAAA7",
            "7777777777777777");

        _steelTile = AddTile(_steelBank,
            "7777777777777777",
            "7000000000000007",
            "7033333333333307",
            "7035555555555307",
            "7035500000055307",
            "7035505555055307",
            "7035505555055307",
            "7035505555055307",
            "7035505555055307",
            "7035500000055307",
            "7035555555555307",
            "7033333333333307",
            "7000000000000007",
            "7777777777777777",
            "7666666666666667",
            "7777777777777777");

        _playerTile = AddTile(_playerBank,
            "................",
            "......7777......",
            ".....7JJJJ7.....",
            "....7JJJJJJ7....",
            "....7J0JJ0J7....",
            "....7JJJJJJ7....",
            "....7JJ00JJ7....",
            ".....7JJJJ7.....",
            "......7JJ7......",
            ".....7JJJJJ7....",
            "....7JJJJJJJ7...",
            "....7JJJJJJJ7...",
            "....7JJJJJJJ7...",
            ".....7J...J7....",
            ".....77...77....",
            "................");

        _bugTile = AddTile(_fireBank,
            "................",
            "................",
            "....77777777....",
            "...7QQQQQQQQ7...",
            "..7QQUUUUUUQQ7..",
            ".7QQUUU00UUUQQ7.",
            "7QQUUUK00KUUUQQ7",
            "7QQUUUK00KUUUQQ7",
            ".7QQUUUKKKUUQQ7.",
            "..7QQUUUUUUQQ7..",
            "...7QQQQQQQQ7...",
            "....77777777....",
            "...7..7..7..7...",
            "..7...7..7...7..",
            "................",
            "................");

        _exitTile = AddTile(_exitBank,
            "7777777777777777",
            "7YYYYYYYYYYYYYY7",
            "7YffffffffffffY7",
            "7YfZZZZZZZZZZfY7",
            "7YfZ00000000ZfY7",
            "7YfZ0ZZZZZZ0ZfY7",
            "7YfZ0Z0000Z0ZfY7",
            "7YfZ0Z0000Z0ZfY7",
            "7YfZ0ZZZZZZ0ZfY7",
            "7YfZ00000000ZfY7",
            "7YfZZZZZZZZZZfY7",
            "7YffffffffffffY7",
            "7YYYYYYYYYYYYYY7",
            "7777777777777777",
            "................",
            "................");

        _boomTile = AddTile(_fireBank,
            "................",
            ".....KKKKKK.....",
            "...KKUUUUUUKK...",
            "..KKUU0000UUKK..",
            ".KKUU000000UUKK.",
            "KKUU00000000UUKK",
            "KUU0000000000UUK",
            "KU000000000000UK",
            "KU000000000000UK",
            "KUU0000000000UUK",
            "KKUU00000000UUKK",
            ".KKUU000000UUKK.",
            "..KKUU0000UUKK..",
            "...KKUUUUUUKK...",
            ".....KKKKKK.....",
            "................");

        // Dirt is WOVEN, not drawn: one grain-and-pebble formula through four
        // theme banks — earth, ice, ash, crystal — evaluated at world
        // coordinates so the texture never repeats or seams. Map cells carry
        // the material; a full screen of dirt costs no sprites.
        string[] themeHex = ["#8A6A3F", "#7FA8C9", "#9A4B33", "#8E6BB5"];

        for (var theme = 0; theme < 4; theme++)
        {
            var shades = Ink.Ramp(themeHex[theme], 4);
            var bank = AddBank("." + shades);
            _dirtFills[theme] = Material(bank,
                "fbm 46 seed 31 oct 2 gain 0.55 period 13\nmul 0.4\nadd 0.2\nst v0\n"
                + "cells 26 seed 12 jitter 1.4 period 13\nmul -1\nadd 0.99\nstep 0.86\nmul 0.45\nadd v0\n"
                + $"ramp {shades} dither 0.4 probes 1\n");
        }

        // The magic wall shimmers on its own clock; dormant it only hints.
        var magicShades = Ink.Ramp("#9FB4C8", 4);
        var magicBank = AddBank("." + magicShades);
        _magicFill = Material(magicBank,
            "t\nmul 2.3\ndy\nfbm 6 seed 5 oct 2 gain 0.5 period 1\n"
            + $"ramp {magicShades} dither 0.3 probes 1\n");
        _magicIdleFill = Material(magicBank,
            "t\nmul 0.15\ndy\nfbm 6 seed 5 oct 2 gain 0.5 period 1\nmul 0.5\n"
            + $"ramp {magicShades} dither 0.3 probes 1\n");

        // The amoeba pulses: a living material, not an animated sprite sheet.
        var amoebaShades = Ink.Ramp("#5FBF4A", 4);
        var amoebaBank = AddBank("." + amoebaShades);
        _amoebaFill = Material(amoebaBank,
            "t\nmul 0.9\nfrac\nsub 0.5\nabs\nmul 0.5\nst v0\n"
            + "fbm 5 seed 77 oct 2 gain 0.5 period 1\nmul 0.6\nadd 0.2\nadd v0\n"
            + $"ramp {amoebaShades} dither 0.3 probes 1\n");

        // Dig and thud dust: a soft torn puff that expands and dies in
        // eighteen frames, phase-pinned to its moment.
        var dustShades = Ink.Ramp("#A98B62", 3);
        var dustBank = AddBank("." + dustShades);
        _dustFill = Material(dustBank,
            "t\nmul 3.4\nfrac\nmul 0.32\nst v3\n"
            + "rad\nmul 2\nst v1\n"
            + "ld v3\nmul 1.6\nadd 0.15\nsub v1\nstep 0\nst v2\n"
            + "cells 5 seed 21 jitter 1.2 period 1\nmul 0.5\nadd 0.2\nsub v3\nmul v2\n"
            + $"ramp .{dustShades} dither 0.3 probes 1\n");

        // A collected gem flashes the same computed ring Gem Rush wears.
        _sparkFill = Material(_gemBank,
            "t\nmul 3.7\nfrac\nmul 0.27\nst v3\n"
            + "rad\nmul 2\nst v1\n"
            + "ld v3\nmul 3\nadd 0.15\nsub v1\nabs\nmul -3.9\nadd 0.99\nst v2\n"
            + "ld v3\nmul -3.5\nadd 0.99\nmul v2\nramp ..np0 dither 0.1 probes 1\n");

        // Rocks and walls follow the dirt into each theme: the same glyphs
        // retinted toward earth, ice, ash and crystal, snapped back to the
        // palette. Computed once; StartCave states the right one.
        for (var theme = 0; theme < 4; theme++)
        {
            _rockThemes[theme] = ThemeSlots(".3567", theme);
            _wallThemes[theme] = ThemeSlots(".8AC7", theme);
        }
    }

    /// <summary>A bank's glyphs pushed toward a cave theme's temperature.</summary>
    private static byte[] ThemeSlots(string glyphs, int theme)
    {
        (double R, double G, double B, int Br, int Bg, int Bb) tint = theme switch
        {
            1 => (0.72, 0.92, 1.12, 8, 16, 34),
            2 => (1.18, 0.78, 0.66, 22, 6, 0),
            3 => (1.02, 0.80, 1.12, 12, 0, 26),
            _ => (1.0, 1.0, 1.0, 0, 0, 0),
        };

        return [.. glyphs.Select((g, i) =>
        {
            if (i == 0)
            {
                return (byte)0;
            }

            var hex = Demake64.PaletteHex[Demake64.ArtCharset.IndexOf(g)];
            var at = hex[0] == '#' ? 1 : 0;
            var r = Math.Clamp((int)(Convert.ToInt32(hex.Substring(at, 2), 16) * tint.R) + tint.Br, 0, 255);
            var gc = Math.Clamp((int)(Convert.ToInt32(hex.Substring(at + 2, 2), 16) * tint.G) + tint.Bg, 0, 255);
            var b = Math.Clamp((int)(Convert.ToInt32(hex.Substring(at + 4, 2), 16) * tint.B) + tint.Bb, 0, 255);
            return Ink.Of($"#{r:X2}{gc:X2}{b:X2}");
        })];
    }

    public override string Id => "rockfall";

    public override string Title => "ROCKFALL";


    public override string Blurb => "TWELVE CAVES. DIG FOR GEMS AND KEEP CLEAR OF THE BOULDERS.";

    public override void Init(Chip chip)
    {
        _phase = Phase.Title;
        _phaseTick = 0;
        _cave = 0;
        _score = 0;
        _lives = 3;
        _saveLoaded = false;
    }

    public override void Update(Chip chip)
    {
        if (!_saveLoaded)
        {
            LoadProgress(chip);
        }

        _phaseTick++;

        switch (_phase)
        {
            case Phase.Title:
                UpdateTitle(chip);
                break;

            case Phase.Intro:
                if (_phaseTick > 90)
                {
                    _phase = Phase.Playing;
                    _phaseTick = 0;
                }

                break;

            case Phase.Playing:
                UpdatePlaying(chip);
                break;

            case Phase.Dying:
                StepWorld(chip);

                if (_phaseTick > 60)
                {
                    _lives--;

                    if (_lives <= 0)
                    {
                        EndRun(chip);
                    }
                    else
                    {
                        StartCave(chip, _cave);
                    }
                }

                break;

            case Phase.Cleared:
                if (_phaseTick > 100)
                {
                    if (_cave + 1 >= Caves.Length)
                    {
                        chip.Say("ALL CAVES CLEAR");
                        EndRun(chip);
                    }
                    else
                    {
                        StartCave(chip, _cave + 1);
                    }
                }

                break;

            case Phase.GameOver:
                if (_phaseTick > 40 && AnyPressed(chip))
                {
                    _phase = Phase.Title;
                    _phaseTick = 0;
                }

                break;
        }
    }

    private void UpdateTitle(Chip chip)
    {
        if (_phaseTick < 20 || !AnyPressed(chip))
        {
            return;
        }

        _score = 0;
        _lives = 3;
        StartCave(chip, 0);
        chip.Say("ROCKFALL");
    }

    private void UpdatePlaying(Chip chip)
    {
        _stepTick++;

        if (_stepTick < TicksPerStep)
        {
            return;
        }

        _stepTick = 0;
        MovePlayer(chip);
        StepWorld(chip);

        if (_phaseTick % (Demake64.TicksPerSecond / TicksPerStep * TicksPerStep) < TicksPerStep && _timeLeft > 0)
        {
            _timeLeft--;

            if (_timeLeft == 10)
            {
                chip.Say("HURRY");
            }

            if (_timeLeft <= 0)
            {
                Die(chip);
            }
        }
    }

    private void MovePlayer(Chip chip)
    {
        var dx = 0;
        var dy = 0;

        if (chip.Btn(0, Pad.Left))
        {
            dx = -1;
        }
        else if (chip.Btn(0, Pad.Right))
        {
            dx = 1;
        }
        else if (chip.Btn(0, Pad.Up))
        {
            dy = -1;
        }
        else if (chip.Btn(0, Pad.Down))
        {
            dy = 1;
        }

        if (dx == 0 && dy == 0)
        {
            return;
        }

        if (dx != 0)
        {
            _facing = dx;
        }

        var tx = _playerX + dx;
        var ty = _playerY + dy;

        if (!InBounds(tx, ty))
        {
            return;
        }

        var target = At(tx, ty);

        // B is the grab: clear a cell without stepping into it.
        var grabbing = chip.Btn(0, Pad.B);

        switch (target)
        {
            case Cell.Empty:
            case Cell.Dirt:
                if (target == Cell.Dirt)
                {
                    Blip(chip, 180, 24);
                    AddPop(tx, ty, 0);
                }

                Set(tx, ty, grabbing ? Cell.Empty : Cell.Player);

                if (!grabbing)
                {
                    Set(_playerX, _playerY, Cell.Empty);
                    _playerX = tx;
                    _playerY = ty;
                }
                else
                {
                    Set(tx, ty, Cell.Empty);
                }

                break;

            case Cell.Diamond:
                Collect(chip);
                AddPop(tx, ty, 1);
                Set(tx, ty, grabbing ? Cell.Empty : Cell.Player);

                if (!grabbing)
                {
                    Set(_playerX, _playerY, Cell.Empty);
                    _playerX = tx;
                    _playerY = ty;
                }

                break;

            case Cell.Rock when dy == 0 && !grabbing:
                // Push: only sideways, and only into a free cell.
                var beyond = _playerX + dx * 2;

                if (InBounds(beyond, ty) && At(beyond, ty) == Cell.Empty)
                {
                    Set(beyond, ty, Cell.Rock);
                    Set(tx, ty, Cell.Player);
                    Set(_playerX, _playerY, Cell.Empty);
                    _playerX = tx;
                    _playerY = ty;
                    Blip(chip, 90, 40);
                }

                break;

            case Cell.Exit when _exitOpen:
                Set(_playerX, _playerY, Cell.Empty);
                _playerX = tx;
                _playerY = ty;
                ClearCave(chip);
                break;
        }
    }

    private void Collect(Chip chip)
    {
        _collected++;
        _score += DiamondScore * (_exitOpen ? 2 : 1);
        Blip(chip, 660 + _collected % 4 * 60, 70);

        if (_collected >= _quota && !_exitOpen)
        {
            _exitOpen = true;
            chip.Say("EXIT OPEN");
        }
    }

    /// <summary>
    /// One world step, scanned bottom-up so a falling column resolves in a
    /// single pass rather than a boulder outrunning the one above it.
    /// </summary>
    private void StepWorld(Chip chip)
    {
        Array.Clear(_moved);

        for (var y = CaveH - 1; y >= 0; y--)
        {
            for (var x = 0; x < CaveW; x++)
            {
                var index = y * CaveW + x;

                if (_moved[index])
                {
                    continue;
                }

                switch (_grid[index])
                {
                    case Cell.Rock:
                    case Cell.Diamond:
                        StepBoulder(chip, x, y);
                        break;

                    case Cell.Firefly:
                    case Cell.Butterfly:
                        StepBug(chip, x, y);
                        break;

                    case Cell.Boom:
                        StepBoom(x, y);
                        break;
                }
            }
        }

        if (_magicActive)
        {
            _magicTicks--;

            if (_magicTicks <= 0)
            {
                _magicActive = false;
            }
        }

        StepAmoeba(chip);
    }

    /// <summary>
    /// The amoeba grows into dirt and open ground, one cell at a time. Seal
    /// it in and the whole colony ripens into diamonds; let it sprawl to
    /// sixty cells and it hardens into boulders instead.
    /// </summary>
    private void StepAmoeba(Chip chip)
    {
        _amoebaSteps++;

        if (_amoebaSteps % 6 != 0)
        {
            return;
        }

        var cells = new List<int>();
        var growable = new List<int>();

        for (var index = 0; index < _grid.Length; index++)
        {
            if (_grid[index] != Cell.Amoeba)
            {
                continue;
            }

            cells.Add(index);
            var x = index % CaveW;
            var y = index / CaveW;

            foreach (var (dx, dy) in Compass)
            {
                if (InBounds(x + dx, y + dy) && At(x + dx, y + dy) is Cell.Dirt or Cell.Empty)
                {
                    growable.Add((y + dy) * CaveW + x + dx);
                }
            }
        }

        if (cells.Count == 0)
        {
            return;
        }

        if (cells.Count >= 60)
        {
            foreach (var index in cells)
            {
                _grid[index] = Cell.Rock;
            }

            chip.Say("THE AMOEBA HARDENS");
            return;
        }

        if (growable.Count == 0)
        {
            foreach (var index in cells)
            {
                _grid[index] = Cell.Diamond;
            }

            chip.Say("THE AMOEBA RIPENS");
            return;
        }

        _grid[growable[chip.Rnd.Next(growable.Count)]] = Cell.Amoeba;
    }

    private void StepBoulder(Chip chip, int x, int y)
    {
        var index = y * CaveW + x;
        var kind = _grid[index];
        var below = At(x, y + 1);

        if (below == Cell.Empty)
        {
            Move(index, x, y + 1, kind, true);
            return;
        }

        // A magic wall transmutes whatever falls through it, once it is running.
        if (below == Cell.Magic && _falling[index])
        {
            if (!_magicActive)
            {
                _magicActive = true;
                _magicTicks = 140;
                chip.Say("MAGIC WALL");
            }

            if (_magicActive && InBounds(x, y + 2) && At(x, y + 2) == Cell.Empty)
            {
                Set(x, y, Cell.Empty);
                Set(x, y + 2, kind == Cell.Rock ? Cell.Diamond : Cell.Rock);
                _falling[(y + 2) * CaveW + x] = true;
                _moved[(y + 2) * CaveW + x] = true;
                return;
            }

            Set(x, y, Cell.Empty);
            return;
        }

        if (_falling[index] && (below == Cell.Player || below == Cell.Firefly || below == Cell.Butterfly))
        {
            Explode(chip, x, y + 1, below == Cell.Butterfly);
            return;
        }

        // Resting on something round: roll off whichever shoulder is clear.
        if (below is Cell.Rock or Cell.Diamond or Cell.Wall)
        {
            if (At(x - 1, y) == Cell.Empty && At(x - 1, y + 1) == Cell.Empty)
            {
                Move(index, x - 1, y, kind, true);
                return;
            }

            if (At(x + 1, y) == Cell.Empty && At(x + 1, y + 1) == Cell.Empty)
            {
                Move(index, x + 1, y, kind, true);
                return;
            }
        }

        if (_falling[index])
        {
            Blip(chip, 70, 60);
            // The thud reaches the CAMERA: one register, one frame of give.
            _shake = Math.Min(_shake + 1, 3);
            AddPop(x, y, 0);
        }

        _falling[index] = false;
    }

    private void Move(int fromIndex, int toX, int toY, Cell kind, bool falling)
    {
        var toIndex = toY * CaveW + toX;
        _grid[fromIndex] = Cell.Empty;
        _falling[fromIndex] = false;
        _grid[toIndex] = kind;
        _falling[toIndex] = falling;
        _moved[toIndex] = true;
    }

    /// <summary>
    /// Bugs hug a wall: try to turn toward their free side first, then straight
    /// on, then the other way. Fireflies prefer their left, butterflies their
    /// right, which is what makes the two patrol in opposite loops.
    /// </summary>
    private void StepBug(Chip chip, int x, int y)
    {
        var index = y * CaveW + x;
        var kind = _grid[index];
        var butterfly = kind == Cell.Butterfly;
        var dir = _bugDir[index] & 3;

        foreach (var (dx, dy) in Neighbours(x, y))
        {
            // The amoeba is lethal to bugs — luring a firefly into it is a
            // free explosion, and a butterfly a free three-by-three of gems.
            if (At(x + dx, y + dy) is Cell.Player or Cell.Amoeba)
            {
                Explode(chip, x, y, butterfly);
                return;
            }
        }

        var turn = butterfly ? 1 : 3;
        var order = new[] { (dir + turn) & 3, dir, (dir + 4 - turn) & 3 };

        foreach (var candidate in order)
        {
            var (dx, dy) = Compass[candidate];
            var tx = x + dx;
            var ty = y + dy;

            if (InBounds(tx, ty) && At(tx, ty) == Cell.Empty)
            {
                var toIndex = ty * CaveW + tx;
                _grid[index] = Cell.Empty;
                _grid[toIndex] = kind;
                _bugDir[toIndex] = candidate;
                _moved[toIndex] = true;
                return;
            }
        }

        // Boxed in: spin on the spot rather than wedging forever.
        _bugDir[index] = (dir + 1) & 3;
    }

    private void StepBoom(int x, int y)
    {
        var index = y * CaveW + x;
        _boomAge[index]--;

        if (_boomAge[index] > 0)
        {
            return;
        }

        _grid[index] = _boomAge[index] == 0 ? Cell.Empty : Cell.Empty;
    }

    /// <summary>
    /// A three-by-three blast. A butterfly's death leaves diamonds behind, which
    /// is the whole reason to lure one somewhere useful.
    /// </summary>
    private void Explode(Chip chip, int x, int y, bool intoDiamonds)
    {
        _shake = 6;
        AddPop(x, y, 2);

        chip.Noise(160, pitch: 2);

        for (var dy = -1; dy <= 1; dy++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                var tx = x + dx;
                var ty = y + dy;

                if (!InBounds(tx, ty) || At(tx, ty) == Cell.Steel)
                {
                    continue;
                }

                var index = ty * CaveW + tx;
                var hitPlayer = _grid[index] == Cell.Player;

                _grid[index] = intoDiamonds ? Cell.Diamond : Cell.Boom;
                _falling[index] = false;
                _boomAge[index] = 4;
                _moved[index] = true;

                if (hitPlayer)
                {
                    Die(chip);
                }
            }
        }
    }

    private void Die(Chip chip)
    {
        if (_phase != Phase.Playing)
        {
            return;
        }

        _phase = Phase.Dying;
        _phaseTick = 0;
        chip.Say("OH NO");
    }

    private void ClearCave(Chip chip)
    {
        _phase = Phase.Cleared;
        _phaseTick = 0;
        _score += _timeLeft * TimeBonus;
        chip.Say("CAVE CLEAR");

        if (_cave + 1 > _highestCave)
        {
            _highestCave = _cave + 1;
        }

        SaveProgress(chip);
    }

    private void EndRun(Chip chip)
    {
        _phase = Phase.GameOver;
        _phaseTick = 0;

        if (_score > _bestScore)
        {
            _bestScore = _score;
        }

        chip.PostScore(0, _score);
        SaveProgress(chip);
    }

    private void StartCave(Chip chip, int index)
    {
        _cave = Math.Clamp(index, 0, Caves.Length - 1);
        _phase = Phase.Intro;
        _phaseTick = 0;
        _stepTick = 0;
        _collected = 0;
        _exitOpen = false;
        _magicActive = false;
        _magicTicks = 0;

        Array.Clear(_grid);
        Array.Clear(_falling);
        Array.Clear(_moved);
        Array.Clear(_boomAge);
        Array.Clear(_bugDir);
        _pops.Clear();
        _amoebaSteps = 0;
        _shake = 0;

        var cave = Caves[_cave];
        _quota = cave.Quota;
        _timeLeft = cave.Seconds;

        for (var y = 0; y < CaveH; y++)
        {
            var row = cave.Rows[y];

            for (var x = 0; x < CaveW; x++)
            {
                var gridIndex = y * CaveW + x;

                switch (row[x])
                {
                    case '#': _grid[gridIndex] = Cell.Steel; break;
                    case 'w': _grid[gridIndex] = Cell.Wall; break;
                    case 'M': _grid[gridIndex] = Cell.Magic; break;
                    case '.': _grid[gridIndex] = Cell.Dirt; break;
                    case 'r': _grid[gridIndex] = Cell.Rock; break;
                    case 'd': _grid[gridIndex] = Cell.Diamond; break;
                    case 'X': _grid[gridIndex] = Cell.Exit; break;
                    case 'f': _grid[gridIndex] = Cell.Firefly; break;
                    case 'b': _grid[gridIndex] = Cell.Butterfly; break;
                    case 'm': _grid[gridIndex] = Cell.Amoeba; break;
                    case 'P':
                        _grid[gridIndex] = Cell.Player;
                        _playerX = x;
                        _playerY = y;
                        break;
                    default: _grid[gridIndex] = Cell.Empty; break;
                }
            }
        }

        // Deeper caves change country: earth, then ice, then ash, then
        // crystal. The dirt weave picks its bank in SyncMap; the rocks and
        // walls retint here, once, because PAL writes persist.
        var caveTheme = _cave / 3 % 4;
        chip.Pal(_rockBank, _rockThemes[caveTheme]);
        chip.Pal(_wallBank, _wallThemes[caveTheme]);

        CentreCamera();
        chip.Say($"CAVE {_cave + 1}");
    }

    public override void Draw(Chip chip)
    {
        // Weight you can feel: boulders thump and blasts rock the cave
        // through the camera register every layer already reads.
        if (_shake > 0)
        {
            chip.Bend(0, chip.Rnd.Next(-_shake, _shake + 1), chip.Rnd.Next(-_shake, _shake + 1));
            _shake--;
        }

        chip.Cls(Ink.Night);

        if (_phase == Phase.Title)
        {
            DrawTitle(chip);
            return;
        }

        if (_phase == Phase.GameOver)
        {
            DrawGameOver(chip);
            return;
        }

        FollowCamera();
        SyncMap(chip);
        chip.Layer(0, _cameraX, _cameraY - HudHeight);
        DrawCave(chip);
        DrawPops(chip);
        DrawHud(chip);

        if (_phase == Phase.Intro)
        {
            Banner(chip, $"CAVE {_cave + 1}", $"{_quota} GEMS - {Caves[_cave].Seconds} SEC");
        }
        else if (_phase == Phase.Cleared)
        {
            Banner(chip, "CAVE CLEAR", $"TIME BONUS {_timeLeft * TimeBonus}");
        }
        else if (_phase == Phase.Dying)
        {
            Banner(chip, "CRUSHED", _lives > 1 ? $"{_lives - 1} LIVES LEFT" : "LAST LIFE");
        }

        Music(chip);
    }

    private void DrawCave(Chip chip)
    {
        var firstCol = Math.Max(0, _cameraX / Tile);
        var firstRow = Math.Max(0, _cameraY / Tile);
        var lastCol = Math.Min(CaveW - 1, (_cameraX + ViewCols * Tile) / Tile);
        var lastRow = Math.Min(CaveH - 1, (_cameraY + ViewRows * Tile) / Tile);

        for (var y = firstRow; y <= lastRow; y++)
        {
            for (var x = firstCol; x <= lastCol; x++)
            {
                var sx = x * Tile - _cameraX;
                var sy = y * Tile - _cameraY + HudHeight;

                // The static world — dirt, walls, the magic wall, the amoeba
                // — is the MAP layer's business now. Only what moves is a
                // sprite, plus the door, whose locked look is a bank remap
                // no map cell can express.
                switch (At(x, y))
                {
                    case Cell.Exit:
                        chip.Spr(_exitTile, sx, sy, bank: _exitOpen ? _exitBank : _steelBank);
                        break;

                    case Cell.Rock:
                        chip.Spr(_rockTile, sx, sy);
                        break;

                    case Cell.Diamond:
                        chip.Spr(_diamondTile, sx, sy);
                        break;

                    case Cell.Player:
                        chip.Spr(_playerTile, sx, sy, flipX: _facing < 0);
                        break;

                    case Cell.Firefly:
                        chip.Spr(_bugTile, sx, sy, bank: _fireBank);
                        break;

                    case Cell.Butterfly:
                        chip.Spr(_bugTile, sx, sy, bank: _flutterBank);
                        break;

                    case Cell.Boom:
                        chip.Spr(_boomTile, sx, sy);
                        break;
                }
            }
        }
    }

    /// <summary>
    /// Heal the map layer toward the grid, visible cells first, inside the
    /// 64-poke frame budget. A cave switch streams in over a few frames
    /// behind the intro banner.
    /// </summary>
    private void SyncMap(Chip chip)
    {
        var theme = _cave / 3 % 4;
        var budget = 64;
        var firstRow = Math.Max(0, _cameraY / Tile);
        var lastRow = Math.Min(CaveH - 1, (_cameraY + ViewRows * Tile) / Tile);

        for (var pass = 0; pass < 2 && budget > 0; pass++)
        {
            for (var y = 0; y < CaveH && budget > 0; y++)
            {
                var visible = y >= firstRow && y <= lastRow;

                if (pass == 0 != visible)
                {
                    continue;
                }

                for (var x = 0; x < CaveW && budget > 0; x++)
                {
                    var index = y * CaveW + x;
                    var want = DesiredCell(index, theme);

                    if (_mapShadow[index] == want)
                    {
                        continue;
                    }

                    chip.MapSet(0, x, y, want);
                    _mapShadow[index] = want;
                    budget--;
                }
            }
        }
    }

    private ushort DesiredCell(int index, int theme) => _grid[index] switch
    {
        Cell.Dirt => _dirtFills[theme],
        Cell.Wall => (ushort)_wallTile,
        Cell.Steel => (ushort)_steelTile,
        Cell.Magic => _magicActive ? _magicFill : _magicIdleFill,
        Cell.Amoeba => _amoebaFill,
        // EMPTY is 0xFFFF on the wire. Zero is a real tile — this cart's
        // boulder, in fact, which is how dug cells briefly grew rocks.
        _ => 0xFFFF,
    };

    private void AddPop(int cellX, int cellY, int kind) =>
        _pops.Add((cellX * Tile, cellY * Tile, kind, -1));

    /// <summary>
    /// Dust, sparks and debris: closed-form ensembles, phase-pinned to their
    /// moment, gone in under twenty frames. Debris is rects — unbudgeted.
    /// </summary>
    private void DrawPops(Chip chip)
    {
        for (var i = _pops.Count - 1; i >= 0; i--)
        {
            var pop = _pops[i];
            var cycle = pop.Kind == 1 ? 17 : 18;

            if (pop.Phase < 0)
            {
                pop = (pop.X, pop.Y, pop.Kind, (cycle - chip.Frame % cycle) % cycle << 8);
            }

            var age = (pop.Phase & 0xFF) + 1;

            if (age > cycle)
            {
                _pops.RemoveAt(i);
                continue;
            }

            _pops[i] = (pop.X, pop.Y, pop.Kind, pop.Phase & ~0xFF | age);
            var sx = pop.X - _cameraX;
            var sy = pop.Y - _cameraY + HudHeight;

            switch (pop.Kind)
            {
                case 0:
                    chip.SprS(_dustFill, sx - 1, sy - 1, 18, pop.Phase >> 8, Blend.Mix);
                    break;

                case 1:
                    chip.SprS(_sparkFill, sx - 2, sy - 2, 20, pop.Phase >> 8, Blend.Add);
                    break;

                default:
                    // Six fragments on ballistic arcs, everything derived from
                    // the fragment index — nothing stored, nothing stepped.
                    for (var k = 0; k < 6; k++)
                    {
                        var vx = k * 73 % 7 - 3;
                        var vy = -4 + k * 37 % 3;
                        var fx = sx + 7 + vx * age / 3;
                        var fy = sy + 7 + vy * age / 3 + age * age / 24;
                        chip.Rect(fx, fy, 2, 2, k % 2 == 0 ? Ink.Slate : Ink.Amber);
                    }

                    break;
            }
        }
    }

    private void DrawHud(Chip chip)
    {
        chip.Rect(0, 0, Demake64.Width, HudHeight, Ink.Slate);
        chip.Rect(0, HudHeight - 1, Demake64.Width, 1, Ink.Grey);

        chip.Print($"CAVE {_cave + 1}", 6, 7, Ink.Cream);
        chip.Print($"{_collected}/{_quota}", 92, 7, _exitOpen ? Ink.Lime : Ink.Ice);
        chip.Print($"TIME {_timeLeft:000}", 160, 7, _timeLeft <= 10 ? Ink.Coral : Ink.Cream);
        chip.Print($"{_score:00000}", 256, 7, Ink.Sun);
        chip.Print($"LIVES {_lives}", 320, 7, Ink.Cream);
    }

    private void DrawTitle(Chip chip)
    {
        // The strata span the full 216 rows — the layout was authored at
        // 320x180 once, and the seam showed.
        chip.Copper(
            ((byte)48, Ink.Night), ((byte)22, Ink.Slate), ((byte)17, Ink.Brown),
            ((byte)14, Ink.Tan), ((byte)115, Ink.Night));

        chip.PrintCentered("ROCKFALL", 30, Ink.Sun);
        chip.PrintCentered("TWELVE CAVES OF FALLING TROUBLE", 46, Ink.Cream);

        chip.Spr(_rockTile, 120, 74);
        chip.Spr(_diamondTile, 152, 74);
        chip.Spr(_playerTile, 184, 74);
        chip.Spr(_bugTile, 216, 74, bank: _fireBank);
        chip.Spr(_bugTile, 248, 74, bank: _flutterBank);

        chip.PrintCentered("DIG WITH THE PAD - B TO GRAB", 106, Ink.Ice);
        chip.PrintCentered("PUSH BOULDERS SIDEWAYS", 118, Ink.Ice);
        chip.PrintCentered("TAKE THE QUOTA THEN FIND THE DOOR", 130, Ink.Ice);

        if (_highestCave > 0)
        {
            chip.PrintCentered($"BEST {_bestScore}  -  REACHED CAVE {_highestCave + 1}", 148, Ink.Lime);
        }

        if (_phaseTick / 24 % 2 == 0)
        {
            chip.PrintCentered("PRESS A", 200, Ink.Cream);
        }
    }

    private void DrawGameOver(Chip chip)
    {
        chip.PrintCentered("GAME OVER", 60, Ink.Coral);
        chip.PrintCentered($"SCORE {_score}", 82, Ink.Cream);
        chip.PrintCentered($"BEST {_bestScore}", 96, Ink.Sun);
        chip.PrintCentered($"CAVES CLEARED {_highestCave}", 110, Ink.Lime);

        if (_phaseTick / 24 % 2 == 0)
        {
            chip.PrintCentered("PRESS A", 138, Ink.Cream);
        }
    }

    private static void Banner(Chip chip, string title, string detail)
    {
        // Centred for THIS screen: the box was authored for 320x180, so its
        // frame sat left of the text that PrintCentered was already centring.
        var x = (Demake64.Width - 240) / 2;
        var y = (Demake64.Height - 44) / 2 - 6;
        chip.Rect(x, y, 240, 44, Ink.Night);
        chip.Rect(x, y, 240, 44, Ink.Cream, fill: false);
        chip.PrintCentered(title, y + 12, Ink.Sun);
        chip.PrintCentered(detail, y + 28, Ink.Cream);
    }

    /// <summary>A slow two-note pulse under the cave — the tension, not a tune.</summary>
    private void Music(Chip chip)
    {
        if (_phase != Phase.Playing)
        {
            return;
        }

        var hurry = _timeLeft <= 20;
        var beat = _phaseTick / (hurry ? 14 : 26) % 4;

        if (_phaseTick % (hurry ? 14 : 26) < 5)
        {
            chip.Triangle(beat switch { 0 => 98, 1 => 131, 2 => 110, _ => 87 }, hurry ? 70 : 44);
        }
    }

    private void Blip(Chip chip, int freq, int volume) => chip.Pulse(1, freq, volume, duty: 1);

    private void CentreCamera()
    {
        _cameraX = ClampCamera(_playerX * Tile - ViewCols * Tile / 2, CaveW, ViewCols);
        _cameraY = ClampCamera(_playerY * Tile - ViewRows * Tile / 2, CaveH, ViewRows);
    }

    /// <summary>
    /// Ease toward the player instead of snapping. The tile planes wrap, so a
    /// camera left unclamped would show the far side of the cave.
    /// </summary>
    private void FollowCamera()
    {
        var targetX = ClampCamera(_playerX * Tile - ViewCols * Tile / 2, CaveW, ViewCols);
        var targetY = ClampCamera(_playerY * Tile - ViewRows * Tile / 2, CaveH, ViewRows);
        _cameraX += Math.Sign(targetX - _cameraX) * Math.Min(4, Math.Abs(targetX - _cameraX));
        _cameraY += Math.Sign(targetY - _cameraY) * Math.Min(4, Math.Abs(targetY - _cameraY));
    }

    private static int ClampCamera(int value, int cells, int view) =>
        Math.Clamp(value, 0, Math.Max(0, cells * Tile - view * Tile));

    private void LoadProgress(Chip chip)
    {
        _saveLoaded = true;
        var save = chip.Load(0);
        _highestCave = save[0];
        _bestScore = save[1] | (save[2] << 8) | (save[3] << 16);
    }

    private void SaveProgress(Chip chip) =>
        chip.Save(0, [
            (byte)Math.Clamp(_highestCave, 0, 255),
            (byte)(_bestScore & 0xFF),
            (byte)(_bestScore >> 8 & 0xFF),
            (byte)(_bestScore >> 16 & 0xFF),
        ]);

    private static bool AnyPressed(Chip chip) =>
        chip.BtnP(0, Pad.A) || chip.BtnP(0, Pad.Start) || chip.BtnP(0, Pad.B);

    private IEnumerable<(int Dx, int Dy)> Neighbours(int x, int y)
    {
        foreach (var step in Compass)
        {
            if (InBounds(x + step.Dx, y + step.Dy))
            {
                yield return step;
            }
        }
    }

    private static bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < CaveW && y < CaveH;

    private Cell At(int x, int y) => InBounds(x, y) ? _grid[y * CaveW + x] : Cell.Steel;

    private void Set(int x, int y, Cell value)
    {
        if (InBounds(x, y))
        {
            _grid[y * CaveW + x] = value;
            _falling[y * CaveW + x] = false;
        }
    }

    /// <summary>
    /// A cave that cannot be finished is a bug, not a hard level, and it is not
    /// something a playtester should have to discover. The same discipline the
    /// art holds to: malformed level data refuses to build, loudly, naming the
    /// cave and the reason.
    /// </summary>
    private static void ValidateCaves()
    {
        const string legend = "# wM.rdXfbPm";

        for (var index = 0; index < Caves.Length; index++)
        {
            var cave = Caves[index];
            var label = $"Cave {index + 1}";

            if (cave.Rows.Length != CaveH)
            {
                throw new ArgumentException($"{label} has {cave.Rows.Length} rows; a cave is {CaveH}");
            }

            var players = 0;
            var exits = 0;
            var diamonds = 0;
            var butterflies = 0;

            for (var y = 0; y < CaveH; y++)
            {
                var row = cave.Rows[y];

                if (row.Length != CaveW)
                {
                    throw new ArgumentException($"{label} row {y} is {row.Length} wide; a cave is {CaveW}");
                }

                for (var x = 0; x < CaveW; x++)
                {
                    var glyph = row[x];

                    if (!legend.Contains(glyph))
                    {
                        throw new ArgumentException($"{label} row {y} uses '{glyph}', which is not cave legend \"{legend}\"");
                    }

                    var edge = x == 0 || y == 0 || x == CaveW - 1 || y == CaveH - 1;

                    if (edge && glyph != '#')
                    {
                        throw new ArgumentException($"{label} leaks at {x},{y}: the border must be steel");
                    }

                    switch (glyph)
                    {
                        case 'P': players++; break;
                        case 'X': exits++; break;
                        case 'd': diamonds++; break;
                        case 'b': butterflies++; break;
                    }
                }
            }

            if (players != 1)
            {
                throw new ArgumentException($"{label} has {players} player starts; it needs exactly one");
            }

            if (exits == 0)
            {
                throw new ArgumentException($"{label} has no exit");
            }

            // Butterflies burst into nine diamonds apiece, so they count toward
            // what a cave can actually yield.
            var available = diamonds + butterflies * 9;

            if (available < cave.Quota)
            {
                throw new ArgumentException($"{label} asks for {cave.Quota} gems but only {available} can be won");
            }

            // A quota with no slack turns one crushed diamond into a dead run.
            if (available < cave.Quota + 2)
            {
                throw new ArgumentException($"{label} leaves no margin: {available} winnable against a quota of {cave.Quota}");
            }
        }
    }

    private readonly record struct Cave(int Quota, int Seconds, string[] Rows);

    // Each cave introduces one idea, then the next combines it with the last.
    // Quotas sit below the diamonds actually present, so a mistake costs time
    // rather than the run.
    private static readonly Cave[] Caves =
    [
        new(4, 90, [
            "########################################",
            "#......................................#",
            "#..P...................................#",
            "#......................................#",
            "#.......d........d........d............#",
            "#......................................#",
            "#......................................#",
            "#....d........d........d...............#",
            "#......................................#",
            "#......................................#",
            "#......................................#",
            "#......................................#",
            "#......................................#",
            "#......................................#",
            "#.................................X....#",
            "#......................................#",
            "#......................................#",
            "########################################",
        ]),
        new(6, 100, [
            "########################################",
            "#......................................#",
            "#..P......r.........r..........r.......#",
            "#......................................#",
            "#....d........d..........d........d....#",
            "#......rrr.......rrr.........rrr.......#",
            "#......................................#",
            "#..d.........d.........d.........d.....#",
            "#......................................#",
            "#....rr........rr.........rr...........#",
            "#......................................#",
            "#......................................#",
            "#......................................#",
            "#......................................#",
            "#..............................X.......#",
            "#......................................#",
            "#......................................#",
            "########################################",
        ]),
        new(7, 110, [
            "########################################",
            "#......................................#",
            "#..P...wwwwwww......wwwwwww............#",
            "#......w.....w......w.....w............#",
            "#..d...w..d..w...d..w..d..w....d.......#",
            "#......w.....w......w.....w............#",
            "#......wwwwwww......wwwwwww............#",
            "#......................................#",
            "#...rrrr.......rrrr........rrrr........#",
            "#......................................#",
            "#..d.......d.........d..........d......#",
            "#......................................#",
            "#....wwwwww.......wwwwww...............#",
            "#......................................#",
            "#..........................X...........#",
            "#......................................#",
            "#......................................#",
            "########################################",
        ]),
        new(7, 100, [
            "########################################",
            "#......................................#",
            "#..P........rrrrrr........rrrrrr.......#",
            "#...........d....d........d....d.......#",
            "#......................................#",
            "#....f.................................#",
            "#......................................#",
            "#..........wwwwwwwwwwwwwwww............#",
            "#..d.....................d.............#",
            "#......................................#",
            "#..............f.......................#",
            "#......................................#",
            "#....d..........d..........d...........#",
            "#......................................#",
            "#............................X.........#",
            "#......................................#",
            "#......................................#",
            "########################################",
        ]),
        new(10, 120, [
            "########################################",
            "#......................................#",
            "#..P...rrrrrrrrrr......rrrrrrrrrr......#",
            "#......d........d......d........d......#",
            "#......................................#",
            "#...wwwwww..........wwwwww.............#",
            "#..d.....................d.............#",
            "#......................................#",
            "#........f...........f.................#",
            "#......................................#",
            "#..d....d....d....d....d....d....d.....#",
            "#......................................#",
            "#...rrrrrr..........rrrrrr.............#",
            "#......................................#",
            "#..............................X.......#",
            "#......................................#",
            "#......................................#",
            "########################################",
        ]),
        new(10, 110, [
            "########################################",
            "#......................................#",
            "#..P..........rrrrrrrrrrrr.............#",
            "#.............d..........d.............#",
            "#......................................#",
            "#....wwwwwwwwwwwwwwwwwwwwwwwwww........#",
            "#....w........................w........#",
            "#....w...b..............b.....w........#",
            "#....w........................w........#",
            "#....w..d..d..d..d..d..d..d...w........#",
            "#....w........................w........#",
            "#....wwwwwwwwwwwww.wwwwwwwwwwww........#",
            "#.......m..............................#",
            "#......................................#",
            "#...................X..................#",
            "#......................................#",
            "#......................................#",
            "########################################",
        ]),
        new(10, 120, [
            "########################################",
            "#......................................#",
            "#..P....rrrr....rrrr....rrrr....rrrr...#",
            "#.......d..d....d..d....d..d....d..d...#",
            "#......................................#",
            "#..MMMMMMMMMMMMMMMMMMMMMMMMMMMMMMMM....#",
            "#......................................#",
            "#......................................#",
            "#..d.......d.......d.......d.......d...#",
            "#......................................#",
            "#....f..............f..................#",
            "#......................................#",
            "#......................................#",
            "#......................................#",
            "#.............................X........#",
            "#......................................#",
            "#......................................#",
            "########################################",
        ]),
        new(12, 130, [
            "########################################",
            "#......................................#",
            "#..P...wwww...wwww...wwww...wwww.......#",
            "#......w..w...w..w...w..w...w..w.......#",
            "#..d...w.dw...w.dw...w.dw...w.dw...d...#",
            "#......wwww...wwww...wwww...wwww.......#",
            "#......................................#",
            "#...rrrrrrrrrrrrrrrrrrrrrrrrrrrrrr.....#",
            "#......................................#",
            "#..b.........b.........b.........b.....#",
            "#......................................#",
            "#..d....d....d....d....d....d....d.....#",
            "#......................................#",
            "#....wwwwwwwwwwwwwwwwwwwwwwwwwwww......#",
            "#.................X....................#",
            "#......................................#",
            "#......................................#",
            "########################################",
        ]),
        new(14, 110, [
            "########################################",
            "#......................................#",
            "#..P..r.r.r.r.r.r.r.r.r.r.r.r.r.r.r....#",
            "#......................................#",
            "#..d.d.d.d.d.d.d.d.d.d.d.d.d.d.d.d.d...#",
            "#......................................#",
            "#..r.r.r.r.r.r.r.r.r.r.r.r.r.r.r.r.r...#",
            "#......................................#",
            "#......f.....................f.........#",
            "#......................................#",
            "#..wwwwwwwwwwwwwwwwwwwwwwwwwwwwwwww....#",
            "#......................................#",
            "#..d......d......d......d......d.......#",
            "#......................................#",
            "#........................X.............#",
            "#......................................#",
            "#................................m.....#",
            "########################################",
        ]),
        new(15, 130, [
            "########################################",
            "#......................................#",
            "#..P...rrrrrrrr......rrrrrrrr..........#",
            "#......d......d......d......d..........#",
            "#......................................#",
            "#..MMMMMMMM......MMMMMMMM..............#",
            "#......................................#",
            "#...b........b........b........b.......#",
            "#......................................#",
            "#..d..d..d..d..d..d..d..d..d..d..d.....#",
            "#......................................#",
            "#..wwwwwwwwwwwwwwwwwwwwwwwwwwwwwwww....#",
            "#......................................#",
            "#..f................................f..#",
            "#..........................X...........#",
            "#......................................#",
            "#......................................#",
            "########################################",
        ]),
        new(16, 140, [
            "########################################",
            "#......................................#",
            "#..P..rrrrrrrrrrrrrrrrrrrrrrrrrrrr.....#",
            "#.....d.d.d.d.d.d.d.d.d.d.d.d.d.d......#",
            "#......................................#",
            "#..wwwwwwwwww......wwwwwwwwww..........#",
            "#..w........w......w........w..........#",
            "#..w...b....w......w....b...w..........#",
            "#..w........w......w........w..........#",
            "#..wwwwwwwwww......wwwwwwwwww..........#",
            "#......................................#",
            "#..d....d....d....d....d....d....d.....#",
            "#......................................#",
            "#....f..........f..........f...........#",
            "#..............X.......................#",
            "#......................................#",
            "#......................................#",
            "########################################",
        ]),
        new(18, 150, [
            "########################################",
            "#......................................#",
            "#..P.rrrrrrrrrrrrrrrrrrrrrrrrrrrrrr....#",
            "#....d.d.d.d.d.d.d.d.d.d.d.d.d.d.d.....#",
            "#......................................#",
            "#..MMMMMMMMMMMMMMMMMMMMMMMMMMMMMMMM....#",
            "#......................................#",
            "#..b......b......b......b......b.......#",
            "#......................................#",
            "#..wwwwwwwwwwwwwwwwwwwwwwwwwwwwwwww....#",
            "#......................................#",
            "#..f....d....f....d....f....d....f.....#",
            "#......................................#",
            "#..d..d..d..d..d..d..d..d..d..d..d.....#",
            "#....................X.................#",
            "#......................................#",
            "#......................................#",
            "########################################",
        ]),
    ];
}
