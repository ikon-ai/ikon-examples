/// <summary>Makes a song out of what people wrote on a card.</summary>
public static class Songwriter
{
    public const LLMModel Writer = LLMModel.Gpt62Sol;

    /// <summary>Helps when the writer is slow or fails.</summary>
    private const LLMModel SecondWriter = LLMModel.Claude55Sonnet;

    /// <summary>Another company's than the writers', so that they don't share their blind spots.</summary>
    private const LLMModel Judge = LLMModel.Gemini38Flash;
    private const int Rounds = 4;
    private static readonly TimeSpan SlowWriting = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LongestWriting = TimeSpan.FromSeconds(80);
    private static readonly TimeSpan LongestSinging = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan LongestListening = TimeSpan.FromSeconds(60);

    public sealed class DraftLine
    {
        public string Text { get; set; } = "";

        [Ikon.Common.Description("The numbers of the people whose words the line comes from, such as P3")]
        public List<string> From { get; set; } = [];

        [Ikon.Common.Description("The words of one of them that the line is about, copied letter for letter")]
        public string Quote { get; set; } = "";
    }

    public sealed class DraftCouplet
    {
        public DraftLine First { get; set; } = new();
        public DraftLine Second { get; set; } = new();
    }

    public sealed class Draft
    {
        public List<DraftCouplet> Couplets { get; set; } = [];
        public string ChorusFirst { get; set; } = "";
        public string ChorusSecond { get; set; } = "";
    }

    public sealed class Ruling
    {
        [Ikon.Common.Description("The number of the pair")]
        public int Number { get; set; }
        public bool OnlySaysWhatTheyWrote { get; set; }
        public bool RhymesWhenSung { get; set; }
        public bool IsKindAndMakesSense { get; set; }

        [Ikon.Common.Description("When one of them is false: what is wrong, in a few words")]
        public string Wrong { get; set; } = "";
    }

    public sealed class Rulings
    {
        public List<Ruling> Pairs { get; set; } = [];
    }

    /// <summary>How it went, for whoever measures it.</summary>
    /// <param name="Refused">Why lines were refused, in the order it happened.</param>
    public sealed record Report(Lyrics Lyrics, int Rounds, IReadOnlyList<string> Refused);

    /// <summary>Writes the words. A line that doesn't come from somebody's words is written again, and left out when it stays wrong.</summary>
    /// <exception cref="UserException">No words could be written.</exception>
    public static async Task<Report> WriteAsync(Front front, IReadOnlyList<Source> sources, LLMModel writer = Writer)
    {
        // Short numbers are copied without mistakes, and say nothing about a person
        var byNumber = sources.Select((s, i) => (Number: $"P{i + 1}", Source: s)).ToDictionary(x => x.Number, x => x.Source with { Id = x.Number });
        var ids = sources.Select((s, i) => (Number: $"P{i + 1}", s.Id)).ToDictionary(x => x.Number, x => x.Id);
        var most = Math.Min(LyricRules.MostCouplets, sources.Count <= 2 ? 3 : sources.Count);
        var task = Script.SongTask(front, byNumber.Values, most);
        var good = new List<(Verse First, Verse Second)>();
        (string First, string Second)? chorus = null;
        var refused = new List<string>();
        IReadOnlyList<string> wrong = [];
        var isUnanswered = true;
        var round = 0;

        while (round < Rounds && (good.Count < most || chorus == null) && (isUnanswered || wrong.Count > 0))
        {
            round++;
            Draft draft;

            try
            {
                draft = await AskAsync(writer, Script.Songwriter, round == 1 ? task : $"{task}\n\n{Script.SongAgain(good, chorus, wrong, most - good.Count)}");
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Round {round} of the words of a song failed: {e.Message}");
                isUnanswered = true;
                continue;
            }

            isUnanswered = false;

            var pairs = draft.Couplets.Take(most - good.Count).Select(c => (First: Of(c.First), Second: Of(c.Second))).ToList();
            var ear = Ear.For(front.Language, [.. pairs.SelectMany(p => new[] { p.First.Text, p.Second.Text }), draft.ChorusFirst, draft.ChorusSecond]);
            wrong = [];
            var said = new List<string>();
            var maybe = new List<(Verse First, Verse Second)>();

            foreach (var pair in pairs)
            {
                if (good.Concat(maybe).Any(g => g.First.Text == pair.First.Text || g.Second.Text == pair.Second.Text))
                {
                    said.Add($"«{pair.First.Text}» is in the song already");
                }
                else if (LyricRules.WhyNot(pair.First, pair.Second, byNumber, ear) is { } why)
                {
                    said.Add(why);
                }
                else
                {
                    maybe.Add(pair);
                }
            }

            var refrain = (First: CardRules.Clean(draft.ChorusFirst, LyricRules.LongestLine), Second: CardRules.Clean(draft.ChorusSecond, LyricRules.LongestLine));
            var asksChorus = chorus == null;

            if (asksChorus && LyricRules.WhyNotChorus(refrain.First, refrain.Second, front.Name, ear) is { } off)
            {
                said.Add($"The chorus: {off}");
                asksChorus = false;
            }

            var moderating = maybe.Select((p, i) => IsFitAsync(i + 1, p.First.Text, p.Second.Text)).ToList();

            if (asksChorus)
            {
                moderating.Add(IsFitAsync(Verdict.Chorus, refrain.First, refrain.Second));
            }

            var rulings = await JudgeAsync(front, byNumber, maybe, asksChorus ? refrain : null);
            var judged = rulings.GroupBy(r => r.Number).ToDictionary(g => g.Key, g => WhyWrong(g.First()));
            var fit = (await Task.WhenAll(moderating)).Where(f => f.IsFit != null).ToDictionary(f => f.Number, f => f.IsFit!.Value);

            for (var i = 0; i < maybe.Count; i++)
            {
                if (Verdict.WhyNot(i + 1, fit, judged) is { } why)
                {
                    said.Add($"«{maybe[i].First.Text} / {maybe[i].Second.Text}»: {why}");
                }
                else
                {
                    good.Add(maybe[i]);
                }
            }

            if (asksChorus)
            {
                if (Verdict.WhyNot(Verdict.Chorus, fit, judged) is { } why)
                {
                    said.Add($"The chorus «{refrain.First} / {refrain.Second}»: {why}");
                }
                else
                {
                    chorus = refrain;
                }
            }

            wrong = said;
            refused.AddRange(said);
        }

        if (good.Count == 0 || chorus == null)
        {
            Log.Instance.Error($"No words for a song were found in {round} rounds, and {refused.Count} pairs were refused");
            throw new UserException("The words didn't turn into a song. Try again.");
        }

        var couplets = good.Select(c => (Real(c.First), Real(c.Second))).ToList();
        return new Report(new Lyrics(front.Language, couplets, chorus.Value), round, refused);

        static Verse Of(DraftLine line) => new(CardRules.Clean(line.Text, LyricRules.LongestLine + 20), line.From.Distinct().Take(4).ToList(), line.Quote);
        Verse Real(Verse line) => line with { From = [.. line.From.Select(p => ids[p])] };
    }

    /// <returns>No answer when nobody could look. Then only these two lines are left out, and not the whole song.</returns>
    private static async Task<(int Number, bool? IsFit)> IsFitAsync(int number, string first, string second)
    {
        try
        {
            return (number, await Guard.ModerateAsync(new ClassificationInput { Text = $"{first}\n{second}" }));
        }
        catch (Guard.NotCheckedException)
        {
            // The guard has logged why
            return (number, null);
        }
    }

    private static string? WhyWrong(Ruling ruling) =>
        ruling is { OnlySaysWhatTheyWrote: true, RhymesWhenSung: true, IsKindAndMakesSense: true } ? null
        : ruling.Wrong.Length > 0 ? ruling.Wrong
        : !ruling.OnlySaysWhatTheyWrote ? "It says something they didn't write" : !ruling.RhymesWhenSung ? "It doesn't rhyme" : "It makes no sense or isn't kind";

    /// <summary>Asks the writer, and the second writer too when the first one is slow or fails. The first answer counts.</summary>
    private static async Task<Draft> AskAsync(LLMModel writer, string system, string command)
    {
        var asked = new List<Task<Draft>> { DraftAsync(writer, system, command) };
        await Task.WhenAny(asked[0], Task.Delay(SlowWriting));

        if (!asked[0].IsCompletedSuccessfully)
        {
            asked.Add(DraftAsync(writer == Writer ? SecondWriter : Writer, system, command));
        }

        while (true)
        {
            var first = await Task.WhenAny(asked);

            if (first.IsCompletedSuccessfully || asked.Count == 1)
            {
                asked.Remove(first);
                asked.ForEach(late => late.ObserveInBackground());
                return await first;
            }

            asked.Remove(first);
            Log.Instance.Warning($"A writer of a song failed: {first.Exception?.GetBaseException().Message}");
        }
    }

    private static async Task<Draft> DraftAsync(LLMModel writer, string system, string command)
    {
        var clock = Stopwatch.StartNew();
        var draft = await Emerge.Run<Draft>(writer, pass =>
        {
            pass.SystemPrompt = system;
            pass.Command = command;
            pass.ReasoningEffort = ReasoningEffort.Low;
        }).AsTask().WaitAsync(LongestWriting);
        Log.Instance.Debug($"{writer} wrote {draft.Couplets.Count} pairs of lines in {clock.Elapsed.TotalSeconds:0.0} s");
        return draft;
    }

    /// <returns>Nothing when the judge didn't answer. What isn't judged isn't sung.</returns>
    private static async Task<IReadOnlyList<Ruling>> JudgeAsync(Front front, IReadOnlyDictionary<string, Source> sources, IReadOnlyList<(Verse First, Verse Second)> pairs, (string First, string Second)? chorus)
    {
        if (pairs.Count == 0 && chorus == null)
        {
            return [];
        }

        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                return (await Emerge.Run<Rulings>(Judge, pass =>
                {
                    pass.SystemPrompt = Script.SongJudge;
                    pass.Command = Script.ToJudge(front, sources, pairs, chorus);
                    pass.ReasoningEffort = ReasoningEffort.Low;
                }).AsTask().WaitAsync(LongestWriting)).Pairs;
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"The words of a song were not judged on attempt {attempt}: {e.Message}");
            }
        }

        return [];
    }

    /// <summary>Has the words sung, and listens to when each of them is heard.</summary>
    /// <returns>The sound as an MP3, its length, its lines with their times, and how many of the words were heard, from 0 to 1.</returns>
    /// <exception cref="UserException">Nobody could sing it.</exception>
    public static async Task<(byte[] Mp3, double Seconds, IReadOnlyList<SungLine> Lines, double Heard)> SingAsync(Lyrics lyrics, Style style, Action listening)
    {
        var lines = lyrics.InOrder();
        var prompt = Script.ToSing(lyrics, style);

        // The song is made again when the singer leaves out words, and another company's singer comes last
        foreach (var singer in new[] { MusicGeneratorModel.ElevenLabsMusicV25, MusicGeneratorModel.ElevenLabsMusicV25, MusicGeneratorModel.Lyria35 })
        {
            try
            {
                using var generator = new MusicGenerator(singer);
                var sound = await generator.GenerateMusicFileAsync(new MusicGeneratorConfig { Prompt = prompt, DurationSeconds = SecondsFor(lines.Count) }).WaitAsync(LongestSinging);
                var mp3 = await sound.GetDataAsync();
                listening();
                using var listener = new SpeechRecognizer(SpeechRecognizerModel.ElevenScribe3);
                var heard = await listener.RecognizeBatchSpeechAsync(new RecognizeSpeechConfig { Data = mp3, MimeType = sound.MimeType, Timestamps = SpeechTimestamps.Word }).WaitAsync(LongestListening);
                var (sung, share) = Timing.Align(lines, [.. heard.Words.Select(w => new SungWord(w.Text, w.Start.TotalSeconds, w.End.TotalSeconds))]);

                if (share >= Timing.Enough)
                {
                    return (mp3, Math.Max(sound.DurationSeconds, sung[^1].Words[^1].End + 1), sung, share);
                }

                Log.Instance.Warning($"{singer} sang only {share:P0} of the words");
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"{singer} did not sing: {e.Message}");
            }
        }

        throw new UserException("The song could not be sung. Try again.");
    }

    /// <summary>A short intro, a line in a little over four seconds, and an ending. The model makes at most two minutes.</summary>
    private static int SecondsFor(int lines) => Math.Clamp((int)Math.Round(11 + (lines * 4.2)), 20, 120);
}
