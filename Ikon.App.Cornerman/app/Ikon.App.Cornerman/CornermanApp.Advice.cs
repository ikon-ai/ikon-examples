/// <summary>What takes more than a word: longer advice in the fight, and the talk in the corner. The AI picks from the allowed tactics and writes the answer. The rules do the rest.</summary>
public partial class CornermanApp
{
    private const LLMModel Mind = LLMModel.Claude55Haiku;
    private const int LongestAdvice = 400;
    private const int MostAdvicePerBout = 14;
    private const int FewestWords = 4;

    // How long a tactic that was shouted in the fight stays in effect
    private const double AdviceSeconds = 18;

    private static readonly TimeSpan LongestThought = TimeSpan.FromSeconds(5);

    public enum Feeling { None, Praise, Calm, Insult }

    public sealed class Reaction
    {
        [Description("At most two of the allowed tactics")]
        public List<Tactic> Tactics { get; set; } = [];

        public Feeling Feeling { get; set; }

        public string Reply { get; set; } = "";
    }

    public sealed class CornerTalk
    {
        [Description("What the two agree on for the next round, at most two of the allowed tactics")]
        public List<Tactic> Tactics { get; set; } = [];

        public Feeling Feeling { get; set; }

        public string Reply { get; set; } = "";

        [Description("Usually empty")]
        public string Note { get; set; } = "";
    }

    public sealed class Line
    {
        public string Say { get; set; } = "";
    }

    /// <summary>A coach has finished a sentence.</summary>
    private void Consider(Hall hall, int who, string said)
    {
        said = (said.Length > LongestAdvice ? said[..LongestAdvice] : said).Replace('«', '"').Replace('»', '"');
        var corner = hall.Corners[who];

        switch (hall.With(b => (Phase?)b.Phase))
        {
            case Phase.Fight when IsLong(said, corner.Language) && corner.IsThinking:
            case Phase.Corner when corner.IsThinking:
                corner.Waiting = said;
                break;

            case Phase.Fight when IsLong(said, corner.Language) && corner.Advice < MostAdvicePerBout:
                corner.Advice++;
                AdviseAsync(hall, corner, said).ObserveInBackground();
                break;

            case Phase.Corner:
                TalkAsync(hall, corner, said).ObserveInBackground();
                break;
        }
    }

    /// <summary>The AI has finished thinking, and now considers what the coach said meanwhile.</summary>
    private void Rested(Hall hall, Corner corner, int bout)
    {
        // Somebody else may sit here by now
        if (hall.Number != bout)
        {
            return;
        }

        corner.IsThinking = false;

        if (corner.Waiting is { } said)
        {
            corner.Waiting = null;
            Consider(hall, corner.Who, said);
        }
    }

    /// <summary>The words alone have found every short command, so the AI is only asked about more than that.</summary>
    private static bool IsLong(string said, Language language) => language.IsJoined ? said.Length >= FewestWords * 2 : said.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= FewestWords;

    private async Task AdviseAsync(Hall hall, Corner corner, string said)
    {
        corner.IsThinking = true;
        var (bout, who) = (hall.Number, corner.Who);

        try
        {
            var asked = Stopwatch.StartNew();
            var reaction = await ThinkAsync<Reaction>(corner, Script.Advice, $"{FactsOf(hall, who)}\n\nYour coach shouts: «{said}»");

            if (reaction == null || hall.Number != bout || !hall.With(b => b.Phase == Phase.Fight))
            {
                return;
            }

            corner.HeardAt = DateTimeOffset.UtcNow;
            var tactics = reaction.Tactics.Distinct().Take(Tactics.Most).ToList();
            hall.With(b =>
            {
                foreach (var tactic in tactics)
                {
                    b.MindOf(who).Adopt(tactic, b.Time + AdviceSeconds);
                }

                return true;
            });
            Log.Instance.Debug($"Advice in {Place} became {string.Join(", ", tactics)} ({reaction.Feeling}) after {asked.ElapsedMilliseconds} ms");

            // The lexicon may have found a feeling in the same words already. Then the AI's feeling isn't applied on top of it
            var known = LexiconOf(corner.Language).Find(said);

            if (reaction.Feeling != Feeling.None && !known.Any(c => Moves.Asked(c) == null && c != Command.Now))
            {
                Order(hall, who, Enum.Parse<Command>(reaction.Feeling.ToString()), 0);
            }

            if (reaction.Reply.Trim() is { Length: > 0 and <= 90 } reply && await MayBeShownAsync(hall, reply))
            {
                FighterSays(hall, who, reply);
            }
        }
        finally
        {
            Rested(hall, corner, bout);
        }
    }

    /// <summary>The break has begun: the fighters say how it went, and the computer coach decides something too.</summary>
    private void OpenCorners(Hall hall)
    {
        foreach (var corner in hall.Corners)
        {
            if (corner.Rival is { } rival)
            {
                hall.Agree(corner.Who, [hall.With(b => rival.Advise(b, corner.Who))]);
            }
            else if (corner.IsPerson)
            {
                BeginTalkAsync(hall, corner).ObserveInBackground();
            }
        }
    }

    private async Task BeginTalkAsync(Hall hall, Corner corner)
    {
        var bout = hall.Number;
        var line = await ThinkAsync<CornerTalk>(corner, Script.Corner, $"{FactsOf(hall, corner.Who)}\n\nYour coach has not said anything yet. Say how the round was for you, with one thing from the facts, and ask what to do about it.");

        if (hall.Number != bout || !hall.With(b => b.Phase == Phase.Corner) || hall.TalkOf(corner.Who).Count > 0)
        {
            return;
        }

        var lines = PackOf(corner.Language).Fighter.GetValueOrDefault("corner") ?? English.Fighter["corner"];
        SayInCorner(hall, corner, line?.Reply is { Length: > 0 } words ? words : lines[0], isReady: line?.Reply is not { Length: > 0 });
    }

    private async Task TalkAsync(Hall hall, Corner corner, string said)
    {
        var (bout, who) = (hall.Number, corner.Who);
        var before = string.Join("\n", hall.TalkOf(who).TakeLast(8).Select(t => t.IsCoach ? $"Coach: «{t.Words}»" : $"You: {t.Words}"));
        corner.IsThinking = true;
        hall.Say(who, isCoach: true, said);
        hall.With(b =>
        {
            b.Extend(7);
            return true;
        });

        // Agreed at once, because the bell may ring before the AI has answered, or it may not answer at all
        if (LexiconOf(corner.Language).Find(said).Select(Tactics.For).OfType<Tactic>().ToList() is { Count: > 0 } heard)
        {
            hall.Agree(who, [.. corner.Agreed.Except(heard).Concat(heard).TakeLast(Tactics.Most)]);
        }

        Show(hall);

        try
        {
            var talk = await ThinkAsync<CornerTalk>(corner, Script.Corner, $"{FactsOf(hall, who)}\n\nSaid so far:\n{before}\n\nYour coach says now: «{said}»");

            // The bell may have rung meanwhile. What the two agree on still holds for the round that has begun
            if (hall.Number != bout || hall.With(b => b.Phase == Phase.Over))
            {
                return;
            }

            if (talk?.Tactics.Count > 0)
            {
                hall.Agree(who, talk.Tactics);
            }

            if (talk != null)
            {
                hall.With(b =>
                {
                    b.MindOf(who).Feel(b.Fighters[who], talk.Feeling == Feeling.Insult ? -1 : talk.Feeling == Feeling.None ? 0 : 1);
                    return true;
                });
                corner.Notes.Add(talk.Note);
                corner.Fighter = corner.Fighter with { Career = Careers.Remember(corner.Fighter.Career, talk.Note) };
            }

            var ready = PackOf(corner.Language).Fighter.GetValueOrDefault("agreed") ?? English.Fighter["agreed"];
            SayInCorner(hall, corner, talk?.Reply is { Length: > 0 } reply ? reply : ready[Random.Shared.Next(ready.Count)], isReady: talk?.Reply is not { Length: > 0 });
        }
        finally
        {
            Rested(hall, corner, bout);
            Show(hall);
        }
    }

    /// <summary>A plan chosen with a button.</summary>
    private void Suggest(Hall hall, int who, Tactic tactic)
    {
        var corner = hall.Corners[who];
        hall.Agree(who, [.. corner.Agreed.Where(t => t != tactic).TakeLast(Tactics.Most - 1), tactic]);
        var ready = PackOf(corner.Language).Fighter.GetValueOrDefault("agreed") ?? English.Fighter["agreed"];
        SayInCorner(hall, corner, ready[Random.Shared.Next(ready.Count)], isReady: true);
    }

    private void SayInCorner(Hall hall, Corner corner, string words, bool isReady)
    {
        words = words.Length > 200 ? words[..200] : words;
        hall.Say(corner.Who, isCoach: false, words);
        FighterSays(hall, corner.Who, words, isUrgent: true, isPrivate: true, isReady);
        Show(hall);
    }

    /// <summary>A fighter who has met the coach before says so on the way into the ring.</summary>
    private async Task GreetAsync(Hall hall, Corner corner)
    {
        var bout = hall.Number;
        var line = await ThinkAsync<Line>(corner, Script.Greeting, $"{FactsOf(hall, corner.Who)}\n\nYour first words to your coach:");

        if (line?.Say is { Length: > 0 and <= 120 } words && hall.Number == bout && hall.With(b => b.Phase == Phase.Entrance || (b.Phase == Phase.Fight && b.Round == 1 && b.Left > Bout.RoundSeconds - 4)) && await MayBeShownAsync(hall, words))
        {
            FighterSays(hall, corner.Who, words, isUrgent: true);
        }
    }

    private string FactsOf(Hall hall, int who)
    {
        var (corner, other) = (hall.Corners[who], hall.Corners[1 - who]);
        var facts = hall.With(b => Facts.Of(b, who, corner.Fighter.Career, other.Fighter.Name)) ?? "";
        return $"""
            You are {corner.Fighter.Name}, {corner.Fighter.Creature.Manner}.
            Your coach speaks {corner.Language.English}.{(corner.Coach.Length > 0 ? $" Your coach is called {corner.Coach}." : "")}
            The allowed tactics: {string.Join("; ", Enum.GetValues<Tactic>().Select(t => $"{t} ({Tactics.Words(t)})"))}.
            Facts:
            {facts}
            """;
    }

    /// <returns>What the AI makes of it, or null when it fails, takes too long or has thought enough for today. The bout goes on without it.</returns>
    private async Task<T?> ThinkAsync<T>(Corner corner, string guide, string about) where T : class
    {
        if (await WhyNotAsync(corner.UserId, Costly.Thought) != null)
        {
            return null;
        }

        try
        {
            async Task<T> Think() => await Emerge.Run<T>(Mind, pass =>
            {
                pass.SystemPrompt = guide;
                pass.Command = about;
                pass.ReasoningEffort = ReasoningEffort.None;
                pass.MaxWallTime = LongestThought;
            });

            // The model's own limit does not count the time it takes to connect
            return await Think().WaitAsync(LongestThought);
        }
        catch (Exception e)
        {
            // Every caller has ready words for this
            Log.Instance.Warning($"No {typeof(T).Name} in {Place}: {e.Message}");
            return null;
        }
    }

    /// <summary>What others will read is checked first. When nobody else is at the ring, only the coach reads it, and it isn't checked.</summary>
    private async Task<bool> MayBeShownAsync(Hall hall, string words) => ClientIds(hall).Length <= 1 || await IsFriendlyAsync(words);

    /// <returns>False also when it could not be checked. What nobody could check is not shown.</returns>
    private async Task<bool> IsFriendlyAsync(string words, bool isName = false) => await JudgeAsync(words, isName) == true;

    /// <returns>Whether everybody may see the words, or null when that could not be checked.</returns>
    private async Task<bool?> JudgeAsync(string words, bool isName = false)
    {
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([new ClassificationInput { Text = words }]).WaitAsync(LongestThought);
                return Friendly.MayShow(result.Details.Select(d => (d.OriginalCategory, (double)d.Score)), isName);
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to check words in {Place} failed: {e.Message}");
            }
        }

        return null;
    }
}
