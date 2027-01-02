using System.Globalization;
using System.Text;

namespace Ikon.App.Demake;

/// <summary>
/// The surface unit of IRIS: a texture as a program rather than as pixels.
///
/// It is an accumulator machine, because silicon has registers. One accumulator
/// and four of them, all Q16.16, and every instruction is one byte with the
/// register index packed into the opcode the way a 6502 spends opcodes on
/// addressing modes. The stack machine this replaces made a generator track
/// operand order, which is exactly the class of mistake the whole design is
/// trying to delete.
///
/// The chip knows how to SAMPLE NOISE. It does not know what a thing looks
/// like. There is no brick opcode, no checker, no radial and no stripe: those
/// are arithmetic on coordinates, and a cart that wants brickwork spends its
/// own bytes on brickwork. That is what stops two carts on this machine looking
/// like each other — the sameness comes from the palette and the budget, never
/// from a shape library soldered in here.
///
/// What bounds what a program can do is three things, and none of them is the
/// register count: sixty-four bytes, STRAIGHT-LINE code with no branch and no
/// loop and no call, and <see cref="MaxReentry"/> on warp. A raymarch needs a
/// loop at any budget.
/// </summary>
public static class Surface
{
    /// <summary>One surface's register bank. A longer program is not a surface.</summary>
    public const int MaxProgramBytes = 64;

    /// <summary>
    /// Working registers beside the accumulator. Measured across THE LAST BEACON,
    /// seven of nine surfaces need one and the hardest — a tree, holding base,
    /// foliage and crown mask live at once — needs three. Four is the smallest
    /// file that fits the worst real surface with one spare.
    /// </summary>
    public const int Registers = 4;

    /// <summary>Surfaces the chip holds at once. Sixteen at 64 bytes is 1 KB a cart.</summary>
    public const int MaxSurfaces = 16;

    /// <summary>Slots a ramp may name — a table's usable entries plus the transparent one.</summary>
    public const int SlotsPerRamp = 16;

    /// <summary>The ramp slot meaning "no pixel", so a surface can carve its own outline.</summary>
    public const byte Transparent = 0xFF;

    /// <summary>
    /// How deeply <c>warp</c> may nest. It is the one re-evaluating operator —
    /// it runs a byte range at other coordinates — which a fragment shader
    /// cannot do at all, because GLSL has no recursion. A bound of two unrolls
    /// into three non-recursive passes, and that is what keeps the shader path
    /// implementable.
    /// </summary>
    public const int MaxReentry = 2;

    /// <summary>
    /// Opcodes. Hardware: never renumber. Ops naming a register occupy four
    /// consecutive values, the low two bits selecting it.
    /// </summary>
    internal static class Op
    {
        public const byte X = 0x00;
        public const byte Y = 0x01;
        public const byte Rad = 0x02;

        /// <summary>Seconds since power-on. Animation is the domain moving through the field.</summary>
        public const byte T = 0x03;

        /// <summary>The SCREEN position, in tiles Q16 — the coordinate that
        /// does not scroll. Grain anchored to the paper while the picture
        /// moves; sheens that live on the glass.</summary>
        public const byte Sx = 0x45;

        public const byte Sy = 0x46;

        /// <summary>The mask boundary pair: signed coverage distance
        /// (positive inside, Q16 of the soft edge), and the tangent
        /// projection along the boundary. Zero anywhere no mask stands.</summary>
        public const byte Edge = 0x4A;

        public const byte Along = 0x4B;

        /// <summary>
        /// Shift the ambient X domain by the accumulator, for everything after.
        /// Flow is noise(x - t*v, y), and the field ops read the ambient
        /// coordinate — without this, no program can advect a lattice.
        /// </summary>
        public const byte Dx = 0x48;

        /// <summary>Shift the ambient Y domain by the accumulator.</summary>
        public const byte Dy = 0x49;

        public const byte Ld = 0x04;
        public const byte St = 0x08;

        public const byte Add = 0x10;
        public const byte Sub = 0x14;
        public const byte Mul = 0x18;
        public const byte Min = 0x1C;
        public const byte Max = 0x20;
        public const byte Step = 0x24;

        public const byte AddK = 0x30;
        public const byte SubK = 0x31;
        public const byte MulK = 0x32;
        public const byte StepK = 0x33;

        public const byte Abs = 0x40;
        public const byte Floor = 0x41;
        public const byte Frac = 0x42;
        public const byte Sqrt = 0x43;
        public const byte Sin = 0x44;

        public const byte Noise = 0x50;
        public const byte Cells = 0x51;
        public const byte Fbm = 0x52;

        public const byte Warp = 0x60;
        public const byte Ramp = 0x70;
    }

    /// <summary>
    /// Immediate scaling, and it is part of the ABI. Integer arithmetic, never
    /// a float divide — a rounding mode is exactly what two implementations
    /// disagree about silently.
    ///
    /// Each immediate's range matches what it MEANS rather than sharing one
    /// scale: a multiplier wants to reach past one and an offset never does, so
    /// giving them the same byte would waste half of each.
    /// </summary>
    private const int MulScale = Fx.One / 32;   // Q3.5: -4 .. +3.97

    private const int AddScale = Fx.One / 128;  // Q1.7: -1 .. +0.99

    private static int Unit(byte b) => (b * Fx.One + 127) / 255;

    private static byte ToUnit(double v) => (byte)Math.Clamp(Math.Round(v * 255), 0, 255);

    private static byte ToMul(double v) => (byte)(sbyte)Math.Clamp(Math.Round(v * 32), -128, 127);

    private static byte ToAdd(double v) => (byte)(sbyte)Math.Clamp(Math.Round(v * 128), -128, 127);

    /// <summary>A loaded surface: the program, and how it lands in a table.</summary>
    public sealed class Program
    {
        private readonly byte[] _code;
        private readonly int _rampAt;

        internal Program(byte[] code, int rampAt, string ramp, int dither, int probes)
        {
            _code = code;
            _rampAt = rampAt;
            Ramp = ramp;
            Dither = dither;
            Probes = probes;
        }

        /// <summary>The ramp's slots, dark to light.</summary>
        public string Ramp { get; }

        /// <summary>Dither strength, Q16.16.</summary>
        public int Dither { get; }

        /// <summary>Field probes per pixel per axis.</summary>
        public int Probes { get; }

        /// <summary>The raw field at a world position, in Q16.16. Coordinates are in tiles.</summary>
        public int Field(int x, int y, int t = 0) => Run(0, _rampAt, x, y, t, new Ctx(x, y, 0, 0), 0);

        /// <summary>
        /// The raw field with the full coordinate menu: screen position and
        /// the mask boundary pair. Screen and boundary are PHYSICAL — warp
        /// displaces the world, never the glass or the edge.
        /// </summary>
        public int Field(int x, int y, int t, int sx, int sy, int edge, int along) =>
            Run(0, _rampAt, x, y, t, new Ctx(sx, sy, edge, along), 0);

        /// <summary>The coordinates a program reads that no warp may move.</summary>
        internal readonly record struct Ctx(int Sx, int Sy, int Edge, int Along);

        /// <summary>
        /// Execute <c>[from, to)</c> and return the accumulator.
        ///
        /// The byte range is the unit of re-evaluation: <c>warp</c> needs its
        /// operand at other coordinates, and re-running its range is how a
        /// linear walk does what a closure tree would get for free.
        /// </summary>
        private int Run(int from, int to, int x, int y, int t, Ctx ctx, int depth)
        {
            var a = 0;
            var v = new int[Registers];
            var at = from;

            while (at < to)
            {
                var op = _code[at++];
                var reg = op & 3;

                switch (op & ~3)
                {
                    case Op.Ld: a = v[reg]; continue;
                    case Op.St: v[reg] = a; continue;
                    case Op.Add: a = a + v[reg]; continue;
                    case Op.Sub: a = a - v[reg]; continue;
                    case Op.Mul: a = Fx.Mul(a, v[reg]); continue;
                    case Op.Min: a = Math.Min(a, v[reg]); continue;
                    case Op.Max: a = Math.Max(a, v[reg]); continue;
                    case Op.Step: a = a < v[reg] ? 0 : Fx.One; continue;
                }

                switch (op)
                {
                    case Op.X: a = x; break;
                    case Op.Y: a = y; break;

                    case Op.T: a = t; break;

                    case Op.Sx: a = ctx.Sx; break;
                    case Op.Sy: a = ctx.Sy; break;

                    case Op.Edge: a = ctx.Edge; break;
                    case Op.Along: a = ctx.Along; break;

                    case Op.Dx: x = unchecked(x + a); break;
                    case Op.Dy: y = unchecked(y + a); break;

                    case Op.Rad:
                    {
                        var dx = Fx.Frac(x) - Fx.Half;
                        var dy = Fx.Frac(y) - Fx.Half;
                        a = Fx.Sqrt(Fx.Mul(dx, dx) + Fx.Mul(dy, dy));
                        break;
                    }

                    case Op.AddK: a += (sbyte)_code[at++] * AddScale; break;
                    case Op.SubK: a -= (sbyte)_code[at++] * AddScale; break;
                    case Op.MulK: a = Fx.Mul(a, (sbyte)_code[at++] * MulScale); break;
                    case Op.StepK: a = a < Unit(_code[at++]) ? 0 : Fx.One; break;

                    case Op.Abs: a = Math.Abs(a); break;
                    case Op.Floor: a = Fx.Floor(a) << 16; break;
                    case Op.Frac: a = Fx.Frac(a); break;
                    case Op.Sqrt: a = Fx.Sqrt(Math.Max(0, a)); break;
                    case Op.Sin: a = Fx.SinTurns(a); break;

                    case Op.Noise:
                        a = Tex.Value(_code[at], _code[at + 1], _code[at + 2])(x, y);
                        at += 3;
                        break;

                    case Op.Cells:
                        a = Tex.Cells(_code[at], _code[at + 1], _code[at + 2] / 128.0, _code[at + 3])(x, y);
                        at += 4;
                        break;

                    case Op.Fbm:
                        a = Tex.Fbm(_code[at], _code[at + 1], _code[at + 2],
                            Fx.To(Unit(_code[at + 3])), _code[at + 4])(x, y);
                        at += 5;
                        break;

                    case Op.Warp:
                    {
                        var amount = (sbyte)_code[at] * MulScale;
                        var source = _code[at + 1];
                        var body = _code[at + 2];
                        at += 3;

                        // The displacement is sampled twice — once here and
                        // once at a decorrelated point — so the warp is
                        // isotropic rather than a diagonal shear.
                        var dx = Fx.Mul(Run(at, at + source, x, y, t, ctx, depth + 1) - Fx.Half, amount);
                        var dy = Fx.Mul(Run(at, at + source, y + 24248, x + 7208, t, ctx, depth + 1) - Fx.Half, amount);
                        a = Run(at + source, at + source + body, x + dx, y + dy, t, ctx, depth + 1);
                        at += source + body;
                        break;
                    }
                }
            }

            return a;
        }

        /// <summary>Weave one tile at a point in WORLD space, in tiles.</summary>
        public string[] WeaveAt(int size, double worldX, double worldY, double time = 0)
        {
            var rows = new string[size];
            var row = new char[size];
            var probes = Math.Clamp(Probes, 1, 8);
            var step = Fx.One / size;
            var sub = step / probes;
            var dither = Dither / Ramp.Length;
            var originX = Fx.From(worldX);
            var originY = Fx.From(worldY);

            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    long sum = 0;

                    for (var sy = 0; sy < probes; sy++)
                    {
                        for (var sx = 0; sx < probes; sx++)
                        {
                            sum += Field(
                                originX + x * step + sx * sub + sub / 2,
                                originY + y * step + sy * sub + sub / 2,
                                Fx.From(time));
                        }
                    }

                    var value = (int)(sum / (probes * probes));

                    if (dither != 0)
                    {
                        value += Fx.Mul(Bayer[(y & 3) * 4 + (x & 3)] * (Fx.One / 16) - 30720, dither);
                    }

                    var level = (int)((long)Fx.Clamp01(Math.Max(0, Math.Min(Fx.One - 1, value))) * Ramp.Length >> 16);
                    row[x] = Ramp[Math.Min(level, Ramp.Length - 1)];
                }

                rows[y] = new string(row);
            }

            return rows;
        }

    /// <summary>The woven tile as ramp POSITIONS rather than characters.</summary>
        public int[] WeaveIndices(int size, double worldX, double worldY, double time = 0)
        {
            var ladder = Demake64.ArtCharset[..Ramp.Length];
            var probe = new Program(_code, _rampAt, ladder, Dither, Probes);
            var art = probe.WeaveAt(size, worldX, worldY, time);
            var levels = new int[size * size];

            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    levels[y * size + x] = ladder.IndexOf(art[y][x]);
                }
            }

            return levels;
        }
    }

    /// <summary>Ordered dither thresholds — the console-correct way to fake shades a table lacks.</summary>
    private static readonly int[] Bayer = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5];

    public static Program Compile(string listing) => Load(Assemble(listing));

    /// <summary>
    /// A program's ramp table — the bank slots its positions resolve to. The
    /// weave emits POSITIONS, because a ramp may name one colour twice and
    /// reading it back by value would lose the repeat; this is what turns a
    /// position into a colour, and the silicon does the same at its own
    /// boundary.
    /// </summary>
    public static byte[] RampSlots(byte[] code)
    {
        var at = code.Length - 1;

        while (at > 0 && code[at - 1] != Op.Ramp)
        {
            at--;
        }

        return code[(at + 1)..(at + 1 + code[at])];
    }

    /// <summary>
    /// Load register bytes, validating the whole program ONCE and completely.
    /// Nothing is checked per pixel.
    ///
    /// Refusing is part of the contract rather than a courtesy: an
    /// implementation that accepts nonsense agrees with the vectors right up to
    /// the day a cart ships it.
    /// </summary>
    public static Program Load(ReadOnlySpan<byte> code)
    {
        if (code.Length > MaxProgramBytes)
        {
            throw new ArgumentException($"Surface is {code.Length} bytes and a register holds {MaxProgramBytes}");
        }

        var scan = Walk(code, 0, code.Length, 0);

        if (scan.RampAt < 0)
        {
            throw new ArgumentException("A surface must end with a ramp");
        }

        return new Program([.. code], scan.RampAt, scan.Ramp!, scan.Dither, scan.Probes);
    }

    private readonly record struct Scan(int RampAt, string? Ramp, int Dither, int Probes);

    private static Scan Walk(ReadOnlySpan<byte> code, int from, int to, int depth)
    {
        if (depth > MaxReentry)
        {
            throw new ArgumentException($"warp nested deeper than {MaxReentry}, which no fragment shader could unroll");
        }

        var at = from;

        while (at < to)
        {
            var start = at;
            var op = code[at++];

            switch (op & ~3)
            {
                case Op.Ld or Op.St or Op.Add or Op.Sub or Op.Mul or Op.Min or Op.Max or Op.Step:
                    continue;
            }

            switch (op)
            {
                case Op.X or Op.Y or Op.Rad or Op.T or Op.Sx or Op.Sy or Op.Edge or Op.Along or Op.Dx or Op.Dy or Op.Abs or Op.Floor or Op.Frac or Op.Sqrt or Op.Sin:
                    break;

                case Op.AddK or Op.SubK or Op.MulK or Op.StepK:
                    at += 1;
                    break;

                case Op.Noise: at += 3; break;
                case Op.Cells: at += 4; break;
                case Op.Fbm: at += 5; break;

                case Op.Warp:
                {
                    if (at + 3 > to)
                    {
                        throw new ArgumentException("warp's header runs off the end");
                    }

                    var source = code[at + 1];
                    var body = code[at + 2];
                    at += 3;

                    if (source == 0 || body == 0 || at + source + body > to)
                    {
                        throw new ArgumentException("warp's ranges run off the end");
                    }

                    Walk(code, at, at + source, depth + 1);
                    Walk(code, at + source, at + source + body, depth + 1);
                    at += source + body;
                    break;
                }

                case Op.Ramp:
                {
                    if (at >= to)
                    {
                        throw new ArgumentException("Program ends inside its ramp");
                    }

                    var count = code[at++];

                    if (count == 0 || count > SlotsPerRamp || at + count + 1 >= to)
                    {
                        throw new ArgumentException($"A ramp names {count} slots; one to {SlotsPerRamp} are allowed");
                    }

                    var ramp = new StringBuilder(count);

                    for (var i = 0; i < count; i++)
                    {
                        var slot = code[at + i];
                        ramp.Append(slot == Transparent ? '.' : Demake64.ArtCharset[slot & 0x3F]);
                    }

                    return new Scan(start, ramp.ToString(), Unit(code[at + count]), code[at + count + 1]);
                }

                default:
                    throw new ArgumentException($"0x{op:X2} is not an instruction");
            }

            if (at > to)
            {
                throw new ArgumentException($"0x{op:X2} at {start} runs off the end of the program");
            }
        }

        return new Scan(-1, null, 0, 2);
    }

    /// <summary>
    /// Compose a tile from a hand-drawn MASK laid over woven surfaces.
    ///
    /// A surface cannot describe a door: where the boards stop and which side
    /// the hinge is on are decisions, and noise does not decide. The oak's
    /// grain is exactly what a surface is for. The mask says where, the surface
    /// says what.
    ///
    /// A mark is a character OUTSIDE the sixty-four of the art charset, so it
    /// can never be confused with a colour. Everything else is painted
    /// literally and '.' stays transparent.
    ///
    /// This is transitional. A table entry that names a surface does the same
    /// job without a second compositing path, and takes this with it.
    /// </summary>
    public static string[] Stencil(
        int size,
        IReadOnlyList<string> mask,
        IReadOnlyList<(char Mark, Program Plane)> planes,
        double worldX = 0,
        double worldY = 0)
    {
        if (planes.Count is 0 or > 4)
        {
            throw new ArgumentException($"A stencil names 1 to 4 planes, got {planes.Count}");
        }

        if (mask.Count == 0 || size % mask.Count != 0)
        {
            throw new ArgumentException($"A {size}-pixel tile needs a mask whose row count divides it, got {mask.Count}");
        }

        foreach (var (mark, _) in planes)
        {
            if (mark == '.' || Demake64.ArtCharset.Contains(mark))
            {
                throw new ArgumentException($"Plane mark '{mark}' is a color name; a mark must be a character no table can mean");
            }
        }

        var scale = size / mask.Count;
        var woven = planes.Select(p => p.Plane.WeaveAt(size, worldX, worldY)).ToArray();
        var rows = new string[size];
        var row = new char[size];

        for (var y = 0; y < size; y++)
        {
            var source = mask[y / scale];

            for (var x = 0; x < size; x++)
            {
                var c = source[x / scale];
                var plane = -1;

                for (var i = 0; i < planes.Count; i++)
                {
                    if (planes[i].Mark == c)
                    {
                        plane = i;
                        break;
                    }
                }

                if (plane < 0 && c != '.' && !Demake64.ArtCharset.Contains(c))
                {
                    throw new ArgumentException($"Mask uses '{c}', which is neither a color nor one of this stencil's plane marks");
                }

                row[x] = plane < 0 ? c : woven[plane][y][x];
            }

            rows[y] = new string(row);
        }

        return rows;
    }

    /// <summary>
    /// Assemble a listing. The listing IS the authoring format, which is the
    /// point of the design: a generator writes this fluently and cannot write
    /// sixteen sixteen-character art strings.
    ///
    /// <code>
    /// fbm 3 seed 3 oct 3 period 4
    /// mul 0.6
    /// add 0.2
    /// st v0
    /// cells 5 seed 14 jitter 1.3 period 4
    /// mul 0.3
    /// add 0.7
    /// mul v0
    /// ramp bbaZ dither 0.3
    /// </code>
    ///
    /// <c>mul 0.6</c> is an immediate and <c>mul v0</c> a register, told apart
    /// by whether the operand names one. Numbers are read invariantly — a
    /// decimal comma arrives as <c>1,6</c> and is refused rather than guessed.
    ///
    /// With <paramref name="bankSource"/> the ramp is written as that bank's
    /// SLOT indices, which is what the silicon blits; without it, as master
    /// palette indices, which is what the authoring weave resolves against.
    /// </summary>
    public static byte[] Assemble(string listing, string? bankSource = null)
    {
        var code = new List<byte>();
        var lines = listing.Split('\n');
        var at = 0;
        Emit(code, lines, ref at, bankSource, terminated: out var terminated);

        if (!terminated)
        {
            throw new ArgumentException("A surface must end with a ramp");
        }

        if (code.Count > MaxProgramBytes)
        {
            throw new ArgumentException($"Surface is {code.Count} bytes and a register holds {MaxProgramBytes}");
        }

        return [.. code];
    }

    private static void Emit(List<byte> code, string[] lines, ref int at, string? bankSource, out bool terminated)
    {
        terminated = false;

        while (at < lines.Length)
        {
            var line = lines[at].Trim();
            at++;

            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var word = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (word[0] is "do" or "end")
            {
                at--;
                return;
            }

            switch (word[0])
            {
                case "x": code.Add(Op.X); break;
                case "y": code.Add(Op.Y); break;
                case "sx": code.Add(Op.Sx); break;
                case "sy": code.Add(Op.Sy); break;
                case "edge": code.Add(Op.Edge); break;
                case "along": code.Add(Op.Along); break;
                case "rad": code.Add(Op.Rad); break;
                case "t": code.Add(Op.T); break;
                case "dx": code.Add(Op.Dx); break;
                case "dy": code.Add(Op.Dy); break;
                case "abs": code.Add(Op.Abs); break;
                case "floor": code.Add(Op.Floor); break;
                case "frac": code.Add(Op.Frac); break;
                case "sqrt": code.Add(Op.Sqrt); break;
                case "sin": code.Add(Op.Sin); break;

                case "ld": code.Add((byte)(Op.Ld | Register(word[1]))); break;
                case "st": code.Add((byte)(Op.St | Register(word[1]))); break;

                case "add": Binary(code, Op.Add, Op.AddK, word, ToAdd); break;
                case "sub": Binary(code, Op.Sub, Op.SubK, word, ToAdd); break;
                case "mul": Binary(code, Op.Mul, Op.MulK, word, ToMul); break;
                case "step": Binary(code, Op.Step, Op.StepK, word, ToUnit); break;
                case "min": code.Add((byte)(Op.Min | Register(word[1]))); break;
                case "max": code.Add((byte)(Op.Max | Register(word[1]))); break;

                case "noise":
                    code.Add(Op.Noise);
                    code.Add(Count(word[1]));
                    code.Add(Named(word, "seed", 0));
                    code.Add(Named(word, "period", 1));
                    break;

                case "cells":
                    code.Add(Op.Cells);
                    code.Add(Count(word[1]));
                    code.Add(Named(word, "seed", 0));
                    code.Add((byte)Math.Clamp(Math.Round(Number(word, "jitter", 1) * 128), 0, 255));
                    code.Add(Named(word, "period", 1));
                    break;

                case "fbm":
                    code.Add(Op.Fbm);
                    code.Add(Count(word[1]));
                    code.Add(Named(word, "seed", 0));
                    code.Add(Named(word, "oct", 4));
                    code.Add(ToUnit(Number(word, "gain", 0.5)));
                    code.Add(Named(word, "period", 1));
                    break;

                case "warp":
                {
                    // warp <amount> by … do … end. Both ranges carry their own
                    // length, so the re-entry structure is IN the encoding —
                    // which is what a fragment shader needs to unroll it.
                    code.Add(Op.Warp);
                    code.Add(ToMul(double.Parse(word[1], CultureInfo.InvariantCulture)));
                    var header = code.Count;
                    code.Add(0);
                    code.Add(0);

                    // `warp 0.35 by` reads better than `by` alone on the next
                    // line, so it is allowed either way.
                    if (word.Length < 3 || word[2] != "by")
                    {
                        Expect(lines, ref at, "by");
                    }

                    var start = code.Count;
                    Emit(code, lines, ref at, bankSource, out _);
                    code[header] = Length(code.Count - start, "warp's displacement");

                    Expect(lines, ref at, "do");
                    start = code.Count;
                    Emit(code, lines, ref at, bankSource, out _);
                    code[header + 1] = Length(code.Count - start, "warp's body");

                    Expect(lines, ref at, "end");
                    break;
                }

                case "ramp":
                {
                    code.Add(Op.Ramp);
                    var slots = word[1];

                    if (slots.Length is 0 or > SlotsPerRamp)
                    {
                        throw new ArgumentException($"A ramp names {slots.Length} slots; one to {SlotsPerRamp} are allowed");
                    }

                    code.Add((byte)slots.Length);

                    foreach (var slot in slots)
                    {
                        if (slot == '.')
                        {
                            // Bank slot 0 is the transparent one, so a stencil
                            // reads the same on both sides of the wire.
                            code.Add(bankSource is null ? Transparent : (byte)0);
                            continue;
                        }

                        if (bankSource is null)
                        {
                            code.Add(Demake64.ArtIndex(slot));
                            continue;
                        }

                        var found = bankSource.IndexOf(slot);

                        if (found <= 0)
                        {
                            throw new ArgumentException(
                                $"Ramp names '{slot}' which is not a slot of bank \"{bankSource}\"");
                        }

                        code.Add((byte)found);
                    }

                    code.Add(ToUnit(Number(word, "dither", 0)));
                    code.Add(Named(word, "probes", 2));
                    terminated = true;
                    return;
                }

                default:
                    throw new ArgumentException($"'{word[0]}' is not an instruction");
            }
        }
    }

    private static void Binary(List<byte> code, byte register, byte immediate, string[] word, Func<double, byte> scale)
    {
        if (word.Length < 2)
        {
            throw new ArgumentException($"'{word[0]}' wants a register or a number");
        }

        if (word[1].Length == 2 && word[1][0] == 'v')
        {
            code.Add((byte)(register | Register(word[1])));
            return;
        }

        code.Add(immediate);
        code.Add(scale(double.Parse(word[1], CultureInfo.InvariantCulture)));
    }

    private static void Expect(string[] lines, ref int at, string keyword)
    {
        while (at < lines.Length && lines[at].Trim().Length == 0)
        {
            at++;
        }

        if (at >= lines.Length || lines[at].Trim() != keyword)
        {
            throw new ArgumentException($"Expected '{keyword}'");
        }

        at++;
    }

    private static byte Length(int bytes, string what) =>
        bytes is > 0 and <= 255 ? (byte)bytes : throw new ArgumentException($"{what} is {bytes} bytes");

    private static int Register(string name) =>
        name.Length == 2 && name[0] == 'v' && name[1] >= '0' && name[1] < '0' + Registers
            ? name[1] - '0'
            : throw new ArgumentException($"'{name}' is not a register; this chip has v0 to v{Registers - 1}");

    private static byte Count(string text) =>
        (byte)Math.Clamp(int.Parse(text, CultureInfo.InvariantCulture), 1, 255);

    private static byte Named(string[] word, string key, int fallback) =>
        (byte)Math.Clamp((int)Number(word, key, fallback), 0, 255);

    private static double Number(string[] word, string key, double fallback)
    {
        for (var i = 1; i < word.Length - 1; i++)
        {
            if (word[i] == key)
            {
                return double.Parse(word[i + 1], CultureInfo.InvariantCulture);
            }
        }

        return fallback;
    }
}
