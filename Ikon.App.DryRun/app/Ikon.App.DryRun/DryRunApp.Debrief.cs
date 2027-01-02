/// <summary>A debrief as a page shows it: the counted facts first, then the comments that passed the checks, then the transcript.</summary>
/// <param name="Id">The id of the saved rehearsal, or null while it is not saved.</param>
/// <param name="IsWriting">The comments are still being written.</param>
/// <param name="IsLost">It could not be saved, so it is only on this page.</param>
/// <param name="Proposed">How many moves a model proposed for the other side, and how many of them the rules refused.</param>
/// <param name="Noted">How many comments a model wrote, and how many of them the checks refused.</param>
/// <param name="ReplyMs">How long the other side took on average to start an answer after the person's last word, or 0 when that was not measured.</param>
/// <param name="Found">The keys of the hidden facts that were told.</param>
/// <param name="Intro">What the person wrote about themselves. Empty for anybody but the owner: no page shows it, so no reader of a link gets it.</param>
/// <param name="IsBranch">It began at a moment of an earlier rehearsal, which is kept as it was.</param>
/// <param name="DealOffer">The line that put the agreed number on the table, and the line that took it. -1 without a deal.</param>
public sealed record DebriefView(
    string? Id, string Scene, string Intro, Facts Facts, IReadOnlyList<LineView> Lines, IReadOnlyList<Comment> Comments, bool IsWriting, bool IsMine, bool IsShared, bool IsLost, bool IsSample,
    int Proposed, int Refused, int Noted, int NotesRefused, int ReplyMs, IReadOnlyList<string> Found, bool IsBranch = false, int DealOffer = -1, int DealAccept = -1);

/// <summary>The end of a rehearsal: the facts are counted at once, a model writes at most three comments, and code checks each against the transcript and the facts.</summary>
public partial class DryRunApp
{
    /// <summary>The debrief of the recorded sample. Its facts are counted like any other, and its comments were written for it and pass the same checks.</summary>
    private static readonly DebriefView SampleDebrief = new(
        null, Sample.Scene.Key, "", Debrief.Count(Sample.Scene, Sample.Whole), LinesOf(Sample.Scene, Sample.Whole, canRetry: false, Sample.You.Split(',')[0]),
        [.. Sample.Notes.Select(n => new Comment(n.Quote, n.Text, Comments.LineOf(Sample.Whole.Lines, n.Quote)))], false, false, false, false, true, 0, 0, 0, 0, 0, Sample.Whole.Mind.Revealed, false,
        Sample.Whole.Deal(Sample.Scene)?.Offer ?? -1, Sample.Whole.Deal(Sample.Scene)?.Accept ?? -1);

    // How long the end of a rehearsal waits for words that are still being written down
    private static readonly TimeSpan LastWords = TimeSpan.FromSeconds(2);

    private async Task EndAsync(int number, string? notice)
    {
        Take take;
        Scene scene;
        string intro;
        string id;
        Measured measured;
        DateTimeOffset since;
        Facts facts;
        int turns;
        string? from;
        var userId = UserId;

        lock (_gate)
        {
            if (_number != number || Now != Stage.Live || _isEnding)
            {
                return;
            }

            // Ending is no cutting in: the line that plays stops without a mark on the record, and ends where the clock stands
            _isEnding = true;
            _speech?.Cancel();
            _speech = null;
            Hush();
            _reply?.Cancel();
            _reply = null;
            _clock.Stop();
            _take = _take.TheyStopped(ClockMs);
            Draw();
        }

        // What the person was saying when the rehearsal ended is still written down, if it comes within two seconds
        FinishEars(number);
        var waited = Stopwatch.StartNew();
        var isMissed = false;

        while (true)
        {
            lock (_gate)
            {
                if (_number != number || Now != Stage.Live)
                {
                    return;
                }

                if (_writing == 0)
                {
                    break;
                }

                if (waited.Elapsed >= LastWords)
                {
                    isMissed = true;
                    break;
                }
            }

            await Task.Delay(50, app.StoppingToken);
        }

        lock (_gate)
        {
            if (_number != number || Now != Stage.Live)
            {
                return;
            }

            _run?.Cancel();
            (_open, _isDeaf, _writing) = (0, false, 0);

            if (_take.Moments.Count == 0)
            {
                Clear("You said nothing, so there is no debrief.");
                return;
            }

            if (_from != null && _take.Lines.Count <= _fromLines)
            {
                Clear("Nothing new was said, so nothing was added. The earlier rehearsal is in your list as it was.");
                return;
            }

            if (isMissed)
            {
                notice = $"{notice} Your last words came too late to be written down.".Trim();
            }

            (take, scene, intro, measured, since, turns, from) = (_take, _scene, _intro, _measured, _since, _turns, _from);
            id = NewId();
            facts = Debrief.Count(scene, take);
            Draw(v => v with { Stage = Stage.Wrapping, Notice = notice, Debrief = ViewOf(null, scene, intro, take, facts, [], measured, 0, 0, isWriting: true, isMine: true, isShared: false, from != null) });
        }

        var replies = measured.ReplyMs.Count == 0 ? 0 : (int)measured.ReplyMs.Average();
        Log.Instance.Info(FormattableString.Invariant(
            $"A rehearsal of user {userId} ended: scene {scene.Key}, {facts.Outcome}, {facts.Seconds:0} s, {take.Lines.Count} lines, {measured.Stretches} stretches, {measured.Proposed} moves proposed, {measured.MovesRefused} moves refused, {measured.LinesRefused} lines refused, {measured.Rewritten} rewritten, {measured.Own} replaced by lines of the app's own, answer after {replies} ms on average and {(measured.ReplyMs.Count == 0 ? 0 : measured.ReplyMs.Max())} ms at most, of which recognizer {Measured.Mean(measured.HearMs)} ms, model {Measured.Mean(measured.ThinkMs)} ms, voice {Measured.Mean(measured.VoiceMs)} ms"));

        IReadOnlyList<Comment> comments = [];
        var (noted, refused) = (0, 0);

        try
        {
            (comments, noted, refused) = await CommentAsync(userId, scene, take, facts, intro);
        }
        catch (Exception e)
        {
            // The facts are on the page, and the debrief is kept without comments
            Log.Instance.Warning($"The comments on a rehearsal of user {userId} were not written: {e.GetType().Name}");
        }

        var kept = new Kept(scene.Key, intro, take, facts, comments, turns, measured.Proposed, measured.Refused, noted, refused, replies, from);

        lock (_gate)
        {
            // The person may have left for a new rehearsal while the comments were written. The debrief is saved all the same,
            // unless they deleted their data: the save itself refuses that
            if (_number == number && Now == Stage.Wrapping)
            {
                Draw(v => v with { Stage = Stage.Debrief, Debrief = ViewOf(null, scene, intro, take, facts, comments, measured, noted, refused, isWriting: false, isMine: true, isShared: false, from != null) });
            }
        }

        await KeepAsync(number, id, userId, kept, since);
    }

    private static DebriefView ViewOf(
        string? id, Scene scene, string intro, Take take, Facts facts, IReadOnlyList<Comment> comments, Measured measured, int noted, int notesRefused, bool isWriting, bool isMine, bool isShared, bool isBranch) =>
        new(id, scene.Key, intro, facts, LinesOf(scene, take, canRetry: isMine, "you"), [.. comments.OrderBy(c => c.Line)], isWriting, isMine, isShared, false, false, measured.Proposed, measured.Refused, noted, notesRefused,
            measured.ReplyMs.Count == 0 ? 0 : (int)measured.ReplyMs.Average(), take.Mind.Revealed, isBranch, take.Deal(scene)?.Offer ?? -1, take.Deal(scene)?.Accept ?? -1);

    // A reader of a link gets what the page shows and nothing else: not what the person wrote about themselves, and notes that say "they"
    private static DebriefView ViewOf(string id, Kept kept, Scene scene, bool isMine, bool isShared) =>
        new(id, scene.Key, isMine ? kept.Intro : "", kept.Facts, LinesOf(scene, kept.Take, canRetry: isMine, isMine ? "you" : "they"),
            [.. kept.Comments.Where(c => c.Line >= 0 && c.Line < kept.Take.Lines.Count).OrderBy(c => c.Line)], false, isMine, isShared, false, false,
            kept.Proposed, kept.Refused, kept.Noted, kept.NotesRefused, kept.ReplyMs, kept.Take.Mind.Revealed, kept.From != null, kept.Take.Deal(scene)?.Offer ?? -1, kept.Take.Deal(scene)?.Accept ?? -1);

    /// <summary>Asks a model for comments and keeps those that quote the transcript and state only counted numbers, three at most. A page shows them in the order of the moments they are about.</summary>
    /// <returns>The comments, how many the model wrote, and how many of them were refused.</returns>
    private async Task<(IReadOnlyList<Comment> Comments, int Noted, int Refused)> CommentAsync(string userId, Scene scene, Take take, Facts facts, string intro)
    {
        NotesForm? form;

        try
        {
            form = await ThinkAsync<NotesForm>(userId, Script.Coach, Script.Review(scene, take, facts, intro), app.StoppingToken, LongestReview);
        }
        catch (OperationCanceledException)
        {
            return ([], 0, 0);
        }

        var comments = new List<Comment>();
        var (noted, refused) = (0, 0);

        foreach (var note in form?.Notes?.Take(Comments.Most + 2) ?? [])
        {
            noted++;
            var (quote, text) = ((note.Quote ?? "").Trim().Trim('"', '“', '”', '«', '»'), (note.Comment ?? "").Trim());
            var why = comments.Count >= Comments.Most ? "three comments are enough" : Comments.WhyNot(scene, take, facts, quote, text, [.. comments.Select(c => c.Line)]);

            if (why != null)
            {
                refused++;

                // The reason names a rule and may hold a number that the model wrote. It never holds what a person said
                Log.Instance.Debug($"A comment on the rehearsal of user {userId} was refused: {why}");
                continue;
            }

            comments.Add(new Comment(quote, text, Comments.LineOf(take.Lines, quote)));
        }

        return (comments, noted, refused);
    }
}
