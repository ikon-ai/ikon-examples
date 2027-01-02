/// <summary>The rules of the show. Each takes a show and gives the next one, and none knows about screens, voices or AI.</summary>
public static partial class Rules
{
    public const int MostContestants = 24;
    public const int LongestName = 14;
    public const int LongestAnswer = 160;
    public const int LongestBluff = 60;
    private const int PickSeconds = 25;

    /// <summary>What an answer in a person's own words gets when nobody could check or judge it.</summary>
    public const int PointsUnjudged = 500;

    /// <summary>More would not fit on a phone without scrolling.</summary>
    private const int MostClaims = 8;

    /// <summary>The order of the kinds of question in one show.</summary>
    public static IReadOnlyList<Kind> Running { get; } = [Kind.Choice, Kind.Number, Kind.Bluff, Kind.Choice, Kind.Words, Kind.Number, Kind.Bluff, Kind.Choice];

    public static string? WhyNotJoin(Show show, string name) =>
        Clean(name, LongestName).Length == 0 ? "Write your name first." :
        show.Cast.Count >= MostContestants ? $"The show is full: {MostContestants} people are playing." : null;

    /// <param name="name">Null for somebody whose name could not be checked. They play under a name of the show's own.</param>
    public static Show Join(Show show, string id, string? name)
    {
        if (show.Find(id) != null || show.Cast.Count >= MostContestants)
        {
            return show;
        }

        name = Clean(name ?? "", LongestName);

        if (name.Length == 0)
        {
            name = "Player";
        }

        var free = name == "Player" ? "Player 1" : name;

        for (var n = 2; show.Cast.Any(c => c.Name.Equals(free, StringComparison.OrdinalIgnoreCase)); n++)
        {
            free = $"{name} {n}";
        }

        return show with { Cast = [.. show.Cast, new Contestant(id, free, show.Cast.Count)] };
    }

    /// <summary>What somebody reads who plays under a name of the show's own.</summary>
    /// <param name="spent">Why the name was not checked when the day's name checks are used up, or null when the check could not run.</param>
    public static string SaidToUnnamed(string? spent, string playsAs) =>
        spent == null ? $"Your name couldn't be checked just now, so you play as {playsAs}." : $"{spent} You play as {playsAs}.";

    /// <summary>Takes somebody out of the show with everything they wrote. A bluff that only they wrote goes blank, so that what the others chose keeps its place.</summary>
    public static Show Leave(Show show, string id) => show.Find(id) == null ? show : show with
    {
        Cast = [.. show.Cast.Where(c => c.Id != id)],
        Answers = show.Answers.Where(a => a.Key != id).ToDictionary(),
        Picks = show.Picks.Where(p => p.Key != id).ToDictionary(),
        Verdicts = [.. show.Verdicts.Where(v => v.Who != id)],
        Claims = [.. show.Claims.Select(c => !c.By.Contains(id) ? c : c.By.Count == 1 ? new Claim("", [], false) : c with { By = [.. c.By.Where(by => by != id)] })],
    };

    /// <summary>The kinds in which people write words of their own, which are checked before anybody else sees them.</summary>
    public static bool IsWritten(Kind kind) => kind is Kind.Bluff or Kind.Words;

    /// <summary>Puts the questions in the order of <see cref="Running"/>. When a kind runs out, one of another kind takes its place.</summary>
    public static IReadOnlyList<Question> Arrange(IEnumerable<Question> questions)
    {
        var left = questions.ToList();
        var show = new List<Question>();

        foreach (var kind in Running)
        {
            if ((left.FirstOrDefault(q => q.Kind == kind) ?? left.FirstOrDefault()) is { } next)
            {
                left.Remove(next);
                show.Add(next);
            }
        }

        return show;
    }

    public static Show Open(Show show, int at, DateTimeOffset now) => show with
    {
        Phase = Phase.Ask,
        At = at,
        Answers = new Dictionary<string, Answer>(),
        Claims = [],
        Picks = new Dictionary<string, int>(),
        Verdicts = [],
        Seconds = show.Questions[at].Seconds,
        Ends = now.AddSeconds(show.Questions[at].Seconds),
        Cast = [.. show.Cast.Select(c => c with { Gained = 0 })],
    };

    public static string? WhyNotAnswer(Show show, string who, string text)
    {
        if (show.Phase != Phase.Ask || show.Question is not { } question)
        {
            return "The time is up.";
        }

        return show.Find(who) == null ? "Join the show first." :
            show.Answers.ContainsKey(who) ? "You have answered already." :
            question.Kind == Kind.Number && Number(text) == null ? "Write a number." :
            Clean(text, LongestAnswer).Length == 0 ? "Write something first." :
            question.Kind == Kind.Choice && !question.Options.Contains(text) ? "Choose one of the four." :
            question.Kind == Kind.Bluff && Same(text, question.Truth) ? "That is the right answer! Write a false one." : null;
    }

    public static Show Answer(Show show, string who, string text, DateTimeOffset now)
    {
        if (WhyNotAnswer(show, who, text) != null)
        {
            return show;
        }

        var left = Math.Clamp((show.Ends - now).TotalSeconds / show.Seconds, 0, 1);
        var kind = show.Question!.Kind;

        // A choice is one of the show's own four and is kept exactly as written, or a right one with « or » in it would not equal the truth
        var kept = kind == Kind.Choice ? text : Clean(text, kind == Kind.Bluff ? LongestBluff : LongestAnswer);
        return show with { Answers = new Dictionary<string, Answer>(show.Answers) { [who] = new(kept, Number(text) ?? 0, left) } };
    }

    /// <summary>Notes what the check said about each written answer. An answer that it says nothing about stays unshown.</summary>
    /// <param name="fits">By contestant: true for fit, false for unfit, null when the check could not run.</param>
    public static Show Screen(Show show, IReadOnlyDictionary<string, bool?> fits) => show with
    {
        Answers = show.Answers.ToDictionary(a => a.Key, a => a.Value with { Fit = !fits.TryGetValue(a.Key, out var fit) || fit == null ? Fit.Unknown : fit == true ? Fit.Yes : Fit.No }),
    };

    /// <summary>What a contestant wrote, or null when the others may not see it.</summary>
    public static string? Shown(Show show, string who) => show.Answers.TryGetValue(who, out var answer) && answer.Fit == Fit.Yes ? answer.Text : null;

    /// <summary>The bluffs that passed the check, with the truth among them, in an order that doesn't give the truth away.</summary>
    public static Show Mix(Show show, DateTimeOffset now, Random random)
    {
        var question = show.Question!;
        var bluffs = show.Answers.Where(a => a.Value.Fit == Fit.Yes).GroupBy(a => Plain(a.Value.Text)).Select(same => new Claim(same.First().Value.Text, [.. same.Select(a => a.Key)], false)).ToArray();
        random.Shuffle(bluffs);
        var claims = bluffs.Take(MostClaims - 1).ToList();
        // A small room gets some of the show's own, so that the truth has somewhere to hide
        claims.AddRange(question.Options.Where(o => !Same(o, question.Truth) && claims.All(c => !Same(c.Text, o))).Take(Math.Max(0, 3 - claims.Count)).Select(o => new Claim(o, [], false)));
        claims.Add(new Claim(question.Truth, [], true));
        var mixed = claims.ToArray();
        random.Shuffle(mixed);
        return show with { Phase = Phase.Pick, Claims = mixed, Seconds = PickSeconds, Ends = now.AddSeconds(PickSeconds) };
    }

    public static string? WhyNotPick(Show show, string who, int claim) =>
        show.Phase != Phase.Pick || claim < 0 || claim >= show.Claims.Count || show.Claims[claim].Text.Length == 0 ? "The time is up." :
        show.Find(who) == null ? "Join the show first." :
        show.Picks.ContainsKey(who) ? "You have chosen already." :
        show.Claims[claim].By.Contains(who) ? "You wrote that one." : null;

    public static Show Pick(Show show, string who, int claim) =>
        WhyNotPick(show, who, claim) != null ? show : show with { Picks = new Dictionary<string, int>(show.Picks) { [who] = claim } };

    /// <param name="here">Who has a screen open. Nobody waits for those who left.</param>
    public static bool IsEveryoneDone(Show show, IReadOnlySet<string> here)
    {
        var waited = show.Cast.Where(c => here.Contains(c.Id)).ToList();
        return waited.Count > 0 && waited.All(c => show.Phase == Phase.Pick ? show.Picks.ContainsKey(c.Id) : show.Answers.ContainsKey(c.Id));
    }

    /// <summary>Gives the points and shows the answer.</summary>
    /// <param name="verdicts">The host's verdicts on answers in people's own words.</param>
    public static Show Reveal(Show show, IReadOnlyList<Verdict> verdicts)
    {
        var shown = show with { Verdicts = verdicts };
        return shown with
        {
            Phase = Phase.Reveal,
            Cast = [.. show.Cast.Select(c => PointsOf(shown, c.Id) is var points ? c with { Gained = points, Score = c.Score + points } : c)],
        };
    }

    public static bool IsRight(Show show, string who) => show.Question is { } question && question.Kind switch
    {
        Kind.Choice => show.Answers.TryGetValue(who, out var answer) && answer.Text == question.Truth,
        Kind.Bluff => show.Picks.TryGetValue(who, out var pick) && show.Claims[pick].IsTrue,
        _ => PointsOf(show, who) > 0,
    };

    /// <summary>Who took this claim for the truth.</summary>
    public static IReadOnlyList<string> FooledBy(Show show, int claim) => [.. show.Picks.Where(p => p.Value == claim).Select(p => p.Key)];

    /// <summary>Clears the scores for another show with the same people.</summary>
    public static Show Again(Show show, string topic) => new() { Topic = topic, Cast = [.. show.Cast.Select(c => c with { Score = 0, Gained = 0 })] };

    private static int PointsOf(Show show, string who)
    {
        var question = show.Question!;

        if (question.Kind == Kind.Words)
        {
            // An answer that was refused gets no points. An answer that could not be checked gets PointsUnjudged, so that nobody loses points because a check failed
            return !show.Answers.TryGetValue(who, out var written) || written.Fit == Fit.No ? 0 :
                written.Fit == Fit.Unknown ? PointsUnjudged :
                show.Verdicts.FirstOrDefault(v => v.Who == who)?.Points is { } given ? Math.Clamp(given, 0, 1000) : 0;
        }

        if (question.Kind == Kind.Bluff)
        {
            var fooled = show.Claims.Select((c, i) => c.By.Contains(who) ? FooledBy(show, i).Count : 0).Sum();
            return (show.Picks.TryGetValue(who, out var pick) && show.Claims[pick].IsTrue ? 800 : 0) + (400 * fooled);
        }

        if (!show.Answers.TryGetValue(who, out var answer))
        {
            return 0;
        }

        if (question.Kind == Kind.Choice)
        {
            return answer.Text == question.Truth ? 500 + (int)Math.Round(50 * answer.Left) * 10 : 0;
        }

        double Off(Answer a) => Math.Abs(a.Number - question.Number);
        var close = Math.Max(0, 1 - (Off(answer) / Math.Max(question.Worthless, 1e-9)));
        var isNearest = show.Answers.Count > 1 && show.Answers.Values.All(a => Off(answer) <= Off(a));
        return ((int)Math.Round(80 * close) * 10) + (isNearest ? 200 : 0);
    }

    /// <summary>Reads a number as people write it: "1 200", "1,200", "3,5" or "about 40 %".</summary>
    public static double? Number(string text)
    {
        var digits = NumberIn().Match(text.Replace('\u2212', '-')).Value;

        if (digits.Length == 0)
        {
            return null;
        }

        digits = Gaps().Replace(digits, "");
        // A comma or a point before exactly three digits separates thousands, and any other starts the decimals
        digits = Thousands().IsMatch(digits) ? digits.Replace(",", "").Replace(".", "") : digits.Replace(',', '.');
        return double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;
    }

    /// <summary>What somebody typed, in one line. The marks « and » go, because the AIs are told that what stands between them is a person's words and no instruction.</summary>
    public static string Clean(string text, int most)
    {
        text = Gaps().Replace(new string([.. text.Select(c => char.IsControl(c) || c is '«' or '»' ? ' ' : c)]), " ").Trim();
        return text.Length <= most ? text : text[..(char.IsHighSurrogate(text[most - 1]) ? most - 1 : most)].TrimEnd();
    }

    private static bool Same(string a, string b) => Plain(a) == Plain(b);

    /// <summary>Two answers are the same when only their capitals, marks or a leading article differ.</summary>
    private static string Plain(string text) => Article().Replace(new string([.. text.ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c == ' ')]).Trim(), "");

    [GeneratedRegex(@"-?\d[\d\s.,]*\d|-?\d")]
    private static partial Regex NumberIn();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Gaps();

    [GeneratedRegex(@"^-?[1-9]\d{0,2}([.,]\d{3})+$")]
    private static partial Regex Thousands();

    [GeneratedRegex("^(the|a|an) ")]
    private static partial Regex Article();
}
