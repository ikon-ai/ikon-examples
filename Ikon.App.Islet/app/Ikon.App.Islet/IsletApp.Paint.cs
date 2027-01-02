/// <summary>A painting being made: the program so far, and the picture it gives already.</summary>
public sealed record Easel(string Words, string? ThingId)
{
    public string Program { get; init; } = "";
    public Painting? SoFar { get; init; }
}

/// <summary>The painter: a language model that writes the program, watched while it does.</summary>
public partial class IsletApp
{
    // It paints clearly better than the other models we tried, and nearly always gets a program right first time
    private static readonly LLMModel Painter = LLMModel.Gpt63Astra;

    private const int Tries = 3;

    // A thing's program is some 1,500 tokens. The rest is room to think, and the most that one try can cost
    private const int MostTokens = 6000;
    private static readonly TimeSpan BetweenLooks = TimeSpan.FromMilliseconds(400);

    private readonly Reactive<Easel?> _easel = new(null);
    private CancellationTokenSource? _painting;

    /// <summary>Paints something new, or paints a thing again with a change.</summary>
    private void Paint(string words, string? thingId = null)
    {
        words = Allowance.Cut(words);

        if (words.Length == 0 || _easel.Value != null)
        {
            return;
        }

        if (thingId == null && Things.Count >= Island.MostThings)
        {
            throw new UserException("The island is full. Take something away first.");
        }

        _problem.Value = null;
        _before.Value = null;
        _easel.Value = new Easel(words, thingId);
        _painting = new CancellationTokenSource();
        var stop = _painting.Token;
        var client = ReactiveScope.ClientId;
        var deletions = _deletions;
        var begun = DateTimeOffset.UtcNow;

        _ = Task.Run(async () =>
        {
            try
            {
                await using var work = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(10), "painting");
                await PaintAsync(words, thingId, client, deletions, begun, stop);
            }
            catch (UserException refused)
            {
                _problem.SetFor(client, refused.Message);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                // The person pressed Stop, and the easel is cleared below
            }
            catch (Exception e)
            {
                // What the person asked for stays out of the log, and so does the error's message, which can quote it
                Log.Instance.Error($"A painting asked for in {words.Length} characters failed for user {UserId}: {e.GetType().Name} at {e.StackTrace}");
                _problem.SetFor(client, "The painter couldn't finish. Try again.");
            }
            finally
            {
                _easel.Value = null;
            }
        });
    }

    /// <exception cref="UserException">The person has used up the day, or the painter got it wrong three times.</exception>
    private async Task PaintAsync(string words, string? thingId, int client, int deletions, DateTimeOffset begun, CancellationToken ct)
    {
        var current = Things.FirstOrDefault(t => t.Id == thingId);
        var ask = current == null ? $"Paint: {words}" : $"This program paints a thing:\n\n{current.Program}\n\nChange it: {words}\nKeep everything else as it is, and answer with the whole program.";

        for (var tryNumber = 1; ; tryNumber++)
        {
            // Counted before the model is asked. When the count can't be made, the model isn't asked
            if (await WhyNotTryAsync(UserId) is { } reason)
            {
                throw new UserException(reason);
            }

            var program = await WriteAsync(ask, ct);
            var attempt = await _studio.PaintAsync(program, ct: ct);

            if (deletions != _deletions)
            {
                return;
            }

            if (attempt.Painting is { } painting)
            {
                _paintings[program] = painting;
                await PutDownAsync(program, painting, current, client, deletions, begun);
                return;
            }

            if (tryNumber == Tries)
            {
                Log.Instance.Warning($"A painting failed on all {Tries} tries for user {UserId}, last with {attempt.Kind}");
                throw new UserException("The painter couldn't get it right. Try it in other words.");
            }

            Log.Instance.Debug($"A painting failed on try {tryNumber} of {Tries} for user {UserId}: {attempt.Kind}");

            ask = $"Paint: {words}\n\nThis program failed:\n\n{program}\n\n{attempt.Problem}\n\nAnswer with the whole program, corrected.";
        }
    }

    // Writes the program, and paints what is written so far a few times a second
    private async Task<string> WriteAsync(string ask, CancellationToken ct)
    {
        var written = new StringBuilder();
        var lookedAt = 0L;
        var time = Stopwatch.StartNew();
        string? shown = null;

        await foreach (var step in Emerge.Run<string>(Painter, pass =>
        {
            pass.SystemPrompt = Studio.Read("painter.md");
            pass.Command = ask;
            pass.ReasoningEffort = ReasoningEffort.Low;
            pass.MaxOutputTokens = MostTokens;

            // A try is counted as one call to the model. A program that fails is asked for again as the next try, which is counted
            pass.MaxRetries = 0;
        }, ct).WithCancellation(ct))
        {
            switch (step)
            {
                case Retry<string>:
                    written.Clear();
                    break;

                case ModelText<string> text:
                    written.Append(text.Text);

                    if (time.ElapsedMilliseconds - lookedAt < BetweenLooks.TotalMilliseconds)
                    {
                        break;
                    }

                    lookedAt = time.ElapsedMilliseconds;
                    var program = written.ToString();
                    var soFar = Studio.SoFar(program);
                    var picture = _easel.Value?.SoFar;

                    if (soFar != null && soFar != shown)
                    {
                        shown = soFar;
                        picture = (await _studio.PaintAsync(soFar, frames: 1, ct: ct)).Painting ?? picture;
                    }

                    _easel.Value = _easel.Value! with { Program = program, SoFar = picture };
                    break;

                case Stopped<string> stopped:
                    throw new InvalidOperationException(stopped.Reason ?? "The model stopped before the program was done");

                case Completed<string> done:
                    return WithoutFence(done.Result ?? "");
            }
        }

        return WithoutFence(written.ToString());
    }

    private static string WithoutFence(string text)
    {
        var lines = text.Trim().Split('\n').ToList();

        if (lines[0].StartsWith("```", StringComparison.Ordinal))
        {
            lines.RemoveAt(0);
        }

        if (lines.Count > 0 && lines[^1].StartsWith("```", StringComparison.Ordinal))
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return string.Join('\n', lines).Trim();
    }

    private async Task PutDownAsync(string program, Painting painting, Thing? current, int client, int deletions, DateTimeOffset begun)
    {
        var island = _island.Value!;

        if (current != null)
        {
            await ChangeAsync(things => [.. things.Select(t => t.Id == current.Id ? t with { Program = program } : t)], deletions: deletions, begun: begun);
            return;
        }

        var others = Things.Select(t => (Painting: PaintingOf(t), t.X, t.Y)).Where(t => t.Painting != null).Select(t => (t.Painting!, t.X, t.Y)).ToList();
        var place = island.FindPlace(painting, others) ?? (island.Ground.Width / 2, island.Ground.Height / 2);
        var thing = new Thing(Guid.NewGuid().ToString("N")[..8], program, place.X, place.Y);
        await ChangeAsync(things => [.. things, thing], canUndo: false, deletions: deletions, begun: begun);
        _chosen.SetFor(client, null);
    }
}
