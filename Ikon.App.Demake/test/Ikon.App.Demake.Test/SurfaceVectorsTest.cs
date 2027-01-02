using System.Globalization;
using Ikon.App.Demake;

namespace Ikon.App.Demake.Test;

/// <summary>
/// console/surface-vectors.txt is what the surface unit must compute. The Rust chip that draws in the
/// browser asserts against the same file, so this keeps the server's half and the browser's half equal.
/// </summary>
public class SurfaceVectorsTest
{
    private sealed record Vector(string Name, int X, int Y, string Listing, string Code, string Probes, List<string> Rows);

    [Fact]
    public void TheAssemblerAndTheFieldMatchTheVectors()
    {
        var vectors = ReadVectors();
        Assert.True(vectors.Count > 50, $"only {vectors.Count} vectors were read");

        foreach (var vector in vectors)
        {
            var code = Surface.Assemble(vector.Listing);
            Assert.Equal(vector.Code, string.Join(" ", code.Select(b => b.ToString("x2", CultureInfo.InvariantCulture))));

            var program = Surface.Load(code);
            Assert.Equal($"{vector.Name}: {vector.Probes}", $"{vector.Name}: {Probe(program, vector.X, vector.Y)}");

            var levels = program.WeaveIndices(16, vector.X, vector.Y);
            var rows = Enumerable.Range(0, 16)
                .Select(row => string.Concat(levels.Skip(row * 16).Take(16).Select(v => v.ToString("x", CultureInfo.InvariantCulture))));
            Assert.Equal(vector.Rows, rows);
        }
    }

    [Fact]
    public void EveryInvalidProgramIsRefused()
    {
        var lines = Lines();
        var refused = 0;

        for (var i = 0; i < lines.Length; i++)
        {
            if (!lines[i].StartsWith("[reject ", StringComparison.Ordinal))
            {
                continue;
            }

            var code = lines[i + 1][2..].Split(' ').Select(b => byte.Parse(b, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray();
            Assert.Throws<ArgumentException>(() => { Surface.Load(code); });
            refused++;
        }

        Assert.True(refused > 5, $"only {refused} invalid programs were read");
    }

    private static string Probe(Surface.Program program, int x, int y)
    {
        var probes = new List<string>();

        for (var py = 0; py < 4; py++)
        {
            for (var px = 0; px < 4; px++)
            {
                var fx = Fx.From(x) + (int)((long)Fx.One * (2 * px + 1) / 8);
                var fy = Fx.From(y) + (int)((long)Fx.One * (2 * py + 1) / 8);
                probes.Add(program.Field(fx, fy).ToString("x8", CultureInfo.InvariantCulture));
            }
        }

        return string.Join(" ", probes);
    }

    private static string[] Lines() => File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "surface-vectors.txt"));

    private static List<Vector> ReadVectors()
    {
        var vectors = new List<Vector>();
        var lines = Lines();

        for (var i = 0; i < lines.Length; i++)
        {
            if (!lines[i].StartsWith("[vector ", StringComparison.Ordinal))
            {
                continue;
            }

            var header = lines[i].Trim('[', ']').Split(' ');
            var at = header[2][1..].Split(',').Select(n => int.Parse(n, CultureInfo.InvariantCulture)).ToArray();
            var listing = new List<string>();

            while (!lines[++i].StartsWith('='))
            {
                listing.Add(lines[i]);
            }

            var code = lines[i][2..];
            var probes = lines[++i][2..];
            var rows = Enumerable.Range(i + 1, 16).Select(row => lines[row][2..]).ToList();
            vectors.Add(new Vector(header[1], at[0], at[1], string.Join("\n", listing), code, probes, rows));
            i += 16;
        }

        return vectors;
    }
}
