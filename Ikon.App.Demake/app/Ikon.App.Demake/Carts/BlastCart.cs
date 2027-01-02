namespace Ikon.App.Demake;

/// <summary>
/// BLAST ARENA — four-player bomb duelling, best of five. Empty pads are taken
/// by the machine, so the cart is playable alone and fills up as people follow
/// the link; a player joining mid-match takes over their seat at the next round.
///
/// The static arena — border and pillars — is drawn with rects, which carry no
/// budget. Only what moves or dies takes a sprite: soft blocks, bombs, flame,
/// pickups and the four fighters, which lands around ninety against the 128
/// IRIS will draw.
/// </summary>
public sealed class BlastCart : Cart
{
    // Odd on both axes so the indestructible pillars land on even cells and
    // every corridor stays a corridor. Sized to the raster: 8 + 23*16 = 376 of
    // 384 across, 26 + 11*16 = 202 of 216 down.
    private const int Cols = 23;
    private const int Rows = 11;
    private const int Tile = Demake64.TileSize;
    private const int HudHeight = 16;
    private const int OriginX = 8;
    private const int OriginY = 26;

    private const int RoundsToWin = 3;
    private const int RoundSeconds = 90;
    private const int FuseTicks = 130;

    /// <summary>Ticks held back from the fuse so an escape is walked, not raced.</summary>
    private const int FuseSafetyTicks = 24;
    private const int FlameTicks = 26;
    private const int MaxBombPower = 6;

    private enum Block : byte
    {
        Floor,
        Soft,
        Hard,
    }

    private enum Pickup : byte
    {
        None,
        Bomb,
        Flame,
        Speed,
        Remote,
        Skull,
    }

    private enum Phase
    {
        Title,
        RoundIntro,
        Fighting,
        RoundOver,
        MatchOver,
    }

    private struct Fighter
    {
        public bool Alive;
        public int X;
        public int Y;
        public int Bombs;
        public int Power;
        public int Speed;
        public int Wins;
        public int Facing;
        public bool Remote;
        public int CurseTicks;
        public int AiCooldown;
        public int AiDirection;
        public int AiFleeCell;
    }

    private struct Bomb
    {
        public bool Live;
        public int Cell;
        public int Owner;
        public int Fuse;
        public int Power;
    }

    private readonly int _crateTile;
    private readonly int _bombTile;
    private readonly int _flameTile;
    private readonly int _fighterTile;
    private readonly int _pickupBombTile;
    private readonly int _pickupFlameTile;
    private readonly int _pickupSpeedTile;
    private readonly int _pickupRemoteTile;
    private readonly int _pickupSkullTile;

    private readonly int _crateBank;
    private readonly int _bombBank;
    private readonly int _flameBank;
    private readonly int[] _fighterBanks = new int[Demake64.MaxPads];

    private readonly Block[] _blocks = new Block[Cols * Rows];
    private readonly Pickup[] _pickups = new Pickup[Cols * Rows];
    private readonly int[] _flames = new int[Cols * Rows];
    private ushort _fireFill;
    private ushort _blastFill;
    private ushort _floorFill;
    private int _shake;
    private int _boomFrames;

    // Live blasts, for the capsule pass: centre cell, the real reach of each
    // arm (walls stop them short), and the age driving the bloom.
    private readonly List<(int Cx, int Cy, int L, int R, int U, int D, int Age)> _blasts = [];

    public override int MapWidth => Cols;

    public override int MapHeight => Rows;

    // Both planes live in the UNDERLAY, in order: the moss, then the fire
    // over it. The raster draws only blocks and sprites, so the floor shows
    // through wherever nothing stands — and the fire shows over the floor.
    // A surface behind the raster cannot burn over raster tiles.
    public override LayerSpec[] Layers => [LayerSpec.Surface(_floorFill), LayerSpec.Surface(_blastFill)];

    private readonly Fighter[] _fighters = new Fighter[Demake64.MaxPads];
    private readonly Bomb[] _bombs = new Bomb[24];

    // Scratch for the machine's escape search. A few hundred cells means a
    // breadth-first walk is free; the stamp saves clearing the arrays.
    private readonly int[] _fleeSeen = new int[Cols * Rows];
    private readonly int[] _fleeDepth = new int[Cols * Rows];
    private readonly int[] _fleeDir = new int[Cols * Rows];
    private readonly int[] _fleeQueue = new int[Cols * Rows];
    private int _fleeStamp;

    private static readonly (int X, int Y)[] Corners = [(1, 1), (Cols - 2, 1), (1, Rows - 2), (Cols - 2, Rows - 2)];
    private static readonly (int Dx, int Dy)[] Compass = [(0, -1), (1, 0), (0, 1), (-1, 0)];

    private Phase _phase = Phase.Title;
    private int _phaseTick;
    private int _round;
    private int _timeLeft;
    private int _winner = -1;
    private int _matchWinner = -1;
    private int _sealRing;
    private int _sealTick;
    private bool _saveLoaded;
    private uint _seed = 0x9E3779B9;

    public BlastCart()
    {
        _crateBank = AddBank(".8AC7");
        _bombBank = AddBank(".76530");
        _flameBank = AddBank(".UKQ0");

        // The arena floor is WOVEN: quiet moss over old flagstones, one
        // formula at world coordinates on a map layer that never changes.
        // It replaces some two hundred and fifty rects a frame, and it
        // gives the camera bend something to shake.
        var mossShades = Ink.Ramp("#2E5B33", 4);
        var mossBank = AddBank("." + mossShades);
        _floorFill = Material(mossBank,
            "fbm 13 seed 17 oct 2 gain 0.5 period 13\nmul 0.2\nst v0\n"
            + "cells 13 seed 6 jitter 1.2 period 13\nmul 0.25\nadd v0\nadd 0.35\n"
            + $"ramp {mossShades} dither 0.35 probes 1\n");

        // The blast is not cells: it is a CAPSULE of woven fire, one
        // continuous jet per arm, evaluated at world coordinates and cooled
        // toward the capsule's rim through the edge coordinate. No cell
        // seams, nothing clipped — the form is the flame's skin.
        var blastShades = Ink.Ramp("#E88410", 3);
        var blastBank = AddBank("." + blastShades + Ink.Char("#FFF3C4"));
        _blastFill = Material(blastBank,
            "t\nmul 6.2\ndy\n"
            + "fbm 22 seed 9 oct 3 gain 0.6 period 7\nmul 0.9\nadd 0.15\n"
            + $"ramp .{blastShades}{Ink.Char("#FFF3C4")} dither 0.25 probes 1\n");
        // Fire is a FORMULA now: one material, flickering on t, phased per
        // cell so no two flames burn alike. The tile stays for the tile-art
        // page of history; the arena burns live.
        _fireFill = Material(_flameBank,
            "t\nmul 5.6\ndy\n"
            + "fbm 4 seed 9 oct 2 gain 0.6 period 1\nmul 0.6\nst v1\n"
            + "rad\nmul 2\nmul -1\nadd 0.99\nmul 1.1\nadd v1\nsub 0.3\n"
            + "ramp .KQU0 dither 0.2 probes 1\n");
        _fighterBanks[0] = AddBank(".7pmn0");
        _fighterBanks[1] = AddBank(".7KJU0");
        _fighterBanks[2] = AddBank(".7QUV0");
        _fighterBanks[3] = AddBank(".7z+V0");

        _crateTile = AddTile(_crateBank,
            "7777777777777777",
            "7AAAAAAAAAAAAAA7",
            "7A8888888888888A",
            "7A8CCCCCCCCCC88A",
            "7A8C88888888C88A",
            "7A8C8CCCCCC8C88A",
            "7A8C8C8888C8C88A",
            "7A8C8C8888C8C88A",
            "7A8C8CCCCCC8C88A",
            "7A8C88888888C88A",
            "7A8CCCCCCCCCC88A",
            "7A88888888888C8A",
            "7ACCCCCCCCCCCC8A",
            "7A8888888888888A",
            "7AAAAAAAAAAAAAA7",
            "7777777777777777");

        _bombTile = AddTile(_bombBank,
            "................",
            "..........00....",
            ".........0330...",
            "........055530..",
            ".......0555530..",
            "....7777.0550...",
            "...776677..00...",
            "..77665577......",
            ".7766553377.....",
            ".7665533337.....",
            ".7665333333.....",
            ".7766333337.....",
            "..77663377......",
            "...7766777......",
            "....7777........",
            "................");

        _flameTile = AddTile(_flameBank,
            "................",
            "....K......K....",
            "...KQK....KQK...",
            "..KQUQK..KQUQK..",
            ".KQU00UQKQU00UQK",
            "KQU0000UUU0000UQ",
            "KQU000000000000U",
            "KQ0000000000000U",
            "KQ0000000000000U",
            "KQU000000000000U",
            "KQU0000UUU0000UQ",
            ".KQU00UQKQU00UQK",
            "..KQUQK..KQUQK..",
            "...KQK....KQK...",
            "....K......K....",
            "................");

        _fighterTile = Art(_fighterBanks[0], "fighter");

        _pickupBombTile = AddTile(_crateBank,
            "................",
            ".77777777777777.",
            ".7CCCCCCCCCCCC7.",
            ".7C88888888888C.",
            ".7C8888778888CC.",
            ".7C888777888CCC.",
            ".7C88777788CCCC.",
            ".7C8777777CCCCC.",
            ".7C8777777CCCCC.",
            ".7C88777788CCCC.",
            ".7C888777888CCC.",
            ".7C8888778888CC.",
            ".7C88888888888C.",
            ".7CCCCCCCCCCCC7.",
            ".77777777777777.",
            "................");

        _pickupFlameTile = AddTile(_flameBank,
            "................",
            ".KKKKKKKKKKKKKK.",
            ".KQQQQQQQQQQQQK.",
            ".KQUUUUUUUUUUQK.",
            ".KQUU0000UUUUQK.",
            ".KQU000000UUUQK.",
            ".KQU0000000UUQK.",
            ".KQU00000000UQK.",
            ".KQU00000000UQK.",
            ".KQU0000000UUQK.",
            ".KQU000000UUUQK.",
            ".KQUU0000UUUUQK.",
            ".KQUUUUUUUUUUQK.",
            ".KQQQQQQQQQQQQK.",
            ".KKKKKKKKKKKKKK.",
            "................");

        _pickupSpeedTile = AddTile(_bombBank,
            "................",
            ".77777777777777.",
            ".76666666666667.",
            ".76555555555567.",
            ".76533333335567.",
            ".76500000335567.",
            ".76533000035567.",
            ".76555300003567.",
            ".76555530000567.",
            ".76555533000567.",
            ".76555555300567.",
            ".76555555555567.",
            ".76666666666667.",
            ".77777777777777.",
            "................",
            "................");

        // The detonator: a plunger box with a live button.
        _pickupRemoteTile = AddTile(_bombBank,
            "................",
            ".77777777777777.",
            ".76666666666667.",
            ".76555555555567.",
            ".76550000055567.",
            ".76500330005567.",
            ".76503333005567.",
            ".76503333005567.",
            ".76500330005567.",
            ".76550000055567.",
            ".76555665555567.",
            ".76556776555567.",
            ".76555555555567.",
            ".76666666666667.",
            ".77777777777777.",
            "................");

        // The skull: taking it is a bet.
        _pickupSkullTile = AddTile(_bombBank,
            "................",
            ".77777777777777.",
            ".76666666666667.",
            ".76555555555567.",
            ".76550000005567.",
            ".76500000000567.",
            ".76503000030567.",
            ".76500000000567.",
            ".76550003000567.",
            ".76550000005567.",
            ".76555050505567.",
            ".76555050505567.",
            ".76555555555567.",
            ".76666666666667.",
            ".77777777777777.",
            "................");
    }

    public override string Id => "blast";

    public override string Title => "BLAST ARENA";


    public override string Blurb => "DROP BOMBS, BLOW THROUGH WALLS, BE THE LAST ONE STANDING.";

    public override void Init(Chip chip)
    {
        _phase = Phase.Title;
        _phaseTick = 0;
        _round = 0;
        _matchWinner = -1;
        _saveLoaded = false;

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            _fighters[pad].Wins = 0;
        }
    }

    public override void Update(Chip chip)
    {
        if (!_saveLoaded)
        {
            _saveLoaded = true;
            var save = chip.Load(0);
            _matchesWon = save[0];
        }

        _phaseTick++;

        // The boom is a decay, not an event: a falling rumble under a fading
        // crack, re-asserted while it rings — one register a frame.
        if (_boomFrames > 0)
        {
            chip.Noise(90 + _boomFrames * 11, pitch: _boomFrames > 9 ? 2 : 1);
            chip.Pulse(2, 34 + _boomFrames * 7, 150 + _boomFrames * 8, duty: 0);
            _boomFrames--;
        }

        switch (_phase)
        {
            case Phase.Title:
                if (_phaseTick > 20 && AnyPressed(chip))
                {
                    for (var pad = 0; pad < Demake64.MaxPads; pad++)
                    {
                        _fighters[pad].Wins = 0;
                    }

                    _round = 0;
                    _matchWinner = -1;
                    StartRound(chip);
                    chip.Say("BLAST ARENA");
                }

                break;

            case Phase.RoundIntro:
                if (_phaseTick > 80)
                {
                    _phase = Phase.Fighting;
                    _phaseTick = 0;
                    chip.Say("FIGHT");
                }

                break;

            case Phase.Fighting:
                UpdateFight(chip);
                break;

            case Phase.RoundOver:
                UpdateWorld(chip);

                if (_phaseTick > 110)
                {
                    if (_matchWinner >= 0)
                    {
                        _phase = Phase.MatchOver;
                        _phaseTick = 0;
                        chip.PostScore(_matchWinner, _fighters[_matchWinner].Wins * 100 + _round);
                        _matchesWon++;
                        chip.Save(0, [(byte)Math.Clamp(_matchesWon, 0, 255)]);
                    }
                    else
                    {
                        StartRound(chip);
                    }
                }

                break;

            case Phase.MatchOver:
                if (_phaseTick > 60 && AnyPressed(chip))
                {
                    _phase = Phase.Title;
                    _phaseTick = 0;
                }

                break;
        }
    }

    private int _matchesWon;

    private void UpdateFight(Chip chip)
    {
        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            if (!_fighters[pad].Alive)
            {
                continue;
            }

            // A held pad plays itself; an empty seat is played by the machine.
            if (chip.IsConnected(pad))
            {
                DrivePlayer(chip, pad);
            }
            else
            {
                DriveMachine(chip, pad);
            }
        }

        UpdateWorld(chip);

        if (_phaseTick % Demake64.TicksPerSecond == 0 && _timeLeft > 0)
        {
            _timeLeft--;

            if (_timeLeft == 20)
            {
                chip.Say("SUDDEN DEATH");
            }
        }

        // Out of time: the arena seals itself from the edge inward until only
        // one fighter is left standing.
        if (_timeLeft <= 20)
        {
            _sealTick++;

            if (_sealTick >= 14)
            {
                _sealTick = 0;
                SealNextCell(chip);
            }
        }

        var alive = CountAlive();

        if (alive <= 1)
        {
            _winner = -1;

            for (var pad = 0; pad < Demake64.MaxPads; pad++)
            {
                if (_fighters[pad].Alive)
                {
                    _winner = pad;
                }
            }

            if (_winner >= 0)
            {
                _fighters[_winner].Wins++;

                if (_fighters[_winner].Wins >= RoundsToWin)
                {
                    _matchWinner = _winner;
                }

                chip.Say($"PLAYER {_winner + 1} WINS");
            }
            else
            {
                chip.Say("NOBODY WINS");
            }

            _phase = Phase.RoundOver;
            _phaseTick = 0;
        }
    }

    private void DrivePlayer(Chip chip, int pad)
    {
        var dx = 0;
        var dy = 0;

        if (chip.Btn(pad, Pad.Left))
        {
            dx = -1;
        }
        else if (chip.Btn(pad, Pad.Right))
        {
            dx = 1;
        }

        if (chip.Btn(pad, Pad.Up))
        {
            dy = -1;
        }
        else if (chip.Btn(pad, Pad.Down))
        {
            dy = 1;
        }

        // The skull's joke: left is right and up is down until it wears off.
        if (_fighters[pad].CurseTicks > 0)
        {
            _fighters[pad].CurseTicks--;
            dx = -dx;
            dy = -dy;
        }

        Walk(pad, dx, dy);

        if (chip.BtnP(pad, Pad.A))
        {
            DropBomb(chip, pad);
        }

        // The detonator: B sets off your oldest planted bomb. Click, then
        // the boom arrives from Detonate like any other.
        if (_fighters[pad].Remote && chip.BtnP(pad, Pad.B))
        {
            for (var i = 0; i < _bombs.Length; i++)
            {
                if (_bombs[i].Live && _bombs[i].Owner == pad)
                {
                    _bombs[i].Fuse = 1;
                    chip.Pulse(1, 1250, 45, duty: 1);
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Deliberately beatable: it runs from anything about to go off, bombs what
    /// it is standing next to, and otherwise wanders. An opponent that never
    /// makes a mistake is not fun to share a couch with.
    /// </summary>
    private void DriveMachine(Chip chip, int pad)
    {
        ref var fighter = ref _fighters[pad];
        var cx = CellX(fighter.X);
        var cy = CellY(fighter.Y);

        if (IsDangerous(cx, cy))
        {
            // Walk the whole path out, not one cell of it: standing on your own
            // bomb, every neighbour is still inside the cross, and a one-cell
            // peek concludes there is nowhere to go and mills about until the
            // fuse ends it.
            // Stick to the exit already chosen. Re-picking the nearest safe cell
            // every tick flips the answer as the fighter crosses a cell boundary,
            // and it paces back and forth inside its own blast until the fuse ends.
            var target = fighter.AiFleeCell;
            var fleeing = false;
            var escape = 0;
            var fleeSteps = 0;

            if (target >= 0 && Walkable(target % Cols, target / Cols) && !IsDangerous(target % Cols, target / Cols))
            {
                fleeing = TryPath(cx, cy, target, -1, 0, fighter.Speed, out escape, out fleeSteps, out _);
            }

            if (!fleeing)
            {
                fleeing = TryPath(cx, cy, -1, -1, 0, fighter.Speed, out escape, out fleeSteps, out var picked);
                fighter.AiFleeCell = fleeing ? picked : -1;
            }

            if (fleeing)
            {
                fighter.AiDirection = escape;
                var (ex, ey) = Compass[escape];
                MachineWalk(pad, ex, ey);
                return;
            }

            // Truly sealed in: keep moving rather than stand still in the fire.
            for (var attempt = 0; attempt < 4; attempt++)
            {
                var (dx, dy) = Compass[(fighter.AiDirection + attempt) & 3];

                if (Walkable(cx + dx, cy + dy))
                {
                    fighter.AiDirection = (fighter.AiDirection + attempt) & 3;
                    MachineWalk(pad, dx, dy);
                    return;
                }
            }

            MachineWalk(pad, Compass[fighter.AiDirection].Dx, Compass[fighter.AiDirection].Dy);
            return;
        }

        fighter.AiFleeCell = -1;
        fighter.AiCooldown--;

        if (fighter.AiCooldown <= 0 && AdjacentToTarget(cx, cy) && !IsDangerous(cx, cy) &&
            CanEscapeOwnBomb(cx, cy, fighter.Power, fighter.Speed))
        {
            DropBomb(chip, pad);
            // Nudged down from ninety: the machines were beatable to a fault
            // — they dropped too rarely to ever press an advantage (DM-15).
            fighter.AiCooldown = 72;
            fighter.AiDirection = (fighter.AiDirection + 2) & 3;
            return;
        }

        var (mx, my) = Compass[fighter.AiDirection];

        if (!Walkable(cx + mx, cy + my) || IsDangerous(cx + mx, cy + my) || Next(16) == 0)
        {
            // Reroll among directions that are open AND clear. The old reroll
            // was blind, so a machine that had just refused to walk into a
            // flame would happily turn and walk into it.
            var first = (int)Next(4);

            for (var attempt = 0; attempt < 4; attempt++)
            {
                var dir = (first + attempt) & 3;
                var (tx, ty) = Compass[dir];

                if (Walkable(cx + tx, cy + ty) && !IsDangerous(cx + tx, cy + ty))
                {
                    fighter.AiDirection = dir;
                    break;
                }
            }

            (mx, my) = Compass[fighter.AiDirection];
        }

        MachineWalk(pad, mx, my);
    }

    /// <summary>
    /// Would a bomb dropped here leave a way out the machine can actually walk
    /// before the fuse ends? This asks the same question the fleeing code
    /// answers, which is the point: the old test proved an exit existed
    /// geometrically while the flee step could not reach it, so the machine
    /// dropped with confidence and died anyway.
    /// </summary>
    private bool CanEscapeOwnBomb(int cx, int cy, int power, int speed) =>
        TrySafeStep(cx, cy, cy * Cols + cx, power, speed, out _, out _);

    /// <summary>
    /// Breadth-first walk to the nearest cell no live bomb can reach, giving
    /// the first step of that path. <paramref name="extraCell"/> adds a bomb
    /// that has not been dropped yet, so the same search answers "can I get
    /// out if I drop here?". A path only counts when the fighter can walk it
    /// at its own speed before the fuse runs out.
    /// </summary>
    private bool TrySafeStep(int cx, int cy, int extraCell, int extraPower, int speed,
        out int firstStep, out int steps) =>
        TryPath(cx, cy, -1, extraCell, extraPower, speed, out firstStep, out steps, out _);

    private bool TryPath(int cx, int cy, int goalCell, int extraCell, int extraPower, int speed,
        out int firstStep, out int steps, out int reached)
    {
        firstStep = 0;
        steps = 0;
        reached = -1;

        var start = cy * Cols + cx;
        var reach = Math.Max(1, FuseTicks - FuseSafetyTicks) * Math.Max(1, speed) / Tile;
        var head = 0;
        var tail = 0;

        _fleeStamp++;
        _fleeSeen[start] = _fleeStamp;
        _fleeDepth[start] = 0;
        _fleeDir[start] = -1;
        _fleeQueue[tail++] = start;

        while (head < tail)
        {
            var cell = _fleeQueue[head++];
            var x = cell % Cols;
            var y = cell / Cols;

            var arrived = goalCell >= 0 ? cell == goalCell : !IsDangerousWith(x, y, extraCell, extraPower);

            if (arrived)
            {
                steps = _fleeDepth[cell];
                firstStep = Math.Max(_fleeDir[cell], 0);
                reached = cell;
                return steps == 0 || steps <= reach;
            }

            if (_fleeDepth[cell] >= reach)
            {
                continue;
            }

            for (var dir = 0; dir < Compass.Length; dir++)
            {
                var (dx, dy) = Compass[dir];
                var nx = x + dx;
                var ny = y + dy;

                if (!Walkable(nx, ny))
                {
                    continue;
                }

                var next = ny * Cols + nx;

                // A blast radius is lethal LATER, and the way out often runs
                // straight down it — but fire is lethal NOW. Route around what
                // is already burning, never through it.
                if (_flames[next] > 0)
                {
                    continue;
                }

                if (_fleeSeen[next] == _fleeStamp)
                {
                    continue;
                }

                _fleeSeen[next] = _fleeStamp;
                _fleeDepth[next] = _fleeDepth[cell] + 1;
                _fleeDir[next] = cell == start ? dir : _fleeDir[cell];
                _fleeQueue[tail++] = next;
            }
        }

        return false;
    }

    private bool IsDangerousWith(int x, int y, int extraCell, int extraPower) =>
        IsDangerous(x, y) ||
        (extraCell >= 0 && BlastReaches(extraCell % Cols, extraCell / Cols, extraPower, x, y));

    private bool AdjacentToTarget(int cx, int cy)
    {
        foreach (var (dx, dy) in Compass)
        {
            if (BlockAt(cx + dx, cy + dy) == Block.Soft)
            {
                return true;
            }
        }

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            if (!_fighters[pad].Alive)
            {
                continue;
            }

            var distance = Math.Abs(CellX(_fighters[pad].X) - cx) + Math.Abs(CellY(_fighters[pad].Y) - cy);

            if (distance is > 0 and <= 2)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// A machine walks the lanes rather than free pixels: it centres itself on
    /// the perpendicular axis first, in steps that land exactly on the lane.
    /// The shared easing nudges by a whole speed step only after a move is
    /// already blocked, which leaves a fighter grinding on a crate corner —
    /// fatal when the thing it is walking away from is its own bomb.
    /// </summary>
    private void MachineWalk(int pad, int dx, int dy)
    {
        ref var fighter = ref _fighters[pad];
        var speed = Math.Max(1, fighter.Speed);

        // Centre on the lane of the cell the planner is reasoning about. The
        // pixel remainder disagrees with CellX/CellY exactly on the half-cell
        // boundary — one says the fighter is in the next cell, the other pulls
        // it back toward the previous one — and the two tie-breaks trap it in a
        // one-pixel oscillation, which is fatal while its own bomb burns down.
        var lane = dx != 0 ? CellY(fighter.Y) * Tile : CellX(fighter.X) * Tile;
        var delta = lane - (dx != 0 ? fighter.Y : fighter.X);

        if (delta != 0)
        {
            var toward = Math.Sign(delta) * Math.Min(speed, Math.Abs(delta));
            var nextX = dx != 0 ? fighter.X : fighter.X + toward;
            var nextY = dx != 0 ? fighter.Y + toward : fighter.Y;

            // Centring moves ACROSS the planned direction, so it can carry the
            // fighter into a cell the caller never vetted — into the flames it
            // just refused to walk into. A fighter already standing in danger
            // takes that risk; one standing clear does not.
            var committed = IsDangerous(CellX(fighter.X), CellY(fighter.Y));

            if ((committed || !IsDangerous(CellX(nextX), CellY(nextY))) &&
                (dx != 0 ? TryStep(ref fighter, 0, toward) : TryStep(ref fighter, toward, 0)))
            {
                return;
            }
        }

        Walk(pad, dx, dy);
    }

    /// <summary>
    /// Pixel movement with a nudge: a fighter aimed at a corner slides along it
    /// rather than sticking, which is what stops the arena feeling like a grid.
    /// </summary>
    private void Walk(int pad, int dx, int dy)
    {
        ref var fighter = ref _fighters[pad];

        if (dx == 0 && dy == 0)
        {
            return;
        }

        if (dx != 0)
        {
            fighter.Facing = dx;
        }

        var speed = fighter.Speed;

        if (dx != 0 && TryStep(ref fighter, dx * speed, 0))
        {
            return;
        }

        if (dy != 0 && TryStep(ref fighter, 0, dy * speed))
        {
            return;
        }

        // Blocked head-on: ease toward the lane centre so the next step clears.
        if (dx != 0)
        {
            var offset = fighter.Y % Tile;

            if (offset != 0)
            {
                TryStep(ref fighter, 0, offset > Tile / 2 ? speed : -speed);
            }
        }
        else if (dy != 0)
        {
            var offset = fighter.X % Tile;

            if (offset != 0)
            {
                TryStep(ref fighter, offset > Tile / 2 ? speed : -speed, 0);
            }
        }
    }

    private bool TryStep(ref Fighter fighter, int dx, int dy)
    {
        var nx = fighter.X + dx;
        var ny = fighter.Y + dy;

        if (!FitsAt(nx, ny))
        {
            return false;
        }

        fighter.X = nx;
        fighter.Y = ny;
        return true;
    }

    private bool FitsAt(int px, int py)
    {
        // A two-pixel inset keeps the body slightly smaller than its cell, so
        // gaps you can see are gaps you can take.
        const int inset = 3;

        foreach (var (cx, cy) in new[]
        {
            (px + inset, py + inset),
            (px + Tile - 1 - inset, py + inset),
            (px + inset, py + Tile - 1 - inset),
            (px + Tile - 1 - inset, py + Tile - 1 - inset),
        })
        {
            if (!Walkable(cx / Tile, cy / Tile))
            {
                return false;
            }
        }

        return true;
    }

    private void DropBomb(Chip chip, int pad)
    {
        ref var fighter = ref _fighters[pad];
        var cx = CellX(fighter.X);
        var cy = CellY(fighter.Y);
        var cell = cy * Cols + cx;

        if (BlockAt(cx, cy) != Block.Floor || LiveBombAt(cell) >= 0)
        {
            return;
        }

        var placed = 0;

        for (var i = 0; i < _bombs.Length; i++)
        {
            if (_bombs[i].Live && _bombs[i].Owner == pad)
            {
                placed++;
            }
        }

        if (placed >= fighter.Bombs)
        {
            return;
        }

        for (var i = 0; i < _bombs.Length; i++)
        {
            if (_bombs[i].Live)
            {
                continue;
            }

            _bombs[i] = new Bomb
            {
                Live = true,
                Cell = cell,
                Owner = pad,
                // A remote bomb waits for its owner; a day's worth of fuse
                // is "never" at sixty ticks a second.
                Fuse = fighter.Remote ? 1_000_000 : FuseTicks,
                Power = fighter.Power,
            };
            chip.Pulse(1, 85, 100, duty: 0);
            chip.Noise(45, pitch: 1);
            return;
        }
    }

    private void UpdateWorld(Chip chip)
    {
        for (var i = 0; i < _bombs.Length; i++)
        {
            if (!_bombs[i].Live)
            {
                continue;
            }

            _bombs[i].Fuse--;

            if (_bombs[i].Fuse <= 0)
            {
                Detonate(chip, i);
            }
        }

        for (var cell = 0; cell < _flames.Length; cell++)
        {
            if (_flames[cell] > 0)
            {
                _flames[cell]--;
            }
        }

        for (var i = _blasts.Count - 1; i >= 0; i--)
        {
            var blast = _blasts[i];

            if (++blast.Age >= FlameTicks)
            {
                _blasts.RemoveAt(i);
            }
            else
            {
                _blasts[i] = blast;
            }
        }

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            if (!_fighters[pad].Alive)
            {
                continue;
            }

            var cell = CellY(_fighters[pad].Y) * Cols + CellX(_fighters[pad].X);

            if (_flames[cell] > 0)
            {
                _fighters[pad].Alive = false;
                chip.Noise(150, pitch: 3);
                continue;
            }

            if (_pickups[cell] != Pickup.None)
            {
                Take(chip, pad, _pickups[cell]);
                _pickups[cell] = Pickup.None;
            }
        }
    }

    private void Take(Chip chip, int pad, Pickup pickup)
    {
        ref var fighter = ref _fighters[pad];

        switch (pickup)
        {
            case Pickup.Bomb: fighter.Bombs = Math.Min(fighter.Bombs + 1, 8); break;
            case Pickup.Flame: fighter.Power = Math.Min(fighter.Power + 1, MaxBombPower); break;
            case Pickup.Speed: fighter.Speed = Math.Min(fighter.Speed + 1, 3); break;

            // The machine has no B button and no hands to trick: a detonator
            // becomes reach in its claws, and a skull becomes nothing.
            case Pickup.Remote when IsMachine(chip, pad): fighter.Power = Math.Min(fighter.Power + 1, MaxBombPower); break;
            case Pickup.Remote: fighter.Remote = true; break;
            case Pickup.Skull when IsMachine(chip, pad): break;
            case Pickup.Skull: fighter.CurseTicks = 360; break;
        }

        chip.Pulse(1, 990, 110, duty: 2);
    }

    private void Detonate(Chip chip, int index)
    {
        _shake = Math.Min(_shake + 3, 6);

        var bomb = _bombs[index];
        _bombs[index].Live = false;
        _boomFrames = Math.Max(_boomFrames, 14);

        var cx = bomb.Cell % Cols;
        var cy = bomb.Cell / Cols;
        Ignite(cx, cy);

        Span<int> reach = stackalloc int[4];

        for (var dir = 0; dir < 4; dir++)
        {
            var (dx, dy) = Compass[dir];

            for (var step = 1; step <= bomb.Power; step++)
            {
                var x = cx + dx * step;
                var y = cy + dy * step;
                var block = BlockAt(x, y);

                if (block == Block.Hard)
                {
                    break;
                }

                Ignite(x, y);
                reach[dir] = step;

                if (block == Block.Soft)
                {
                    _blocks[y * Cols + x] = Block.Floor;
                    break;
                }

                // Chain: a bomb caught in the blast goes off with it.
                var chained = LiveBombAt(y * Cols + x);

                if (chained >= 0)
                {
                    _bombs[chained].Fuse = 1;
                }
            }
        }

        // Compass order is up, right, down, left.
        _blasts.Add((cx, cy, reach[3], reach[1], reach[0], reach[2], 0));
    }

    private void Ignite(int x, int y)
    {
        if (BlockAt(x, y) == Block.Hard)
        {
            return;
        }

        var cell = y * Cols + x;
        _flames[cell] = FlameTicks;
        _pickups[cell] = Pickup.None;
    }

    private void SealNextCell(Chip chip)
    {
        // Walk the ring inward, turning floor to hard wall. Anything standing
        // where the wall lands is gone.
        var ring = _sealRing;
        var perimeter = 0;

        for (var y = 0; y < Rows; y++)
        {
            for (var x = 0; x < Cols; x++)
            {
                var depth = Math.Min(Math.Min(x, Cols - 1 - x), Math.Min(y, Rows - 1 - y));

                if (depth != ring)
                {
                    continue;
                }

                perimeter++;

                if (_blocks[y * Cols + x] == Block.Hard)
                {
                    continue;
                }

                _blocks[y * Cols + x] = Block.Hard;
                _pickups[y * Cols + x] = Pickup.None;

                for (var pad = 0; pad < Demake64.MaxPads; pad++)
                {
                    if (_fighters[pad].Alive && CellX(_fighters[pad].X) == x && CellY(_fighters[pad].Y) == y)
                    {
                        _fighters[pad].Alive = false;
                        chip.Noise(160, pitch: 4);
                    }
                }

                return;
            }
        }

        if (perimeter > 0 && ring < Rows / 2)
        {
            _sealRing++;
        }
    }

    private void StartRound(Chip chip)
    {
        _round++;
        _phase = Phase.RoundIntro;
        _phaseTick = 0;
        _timeLeft = RoundSeconds;
        _sealRing = 1;
        _sealTick = 0;
        _winner = -1;

        Array.Clear(_flames);
        Array.Clear(_pickups);

        for (var i = 0; i < _bombs.Length; i++)
        {
            _bombs[i].Live = false;
        }

        for (var y = 0; y < Rows; y++)
        {
            for (var x = 0; x < Cols; x++)
            {
                var cell = y * Cols + x;
                var edge = x == 0 || y == 0 || x == Cols - 1 || y == Rows - 1;
                var pillar = x % 2 == 0 && y % 2 == 0;
                _blocks[cell] = edge || pillar ? Block.Hard : Block.Floor;
            }
        }

        // Soft blocks everywhere except the corners, so nobody starts boxed in.
        for (var y = 1; y < Rows - 1; y++)
        {
            for (var x = 1; x < Cols - 1; x++)
            {
                if (_blocks[y * Cols + x] != Block.Floor || IsSpawnApron(x, y))
                {
                    continue;
                }

                if (Next(100) < 62)
                {
                    _blocks[y * Cols + x] = Block.Soft;
                    var roll = Next(100);

                    _pickups[y * Cols + x] = roll switch
                    {
                        < 20 => Pickup.Bomb,
                        < 34 => Pickup.Flame,
                        < 42 => Pickup.Speed,
                        < 48 => Pickup.Remote,
                        < 56 => Pickup.Skull,
                        _ => Pickup.None,
                    };
                }
            }
        }

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            var (sx, sy) = Corners[pad];
            _fighters[pad].Alive = true;
            _fighters[pad].X = sx * Tile;
            _fighters[pad].Y = sy * Tile;
            _fighters[pad].Bombs = 1;
            _fighters[pad].Power = 2;
            _fighters[pad].Speed = 1;
            _fighters[pad].AiFleeCell = -1;
            _fighters[pad].Facing = sx < Cols / 2 ? 1 : -1;
            _fighters[pad].AiCooldown = 30 + (int)Next(60);
            _fighters[pad].AiDirection = (int)Next(4);
        }
    }

    private static bool IsSpawnApron(int x, int y)
    {
        foreach (var (sx, sy) in Corners)
        {
            if (Math.Abs(sx - x) + Math.Abs(sy - y) <= 2)
            {
                return true;
            }
        }

        return false;
    }

    public override void Draw(Chip chip)
    {
        // Detonations rock the whole scene: the bend carries the map layer,
        // the same jolt carries the sprites, and the HUD stays put.
        var jx = 0;
        var jy = 0;

        if (_shake > 0)
        {
            jx = chip.Rnd.Next(-_shake, _shake + 1);
            jy = chip.Rnd.Next(-_shake, _shake + 1);
            _shake--;
        }

        chip.Bend(0, jx, jy);
        chip.Cls(Ink.Night);

        if (_phase == Phase.Title)
        {
            DrawTitle(chip);
            return;
        }

        chip.Layer(0, -OriginX, -OriginY);

        // The moss runs full-bleed under everything; the frame rects put
        // the night back around the arena.
        chip.Rect(0, 0, OriginX, Demake64.Height, Ink.Night);
        chip.Rect(OriginX + Cols * Tile, 0, Demake64.Width - OriginX - Cols * Tile, Demake64.Height, Ink.Night);
        chip.Rect(0, 0, Demake64.Width, OriginY, Ink.Night);
        chip.Rect(0, OriginY + Rows * Tile, Demake64.Width, Demake64.Height - OriginY - Rows * Tile, Ink.Night);

        // The fire layer: one capsule per blast arm pair, radius blooming
        // out and dying back with age, gating a world-woven flame. Sixteen
        // form registers carry eight simultaneous blasts.
        if (_blasts.Count > 0)
        {
            chip.LayerBlend(1, Blend.Add);
            var form = 0;

            foreach (var blast in _blasts)
            {
                if (form > 14)
                {
                    break;
                }

                var grow = Math.Min(1f, (blast.Age + 1) / 4f);
                var fade = blast.Age > FlameTicks - 7 ? (FlameTicks - blast.Age) / 7f : 1f;
                var r = 7.5 * fade;
                var wx = blast.Cx * Tile + Tile / 2;
                var wy = blast.Cy * Tile + Tile / 2;

                // The layer has no mask, so its cover starts full: the FIRST
                // capsule intersects the screen down to itself, and every
                // capsule after unions in. The result is fire exactly where
                // the capsules are and nowhere else.
                chip.Form(form++, FormShape.Capsule, form == 1 ? FormOp.Intersect : FormOp.Union,
                    wx - blast.L * Tile * grow, wy, wx + blast.R * Tile * grow, wy, r, 1 << 1);
                chip.Form(form++, FormShape.Capsule, FormOp.Union,
                    wx, wy - blast.U * Tile * grow, wx, wy + blast.D * Tile * grow, r, 1 << 1);
            }

            chip.Layer(1, -OriginX, -OriginY);
        }

        DrawArena(chip, jx, jy);
        DrawHud(chip);

        switch (_phase)
        {
            case Phase.RoundIntro:
                Banner(chip, $"ROUND {_round}", "FIRST TO THREE WINS");
                break;

            case Phase.RoundOver:
                Banner(chip, _winner >= 0 ? $"PLAYER {_winner + 1} TAKES IT" : "NOBODY SURVIVED", ScoreLine());
                break;

            case Phase.MatchOver:
                Banner(chip, $"PLAYER {_matchWinner + 1} WINS THE MATCH", "PRESS A");
                break;
        }
    }

    private void DrawArena(Chip chip, int jx, int jy)
    {
        for (var y = 0; y < Rows; y++)
        {
            for (var x = 0; x < Cols; x++)
            {
                var sx = OriginX + jx + x * Tile;
                var sy = OriginY + jy + y * Tile;
                var cell = y * Cols + x;

                switch (_blocks[cell])
                {
                    case Block.Hard:
                        // Static geometry costs rects, never sprites.
                        chip.Rect(sx, sy, Tile, Tile, Ink.Slate);
                        chip.Rect(sx + 1, sy + 1, Tile - 2, Tile - 3, Ink.Grey);
                        chip.Rect(sx + 3, sy + 3, Tile - 6, Tile - 8, Ink.Silver);
                        break;

                    case Block.Soft:
                        chip.Spr(_crateTile, sx, sy);
                        break;

                    default:
                        // The woven floor is the map layer's; only pickups
                        // draw here.
                        if (_pickups[cell] != Pickup.None)
                        {
                            chip.Spr(_pickups[cell] switch
                            {
                                Pickup.Bomb => _pickupBombTile,
                                Pickup.Flame => _pickupFlameTile,
                                Pickup.Remote => _pickupRemoteTile,
                                Pickup.Skull => _pickupSkullTile,
                                _ => _pickupSpeedTile,
                            }, sx, sy);
                        }

                        break;
                }
            }
        }

        foreach (var bomb in _bombs)
        {
            if (!bomb.Live)
            {
                continue;
            }

            // The pulse is the tell: a bomb about to go rides up a pixel.
            var lift = bomb.Fuse / 8 % 2 == 0 ? 0 : -1;
            chip.Spr(_bombTile, OriginX + jx + bomb.Cell % Cols * Tile, OriginY + jy + bomb.Cell / Cols * Tile + lift);
        }

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            if (_fighters[pad].Alive)
            {
                chip.Spr(_fighterTile, OriginX + jx + _fighters[pad].X, OriginY + jy + _fighters[pad].Y,
                    flipX: _fighters[pad].Facing < 0, bank: _fighterBanks[pad]);
            }
        }
    }

    private void DrawHud(Chip chip)
    {
        chip.Rect(0, 0, Demake64.Width, HudHeight, Ink.Slate);

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            var x = 6 + pad * 68;
            var colour = pad switch { 0 => Ink.Teal, 1 => Ink.Red, 2 => Ink.Gold, _ => Ink.Magenta };
            chip.Rect(x, 5, 6, 6, _fighters[pad].Alive ? colour : Ink.Grey);
            chip.Print($"{_fighters[pad].Wins}", x + 10, 5, Ink.Cream);
            chip.Print(_fighters[pad].Alive ? (IsMachine(chip, pad) ? "CPU" : "YOU") : "OUT", x + 20, 5,
                _fighters[pad].Alive ? Ink.Cream : Ink.Grey);
        }

        chip.Print($"{_timeLeft:00}", 292, 5, _timeLeft <= 20 ? Ink.Coral : Ink.Cream);

    }

    private static bool IsMachine(Chip chip, int pad) => !chip.IsConnected(pad);

    private void DrawTitle(Chip chip)
    {
        // Authored at 320x180 once; the strata now span all 216 rows and
        // the cast row centres on the actual screen.
        chip.Copper(
            ((byte)36, Ink.Night), ((byte)12, Ink.Slate), ((byte)10, Ink.Forest), ((byte)158, Ink.Night));

        chip.PrintCentered("BLAST ARENA", 32, Ink.Sun);
        chip.PrintCentered("FOUR-WAY BOMB DUEL - BEST OF FIVE", 50, Ink.Cream);

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            chip.Spr(_fighterTile, (Demake64.Width - 106) / 2 + pad * 30, 76, bank: _fighterBanks[pad]);
        }

        chip.PrintCentered("PAD MOVES - A DROPS A BOMB", 112, Ink.Ice);
        chip.PrintCentered("SEND THE LINK AND A FRIEND TAKES PAD TWO", 124, Ink.Ice);
        chip.PrintCentered("EMPTY SEATS ARE PLAYED BY THE MACHINE", 136, Ink.Ice);

        if (_matchesWon > 0)
        {
            chip.PrintCentered($"MATCHES PLAYED {_matchesWon}", 158, Ink.Lime);
        }

        if (_phaseTick / 24 % 2 == 0)
        {
            chip.PrintCentered("PRESS A", 184, Ink.Cream);
        }
    }

    private string ScoreLine()
    {
        var parts = new string[Demake64.MaxPads];

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            parts[pad] = $"P{pad + 1} {_fighters[pad].Wins}";
        }

        return string.Join("  ", parts);
    }

    private static void Banner(Chip chip, string title, string detail)
    {
        // Centred for THIS screen — the box was authored for 320x180 and sat
        // left and high of the text that PrintCentered already centred.
        var x = (Demake64.Width - 272) / 2;
        var y = (Demake64.Height - 42) / 2 - 6;
        chip.Rect(x, y, 272, 42, Ink.Night);
        chip.Rect(x, y, 272, 42, Ink.Cream, fill: false);
        chip.PrintCentered(title, y + 10, Ink.Sun);
        chip.PrintCentered(detail, y + 26, Ink.Cream);
    }

    private int CountAlive()
    {
        var alive = 0;

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            if (_fighters[pad].Alive)
            {
                alive++;
            }
        }

        return alive;
    }

    /// <summary>
    /// Does this bomb's blast actually arrive at the cell? Each arm stops at
    /// the first thing it meets — a crate eats the blast, so the floor behind
    /// it is safe. Treating the whole cross as lethal had the machines running
    /// from blasts a wall had already stopped.
    /// </summary>
    private bool BlastReaches(int bx, int by, int power, int x, int y)
    {
        if (bx == x && by == y)
        {
            return true;
        }

        foreach (var (dx, dy) in Compass)
        {
            for (var step = 1; step <= power; step++)
            {
                var ax = bx + dx * step;
                var ay = by + dy * step;

                if (!InBounds(ax, ay))
                {
                    break;
                }

                if (ax == x && ay == y)
                {
                    return true;
                }

                if (BlockAt(ax, ay) != Block.Floor)
                {
                    break;
                }
            }
        }

        return false;
    }

    private bool IsDangerous(int x, int y)
    {
        if (!InBounds(x, y))
        {
            return true;
        }

        if (_flames[y * Cols + x] > 0)
        {
            return true;
        }

        foreach (var bomb in _bombs)
        {
            if (!bomb.Live)
            {
                continue;
            }

            if (BlastReaches(bomb.Cell % Cols, bomb.Cell / Cols, bomb.Power, x, y))
            {
                return true;
            }
        }

        return false;
    }

    private int LiveBombAt(int cell)
    {
        for (var i = 0; i < _bombs.Length; i++)
        {
            if (_bombs[i].Live && _bombs[i].Cell == cell)
            {
                return i;
            }
        }

        return -1;
    }

    private bool Walkable(int x, int y) => BlockAt(x, y) == Block.Floor;

    private Block BlockAt(int x, int y) => InBounds(x, y) ? _blocks[y * Cols + x] : Block.Hard;

    private static bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Cols && y < Rows;

    private static int CellX(int px) => Math.Clamp((px + Tile / 2) / Tile, 0, Cols - 1);

    private static int CellY(int py) => Math.Clamp((py + Tile / 2) / Tile, 0, Rows - 1);

    private static bool AnyPressed(Chip chip)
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

    /// <summary>Cart-local randomness — carts are pure, so the arena comes from a seed we own.</summary>
    private uint Next(uint bound)
    {
        _seed ^= _seed << 13;
        _seed ^= _seed >> 17;
        _seed ^= _seed << 5;
        return _seed % bound;
    }
}
