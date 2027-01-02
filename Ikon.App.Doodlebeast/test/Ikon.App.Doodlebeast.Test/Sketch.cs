/// <summary>Paints the photos and cut-outs that the tests need: a table, a sheet of paper, lines and blobs, and the light of a room.</summary>
internal sealed class Sketch
{
    public static readonly (int R, int G, int B) Table = (92, 64, 44), Paper = (244, 242, 236), Pen = (28, 28, 34), Red = (214, 52, 44), Skin = (226, 172, 140), Green = (60, 160, 80);

    private readonly double[] _rgb;

    public Sketch(int width, int height, (int R, int G, int B) ground)
    {
        (Width, Height) = (width, height);
        _rgb = new double[width * height * 3];
        Shape((_, _) => true, ground);
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>A small photo of a sheet on a table, 300 by 225, with the sheet from 40,25 to 260,200.</summary>
    public static Sketch Sheet() => new Sketch(300, 225, Table).Box(40, 25, 260, 200, Paper);

    public Sketch Shape(Func<int, int, bool> isIn, (int R, int G, int B) colour)
    {
        for (var i = 0; i < Width * Height; i++)
        {
            if (isIn(i % Width, i / Width))
            {
                (_rgb[i * 3], _rgb[i * 3 + 1], _rgb[i * 3 + 2]) = (colour.R, colour.G, colour.B);
            }
        }

        return this;
    }

    public Sketch Box(int left, int top, int right, int bottom, (int R, int G, int B) colour) => Shape((x, y) => x >= left && x < right && y >= top && y < bottom, colour);

    public Sketch Blob(double x, double y, double radiusX, double radiusY, (int R, int G, int B) colour) => Shape((px, py) => In(px, py, x, y, radiusX, radiusY), colour);

    /// <summary>The outline of an ellipse, drawn with a pen of a width.</summary>
    public Sketch Ring(double x, double y, double radiusX, double radiusY, double pen, (int R, int G, int B) colour) =>
        Shape((px, py) => In(px, py, x, y, radiusX, radiusY) && !In(px, py, x, y, radiusX - pen, radiusY - pen), colour);

    public Sketch Line(double fromX, double fromY, double toX, double toY, double pen, (int R, int G, int B) colour) => Shape((px, py) =>
    {
        var (dx, dy) = (toX - fromX, toY - fromY);
        var along = Math.Clamp(((px - fromX) * dx + (py - fromY) * dy) / (dx * dx + dy * dy), 0, 1);
        var (nearX, nearY) = (fromX + dx * along, fromY + dy * along);
        return (px - nearX) * (px - nearX) + (py - nearY) * (py - nearY) <= pen * pen / 4;
    }, colour);

    /// <summary>The word HELLO in capitals of a height, written with a pen. Each letter is three fifths as wide as it is tall, and the next one starts one letter's height further on.</summary>
    public Sketch Hello(double x, double y, double tall, double pen, (int R, int G, int B) colour)
    {
        var (wide, step) = (tall * 0.6, tall);
        Line(x, y, x, y + tall, pen, colour).Line(x + wide, y, x + wide, y + tall, pen, colour).Line(x, y + tall / 2, x + wide, y + tall / 2, pen, colour);
        x += step;
        Line(x, y, x, y + tall, pen, colour).Line(x, y, x + wide, y, pen, colour).Line(x, y + tall / 2, x + wide * 0.8, y + tall / 2, pen, colour).Line(x, y + tall, x + wide, y + tall, pen, colour);

        for (var l = 0; l < 2; l++)
        {
            x += step;
            Line(x, y, x, y + tall, pen, colour).Line(x, y + tall, x + wide, y + tall, pen, colour);
        }

        x += step;
        return Ring(x + wide / 2, y + tall / 2, wide / 2 + pen / 2, tall / 2 + pen / 2, pen, colour);
    }

    /// <summary>Leaves every pixel the share of its light that a function of its place says, from 0 for black to 1 for no change.</summary>
    public Sketch Light(Func<double, double, double> share)
    {
        for (var i = 0; i < Width * Height; i++)
        {
            var light = share((double)(i % Width) / Width, (double)(i / Width) / Height);
            (_rgb[i * 3], _rgb[i * 3 + 1], _rgb[i * 3 + 2]) = (_rgb[i * 3] * light, _rgb[i * 3 + 1] * light, _rgb[i * 3 + 2] * light);
        }

        return this;
    }

    /// <summary>The grain of a camera.</summary>
    public Sketch Noise(int seed, double most)
    {
        var random = new Random(seed);

        for (var i = 0; i < _rgb.Length; i++)
        {
            _rgb[i] += (random.NextDouble() * 2 - 1) * most;
        }

        return this;
    }

    public Pixels Pixels()
    {
        var rgba = new byte[Width * Height * 4];

        for (var i = 0; i < Width * Height; i++)
        {
            (rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]) = ((byte)Math.Clamp(_rgb[i * 3], 0, 255), (byte)Math.Clamp(_rgb[i * 3 + 1], 0, 255), (byte)Math.Clamp(_rgb[i * 3 + 2], 0, 255), 255);
        }

        return new Pixels(rgba, Width, Height);
    }

    /// <summary>The picture as a cut-out: everything that isn't the ground colour is the creature.</summary>
    public (Pixels Beast, byte[] Solid) CutOut((int R, int G, int B) ground)
    {
        var pixels = Pixels();
        var solid = new byte[Width * Height];

        for (var i = 0; i < solid.Length; i++)
        {
            var isGround = pixels.Rgba[i * 4] == ground.R && pixels.Rgba[i * 4 + 1] == ground.G && pixels.Rgba[i * 4 + 2] == ground.B;
            solid[i] = isGround ? (byte)0 : (byte)255;
            pixels.Rgba[i * 4 + 3] = solid[i];
        }

        return (pixels, solid);
    }

    private static bool In(double px, double py, double x, double y, double radiusX, double radiusY) =>
        radiusX > 0 && radiusY > 0 && (px - x) * (px - x) / (radiusX * radiusX) + (py - y) * (py - y) / (radiusY * radiusY) <= 1;
}

internal static class Some
{
    public static Seen Part(PartKind kind, double left, double top, double right, double bottom, int width = 400, int height = 400) => new(kind, new Area(left / width, top / height, right / width, bottom / height));

    public static Beast Beast(string id, string owner, DateTimeOffset madeAt, params Trait[] traits) =>
        new(id, owner, Shelf.PictureOf(id), "", Shelf.PartsOf(id), "", 100, 100, Facing.Right, Rig.Blob(), Nature.Of("Blot", Voice.Squeaky, traits, null, null, 1), madeAt);
}

/// <summary>A file tree in memory, whose files are as old as the clock says. A folder lists everything under it, as the app's files do.</summary>
internal sealed class MemoryTree(TimeProvider clock) : ITree
{
    public Dictionary<string, (string Text, DateTimeOffset At)> Files { get; } = [];

    /// <summary>Files that can't be read just now.</summary>
    public HashSet<string> Unreadable { get; } = [];

    public Task<string?> ReadAsync(string path) => Unreadable.Contains(path) ? Task.FromException<string?>(new IOException("no storage")) : Task.FromResult(Files.TryGetValue(path, out var file) ? file.Text : null);

    /// <summary>Runs once, just before the next write of a path: what another server does in the middle of this one's work.</summary>
    public (string Path, Func<Task> Does)? Meanwhile { get; set; }

    public async Task WriteAsync(string path, string text)
    {
        if (Meanwhile is { } meanwhile && meanwhile.Path == path)
        {
            Meanwhile = null;
            await meanwhile.Does();
        }

        Files[path] = (text, clock.GetUtcNow());
    }

    public Task WriteAsync(string path, byte[] bytes, string type) => WriteAsync(path, Convert.ToBase64String(bytes));

    public Task DeleteAsync(string path)
    {
        Files.Remove(path);
        return Task.CompletedTask;
    }

    public Task DeleteFolderAsync(string folder)
    {
        foreach (var path in Files.Keys.Where(p => p.StartsWith($"{folder}/", StringComparison.Ordinal)).ToList())
        {
            Files.Remove(path);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Entry>> ListAsync(string folder) =>
        Task.FromResult<IReadOnlyList<Entry>>([.. Files.Where(f => f.Key.StartsWith($"{folder}/", StringComparison.Ordinal)).OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => new Entry(f.Key, f.Value.At))]);
}

/// <summary>A clock that the test sets.</summary>
internal sealed class SetClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}
