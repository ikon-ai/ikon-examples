namespace Ikon.App.Demake;

/// <summary>
/// RISING — Arkanoid, but the wall comes down. Every few seconds the whole
/// brick field steps one row closer on a single MAPSHIFT and a fresh row
/// grows in at the top; the game ends when the bricks reach the paddle line.
/// Bricks are WOVEN materials on the map plane — four jewel tones and a
/// stubborn stone — over a deep woven backdrop, with the ball a glowing
/// computed dot trailing ghosts. One pad; the wall is opponent enough.
/// </summary>
public sealed class RisingCart : Cart
{
    private const int FieldCols = 24;
    private const int FieldRows = 14;
    private const int Tile = Demake64.TileSize;
    private const int HudHeight = 14;
    private const int LeftWall = 8;
    private const int RightWall = Demake64.Width - 8;
    private const int PaddleY = Demake64.Height - 14;
    private const int BuriedRow = 10;
    private const int StartRisePeriod = 9 * Demake64.TicksPerSecond;
    private const int MinRisePeriod = 4 * Demake64.TicksPerSecond;

    private enum Phase
    {
        Title,
        Serving,
        Playing,
        GameOver,
    }

    private readonly ushort _backFill;
    private readonly ushort[] _brickFills = new ushort[4];
    private readonly ushort _stoneFill;
    private readonly ushort _stoneCrackedFill;
    private readonly ushort _ballFill;
    private readonly ushort _sparkFill;
    private readonly int _wideTile;
    private readonly int _slowTile;
    private readonly int _lifeTile;
    private readonly int _pickupBank;

    private readonly ushort[] _field = MakeEmptyField();
    private readonly byte[] _bricks = new byte[FieldCols * FieldRows];
    private readonly List<(int X, int Y, int Kind, int Phase)> _pops = [];
    private readonly List<(float X, float Y, int Kind)> _drops = [];

    private Phase _phase = Phase.Title;
    private int _phaseTick;
    private float _paddleX;
    private int _paddleW = 28;
    private int _wideTicks;
    private int _slowTicks;
    private float _ballX;
    private float _ballY;
    private float _ballVx;
    private float _ballVy;
    private float _ballSpeed;
    private int _lives;
    private int _score;
    private int _best;
    private int _wave;
    private int _riseTick;
    private int _risePeriod;
    private int _shake;
    private int _rumbleFrames;
    private bool _saveLoaded;
    private uint _seed = 0x2545F491;

    public RisingCart()
    {
        // The deep behind the wall: a quiet abyss the bricks descend out of.
        var deep = Ink.Ramp("#232B4A", 4, dark: 0.12, light: 0.4);
        var deepBank = AddBank("." + deep);
        _backFill = Material(deepBank,
            "t\nmul 0.03\ndy\n"
            + "fbm 26 seed 5 oct 2 gain 0.5 period 26\nmul 0.35\nadd 0.3\n"
            + $"ramp {deep} dither 0.35 probes 1\n");

        // Four jewel rows and the stone that takes two hits — every brick
        // woven at world coordinates, so no two ever match.
        string[] jewels = ["#C43A4B", "#DD8A1E", "#3E9E52", "#3E6FC4"];

        for (var i = 0; i < 4; i++)
        {
            var shades = Ink.Ramp(jewels[i], 4);
            var bank = AddBank("." + shades);
            _brickFills[i] = Material(bank,
                $"fbm 39 seed {11 + i * 7} oct 2 gain 0.5 period 13\nmul 0.35\nadd 0.45\n"
                + $"ramp {shades} dither 0.3 probes 1\n");
        }

        var stone = Ink.Ramp("#8B93A0", 4);
        var stoneBank = AddBank("." + stone);
        _stoneFill = Material(stoneBank,
            "cells 26 seed 3 jitter 1.3 period 13\nmul 0.5\nadd 0.35\n"
            + $"ramp {stone} dither 0.35 probes 1\n");
        _stoneCrackedFill = Material(stoneBank,
            "cells 39 seed 21 jitter 1.4 period 13\nmul 0.7\nadd 0.15\n"
            + $"ramp {stone} dither 0.5 probes 1\n");

        // The ball burns; its ghosts trail it through the pops list.
        var ballShades = Ink.Ramp("#F0C64A", 3);
        var ballBank = AddBank("." + ballShades + Ink.Char("#FFF7E0"));
        _ballFill = Material(ballBank,
            "rad\nmul 2.2\nmul -1\nadd 0.95\n"
            + $"ramp .{ballShades}{Ink.Char("#FFF7E0")} dither 0.2 probes 1\n");

        // A broken brick flashes the proven ring.
        _sparkFill = Material(ballBank,
            "t\nmul 3.7\nfrac\nmul 0.27\nst v3\n"
            + "rad\nmul 2\nst v1\n"
            + "ld v3\nmul 3\nadd 0.15\nsub v1\nabs\nmul -3.9\nadd 0.99\nst v2\n"
            + "ld v3\nmul -3.5\nadd 0.99\nmul v2\n"
            + $"ramp ..{ballShades[2]}{Ink.Char("#FFF7E0")} dither 0.1 probes 1\n");

        _pickupBank = AddBank(".76530");

        _wideTile = AddTile(_pickupBank,
            "................",
            ".77777777777777.",
            ".76666666666667.",
            ".76555555555567.",
            ".76530000035567.",
            ".76500330005567.",
            ".76503333305567.",
            ".76533333335567.",
            ".76503333305567.",
            ".76500330005567.",
            ".76530000035567.",
            ".76555555555567.",
            ".76666666666667.",
            ".77777777777777.",
            "................",
            "................");

        _slowTile = AddTile(_pickupBank,
            "................",
            ".77777777777777.",
            ".76666666666667.",
            ".76555555555567.",
            ".76550003305567.",
            ".76500330005567.",
            ".76503300305567.",
            ".76503333305567.",
            ".76503300305567.",
            ".76500330005567.",
            ".76550003305567.",
            ".76555555555567.",
            ".76666666666667.",
            ".77777777777777.",
            "................",
            "................");

        _lifeTile = AddTile(_pickupBank,
            "................",
            ".77777777777777.",
            ".76666666666667.",
            ".76555555555567.",
            ".76550330330567.",
            ".76503003003567.",
            ".76530000003567.",
            ".76553000035567.",
            ".76555300355567.",
            ".76555530555567.",
            ".76555553555567.",
            ".76555555555567.",
            ".76666666666667.",
            ".77777777777777.",
            "................",
            "................");
    }

    public override string Id => "rising";

    public override string Title => "RISING";

    public override string Blurb => "THE WALL COMES DOWN BRICK BY BRICK. BREAK IT OR BE BURIED.";

    public override int MapWidth => FieldCols;

    public override int MapHeight => FieldRows;

    public override LayerSpec[] Layers => [LayerSpec.Surface(_backFill), LayerSpec.Tiles(_field)];

    public override void Init(Chip chip)
    {
        _phase = Phase.Title;
        _phaseTick = 0;
    }

    public override void Update(Chip chip)
    {
        _phaseTick++;

        if (!_saveLoaded)
        {
            _saveLoaded = true;
            var save = chip.Load(0);
            _best = save[0] | save[1] << 8;
        }

        // The rise rumbles for a moment after every step.
        if (_rumbleFrames > 0)
        {
            chip.Noise(60 + _rumbleFrames * 9, pitch: 1);
            chip.Pulse(2, 30 + _rumbleFrames * 4, 130, duty: 0);
            _rumbleFrames--;
        }

        switch (_phase)
        {
            case Phase.Title:
            case Phase.GameOver:
                if (_phaseTick > 20 && AnyPressed(chip))
                {
                    StartRun(chip);
                }

                break;

            case Phase.Serving:
                DrivePaddle(chip);
                _ballX = _paddleX;
                _ballY = PaddleY - 6;

                if (chip.BtnP(0, Pad.A))
                {
                    _phase = Phase.Playing;
                    var lean = (Rnd() % 2 == 0 ? -1 : 1) * 0.45f;
                    _ballVx = lean;
                    _ballVy = -1f;
                    Normalise();
                    chip.Pulse(1, 660, 60, duty: 2);
                }

                break;

            case Phase.Playing:
                DrivePaddle(chip);
                StepBall(chip);
                StepDrops(chip);
                StepRise(chip);
                break;
        }
    }

    public override void Draw(Chip chip)
    {
        if (_shake > 0)
        {
            chip.Bend(0, chip.Rnd.Next(-_shake, _shake + 1), chip.Rnd.Next(-_shake, _shake + 1));
            _shake--;
        }

        chip.Cls(Ink.Night);
        chip.Layer(0);
        chip.Layer(1, 0, -HudHeight);

        if (_phase == Phase.Title || _phase == Phase.GameOver)
        {
            DrawTitle(chip);
            return;
        }

        // The rim the field lives in.
        chip.Rect(LeftWall - 3, HudHeight, 3, Demake64.Height - HudHeight, Ink.Slate);
        chip.Rect(RightWall, HudHeight, 3, Demake64.Height - HudHeight, Ink.Slate);

        // The buried line: where the wall wins.
        if (_phase == Phase.Playing && HighestBrickRow() >= BuriedRow - 2)
        {
            var flash = _phaseTick / 8 % 2 == 0 ? Ink.Coral : Ink.DeepRed;
            chip.Rect(LeftWall, HudHeight + BuriedRow * Tile, RightWall - LeftWall, 1, flash);
        }

        DrawPops(chip);

        foreach (var drop in _drops)
        {
            chip.Spr(drop.Kind switch
            {
                0 => _wideTile,
                1 => _slowTile,
                _ => _lifeTile,
            }, (int)drop.X - 8, (int)drop.Y - 8);
        }

        // The paddle: rects carry no budget, and the wide state reads at a
        // glance.
        var half = _paddleW / 2;
        chip.Rect((int)_paddleX - half, PaddleY, _paddleW, 5, Ink.Silver);
        chip.Rect((int)_paddleX - half + 2, PaddleY + 1, _paddleW - 4, 2, Ink.White);

        if (_wideTicks > 0)
        {
            chip.Rect((int)_paddleX - half, PaddleY, 3, 5, Ink.Sun);
            chip.Rect((int)_paddleX + half - 3, PaddleY, 3, 5, Ink.Sun);
        }

        // The ball, burning, with two closed-form ghosts behind it.
        chip.SprS(_ballFill, (int)(_ballX - _ballVx * 3) - 3, (int)(_ballY - _ballVy * 3) - 3, 6, 0, Blend.Add);
        chip.SprS(_ballFill, (int)(_ballX - _ballVx * 6) - 2, (int)(_ballY - _ballVy * 6) - 2, 4, 0, Blend.Add);
        chip.SprS(_ballFill, (int)_ballX - 4, (int)_ballY - 4, 8, 0, Blend.Add);

        DrawHud(chip);

        if (_phase == Phase.Serving && _phaseTick / 24 % 2 == 0)
        {
            chip.PrintCentered("A SERVES", PaddleY - 26, Ink.Cream);
        }
    }

    private static ushort[] MakeEmptyField()
    {
        var field = new ushort[FieldCols * FieldRows];
        Array.Fill(field, (ushort)0xFFFF);
        return field;
    }

    private void StartRun(Chip chip)
    {
        _phase = Phase.Serving;
        _phaseTick = 0;
        _score = 0;
        _wave = 0;
        _lives = 3;
        _paddleX = Demake64.Width / 2f;
        _paddleW = 28;
        _wideTicks = 0;
        _slowTicks = 0;
        _ballSpeed = 2.1f;
        _risePeriod = StartRisePeriod;
        _riseTick = 0;
        _pops.Clear();
        _drops.Clear();
        Array.Clear(_bricks);

        for (var y = 0; y < FieldRows; y++)
        {
            for (var x = 0; x < FieldCols; x++)
            {
                chip.MapSet(1, x, y, 0xFFFF);
            }
        }

        // Five rows to start; the abyss supplies the rest.
        for (var row = 4; row >= 0; row--)
        {
            SpawnRow(chip, row);
        }

        chip.Say("RISING");
    }

    private void DrivePaddle(Chip chip)
    {
        var speed = 3.4f;

        if (chip.Btn(0, Pad.Left))
        {
            _paddleX -= speed;
        }

        if (chip.Btn(0, Pad.Right))
        {
            _paddleX += speed;
        }

        var half = _paddleW / 2;
        _paddleX = Math.Clamp(_paddleX, LeftWall + half, RightWall - half);

        if (_wideTicks > 0 && --_wideTicks == 0)
        {
            _paddleW = 28;
        }

        if (_slowTicks > 0)
        {
            _slowTicks--;
        }
    }

    private void StepBall(Chip chip)
    {
        var speed = _ballSpeed * (_slowTicks > 0 ? 0.65f : 1f);
        var steps = 2;

        for (var s = 0; s < steps; s++)
        {
            _ballX += _ballVx * speed / steps;
            _ballY += _ballVy * speed / steps;

            if (_ballX < LeftWall + 3)
            {
                _ballX = LeftWall + 3;
                _ballVx = Math.Abs(_ballVx);
                chip.Pulse(1, 300, 40, duty: 1);
            }
            else if (_ballX > RightWall - 3)
            {
                _ballX = RightWall - 3;
                _ballVx = -Math.Abs(_ballVx);
                chip.Pulse(1, 300, 40, duty: 1);
            }

            if (_ballY < HudHeight + 3)
            {
                _ballY = HudHeight + 3;
                _ballVy = Math.Abs(_ballVy);
                chip.Pulse(1, 300, 40, duty: 1);
            }

            // The paddle: english by where the ball lands on it.
            var half = _paddleW / 2;

            if (_ballVy > 0 && _ballY >= PaddleY - 3 && _ballY <= PaddleY + 4 &&
                _ballX >= _paddleX - half - 3 && _ballX <= _paddleX + half + 3)
            {
                _ballY = PaddleY - 3;
                var lean = (_ballX - _paddleX) / half;
                _ballVx = Math.Clamp(lean, -0.9f, 0.9f);
                _ballVy = -1f;
                Normalise();
                chip.Pulse(1, 440, 50, duty: 2);
            }

            HitBricks(chip);
        }

        if (_ballY > Demake64.Height + 6)
        {
            _lives--;
            chip.Noise(170, pitch: 2);

            if (_lives <= 0)
            {
                EndRun(chip);
            }
            else
            {
                _phase = Phase.Serving;
                _phaseTick = 0;
            }
        }
    }

    private void HitBricks(Chip chip)
    {
        var cx = (int)(_ballX / Tile);
        var cy = (int)((_ballY - HudHeight) / Tile);

        if (cx < 0 || cx >= FieldCols || cy < 0 || cy >= FieldRows)
        {
            return;
        }

        var index = cy * FieldCols + cx;

        if (_bricks[index] == 0)
        {
            return;
        }

        // Bounce off the shallower penetration axis.
        var cellCentreX = cx * Tile + Tile / 2;
        var cellCentreY = HudHeight + cy * Tile + Tile / 2;
        var dx = _ballX - cellCentreX;
        var dy = _ballY - cellCentreY;

        if (Math.Abs(dx) > Math.Abs(dy))
        {
            _ballVx = dx > 0 ? Math.Abs(_ballVx) : -Math.Abs(_ballVx);
        }
        else
        {
            _ballVy = dy > 0 ? Math.Abs(_ballVy) : -Math.Abs(_ballVy);
        }

        var kind = _bricks[index];

        if (kind == 5)
        {
            // Stone cracks first.
            _bricks[index] = 6;
            chip.MapSet(1, cx, cy, _stoneCrackedFill);
            chip.Pulse(1, 180, 60, duty: 0);
            return;
        }

        _bricks[index] = 0;
        chip.MapSet(1, cx, cy, 0xFFFF);
        _score += kind == 6 ? 50 : kind * 10;
        _pops.Add((cx * Tile + Tile / 2 - 10, HudHeight + cy * Tile + Tile / 2 - 10, 1, -1));
        chip.Pulse(1, 520 + kind * 90, 60, duty: 2);

        // Some bricks carry gifts down with them.
        if (Rnd() % 100 < 15)
        {
            _drops.Add((cx * Tile + Tile / 2, HudHeight + cy * Tile + Tile / 2, (int)(Rnd() % 100) switch
            {
                < 45 => 0,
                < 80 => 1,
                _ => 2,
            }));
        }
    }

    private void StepDrops(Chip chip)
    {
        for (var i = _drops.Count - 1; i >= 0; i--)
        {
            var drop = _drops[i];
            drop.Y += 1.1f;
            _drops[i] = drop;

            if (drop.Y > Demake64.Height + 8)
            {
                _drops.RemoveAt(i);
                continue;
            }

            var half = _paddleW / 2;

            if (drop.Y >= PaddleY - 4 && drop.Y <= PaddleY + 6 &&
                drop.X >= _paddleX - half - 6 && drop.X <= _paddleX + half + 6)
            {
                _drops.RemoveAt(i);
                chip.Pulse(1, 990, 100, duty: 2);

                switch (drop.Kind)
                {
                    case 0:
                        _paddleW = 44;
                        _wideTicks = 10 * Demake64.TicksPerSecond;
                        break;

                    case 1:
                        _slowTicks = 8 * Demake64.TicksPerSecond;
                        break;

                    default:
                        _lives = Math.Min(_lives + 1, 4);
                        break;
                }
            }
        }
    }

    private void StepRise(Chip chip)
    {
        _riseTick++;

        if (_riseTick < _risePeriod)
        {
            return;
        }

        _riseTick = 0;
        _wave++;
        _risePeriod = Math.Max(MinRisePeriod, StartRisePeriod - _wave * 30);
        _ballSpeed = Math.Min(3.4f, _ballSpeed + 0.06f);

        // One register drags the whole wall down a row; a fresh row grows in
        // at the top. This is what MAPSHIFT was minted for.
        for (var y = FieldRows - 1; y >= 1; y--)
        {
            for (var x = 0; x < FieldCols; x++)
            {
                _bricks[y * FieldCols + x] = _bricks[(y - 1) * FieldCols + x];
            }
        }

        Array.Clear(_bricks, 0, FieldCols);
        chip.MapShift(1, 0, 1);
        SpawnRow(chip, 0);

        _shake = 3;
        _rumbleFrames = Math.Max(_rumbleFrames, 10);

        if (HighestBrickRow() >= BuriedRow)
        {
            EndRun(chip);
        }
    }

    private void SpawnRow(Chip chip, int row)
    {
        var density = Math.Min(88, 55 + _wave * 3);

        for (var x = 1; x < FieldCols - 1; x++)
        {
            if (Rnd() % 100 >= density)
            {
                continue;
            }

            byte kind = Rnd() % 100 < Math.Min(20, 6 + _wave) ? (byte)5 : (byte)(1 + Rnd() % 4);
            _bricks[row * FieldCols + x] = kind;
            chip.MapSet(1, x, row, kind == 5 ? _stoneFill : _brickFills[kind - 1]);
        }
    }

    private int HighestBrickRow()
    {
        for (var y = FieldRows - 1; y >= 0; y--)
        {
            for (var x = 0; x < FieldCols; x++)
            {
                if (_bricks[y * FieldCols + x] != 0)
                {
                    return y;
                }
            }
        }

        return -1;
    }

    private void EndRun(Chip chip)
    {
        _phase = Phase.GameOver;
        _phaseTick = 0;
        chip.Noise(200, pitch: 1);
        chip.Say(_lives <= 0 ? "GAME OVER" : "BURIED");

        if (_score > _best)
        {
            _best = _score;
            Span<byte> save = stackalloc byte[Demake64.SaveBytes];
            save[0] = (byte)(_best & 0xFF);
            save[1] = (byte)(_best >> 8 & 0xFF);
            chip.Save(0, save);
        }

        chip.PostScore(0, _score);
    }

    private void DrawPops(Chip chip)
    {
        for (var i = _pops.Count - 1; i >= 0; i--)
        {
            var pop = _pops[i];

            if (pop.Phase < 0)
            {
                pop = (pop.X, pop.Y, pop.Kind, (17 - chip.Frame % 17) % 17 << 8);
            }

            var age = (pop.Phase & 0xFF) + 1;

            if (age > 17)
            {
                _pops.RemoveAt(i);
                continue;
            }

            _pops[i] = (pop.X, pop.Y, pop.Kind, pop.Phase & ~0xFF | age);
            chip.SprS(_sparkFill, pop.X, pop.Y, 20, pop.Phase >> 8, Blend.Add);
        }
    }

    private void DrawHud(Chip chip)
    {
        chip.Rect(0, 0, Demake64.Width, HudHeight, Ink.Night);
        chip.Rect(0, HudHeight - 1, Demake64.Width, 1, Ink.Slate);
        chip.Print($"{_score:00000}", 8, 4, Ink.Sun);
        chip.Print($"BEST {_best:00000}", 96, 4, Ink.Cream);
        chip.Print($"WAVE {_wave + 1}", 232, 4, Ink.Ice);
        chip.Print($"LIVES {_lives}", 320, 4, Ink.Cream);
    }

    private void DrawTitle(Chip chip)
    {
        chip.PrintCentered("RISING", 44, Ink.Sun);
        chip.PrintCentered("THE WALL COMES DOWN", 62, Ink.Cream);

        // The cast: the four jewels and the stone, woven live on the title.
        var start = (Demake64.Width - 5 * 26 + 10) / 2;

        for (var i = 0; i < 4; i++)
        {
            chip.SprS(_brickFills[i], start + i * 26, 88, 16, 0, Blend.Opaque);
        }

        chip.SprS(_stoneFill, start + 4 * 26, 88, 16, 0, Blend.Opaque);

        chip.PrintCentered("PAD MOVES - A SERVES", 124, Ink.Ice);
        chip.PrintCentered("EVERY WAVE THE WALL STEPS CLOSER", 136, Ink.Ice);
        chip.PrintCentered("STONE TAKES TWO - DO NOT GET BURIED", 148, Ink.Ice);

        if (_phase == Phase.GameOver)
        {
            chip.PrintCentered($"SCORE {_score}  -  BEST {_best}", 170, Ink.Lime);
        }
        else if (_best > 0)
        {
            chip.PrintCentered($"BEST {_best}", 170, Ink.Lime);
        }

        if (_phaseTick / 24 % 2 == 0)
        {
            chip.PrintCentered("PRESS A", 196, Ink.Cream);
        }
    }

    private void Normalise()
    {
        var len = MathF.Sqrt(_ballVx * _ballVx + _ballVy * _ballVy);
        _ballVx /= len;
        _ballVy /= len;
    }

    private bool AnyPressed(Chip chip)
    {
        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            if (chip.BtnP(pad, Pad.A) || chip.BtnP(pad, Pad.Start))
            {
                return true;
            }
        }

        return false;
    }

    private uint Rnd()
    {
        _seed ^= _seed << 13;
        _seed ^= _seed >> 17;
        _seed ^= _seed << 5;
        return _seed;
    }
}
