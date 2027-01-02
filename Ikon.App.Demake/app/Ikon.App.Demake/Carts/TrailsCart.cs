namespace Ikon.App.Demake;

/// <summary>
/// A duel of light trails for one to four pads, first to three rounds. When only
/// one person plays, the machine rides against them. Everything is lines: the
/// game stores no pixels, and the glow and the crashes are one formula per rider.
/// </summary>
public sealed class TrailsCart : Cart
{
    private const int ArenaLeft = 6;
    private const int ArenaTop = 16;
    private const int ArenaRight = Demake64.Width - 6;
    private const int ArenaBottom = Demake64.Height - 6;
    private const int Step = 2;
    private const int TicksPerStep = 2;
    private const int WinsToTakeMatch = 3;

    private static readonly byte[] RiderColors = [Ink.Teal, Ink.Coral, Ink.Amber, Ink.Pink];
    private static readonly string[] RiderHex = ["#14868F", "#F0765A", "#F0930F", "#F07AA8"];

    private readonly Rider?[] _riders = new Rider?[Demake64.MaxPads];
    private readonly HashSet<(int X, int Y)> _occupied = [];
    private readonly byte[] _haloColors = new byte[Demake64.MaxPads];
    private readonly ushort[] _pulseFills = new ushort[Demake64.MaxPads];
    private readonly ushort[] _crashFills = new ushort[Demake64.MaxPads];
    private readonly ushort _gridFill;

    public override int MapWidth => 24;

    public override int MapHeight => 14;

    public override LayerSpec[] Layers => [LayerSpec.Surface(_gridFill)];
    private readonly List<(int X, int Y, int Pad, int Phase)> _crashPops = [];
    private Phase _phase = Phase.Countdown;
    private int _phaseTicks;
    private int _lastWinner = -1;
    private int _crashFrames;
    private int _shake;

    public TrailsCart()
    {
        // The arena floor: a woven grid breathing under everything, the
        // sixteen-pixel lattice glowing faintly at its lines. The whole
        // backdrop is one formula on one register.
        var gridShades = $"{Ink.Char("#2E222F")}{Ink.Char("#323353")}{Ink.Char("#0B5E65")}";
        var gridBank = AddBank("." + gridShades);
        _gridFill = Material(gridBank,
            "x\nfrac\nsub 0.5\nabs\nmul 2\nst v0\nld v0\nmul v0\nmul v0\nst v0\nld v0\nmul v0\nmul v0\nst v0\n"
            + "y\nfrac\nsub 0.5\nabs\nmul 2\nst v1\nld v1\nmul v1\nmul v1\nst v1\nld v1\nmul v1\nmul v1\n"
            + "max v0\nst v2\n"
            + "t\nmul 0.4\nfrac\nsub 0.5\nabs\nmul 0.2\nadd v2\nmul 0.7\n"
            + $"ramp {gridShades} dither 0.25 probes 1\n");

        // One glow and one explosion, woven once and recoloured per rider
        // through its bank — so four riders share one drawing. The cart still stores no pixels.
        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            // The ramp search can come home with fewer steps than asked for
            // when a hue family is sparse in the master 64 — index from the
            // ends, never by position.
            var shades = Ink.Ramp(RiderHex[pad], 4);
            var mid = shades[Math.Min(2, shades.Length - 1)];
            var top = shades[^1];
            var bank = AddBank("." + shades + Ink.Char("#FFF7E8"));
            _haloColors[pad] = (byte)Demake64.ArtCharset.IndexOf(shades[0]);

            // The head burns: a soft radial core breathing on its own clock.
            _pulseFills[pad] = Material(bank,
                "t\nmul 1.6\nfrac\nsub 0.5\nabs\nmul 0.5\nst v0\n"
                + "rad\nmul 2.4\nmul -1\nadd 0.9\nadd v0\n"
                + $"ramp .{shades}{Ink.Char("#FFF7E8")} dither 0.15 probes 1\n");

            // A crash is IKARO's torn ring in the rider's own light — the
            // cycle is ~22 frames, phase-pinned to the moment of impact.
            _crashFills[pad] = Material(bank,
                "t\nmul 2.7\nfrac\nmul 0.37\nst v3\n"
                + "ld v3\nmul 1.5\nadd 0.2\nst v2\n"
                + "ld v3\nmul 2.3\nsub 0.3\nst v0\n"
                + "rad\nmul 2\nst v1\n"
                + "ld v2\nsub v1\nstep 0\nst v2\n"
                + "ld v1\nsub v0\nstep 0\nmul v2\nst v2\n"
                + "cells 6 seed 40 jitter 1.4 period 1\nmul 0.7\nadd 0.4\nmul v2\n"
                + $"ramp ..{mid}{top}{Ink.Char("#FFF7E8")} dither 0.2 probes 1\n");
        }
    }

    private enum Phase
    {
        Countdown,
        Battle,
        RoundOver,
        MatchOver
    }

    public override string Id => "trails";

    public override string Title => "NEON TRAILS";


    public override string Blurb => "LEAVE A WALL BEHIND YOU. LAST RIDER MOVING WINS THE ROUND.";

    public override void Init(Chip chip)
    {
        StartRound(chip);
    }

    public override void Update(Chip chip)
    {
        if (chip.ConnectedPads == 0)
        {
            return;
        }

        _phaseTicks++;

        // Crash noise rings across phase changes, re-asserted while it decays.
        if (_crashFrames > 0)
        {
            chip.Noise(_crashFrames * 8, pitch: 5);
            _crashFrames--;
        }

        switch (_phase)
        {
            case Phase.Countdown:
                // A beep per countdown digit, a higher one on GO.
                if (_phaseTicks % Demake64.TicksPerSecond < 8)
                {
                    chip.Pulse(0, 440, 90, duty: 2);
                }

                if (_phaseTicks >= 3 * Demake64.TicksPerSecond)
                {
                    _phase = Phase.Battle;
                    _phaseTicks = 0;
                }

                ReadSteering(chip);
                break;

            case Phase.Battle:
                if (_phaseTicks < 10)
                {
                    chip.Pulse(0, 880, 100, duty: 2);
                }

                ReadSteering(chip);
                StepRiders(chip);
                break;

            case Phase.RoundOver:
                if (_phaseTicks >= 2 * Demake64.TicksPerSecond)
                {
                    StartRound(chip);
                }

                break;

            case Phase.MatchOver:
                for (var pad = 0; pad < Demake64.MaxPads; pad++)
                {
                    if (chip.BtnP(pad, Pad.Start))
                    {
                        foreach (var rider in _riders)
                        {
                            if (rider != null)
                            {
                                rider.Wins = 0;
                            }
                        }

                        StartRound(chip);
                    }
                }

                break;
        }
    }

    public override void Draw(Chip chip)
    {
        chip.Cls(Ink.Night);
        chip.Layer(0);

        // A crash rocks the arena. Everything here is rects and lines, so
        // the draw origin itself jolts and the HUD stays put.
        var jx = 0;
        var jy = 0;

        if (_shake > 0)
        {
            jx = chip.Rnd.Next(-_shake, _shake + 1);
            jy = chip.Rnd.Next(-_shake, _shake + 1);
            _shake--;
        }

        chip.Rect(ArenaLeft - 2 + jx, ArenaTop - 2 + jy, ArenaRight - ArenaLeft + 4, ArenaBottom - ArenaTop + 4, Ink.Sea, fill: false);
        chip.Line(ArenaLeft - 2 + jx, ArenaTop - 2 + jy, ArenaRight + 2 + jx, ArenaTop - 2 + jy, Ink.Teal);
        chip.Line(ArenaLeft - 2 + jx, ArenaBottom + 2 + jy, ArenaRight + 2 + jx, ArenaBottom + 2 + jy, Ink.Teal);
        chip.Line(ArenaLeft - 2 + jx, ArenaTop - 2 + jy, ArenaLeft - 2 + jx, ArenaBottom + 2 + jy, Ink.Teal);
        chip.Line(ArenaRight + 2 + jx, ArenaTop - 2 + jy, ArenaRight + 2 + jx, ArenaBottom + 2 + jy, Ink.Teal);

        // Neon needs its bloom: every trail's halo first, every core on top,
        // so no rider's glow dims another's line.
        foreach (var rider in ActiveRiders())
        {
            DrawTrailHalo(chip, rider, jx, jy);
        }

        foreach (var rider in ActiveRiders())
        {
            DrawTrail(chip, rider, jx, jy);
        }

        DrawCrashPops(chip, jx, jy);
        DrawHud(chip);

        if (chip.ConnectedPads == 0)
        {
            chip.PrintCentered("NEON TRAILS", 76, Ink.Teal);
            chip.PrintCentered("PRESS ANY BUTTON TO GRAB A PAD", 92, Ink.Sky);
            return;
        }

        switch (_phase)
        {
            case Phase.Countdown:
                var count = 3 - _phaseTicks / Demake64.TicksPerSecond;
                chip.Circ(Demake64.Width / 2, 90, 14 + _phaseTicks % Demake64.TicksPerSecond / 4, Ink.Sun, fill: false);
                chip.PrintCentered(count.ToString(), 87, Ink.Sun);
                break;

            case Phase.RoundOver:
                chip.PrintCentered(_lastWinner >= 0 ? $"{RiderLabel(_lastWinner)} TAKES THE ROUND" : "MUTUAL WIPEOUT", 87, Ink.Sun);
                break;

            case Phase.MatchOver:
                chip.PrintCentered($"{RiderLabel(_lastWinner)} WINS THE MATCH", 80, Ink.Sun);
                chip.PrintCentered("PRESS START", 96, Ink.White);
                break;
        }
    }

    private void StartRound(Chip chip)
    {
        _occupied.Clear();
        _crashPops.Clear();
        _shake = 0;
        _phase = Phase.Countdown;
        _phaseTicks = 0;

        var riderCount = Math.Max(2, chip.ConnectedPads);

        // Every coordinate stays on the even 2px lattice — a rider born on an odd
        // row would slide BETWEEN the cells of perpendicular trails and never
        // collide with them.
        var midX = (ArenaLeft + ArenaRight) / 2 & ~1;
        var midY = (ArenaTop + ArenaBottom) / 2 & ~1;

        (int X, int Y, int Dx, int Dy)[] starts =
        [
            (ArenaLeft + 20, midY, Step, 0),
            (ArenaRight - 20, midY, -Step, 0),
            (midX, ArenaTop + 16, 0, Step),
            (midX, ArenaBottom - 16, 0, -Step)
        ];

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            var wins = _riders[pad]?.Wins ?? 0;

            if (pad < riderCount || chip.IsConnected(pad))
            {
                var start = starts[pad];
                _riders[pad] = new Rider
                {
                    X = start.X,
                    Y = start.Y,
                    Dx = start.Dx,
                    Dy = start.Dy,
                    Alive = true,
                    IsAi = !chip.IsConnected(pad),
                    Wins = wins
                };
                // Two copies: a fixed anchor at the spawn plus the live head the
                // step loop keeps overwriting.
                _riders[pad]!.Points.Add((start.X, start.Y));
                _riders[pad]!.Points.Add((start.X, start.Y));
                _occupied.Add((start.X, start.Y));
            }
            else
            {
                _riders[pad] = null;
            }
        }
    }

    private void ReadSteering(Chip chip)
    {
        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            var rider = _riders[pad];

            if (rider == null || !rider.Alive || rider.IsAi)
            {
                continue;
            }

            if (chip.Btn(pad, Pad.Up) && rider.Dy == 0)
            {
                rider.Turn(0, -Step);
            }
            else if (chip.Btn(pad, Pad.Down) && rider.Dy == 0)
            {
                rider.Turn(0, Step);
            }
            else if (chip.Btn(pad, Pad.Left) && rider.Dx == 0)
            {
                rider.Turn(-Step, 0);
            }
            else if (chip.Btn(pad, Pad.Right) && rider.Dx == 0)
            {
                rider.Turn(Step, 0);
            }
        }
    }

    private void StepRiders(Chip chip)
    {
        if (_phaseTicks % TicksPerStep != 0)
        {
            return;
        }

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            var rider = _riders[pad];

            if (rider == null || !rider.Alive)
            {
                continue;
            }

            // A rider whose pad vanished mid-round hands the bars to the AI
            // instead of driving straight into the nearest wall.
            if (rider.IsAi || !chip.IsConnected(pad))
            {
                SteerAi(chip, rider);
            }

            var nx = rider.X + rider.Dx;
            var ny = rider.Y + rider.Dy;

            if (IsBlocked(nx, ny))
            {
                rider.Alive = false;
                _crashFrames = 22;
                _crashPops.Add((rider.X, rider.Y, pad, -1));
                _shake = Math.Min(_shake + 4, 6);
                continue;
            }

            rider.X = nx;
            rider.Y = ny;
            rider.Points[^1] = (nx, ny);
            _occupied.Add((nx, ny));
        }

        var alive = ActiveRiders().Where(r => r.Alive).ToList();

        if (alive.Count <= 1)
        {
            var winner = alive.Count == 1 ? alive[0] : null;
            _lastWinner = winner != null ? Array.IndexOf(_riders, winner) : -1;

            if (winner != null)
            {
                winner.Wins++;
            }

            _phase = winner != null && winner.Wins >= WinsToTakeMatch
                ? Phase.MatchOver
                : Phase.RoundOver;
            _phaseTicks = 0;

            if (_phase == Phase.MatchOver && winner != null)
            {
                chip.Say(winner.IsAi
                    ? "THE MACHINE WINS THE MATCH"
                    : $"PLAYER {NumberWord(_lastWinner + 1)} WINS THE MATCH");

                if (!winner.IsAi)
                {
                    chip.PostScore(_lastWinner, winner.Wins);
                }
            }
            else if (winner == null)
            {
                chip.Say("WIPEOUT");
            }
        }
    }

    private void SteerAi(Chip chip, Rider rider)
    {
        var ahead = (rider.X + rider.Dx * 3, rider.Y + rider.Dy * 3);
        var mustTurn = IsBlocked(rider.X + rider.Dx, rider.Y + rider.Dy) || IsBlocked(ahead.Item1, ahead.Item2);

        if (!mustTurn && chip.Rnd.Next(60) != 0)
        {
            return;
        }

        (int Dx, int Dy)[] options = rider.Dx == 0
            ? [(-Step, 0), (Step, 0)]
            : [(0, -Step), (0, Step)];

        var open = options
            .Where(o => !IsBlocked(rider.X + o.Dx, rider.Y + o.Dy) && !IsBlocked(rider.X + o.Dx * 4, rider.Y + o.Dy * 4))
            .ToList();

        if (open.Count == 0)
        {
            open = options.Where(o => !IsBlocked(rider.X + o.Dx, rider.Y + o.Dy)).ToList();
        }

        if (open.Count == 0)
        {
            if (mustTurn)
            {
                var fallback = options[chip.Rnd.Next(options.Length)];
                rider.Turn(fallback.Dx, fallback.Dy);
            }

            return;
        }

        if (mustTurn || chip.Rnd.Next(3) == 0)
        {
            var pick = open[chip.Rnd.Next(open.Count)];
            rider.Turn(pick.Dx, pick.Dy);
        }
    }

    private bool IsBlocked(int x, int y)
    {
        if (x <= ArenaLeft || x >= ArenaRight || y <= ArenaTop || y >= ArenaBottom)
        {
            return true;
        }

        return _occupied.Contains((x, y));
    }

    private string RiderLabel(int pad) =>
        pad >= 0 && _riders[pad] is { IsAi: true } ? "AI" : $"P{pad + 1}";

    private static string NumberWord(int n) => n switch
    {
        1 => "ONE",
        2 => "TWO",
        3 => "THREE",
        _ => "FOUR"
    };

    private IEnumerable<Rider> ActiveRiders()
    {
        foreach (var rider in _riders)
        {
            if (rider != null)
            {
                yield return rider;
            }
        }
    }

    private void DrawTrailHalo(Chip chip, Rider rider, int jx, int jy)
    {
        var pad = Array.IndexOf(_riders, rider);
        var halo = _haloColors[pad];

        for (var i = 1; i < rider.Points.Count; i++)
        {
            var (x1, y1) = rider.Points[i - 1];
            var (x2, y2) = rider.Points[i];
            chip.Line(x1 + jx + 1, y1 + jy, x2 + jx + 1, y2 + jy, halo);
            chip.Line(x1 + jx - 1, y1 + jy, x2 + jx - 1, y2 + jy, halo);
            chip.Line(x1 + jx, y1 + jy + 1, x2 + jx, y2 + jy + 1, halo);
            chip.Line(x1 + jx, y1 + jy - 1, x2 + jx, y2 + jy - 1, halo);
        }
    }

    private void DrawTrail(Chip chip, Rider rider, int jx, int jy)
    {
        var pad = Array.IndexOf(_riders, rider);
        var color = RiderColors[pad];

        for (var i = 1; i < rider.Points.Count; i++)
        {
            var (x1, y1) = rider.Points[i - 1];
            var (x2, y2) = rider.Points[i];
            chip.Line(x1 + jx, y1 + jy, x2 + jx, y2 + jy, color);
        }

        if (rider.Alive)
        {
            chip.Circ(rider.X + jx, rider.Y + jy, 3, color, fill: true);
            // The head burns over its own silhouette, each rider on a
            // different beat of the same breath.
            chip.SprS(_pulseFills[pad], rider.X + jx - 6, rider.Y + jy - 6, 12, pad * 9, Blend.Add);
        }
        else
        {
            chip.Circ(rider.X + jx, rider.Y + jy, 5, Ink.Grey, fill: false);
        }
    }

    private void DrawCrashPops(Chip chip, int jx, int jy)
    {
        // A crash blooms one torn ring in the rider's colour and is gone.
        // Phase packs the material-cycle alignment high, age low.
        for (var i = _crashPops.Count - 1; i >= 0; i--)
        {
            var pop = _crashPops[i];

            if (pop.Phase < 0)
            {
                pop = (pop.X, pop.Y, pop.Pad, (22 - chip.Frame % 22) % 22 << 8);
            }

            var age = (pop.Phase & 0xFF) + 1;

            if (age > 22)
            {
                _crashPops.RemoveAt(i);
                continue;
            }

            _crashPops[i] = (pop.X, pop.Y, pop.Pad, pop.Phase & ~0xFF | age);
            chip.SprS(_crashFills[pop.Pad], pop.X + jx - 15, pop.Y + jy - 15, 30, pop.Phase >> 8, Blend.Add);
        }
    }

    private void DrawHud(Chip chip)
    {
        chip.Print("NEON TRAILS", 8, 4, Ink.Silver);

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            var rider = _riders[pad];

            if (rider == null)
            {
                continue;
            }

            var label = rider.IsAi ? "AI" : $"P{pad + 1}";
            chip.Print($"{label} {rider.Wins}", 224 + pad * 38, 4, RiderColors[pad]);
        }
    }

    private sealed class Rider
    {
        public int X;
        public int Y;
        public int Dx;
        public int Dy;
        public bool Alive;
        public bool IsAi;
        public int Wins;
        public List<(int X, int Y)> Points { get; } = [];

        public void Turn(int dx, int dy)
        {
            if (dx == -Dx && dy == -Dy)
            {
                return;
            }

            if (dx == Dx && dy == Dy)
            {
                return;
            }

            // The current head becomes a fixed corner; the appended copy is the
            // new live head.
            Points.Add((X, Y));
            Dx = dx;
            Dy = dy;
        }
    }
}
