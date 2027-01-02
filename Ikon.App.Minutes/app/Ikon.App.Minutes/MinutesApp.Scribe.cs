/// <summary>The AI that listens. It answers new lines with moves, and <see cref="Table"/> decides which of them are made.</summary>
public partial class MinutesApp
{
    private const LLMModel Scribe = LLMModel.Gpt6Luna;
    private const LLMModel SecondScribe = LLMModel.Gemini35FlashLite;
    private const int LinesOfContext = 30;
    private const int MostNewLines = 12;
    private static readonly TimeSpan LongestScribing = TimeSpan.FromSeconds(12);

    // A model nearly always begins within 2 seconds. When it hasn't by now, the second one is there sooner
    private static readonly TimeSpan LongestSilence = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan BeforeAnotherTry = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan LongestBeforeAnotherTry = TimeSpan.FromSeconds(30);

    // After this many tries in a row people are told, because until then they hardly notice
    private const int TriesToShow = 2;

    private readonly Channel<bool> _toScribe = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
    private string _scribe = "";

    // The last line that the scribe has answered
    private int _scribed;

    // How many times in a row both models failed
    private int _failedTries;

    // Whether the people in the call have been told that the table is full, since it last had room
    private bool _isToldOfFullTable;

    /// <summary>Whether something was said that the AI could not take up yet.</summary>
    private readonly Reactive<bool> _isBehind = new(false);

    public sealed class Heard
    {
        [Description("Usually empty")]
        public List<Move> Moves { get; set; } = [];

        [Description("What you say aloud. Empty, unless one of the new lines speaks to you")]
        public string Say { get; set; } = "";
    }

    private async Task ScribeAsync()
    {
        await foreach (var _ in _toScribe.Reader.ReadAllAsync(app.StoppingToken))
        {
            var call = _call.Value;
            var fresh = call.Lines.Where(l => l.Number > _scribed && l.PersonId.Length > 0).Take(MostNewLines).ToList();

            if (fresh.Count == 0)
            {
                _isBehind.Value = false;
                continue;
            }

            try
            {
                try
                {
                    await ScribeAsync(Scribe, call, fresh, LongestSilence);
                }
                catch (Exception e) when (!app.StoppingToken.IsCancellationRequested)
                {
                    Log.Instance.Warning($"The scribe of call {CallTag} failed on line {fresh[^1].Number}, so another model tries: {e.Message}");
                    await ScribeAsync(SecondScribe, _call.Value, fresh, LongestScribing);
                }

                _scribed = fresh[^1].Number;
                _failedTries = 0;
                _isBehind.Value = false;

                if (_call.Value.LastNumber > _scribed)
                {
                    _toScribe.Writer.TryWrite(true);
                }
            }
            catch (Exception e) when (!app.StoppingToken.IsCancellationRequested)
            {
                // The lines stay new, so another try or the next thing that somebody says brings them back
                Log.Instance.Warning($"Nothing came to the table in call {CallTag} for line {fresh[^1].Number}: {e}");

                _isBehind.Value = ++_failedTries >= TriesToShow;

                // When everybody has left, the lines wait for the next call
                if (_present.Count > 0)
                {
                    await Task.Delay(TimeSpan.FromSeconds(Math.Min(LongestBeforeAnotherTry.TotalSeconds, BeforeAnotherTry.TotalSeconds * _failedTries)), app.StoppingToken);
                    _toScribe.Writer.TryWrite(true);
                }
            }
        }
    }

    private async Task ScribeAsync(LLMModel model, Call call, IReadOnlyList<Line> fresh, TimeSpan silence)
    {
        var after = fresh[0].Number - 1;
        var clock = Stopwatch.StartNew();
        var (text, taken) = (new StringBuilder(), 0);
        Heard? heard = null;
        var made = Task.CompletedTask;
        var checks = new Dictionary<string, Task<bool>>();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
        stop.CancelAfter(silence);

        try
        {
            await foreach (var happened in Emerge.Run<Heard>(model, pass =>
            {
                pass.SystemPrompt = _scribe;
                pass.Command = $"""
                    The language of the call: {Languages.Of(call.Language).English}
                    In the call: {string.Join(", ", call.People.Where(p => _present.Values.Contains(p.Id)).Select(p => p.Name))}

                    On the table:
                    {TableInWords(call)}
                    {BusyInWords()}

                    Said before:
                    {InWords(call.Lines.Where(l => l.Number <= after).TakeLast(LinesOfContext))}

                    New lines:
                    {InWords(fresh)}

                    Go through the new lines one by one, whatever language they are in. Write everything in {Languages.Of(call.Language).English}, the names of texts and tables too.
                    """;
                pass.ReasoningEffort = ReasoningEffort.Minimal;
                pass.MaxWallTime = LongestScribing;
            }, stop.Token))
            {
                if (happened is ModelText<Heard> part)
                {
                    stop.CancelAfter(Timeout.InfiniteTimeSpan);
                    text.Append(part.Text);

                    // The check of a move begins when its words are there, while the model writes the rest of it
                    var last = Draft.Last(text.ToString(), nameof(Move.Do));

                    if (Draft.HasEnded(last, nameof(Move.When)))
                    {
                        _ = CheckOnce(Draft.Growing(last, nameof(Move.Text)), Draft.Growing(last, nameof(Move.Who)), Draft.Growing(last, nameof(Move.When)));
                    }

                    // Each move is made as soon as it is written
                    foreach (var move in Draft.Whole<Move>(text.ToString(), nameof(Heard.Moves)).Skip(taken))
                    {
                        taken++;
                        made = MakeInTurnAsync(made, CheckOnce(move.Text, move.Who, move.When), move, after, fresh, clock);
                    }
                }
                else if (happened is Completed<Heard> { HasResult: true } done)
                {
                    heard = done.Result;
                }
            }
        }
        finally
        {
            // Another model may begin after this one failed, and it has to see what is on the table by now
            await made;
        }

        if (heard == null)
        {
            throw new InvalidOperationException($"There was no usable answer: {text.Length} characters");
        }

        foreach (var move in heard.Moves.Skip(taken))
        {
            made = MakeInTurnAsync(made, CheckOnce(move.Text, move.Who, move.When), move, after, fresh, clock);
        }

        Log.Instance.Debug($"The scribe of call {CallTag} answered lines {fresh[0].Number} to {fresh[^1].Number} in {clock.Elapsed.TotalSeconds:0.00} s with {heard.Moves.Count} moves");

        // The answer doesn't wait for the pieces
        await Task.WhenAll(made, heard.Say.Trim().Length > 0 ? AnswerAsync(heard.Say, fresh[^1]) : Task.CompletedTask);

        Task<bool> CheckOnce(params string[] words)
        {
            var all = string.Join("\n", words);
            return checks.TryGetValue(all, out var check) ? check : checks[all] = IsFineAsync(words);
        }
    }

    /// <summary>Makes a move once it has been checked. The checks run beside each other, and the moves are made in their order.</summary>
    private async Task MakeInTurnAsync(Task before, Task<bool> check, Move move, int after, IReadOnlyList<Line> fresh, Stopwatch clock)
    {
        var began = clock.Elapsed;
        await before;

        if (await check)
        {
            Make(move, after, fresh, began, clock.Elapsed);
        }
        else
        {
            LeaveOut("");
        }
    }

    private void Make(Move move, int after, IReadOnlyList<Line> fresh, TimeSpan proposed, TimeSpan done)
    {
        Moved? moved = null;
        Change(c => (moved = Table.Make(c, move, after, _editing.Keys.ToHashSet(), Now)).Call);

        if (moved!.Call.Pieces.Count < Rules.MostPieces)
        {
            _isToldOfFullTable = false;
        }

        if (moved.Refusal is { } refusal)
        {
            // Otherwise people would wait for a piece that never comes
            if (refusal == Refusal.TableFull && !_isToldOfFullTable)
            {
                _isToldOfFullTable = true;

                foreach (var client in _present.Keys.ToList())
                {
                    _problem.SetFor(client, $"The table is full: it holds {Rules.MostPieces} pieces. Remove one, and the AI can add new ones again.");
                }
            }

            Log.Instance.Info($"Refused a move in call {CallTag}, {refusal}: {move.Do} {move.Piece}");
            return;
        }

        var said = fresh.LastOrDefault(l => move.Lines.Contains(l.Number)) ?? fresh[^1];
        Log.Instance.Info($"Call {CallTag}: {move.Do} {moved.PieceId} came {Now - said.To:0.00} s after line {said.Number} ended, {proposed.TotalSeconds:0.00} s of it at the scribe and {(done - proposed).TotalSeconds:0.00} s at the check");

        if (moved.NeedsWriter)
        {
            Write(moved.PieceId, move.Brief, move.Lines);
        }
        else if (_call.Value.Changes.LastOrDefault() is { After: null, Before.Kind: not Kind.Question } gone && gone.PieceId == moved.PieceId)
        {
            _removed.Value = gone;
        }
    }

    private static string InWords(IEnumerable<Line> lines) =>
        string.Join("\n", lines.Select(l => $"{l.Number} [{l.From:0.0}-{l.To:0.0}] {(l.PersonId.Length > 0 ? l.Name : "You")}: {l.Text}")) is { Length: > 0 } words ? words : "nothing";

    /// <summary>What the writers are adding at this moment, so that "no, leave it out" reaches a text that doesn't have it yet.</summary>
    private string BusyInWords()
    {
        lock (_gate)
        {
            return string.Join("\n", _asked.Busy.Select(b => $"{b.PieceId} is being written now: {b.Briefs}"));
        }
    }

    private static string TableInWords(Call call) =>
        string.Join("\n", call.Pieces.Select(p => p.Kind switch
        {
            Kind.Decision => $"{p.Id} decision: {p.Title}",
            Kind.Task => $"{p.Id} task: {p.Title} | who: {p.Who} | when: {p.When}",
            Kind.Question => $"{p.Id} question: {p.Title} | answer: {p.Body}",
            Kind.Table => $"{p.Id} table «{p.Title}»:\n{string.Join("\n", p.Rows.Select(r => $"  | {string.Join(" | ", r)} |"))}",
            _ => $"{p.Id} text «{p.Title}»:\n  {p.Body.Replace("\n", "\n  ")}",
        })) is { Length: > 0 } words ? words : "nothing";
}
