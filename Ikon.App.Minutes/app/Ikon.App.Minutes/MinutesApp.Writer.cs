/// <summary>The AI that writes the texts and the tables. Several can grow at once, and each piece has one writer at a time.</summary>
public partial class MinutesApp
{
    private const LLMModel Writer = LLMModel.Gpt6Luna;
    private const LLMModel SecondWriter = LLMModel.Gemini35FlashLite;
    private const int LinesForWriter = 60;
    private static readonly TimeSpan LongestWriting = TimeSpan.FromSeconds(20);

    // How often a growing piece is sent to the pages, which draw the letters between two times themselves
    private static readonly TimeSpan BetweenGrowth = TimeSpan.FromMilliseconds(140);

    private string _writer = "";

    /// <summary>What has been asked of the writers, by piece. Read and changed under the lock.</summary>
    private readonly Requests _asked = new();

    public sealed class WrittenRow
    {
        public List<string> Cells { get; set; } = [];
    }

    public sealed class WrittenPiece
    {
        [Description("Only for a number, a date or a name that is written in another way than it was said. Usually empty")]
        public List<Fact> Facts { get; set; } = [];

        [Description("The whole text, or empty for a table")]
        public string Text { get; set; } = "";

        [Description("The rows of the whole table, the headings first, or empty for a text")]
        public List<WrittenRow> Rows { get; set; } = [];
    }

    private void Write(string pieceId, string brief, IReadOnlyList<int> lines) => Write(pieceId, new Request(brief, lines));

    /// <param name="requests">None asks again for what no model could write.</param>
    private void Write(string pieceId, params IEnumerable<Request> requests)
    {
        lock (_gate)
        {
            var hadFailed = _asked.HasFailed(pieceId);
            var needsWriter = _asked.Ask(pieceId, requests);

            if (hadFailed)
            {
                Grows(pieceId, needsWriter ? Growth.Nothing : null);
            }

            if (!needsWriter)
            {
                return;
            }
        }

        WriteAsync(pieceId).ObserveInBackground();
    }

    private async Task WriteAsync(string pieceId)
    {
        while (true)
        {
            IReadOnlyList<Request> asked;

            lock (_gate)
            {
                asked = _asked.Take(pieceId);

                if (asked.Count == 0 || _call.Value.Find(pieceId) == null)
                {
                    _asked.Done(pieceId);
                    Grows(pieceId, null);
                    return;
                }
            }

            while (_editing.ContainsKey(pieceId))
            {
                await Task.Delay(300);
            }

            var brief = Requests.BriefOf(asked);
            var lines = asked.SelectMany(a => a.Lines).ToHashSet();

            try
            {
                try
                {
                    await WriteAsync(Writer, pieceId, brief, lines, LongestSilence);
                }
                catch (Exception e) when (!app.StoppingToken.IsCancellationRequested)
                {
                    Log.Instance.Warning($"Piece {pieceId} of call {CallTag} was not written, so another model tries: {e.Message}");
                    await WriteAsync(SecondWriter, pieceId, brief, lines, LongestWriting);
                }
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Piece {pieceId} of call {CallTag} was not written: {e}");

                lock (_gate)
                {
                    // What was asked stays, so that "Try again" and the next request for the piece ask it again
                    _asked.Fail(pieceId);
                    Grows(pieceId, Growth.Nothing with { HasFailed = true });
                    return;
                }
            }
        }
    }

    private async Task WriteAsync(LLMModel model, string pieceId, string brief, IReadOnlySet<int> from, TimeSpan silence)
    {
        if (_call.Value is not { } call || call.Find(pieceId) is not { } piece)
        {
            return;
        }

        var clock = Stopwatch.StartNew();
        var said = call.Lines.Where(l => from.Contains(l.Number)).Select(l => l.To).DefaultIfEmpty(Now).Max();
        var (text, shown) = (new StringBuilder(), TimeSpan.Zero);
        WrittenPiece? written = null;
        (string Body, Task<bool> IsFine)? early = null;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
        stop.CancelAfter(silence);

        if (piece.IsEmpty)
        {
            Grows(pieceId, Growth.Nothing);
        }

        await foreach (var happened in Emerge.Run<WrittenPiece>(model, pass =>
        {
            pass.SystemPrompt = _writer;
            pass.Command = $"""
                The language of the call: {Languages.Of(call.Language).English}
                In the call: {string.Join(", ", call.People.Select(p => p.Name))}
                You write: a {(piece.Kind == Kind.Table ? "table" : "text")} called «{piece.Title}»
                What to do: {(brief.Length > 0 ? brief : "write it from what was said")}

                The piece now:
                {(piece.IsEmpty ? "empty" : piece.Kind == Kind.Table ? string.Join("\n", piece.Rows.Select(r => $"| {string.Join(" | ", r)} |")) : piece.Body)}

                Also on the table:
                {TableInWords(call with { Pieces = call.Pieces.Remove(piece) })}

                What was said, the newest last:
                {InWords(call.Lines.TakeLast(LinesForWriter))}

                Write the whole piece in {Languages.Of(call.Language).English}, whatever language people spoke.
                """;
            pass.ReasoningEffort = ReasoningEffort.Minimal;
            pass.MaxWallTime = LongestWriting;
        }, stop.Token))
        {
            if (happened is ModelText<WrittenPiece> part)
            {
                stop.CancelAfter(Timeout.InfiniteTimeSpan);
                text.Append(part.Text);

                // The check begins when the last word is there, a little before the model has ended its answer
                if (early == null && piece.Kind == Kind.Text && Draft.HasEnded(text.ToString(), nameof(WrittenPiece.Text)))
                {
                    var body = Draft.Growing(text.ToString(), nameof(WrittenPiece.Text));
                    early = (body, IsFineAsync(body));
                }

                if (piece.IsEmpty && clock.Elapsed - shown > BetweenGrowth)
                {
                    shown = clock.Elapsed;
                    var json = text.ToString();
                    // Only its shape is sent to the pages, because it hasn't been checked
                    Grows(pieceId, new Growth(Draft.Veil(Draft.Growing(json, nameof(WrittenPiece.Text))), [.. Draft.Whole<WrittenRow>(json, nameof(WrittenPiece.Rows)).Select(r => r.Cells.Select(Draft.Veil).ToImmutableList())], IsVeiled: true));
                }
            }
            else if (happened is Completed<WrittenPiece> { HasResult: true } done)
            {
                written = done.Result;
            }
        }

        if (written == null || (piece.Kind == Kind.Table ? written.Rows.Count == 0 : written.Text.Trim().Length == 0))
        {
            throw new InvalidOperationException($"There was no usable answer: {text.Length} characters");
        }

        var writtenAfter = clock.Elapsed;

        if (!await (early is { } check && check.Body == written.Text ? check.IsFine : IsFineAsync([written.Text, .. written.Rows.SelectMany(r => r.Cells)])))
        {
            LeaveOut(pieceId);
            Grows(pieceId, null);
            return;
        }

        var isDone = false;
        Change(c =>
        {
            // Somebody changed or removed it in the meantime, and their words count
            if (c.Find(pieceId) is not { } now || !now.SaysTheSameAs(piece) || _editing.ContainsKey(pieceId))
            {
                return c;
            }

            isDone = true;
            var lines = now.Lines.Union(from.Where(n => c.LineOf(n) != null)).Order().ToImmutableList();
            return Rules.Write(c, pieceId, "", Now, Table.Written(c, now with { Lines = lines }, written.Text, written.Rows.Select(r => r.Cells), written.Facts));
        });
        Grows(pieceId, null);
        Log.Instance.Info($"Call {CallTag}: {pieceId} was written {Now - said:0.00} s after its line ended, {writtenAfter.TotalSeconds:0.00} s of it at the writer and {(clock.Elapsed - writtenAfter).TotalSeconds:0.00} s at the check");

        if (!isDone && _call.Value.Find(pieceId) != null)
        {
            Write(pieceId, brief, [.. from]);
        }
    }

    /// <summary>Asks again for what no model could write or change, with the same words as before.</summary>
    private void WriteAgain(Piece piece)
    {
        if (Rules.WhyNotChange(_call.Value, Me) is { } why)
        {
            throw new UserException(why);
        }

        lock (_gate)
        {
            if (_asked.HasFailed(piece.Id))
            {
                Write(piece.Id);
            }
            else if (piece.IsEmpty)
            {
                Write(piece.Id, "", piece.Lines);
            }
            else
            {
                Grows(piece.Id, null);
            }
        }
    }

    /// <param name="growth">What there is of it, or null when nobody writes it.</param>
    private void Grows(string pieceId, Growth? growth)
    {
        lock (_gate)
        {
            _growing.Value = growth == null ? _growing.Value.Remove(pieceId) : _growing.Value.SetItem(pieceId, growth);
        }
    }
}
