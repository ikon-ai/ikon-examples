/// <summary>The models, and how a turn gets from a model to the air: written, held to its passages, written once more, and otherwise read from the document.</summary>
public partial class OnAirApp
{
    // Claude on Amazon Bedrock, in the EU or else the United States: those routes keep nothing of a call and train on nothing. The same model's route without a region
    // keeps calls for 30 days, so every call names the regions. 'ikon model show' says what a model's routes do: never put one here that trains on what people send
    private const LLMModel Mind = LLMModel.Claude55Haiku;
    private static readonly ModelRegion[] MindRegions = [ModelRegion.Eu, ModelRegion.Us];

    private static readonly TimeSpan LongestThought = TimeSpan.FromSeconds(9);
    private static readonly TimeSpan LongestPlan = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(6);

    private enum Checked
    {
        Passed,
        Refused,

        /// <summary>The safety model could not be reached, gave no scores, or the day's checks are used up. What nobody could check is not shown or said.</summary>
        NotChecked,
    }

    /// <summary>What a model made, or why there is nothing.</summary>
    /// <param name="IsOut">The person's day is used up.</param>
    private readonly record struct Thought<T>(T? Value, bool IsOut) where T : class;

    private async Task<Thought<T>> ThinkAsync<T>(string userId, string guide, string about, CancellationToken stop, TimeSpan? longest = null) where T : class
    {
        if (await WhyNotAsync(userId, Costly.Thought) is { } reason)
        {
            return new Thought<T>(null, reason != DailyLimit.WhyNotCounted(Costly.Thought));
        }

        var limit = longest ?? LongestThought;

        try
        {
            async Task<T> Think() => await Emerge.Run<T>(Mind, pass =>
            {
                pass.SystemPrompt = guide;
                pass.Command = about;
                pass.ReasoningEffort = ReasoningEffort.None;
                pass.MaxWallTime = limit;
                pass.Regions = MindRegions;
            });

            // The model's own limit does not count the time it takes to connect
            return new Thought<T>(await Think().WaitAsync(limit, stop), false);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            // Also a cancellation from below that nobody here asked for: it is a failed call, and the turn is read from the document
            Log.Instance.Warning($"The model returned no {typeof(T).Name} in studio {Tag}: {e.GetType().Name}");
            return new Thought<T>(null, false);
        }
    }

    /// <summary>Has a safety model read some texts. All of them pass, or none does.</summary>
    /// <param name="userId">Whose day the check counts towards.</param>
    private async Task<Checked> CheckAsync(string userId, params string[] texts)
    {
        if (await WhyNotAsync(userId, Costly.Check) != null)
        {
            return Checked.NotChecked;
        }

        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var isAllowed = true;

                foreach (var text in texts)
                {
                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
                    limit.CancelAfter(LongestCheck);
                    var result = await classifier.ClassifyAsync([new ClassificationInput { Text = text }], limit.Token).WaitAsync(LongestCheck);
                    var scores = result.Details.Select(d => (d.OriginalCategory, (double)d.Score)).ToList();

                    // An answer without scores is no check
                    if (scores.Count == 0)
                    {
                        return Checked.NotChecked;
                    }

                    isAllowed &= Friendly.MayShow(scores);
                }

                return isAllowed ? Checked.Passed : Checked.Refused;
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} at a safety check in studio {Tag} failed: {e.GetType().Name}");
            }
        }

        return Checked.NotChecked;
    }

    /// <summary>Makes the turn for a cue ready to be said.</summary>
    /// <param name="said">What has been said in the cue's segment, oldest first.</param>
    private async Task<Ready> PrepareAsync(Cue cue, Source source, IReadOnlyList<Segment> order, Tone tone, string payer, bool isSample, IReadOnlyList<Spoken> said, CancellationToken stop)
    {
        var host = Hosts.Of(cue.Who);
        var segment = order[cue.Segment];

        switch (cue.Kind)
        {
            case CueKind.Welcome:
                var welcome = Plain.Welcome(source.Title);

                // The sample's welcome is the same every time. Another document's title is voiced for whoever put it on
                return new Ready(welcome, 0, "ready", isSample ? ClipAsync(host, welcome) : VoiceAsync(host, welcome, payer, stop), Payer: isSample ? "" : payer);
            case CueKind.Goodbye:
                return new Ready(Plain.Goodbye, 0, "ready", ClipAsync(host, Plain.Goodbye));
        }

        if (cue.Script is { } scripted)
        {
            return new Ready(scripted, Retrieval.Lit(source, segment.Passages, scripted), "ready", ClipAsync(host, scripted));
        }

        var facts = Lines.WithTitle(Grounding.OfSource(source.TextsOf(segment.Passages)), source.Title);
        var titleWords = Lines.TitleWords(source.Title);
        string? refused = null;
        var isRewritten = false;

        for (var attempt = 1; attempt <= 2; attempt++)
        {
            var thought = await ThinkAsync<TurnForm>(payer, Script.Turn(tone), Script.TurnFor(source, order, cue, said, refused), stop);

            if (thought.IsOut)
            {
                return Read(source, segment, cue, payer, stop) with { IsOutOfThoughts = true };
            }

            if (thought.Value == null)
            {
                break;
            }

            var say = Lines.Tidy(thought.Value.Say);
            refused = Lines.WhyNotSay(say, facts, cue.Who, titleWords);

            if (refused != null)
            {
                // What was refused is a word of the document or of a model, so the log gets only the kind of reason
                Log.Instance.Debug($"A turn in studio {Tag} was not said as written, attempt {attempt}: {Lines.KindOf(refused)}");
                isRewritten = true;
                continue;
            }

            // A line that holds but talks about "the passage" is written once more. That is about style, so the page does not count it as a rewrite
            if (attempt == 1 && Lines.WhyNotStyle(say) is { } stilted)
            {
                refused = stilted;
                continue;
            }

            // The voice is made while the line is checked, so the check costs no time on the air
            var voice = VoiceAsync(host, say, payer, stop);

            if (await CheckAsync(payer, say) != Checked.Passed)
            {
                break;
            }

            return new Ready(say, Retrieval.Lit(source, segment.Passages, say), isRewritten ? "rewritten" : "", voice, Payer: payer);
        }

        return Read(source, segment, cue, payer, stop);
    }

    /// <summary>A plain line read from the document, in place of a turn that could not be used. The document passed its safety check before the programme was made.</summary>
    private Ready Read(Source source, Segment segment, Cue cue, string payer, CancellationToken stop)
    {
        var (words, passage) = Plain.Read(source, segment, cue.Who, cue.Turn);
        return new Ready(words, passage, "read", VoiceAsync(Hosts.Of(cue.Who), words, payer, stop), Payer: payer);
    }

    /// <summary>Makes the answer to somebody who broke in. It is held to the passages it was written from, as a turn is held to its segment's.</summary>
    /// <param name="asker">Who asked. The answer counts towards their day.</param>
    /// <param name="client">The page they asked from, which is told when their day is used up.</param>
    /// <param name="stop">Ends when the programme does, and when whoever asked deletes their data.</param>
    private async Task<Ready> AnswerAsync(Cue cue, Source source, Segment segment, Tone tone, string asker, int client, string question, CancellationToken stop)
    {
        var host = Hosts.Of(cue.Who);

        // The passages that share words with the question, and those of the segment that was on, because "what does that mean" is about them
        var passages = Retrieval.Best(source, question).Concat(segment.Passages.Select(source.Find).Where(p => p != null).Select(p => p!)).DistinctBy(p => p.Number).Take(5).ToList();
        var facts = Lines.WithTitle(Grounding.OfSource(passages.Select(p => p.Text)), source.Title);
        string? refused = null;
        var notHeld = 0;
        var clock = Stopwatch.StartNew();

        try
        {
            for (var attempt = 1; attempt <= 2; attempt++)
            {
                var thought = await ThinkAsync<AnswerForm>(asker, Script.Answer(tone), Script.AnswerFor(source, passages, cue.Who, question, refused), stop);

                if (thought.IsOut)
                {
                    _problem.SetFor(client, DailyLimit.WhyNot(Costly.Thought, int.MaxValue));
                }

                if (thought.Value == null)
                {
                    break;
                }

                var say = Lines.Tidy(thought.Value.Say);
                refused = Lines.WhyNotSay(say, facts, cue.Who, Lines.TitleWords(source.Title));

                if (refused != null)
                {
                    notHeld++;
                    continue;
                }

                var written = clock.Elapsed.TotalSeconds;
                var voice = VoiceAsync(host, say, asker, stop);

                if (await CheckAsync(asker, say) != Checked.Passed)
                {
                    break;
                }

                Log.Instance.Debug($"An answer in studio {Tag} was written in {Seconds(written)} s{(attempt == 2 ? ", at the second attempt" : "")} and checked {Seconds(clock.Elapsed.TotalSeconds - written)} s later");
                return new Ready(say, thought.Value.IsInDocument ? Retrieval.Lit(source, [.. passages.Select(p => p.Number)], say) : 0, "answer", voice, Payer: asker);
            }
        }
        catch (OperationCanceledException)
        {
            // The programme is over, or whoever asked deleted their data: this answer is said by nobody
            return new Ready(Plain.CantAnswerNow, 0, "answer", Task.FromResult<AudioClip?>(null));
        }

        // "I can't find that in the document" is said only when a model wrote an answer twice and neither could be held to the passages.
        // A model that failed or took too long, a day that is used up and an answer that did not pass its safety check say nothing about the document
        var words = notHeld == 2 ? Plain.NotInDocument : Plain.CantAnswerNow;
        return new Ready(words, 0, "answer", ClipAsync(host, words));
    }
}
