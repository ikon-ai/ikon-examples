using System.Reflection;
using System.Text;
using System.Text.Json;
using Ikon.Agentic.Compute;

/// <summary>
/// What a program painted. A picture is one letter per pixel, row by row (LETTERS in paintbox.js), so a still
/// thing has one picture and a moving one has eight.
/// </summary>
public sealed record Painting(string Name, string Lives, int Width, int Height, IReadOnlyList<string> Frames);

/// <summary>A painting, or why there is none, in words the painter can act on.</summary>
public sealed record Attempt(Painting? Painting, string? Problem)
{
    /// <summary>The kind of problem and its line. What follows it in <see cref="Problem"/> may quote the program, which is made from what a person typed, so only this goes to a log.</summary>
    public string? Kind => Problem?.Split(':')[0];
}

/// <summary>
/// Runs the programs that paint. Each is JavaScript an AI wrote, so it runs in Ikon.Agentic.Compute: it reaches
/// nothing but its own canvas, and it is stopped when it takes too long.
/// </summary>
public sealed class Studio : IDisposable
{
    public const int FramesPerLoop = 8;
    public const int LargestThing = 96;
    private const int LongestProgram = 24_000;
    private const int LongestName = 40;

    // LETTERS in paintbox.js
    private const string Letters = ".ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-";

    /// <summary>Where a thing may live.</summary>
    public static readonly IReadOnlyList<string> Homes = ["land", "walks", "water", "swims", "flies"];

    private static readonly string Paintbox = Read("paintbox.js");
    private static readonly int PaintboxLines = Paintbox.Count(c => c == '\n') + 1;
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static readonly ComputeLimits Limits = new() { TimeLimit = TimeSpan.FromSeconds(3), Fuel = 6_000_000_000, MaxMemoryBytes = 48 * 1024 * 1024 };

    private readonly ComputeHost _compute;

    /// <param name="limits">What one program may use, <see cref="Limits"/> when null.</param>
    public Studio(ComputeLimits? limits = null) => _compute = new ComputeHost(limits ?? Limits, concurrentRuns: 2);

    /// <summary>A file of the Painting folder.</summary>
    public static string Read(string name)
    {
        using var stream = typeof(Studio).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    public async Task<Attempt> PaintAsync(string program, int frames = FramesPerLoop, int largest = LargestThing, CancellationToken ct = default)
    {
        if (program.Length > LongestProgram)
        {
            return new Attempt(null, "The program is too long. Keep it under 120 lines.");
        }

        var result = await _compute.RunJsonAsync($"{Paintbox}\n{program}", $$"""{"frames": {{frames}}, "most": {{largest}}}""", cancellationToken: ct);

        if (!result.Succeeded)
        {
            var line = result.Line > PaintboxLines ? $" on line {result.Line - PaintboxLines}" : "";
            return new Attempt(null, $"{result.Failure}{line}: {result.Message}");
        }

        if (PictureIn(result.Json!) is not { } painting)
        {
            return new Attempt(null, "The program gave no picture. Leave run as the paint box has it.");
        }

        if (WhyNot(painting, frames, largest) is { } problem)
        {
            return new Attempt(null, problem);
        }

        painting = painting with { Name = Named(painting.Name) };

        if (painting.Frames.All(frame => frame.All(letter => letter == '.')))
        {
            return new Attempt(null, "Nothing was painted: every pixel is empty.");
        }

        if (painting.Frames.All(frame => frame == painting.Frames[0]))
        {
            painting = painting with { Frames = [painting.Frames[0]] };
        }

        return new Attempt(painting, null);
    }

    private static Painting? PictureIn(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Painting>(json, Json) is { Name: not null, Lives: not null, Frames: not null } painting && painting.Frames.All(frame => frame != null) ? painting : null;
        }
        catch (JsonException)
        {
            // The program answered with something that is no picture, which the caller reports
            return null;
        }
    }

    /// <summary>
    /// Why a picture is not one to keep or to send to a browser, or null. The paint box keeps a picture within its
    /// size, but it runs inside the program, which can change the size under it. So what comes back is checked again.
    /// </summary>
    public static string? WhyNot(Painting painting, int frames, int largest)
    {
        if (painting.Width < 1 || painting.Height < 1 || painting.Width > largest || painting.Height > largest)
        {
            return $"The picture is {painting.Width} by {painting.Height}. The most is {largest} each way, and the paint box sets the size from thing.width and thing.height.";
        }

        if (!Homes.Contains(painting.Lives))
        {
            return $"lives must be one of {string.Join(", ", Homes)}.";
        }

        if (painting.Frames.Count < 1 || painting.Frames.Count > frames || painting.Frames.Any(frame => frame.Length != painting.Width * painting.Height || frame.Any(letter => !Letters.Contains(letter))))
        {
            return "The picture is not one the paint box gives. Paint only with its functions.";
        }

        return null;
    }

    private static string Named(string name)
    {
        name = name.Trim();
        return name.Length == 0 ? "Thing" : name.Length > LongestName ? name[..LongestName].Trim() : name;
    }

    /// <summary>
    /// Makes a program that can run out of one still being written: everything up to the last finished statement,
    /// with the open blocks closed. Null when no stroke is finished yet.
    /// </summary>
    public static string? SoFar(string written)
    {
        var open = new Stack<char>();
        var good = -1;
        var closers = "";
        var i = 0;

        while (i < written.Length)
        {
            var c = written[i];

            if (c == '/' && i + 1 < written.Length && written[i + 1] == '/')
            {
                var end = written.IndexOf('\n', i);

                if (end < 0)
                {
                    break;
                }

                i = end;
                continue;
            }

            if (c is '"' or '\'' or '`')
            {
                i++;

                while (i < written.Length && written[i] != c)
                {
                    i += written[i] == '\\' ? 2 : 1;
                }
            }
            else if (c is '(' or '[' or '{')
            {
                open.Push(c == '(' ? ')' : c == '[' ? ']' : '}');
            }
            else if (c is ')' or ']' or '}')
            {
                if (!open.TryPop(out var expected) || expected != c)
                {
                    return null;
                }
            }

            if (c is ';' or '}' && open.All(closer => closer == '}'))
            {
                good = i + 1;
                closers = string.Concat(open);
            }

            i++;
        }

        return good > 0 && written.IndexOf("function paint", StringComparison.Ordinal) is >= 0 and var start && start < good
            ? written[..good] + "\n" + closers
            : null;
    }

    public void Dispose() => _compute.Dispose();
}
