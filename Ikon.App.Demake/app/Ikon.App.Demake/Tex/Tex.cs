namespace Ikon.App.Demake;

/// <summary>
/// A texture field: greyscale, in tile space, where (0,0) is a tile's top left
/// and (1,1) its bottom right — but expressed in Q16.16, because a field is
/// what silicon evaluates and silicon may not disagree with itself. See
/// <see cref="Fx"/> for why floating point cannot be in this loop.
///
/// Coordinates are WORLD coordinates in tiles. Whether a field repeats every
/// tile or every N tiles is the generator's <c>period</c>, and the two cannot
/// both be true: a tile that seams with itself is by definition the same tile
/// everywhere.
/// </summary>
public delegate int TexField(int x, int y);

public enum TexBlend
{
    Mix,
    Add,
    Mul,
    Screen,
    Min,
    Max,
    Diff
}

/// <summary>
/// Procedural surface synthesis — the VOX2 idea applied to pixels. A material
/// is a handful of numbers run through generators and filters, exactly as an
/// instrument is a handful of numbers run through oscillators and envelopes.
///
/// Doubles appear only in the constructors, where an authored number is
/// quantised on the way in. Nothing downstream of that sees one.
///
///     var moss = Tex.Fbm(4, seed).Contrast(1.4).Blend(Tex.Cells(6, seed + 1), TexBlend.Mul, 0.35);
///     AddTile(bank, moss.Bake(16, "bbaacd", dither: 0.6));
/// </summary>
public static class Tex
{
    /// <summary>Ordered dither threshold matrix — the console-correct way to fake shades a bank does not have.</summary>
    private static readonly int[] Bayer =
    [
        0, 8, 2, 10,
        12, 4, 14, 6,
        3, 11, 1, 9,
        15, 7, 13, 5
    ];

    /// <summary>
    /// The eight gradient directions a lattice corner may take. A table rather
    /// than an angle because three implementations have to agree bit for bit,
    /// and a transcendental is what they would disagree about. Picking a
    /// direction with three bits of the hash removes the only sine that was
    /// ever in the inner loop.
    /// </summary>
    private static readonly int[] GradX = [1, -1, 1, -1, 1, -1, 0, 0];

    private static readonly int[] GradY = [1, 1, -1, -1, 0, 0, 1, -1];

    /// <summary>A field of one value everywhere; the identity a blend chain starts from.</summary>
    public static TexField Flat(double level)
    {
        var v = Fx.From(level);
        return (_, _) => v;
    }

    /// <summary>
    /// Value noise on a lattice of <paramref name="cells"/> cells spanning
    /// <paramref name="period"/> tiles — features every period/cells tiles,
    /// repeating every period tiles. Chunkier
    /// than Perlin and closer to what an 8-bit artist would stipple by hand, so
    /// it is the better default for dirt and rock.
    /// </summary>
    public static TexField Value(int cells, int seed, int period = 1)
    {
        var n = Math.Max(1, cells);
        var per = Math.Max(1, period);
        var wrap = n;

        return (x, y) =>
        {
            var fx = x / per * n;
            var fy = y / per * n;
            var ix = Fx.Floor(fx);
            var iy = Fx.Floor(fy);
            var tx = Fx.Smooth(Fx.Frac(fx));
            var ty = Fx.Smooth(Fx.Frac(fy));

            var a = Hash(ix, iy, wrap, seed);
            var b = Hash(ix + 1, iy, wrap, seed);
            var c = Hash(ix, iy + 1, wrap, seed);
            var d = Hash(ix + 1, iy + 1, wrap, seed);

            return Fx.Lerp(Fx.Lerp(a, b, tx), Fx.Lerp(c, d, tx), ty);
        };
    }

    /// <summary>Gradient noise — smoother than <see cref="Value"/>, for grass and cloth.</summary>
    public static TexField Perlin(int cells, int seed, int period = 1)
    {
        var n = Math.Max(1, cells);
        var per = Math.Max(1, period);
        var wrap = n;

        return (x, y) =>
        {
            var fx = x / per * n;
            var fy = y / per * n;
            var ix = Fx.Floor(fx);
            var iy = Fx.Floor(fy);
            var dx = Fx.Frac(fx);
            var dy = Fx.Frac(fy);
            var tx = Fx.Smooth(dx);
            var ty = Fx.Smooth(dy);

            var a = Dot(ix, iy, wrap, seed, dx, dy);
            var b = Dot(ix + 1, iy, wrap, seed, dx - Fx.One, dy);
            var c = Dot(ix, iy + 1, wrap, seed, dx, dy - Fx.One);
            var d = Dot(ix + 1, iy + 1, wrap, seed, dx - Fx.One, dy - Fx.One);

            // Gradient noise is signed around zero; the rest of the graph works in 0-1.
            var v = Fx.Lerp(Fx.Lerp(a, b, tx), Fx.Lerp(c, d, tx), ty);
            return Fx.Clamp01(Fx.Mul(v, 45875) + Fx.Half);
        };
    }

    /// <summary>
    /// Octaves at doubling frequency. Every octave shares the material's
    /// period, or the coarse ones would repeat sooner than the fine ones.
    /// </summary>
    public static TexField Fbm(int cells, int seed, int octaves = 4, double gain = 0.5, int period = 1)
    {
        var layers = new TexField[Math.Clamp(octaves, 1, 6)];
        var weights = new int[layers.Length];
        var total = 0L;
        var weight = Fx.One;
        var gainFx = Fx.From(gain);

        for (var i = 0; i < layers.Length; i++)
        {
            layers[i] = Perlin(Math.Max(1, cells) << i, seed + i * 7919, period);
            weights[i] = weight;
            total += weight;
            weight = Fx.Mul(weight, gainFx);
        }

        return (x, y) =>
        {
            var sum = 0L;

            for (var i = 0; i < layers.Length; i++)
            {
                sum += (long)layers[i](x, y) * weights[i] >> 16;
            }

            return (int)(sum * Fx.One / total);
        };
    }

    /// <summary>
    /// Worley cells: distance to the nearest of one jittered feature point per
    /// lattice cell. Low <paramref name="jitter"/> reads as masonry, high as
    /// pebbles or foliage clumps.
    /// </summary>
    public static TexField Cells(int cells, int seed, double jitter = 1.0, int period = 1)
    {
        var n = Math.Max(1, cells);
        var per = Math.Max(1, period);
        var wrap = n;
        var jitterFx = Fx.From(jitter);

        return (x, y) =>
        {
            var fx = x / per * n;
            var fy = y / per * n;
            var ix = Fx.Floor(fx);
            var iy = Fx.Floor(fy);
            var nearest = int.MaxValue;

            for (var oy = -1; oy <= 1; oy++)
            {
                for (var ox = -1; ox <= 1; ox++)
                {
                    var cx = ix + ox;
                    var cy = iy + oy;

                    // Hash the WRAPPED cell so the material repeats on its own
                    // period, but measure to the unwrapped position so the
                    // distance stays continuous across the join.
                    var px = (cx << 16) + Fx.Half + Fx.Mul(Hash(cx, cy, wrap, seed) - Fx.Half, jitterFx);
                    var py = (cy << 16) + Fx.Half + Fx.Mul(Hash(cx, cy, wrap, seed + 6151) - Fx.Half, jitterFx);
                    var ax = fx - px;
                    var ay = fy - py;
                    var d = Fx.Mul(ax, ax) + Fx.Mul(ay, ay);

                    if (d < nearest)
                    {
                        nearest = d;
                    }
                }
            }

            return Fx.Clamp01(Fx.Sqrt(nearest));
        };
    }

    /// <summary>
    /// Parallel bands, given as whole waves across the tile in each axis:
    /// (4,0) runs them down the screen, (0,4) across, (3,3) at forty-five
    /// degrees. Bands are counted rather than angled because only an INTEGER
    /// wave vector closes on itself — an arbitrary angle leaves a hard line at
    /// the join, which is the seam this design exists to avoid.
    /// </summary>
    public static TexField Stripes(int alongX, int alongY = 0)
        => (x, y) => Fx.Half + Fx.Mul(Fx.SinTurns(x * alongX + y * alongY), Fx.Half);

    /// <summary>
    /// A sawtooth: rises from dark to light and drops, whole cycles per tile.
    /// Where <see cref="Stripes"/> is symmetric this has a direction, which is
    /// what a course of shingles or a flight of steps needs.
    /// </summary>
    public static TexField Saw(int alongX, int alongY = 0)
        => (x, y) => Fx.Frac(x * alongX + y * alongY);

    /// <summary>
    /// A running-bond lattice: the one structure noise will never find on its
    /// own. Row count rounds up to even, because the alternating half-course
    /// offset only lines up again after two rows.
    /// </summary>
    public static TexField Bricks(int across, int down, double mortar = 0.12)
    {
        var w = Math.Max(1, across);
        var h = Math.Max(2, down + (down & 1));
        var mortarFx = Fx.From(mortar);
        var offset = Fx.Half / w;

        return (x, y) =>
        {
            var scaledY = y * h;
            var row = Fx.Floor(scaledY);
            var shifted = x + ((row & 1) == 0 ? 0 : offset);
            var u = Fx.Frac(shifted * w);
            var v = Fx.Frac(scaledY);
            var edge = Math.Min(Math.Min(u, Fx.One - u), Math.Min(v, Fx.One - v));

            return edge < mortarFx ? 0 : Fx.One;
        };
    }

    /// <summary>
    /// Distance from the centre of whatever tile a sample falls in, zero at the
    /// middle and <paramref name="scale"/> at the corners.
    ///
    /// Every other generator here is a texture; this one is a SHAPE, and the
    /// distinction earns its opcode. Building IKARO meant writing disc masks
    /// and silhouette cuts in C# because a material could not describe its own
    /// outline — an explosion is a ring that grows, and a ring is a threshold
    /// on a radius. A chip that can weave fire but not the shape of fire is
    /// only half a chip.
    /// </summary>
    public static TexField Radial(double scale)
    {
        var scaleFx = Fx.From(scale);

        return (x, y) =>
        {
            var dx = Fx.Frac(x) - Fx.Half;
            var dy = Fx.Frac(y) - Fx.Half;
            return Fx.Clamp01(Fx.Mul(Fx.Sqrt(Fx.Mul(dx, dx) + Fx.Mul(dy, dy)), scaleFx));
        };
    }

    /// <summary>Squares; the count rounds up to even so the parity closes over the tile.</summary>
    public static TexField Checker(int across)
    {
        var n = Math.Max(2, across + (across & 1));
        return (x, y) => ((Fx.Floor(x * n) + Fx.Floor(y * n)) & 1) == 0 ? 0 : Fx.One;
    }

    /// <summary>
    /// A linear ramp — top-lighting and vignettes. THE ONE GENERATOR HERE THAT
    /// DOES NOT REPEAT, and it cannot: a ramp that arrives somewhere different
    /// from where it started has a step at the join by definition. Use it on
    /// sprites and one-off tiles, never on ground the camera scrolls over.
    /// </summary>
    public static TexField Gradient(bool vertical = true)
        => vertical
            ? (_, y) => Fx.Clamp01(Fx.Frac(y))
            : (x, _) => Fx.Clamp01(Fx.Frac(x));

    /// <summary>
    /// Push the sampling position around by another field. Domain warping is
    /// what turns stripes into grain and noise into flow.
    /// </summary>
    public static TexField Warp(this TexField field, TexField by, double amount)
    {
        var amountFx = Fx.From(amount);

        return (x, y) => field(
            x + Fx.Mul(by(x, y) - Fx.Half, amountFx),
            y + Fx.Mul(by(y + 24248, x + 7208) - Fx.Half, amountFx));
    }

    public static TexField Threshold(this TexField field, double at)
    {
        var atFx = Fx.From(at);
        return (x, y) => field(x, y) < atFx ? 0 : Fx.One;
    }

    /// <summary>Quantise to flat levels — banded, poster-like, deliberately 8-bit.</summary>
    public static TexField Posterize(this TexField field, int steps)
    {
        var n = Math.Max(2, steps);

        return (x, y) =>
        {
            var level = (int)((long)Math.Clamp(field(x, y), 0, Fx.One - 1) * n >> 16);
            return (int)((long)level * Fx.One / (n - 1));
        };
    }

    /// <summary>Steepen or flatten around mid grey; below 1 flattens, above 1 steepens.</summary>
    public static TexField Contrast(this TexField field, double amount)
    {
        var amountFx = Fx.From(amount);
        return (x, y) => Fx.Clamp01(Fx.Mul(field(x, y) - Fx.Half, amountFx) + Fx.Half);
    }

    public static TexField Level(this TexField field, double scale, double offset = 0)
    {
        var scaleFx = Fx.From(scale);
        var offsetFx = Fx.From(offset);
        return (x, y) => Fx.Clamp01(Fx.Mul(field(x, y), scaleFx) + offsetFx);
    }

    public static TexField Invert(this TexField field)
        => (x, y) => Fx.One - field(x, y);

    public static TexField Blend(this TexField field, TexField other, TexBlend mode, double mix = 1)
    {
        var mixFx = Fx.From(mix);

        return (x, y) =>
        {
            var a = field(x, y);
            var b = other(x, y);

            var blended = mode switch
            {
                TexBlend.Mix => b,
                TexBlend.Add => a + b,
                TexBlend.Mul => Fx.Mul(a, b),
                TexBlend.Screen => Fx.One - Fx.Mul(Fx.One - a, Fx.One - b),
                TexBlend.Min => Math.Min(a, b),
                TexBlend.Max => Math.Max(a, b),
                _ => Math.Abs(a - b)
            };

            return Fx.Clamp01(a + Fx.Mul(blended - a, mixFx));
        };
    }

    /// <summary>Choose between two fields per pixel — the compositing operator, for mixing materials.</summary>
    public static TexField Mask(this TexField field, TexField other, TexField mask)
        => (x, y) => Fx.Lerp(field(x, y), other(x, y), Fx.Clamp01(mask(x, y)));

    /// <summary>
    /// Light the field as a height map and lay the result back over it. Shading
    /// alone is a derivative — mid grey everywhere except at edges — and
    /// through a four-colour ramp that dithers into streaky static, so keeping
    /// the height underneath is what gives a material its mass.
    /// </summary>
    public static TexField Bump(this TexField field, double lightX = -0.7, double lightY = -0.7,
        double strength = 1, double mix = 0.55)
    {
        const int Step = Fx.One / 32;
        var lx = Fx.From(lightX);
        var ly = Fx.From(lightY);
        var strengthFx = Fx.From(strength * 4);
        var mixFx = Fx.From(mix);

        return (x, y) =>
        {
            var gx = field(x + Step, y) - field(x - Step, y);
            var gy = field(x, y + Step) - field(x, y - Step);
            var shade = Fx.Clamp01(Fx.Half + Fx.Mul(Fx.Mul(gx, lx) + Fx.Mul(gy, ly), strengthFx));
            return Fx.Lerp(field(x, y), shade, mixFx);
        };
    }

    public static string[] Bake(this TexField field, int size, string ramp, double dither = 0, int samples = 2)
        => field.BakeAt(size, ramp, 0, 0, 1, dither, samples);

    /// <summary>
    /// Bake an arbitrary WINDOW of the field: origin and span in tile units.
    /// This is the whole argument for holding a material as a function rather
    /// than a bitmap. A bitmap can only be resampled, and resampling to a
    /// fractional offset smears it; a field is asked again at the offset
    /// actually wanted, exactly. So an origin of 1/128 is a genuine
    /// eighth-of-a-pixel scroll and a span below one is a true zoom.
    ///
    /// Averaging the FIELD is correct where averaging colours would not be: the
    /// mean is taken before the ramp, so no colour outside it is invented and a
    /// mortar line falling between two pixel centres darkens them rather than
    /// dropping out.
    /// </summary>
    public static string[] BakeAt(this TexField field, int size, string ramp,
        double originX, double originY, double span, double dither = 0, int samples = 2)
    {
        if (ramp.Length == 0)
        {
            throw new ArgumentException("A tile ramp needs at least one art character");
        }

        var n = Math.Clamp(samples, 1, 8);
        var rows = new string[size];
        var chars = new char[size];
        var ox = Fx.From(originX);
        var oy = Fx.From(originY);
        var step = Fx.From(span) / size;
        var sub = step / n;
        var ditherFx = Fx.From(dither) / ramp.Length;

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var sum = 0L;

                for (var sy = 0; sy < n; sy++)
                {
                    for (var sx = 0; sx < n; sx++)
                    {
                        sum += field(ox + x * step + sx * sub + sub / 2,
                                     oy + y * step + sy * sub + sub / 2);
                    }
                }

                var v = (int)(sum / (n * n));

                if (ditherFx != 0)
                {
                    v += Fx.Mul(Bayer[(y & 3) * 4 + (x & 3)] * (Fx.One / 16) - 30720, ditherFx);
                }

                var level = (int)((long)Math.Clamp(v, 0, Fx.One - 1) * ramp.Length >> 16);
                chars[x] = ramp[Math.Clamp(level, 0, ramp.Length - 1)];
            }

            rows[y] = new string(chars);
        }

        return rows;
    }

    /// <summary>
    /// How far a field misses repeating over one tile, as the largest
    /// disagreement between its two opposite edges. Zero for a material whose
    /// period is one; deliberately NOT zero for anything with a longer period,
    /// which is what makes a world stop looking like wallpaper.
    /// </summary>
    public static double Periodicity(TexField field, int samples = 64)
    {
        var worst = 0;

        for (var i = 0; i < samples; i++)
        {
            var t = (int)((long)Fx.One * (2 * i + 1) / (2 * samples));
            worst = Math.Max(worst, Math.Abs(field(0, t) - field(Fx.One, t)));
            worst = Math.Max(worst, Math.Abs(field(t, 0) - field(t, Fx.One)));
        }

        return Fx.To(worst);
    }

    /// <summary>
    /// How visible the join is in a BAKED tile, as the amount by which a step
    /// across the wrap exceeds an ordinary step between neighbouring pixels, in
    /// fractions of the ramp's range. Works on any tile, so it is also the
    /// check to run against hand-drawn art and against anything an image model
    /// produced — neither of which tiles unless someone made it.
    /// </summary>
    public static double Seam(string[] rows, string ramp)
    {
        var size = rows.Length;
        var interior = 0.0;
        var interiorCount = 0;
        var boundary = 0.0;

        int Index(int x, int y) => Math.Max(0, ramp.IndexOf(rows[y][x]));

        for (var i = 0; i < size; i++)
        {
            for (var j = 0; j < size - 1; j++)
            {
                interior += Math.Abs(Index(j + 1, i) - Index(j, i));
                interior += Math.Abs(Index(i, j + 1) - Index(i, j));
                interiorCount += 2;
            }

            boundary += Math.Abs(Index(0, i) - Index(size - 1, i));
            boundary += Math.Abs(Index(i, 0) - Index(i, size - 1));
        }

        var range = Math.Max(1, ramp.Length - 1);
        var excess = boundary / (2.0 * size) - interior / Math.Max(1, interiorCount);
        return Math.Max(0, excess) / range;
    }

    private static int Wrap(int i, int n) => ((i % n) + n) % n;

    /// <summary>Lattice hash, wrapped so the material repeats on its own period.</summary>
    private static int HashBits(int x, int y, int period, int seed)
    {
        unchecked
        {
            var h = Wrap(x, period) * 374761393 + Wrap(y, period) * 668265263 + seed * 1274126177;
            h = (h ^ (h >> 13)) * 1274126177;
            return h ^ (h >> 16);
        }
    }

    /// <summary>A lattice corner's value, as Q16.16 in 0-1.</summary>
    private static int Hash(int x, int y, int period, int seed) => HashBits(x, y, period, seed) & 0xFFFF;

    /// <summary>One lattice corner's gradient dotted with the offset to the sample.</summary>
    private static int Dot(int x, int y, int period, int seed, int dx, int dy)
    {
        var g = HashBits(x, y, period, seed) & 7;
        return GradX[g] * dx + GradY[g] * dy;
    }
}
