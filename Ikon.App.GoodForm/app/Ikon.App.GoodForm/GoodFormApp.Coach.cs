/// <summary>The coach's own words. A model words what the rules found: it finds nothing itself, and no number of its own is used, in digits or in words.</summary>
public partial class GoodFormApp
{
    // Google's model does not train on what it is sent
    private const LLMModel Wording = LLMModel.Gemini38Flash;

    private static readonly TimeSpan LongestWriting = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(6);

    [Description("Lines for a calm exercise coach to say during one set")]
    public sealed class SheetDraft
    {
        [Description("One sentence of at most 25 words to greet the person as the set begins. Build it on what their last sets showed, if anything; otherwise say what to keep in mind for this movement. No numbers")]
        public string Opening { get; set; } = "";

        [Description("Two lines for each fault in the list, each a different way to ask for the change")]
        public List<FixDraft> Fixes { get; set; } = [];
    }

    public sealed class FixDraft
    {
        [Description("The fault's name, exactly as in the list")]
        public string Fault { get; set; } = "";

        [Description("What the coach says: at most 10 words, plain, what to do with the body, no numbers")]
        public string Line { get; set; } = "";
    }

    [Description("What a calm exercise coach says after a set")]
    public sealed class DebriefDraft
    {
        [Description("Two sentences at most: how the set went, in the coach's words")]
        public string Summary { get; set; } = "";

        [Description("One sentence on what changed between the first and the last reps, from the facts")]
        public string Tiredness { get; set; } = "";

        [Description("One sentence: the one thing to practise, in your own words but the same exercise as in the facts")]
        public string Practise { get; set; } = "";
    }

    private const string Guide =
        """
        You word the lines of a calm, kind exercise coach. A rule engine has watched the person's joints and found what is listed. You find nothing yourself.
        - Say only what the facts say. Add no fault, no cause and no number that is not in them.
        - Plain everyday words, said to the person as "you". No jargon, no exclamation marks, no emoji.
        - You are not a doctor: nothing about injuries, pain, health or the body's condition.
        - Write English.
        """;

    /// <summary>Counts a set against the person's day, and asks a model for lines for it. They are used from when they arrive, and the ready lines until then.</summary>
    private async Task WriteSheetAsync(Session session, Movement movement, int no)
    {
        var userId = session.UserId;

        try
        {
            if (!Allowance.IsWithin(Costly.Wording, await CountAsync(userId, Costly.Wording)))
            {
                NoWords(session, no, "spent", "You've reached today's limit for lines the coach writes for you, so it uses its standard lines.");
                return;
            }

            lock (session.Gate)
            {
                if (session.No != no)
                {
                    return;
                }

                session.MayWord = true;
            }

            var spec = MoveRules.Of(movement);
            var past = await LastSetsAsync(userId, movement);
            var history = past.Count == 0
                ? "This is their first saved set of this movement."
                : string.Join(" ", past.Select((p, i) => $"{(i == 0 ? "Last set" : $"{i + 1} sets ago")}: form {p.Score} out of 100, main fault {(Enum.TryParse<Fault>(p.Main, out var main) ? Lines.Name(movement, main) : "none")}."));
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
            limit.CancelAfter(LongestWriting);
            var draft = await Emerge.Run<SheetDraft>(Wording, pass =>
            {
                pass.SystemPrompt = Guide;
                pass.Command = $"""
                    The movement: {spec.Name}.
                    The faults the engine can find, each with the way the app says it:
                    {string.Join("\n", spec.Faults.Select(f => $"- {f}: {Lines.Fixes(movement, f)[0]}"))}

                    What the engine found in this person's last sets: {history}
                    """;
                pass.ReasoningEffort = ReasoningEffort.Minimal;
            }, limit.Token).AsTask();

            var sheet = Lines.Checked(movement, draft.Opening, draft.Fixes.Select(f => ((string?)f.Fault, (string?)f.Line)));

            if (sheet == null || !await MayShowAsync([sheet.Opening, .. sheet.Fixes.Values.SelectMany(lines => lines)]))
            {
                return;
            }

            lock (session.Gate)
            {
                // The set may be over by now, and these lines were made for it alone
                if (session.No == no)
                {
                    session.Sheet = sheet;
                }
            }
        }
        catch (Exception e)
        {
            // The ready lines say the same things. If the set was counted, the words after it are still asked for
            Log.Instance.Warning($"A set of user {userId} goes on with the ready lines, because a model's lines could not be generated: {e.GetType().Name}");
            NoWords(session, no, "failed", "");
        }
    }

    /// <summary>Asks a model to word what a set came to, and keeps its words with the set.</summary>
    private async Task WriteDebriefAsync(Session session, ShownSet shown)
    {
        var review = shown.Review;
        var spec = MoveRules.Of(review.Movement);

        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
            limit.CancelAfter(LongestWriting);
            var draft = await Emerge.Run<DebriefDraft>(Wording, pass =>
            {
                pass.SystemPrompt = Guide;
                pass.Command = $"""
                    The movement: {spec.Name}.
                    The set: {Lines.Sum(review)}
                    The fault that cost the most: {(review.Main is { } main ? $"{Lines.Name(review.Movement, main)}, in {review.MainCount} of {review.Reps.Count} {(spec.IsHold ? "five-second pieces" : "reps")}" : "none")}.
                    What changed between the first and the last reps: {(review.Changes.Count > 0 ? string.Join(" ", review.Changes.Select(c => Lines.Say(review.Movement, c))) : "Too few reps to compare the first with the last. Say only that.")}
                    The thing to practise: {Lines.Drill(review.Movement, review.Main)}
                    """;
                pass.ReasoningEffort = ReasoningEffort.Minimal;
            }, limit.Token).AsTask();

            var numbers = Lines.NumbersOf(review);
            var words = (Summary: Lines.Checked(draft.Summary, Lines.LongestSentence, numbers), Tiredness: Lines.Checked(draft.Tiredness, Lines.LongestSentence, numbers), Practise: Lines.Checked(draft.Practise, Lines.LongestSentence, numbers));

            if (words.Summary == null || words.Tiredness == null || words.Practise == null || !await MayShowAsync([words.Summary, words.Tiredness, words.Practise]))
            {
                Change(session, shown.Id, s => s with { WordsState = "failed" });
                return;
            }

            var debrief = new Debrief(words.Summary, words.Tiredness, words.Practise);

            // Kept with the set if it is still there. A set that was deleted meanwhile takes no words
            await SaveWordsAsync(session.UserId, shown.Id, debrief);
            Change(session, shown.Id, s => s with { WordsState = "ready", Words = debrief });
            int no;

            lock (session.Gate)
            {
                no = session.Shown?.Id == shown.Id && session.Stage == Stage.Review ? session.No : 0;
            }

            if (no > 0)
            {
                SayLine(session, debrief.Summary, "info", no, isReady: false);
            }
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"The coach's words for set {Ids.Short(shown.Id)} of user {session.UserId} could not be written: {e.GetType().Name}");
            Change(session, shown.Id, s => s with { WordsState = "failed" });
        }
    }

    /// <summary>Whether a safety model has looked at the lines and found nothing. An answer without a verdict is no check.</summary>
    /// <exception cref="Exception">The check could not be made. What nobody checked is not used.</exception>
    private async Task<bool> MayShowAsync(IEnumerable<string> lines)
    {
        var text = string.Join("\n", lines.Where(l => l.Length > 0));
        using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
        var result = await classifier.ClassifyAsync([new ClassificationInput { Text = text }]).WaitAsync(LongestCheck, app.StoppingToken);
        return Friendly.MayShow(result.Details.Select(d => (d.OriginalCategory, (double)d.Score)));
    }

    /// <summary>Notes why a set goes without a model's lines, unless it has been counted and may have them after all.</summary>
    private void NoWords(Session session, int no, string why, string note)
    {
        lock (session.Gate)
        {
            if (session.No != no || session.MayWord)
            {
                return;
            }

            (session.NoWords, session.Note) = (why, note);
        }

        Show(session);
    }
}
