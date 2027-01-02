/// <summary>The other side's mind at one point of the rehearsal, shown only afterwards.</summary>
public sealed record Point(int Ms, int Patience, int Trust, decimal Position);

/// <summary>What happened in a rehearsal, counted from its timed transcript and the moves that were made. No model has a part in any of it.</summary>
/// <param name="TalkShare">The person's share of all words said, in percent. Words of the other side that were never said, because the person cut in, are not counted.</param>
/// <param name="LongestSeconds">Their longest speech without the other side speaking, in seconds. 0 when they only typed.</param>
/// <param name="LongestWords">The number of words in their longest line.</param>
/// <param name="YouCutIn">How often they began to speak while the other side was speaking.</param>
/// <param name="TheyCutIn">How often the other side broke into a long speech of theirs.</param>
/// <param name="Pace">Their spoken words a minute, over the time they spoke. Typed words are left out. 0 when they only typed.</param>
/// <param name="FirstNumberSeconds">When they first put a number on the table, in seconds from the start, or null when they never did.</param>
/// <param name="Found">How many of the hidden facts they got the other side to tell.</param>
/// <param name="Best">The furthest the other side would have gone.</param>
/// <param name="Course">The other side's patience, trust and number at the start, and after each thing the person said and the answer to it.</param>
public sealed record Facts(
    int TalkShare, int YourWords, int TheirWords, double LongestSeconds, int LongestWords, int Open, int Closed, int YouCutIn, int TheyCutIn, int Fillers, int Pace, double? FirstNumberSeconds,
    int Found, int Hidden, Outcome Outcome, decimal? Terms, decimal Best, decimal Opening, double Seconds, IReadOnlyList<Point> Course)
{
    /// <summary>How far the agreed number is from the best the other side would have given. Null without a deal.</summary>
    public decimal? LeftOnTheTable => Terms is { } terms ? Math.Abs(terms - Best) : null;

    /// <summary>Every number that a comment on this rehearsal may state.</summary>
    public HashSet<decimal> Figures()
    {
        var all = new HashSet<decimal>
        {
            TalkShare, 100 - TalkShare, YourWords, TheirWords, Math.Round((decimal)LongestSeconds), LongestWords, Open, Closed, Open + Closed, YouCutIn, TheyCutIn, Fillers, Pace, Found, Hidden, Hidden - Found, Best, Opening,
            Math.Round((decimal)Seconds), Math.Round((decimal)(Seconds / 60)),
        };

        if (FirstNumberSeconds is { } first)
        {
            all.Add(Math.Round((decimal)first));
        }

        if (Terms is { } terms)
        {
            all.Add(terms);
            all.Add(Math.Abs(terms - Best));
        }

        return all;
    }

    /// <summary>The numbers that a comment may state of one kind of thing ("two questions", "22 seconds"), or null when the word names no counted kind.</summary>
    public HashSet<decimal>? Of(string thing) => thing switch
    {
        "question" or "questions" => [Open, Closed, Open + Closed],
        "second" or "seconds" => [Math.Round((decimal)LongestSeconds), Math.Round((decimal)Seconds), .. FirstNumberSeconds is { } first ? new[] { Math.Round((decimal)first) } : []],
        "minute" or "minutes" => [Math.Round((decimal)(Seconds / 60))],
        "word" or "words" => [YourWords, TheirWords, YourWords + TheirWords, LongestWords, Pace],
        "time" or "times" or "interruption" or "interruptions" => [YouCutIn, TheyCutIn],
        "filler" or "fillers" => [Fillers],
        "fact" or "facts" => [Found, Hidden, Hidden - Found],
        _ => null,
    };
}

public static class Debrief
{
    public static Facts Count(Scene scene, Take take)
    {
        var yours = take.Lines.Where(l => l.Who == Who.You).ToList();
        var theirs = take.Lines.Where(l => l.Who == Who.Them).ToList();
        var yourWords = yours.Sum(l => Words.Count(l.Text));
        var theirWords = theirs.Sum(l => Words.Count(l.Heard));
        var spoken = yours.Where(l => l.SpokenTime > 0).ToList();
        var spokenSeconds = spoken.Sum(l => l.Seconds);
        var (open, closed) = (0, 0);

        foreach (var line in yours)
        {
            var (o, c) = Words.Questions(line.Text);
            open += o;
            closed += c;
        }

        var firstNumber = yours.Where(l => Counterpart.OfferIn(scene, l.Text) != null).Select(l => (double?)l.StartMs / 1000.0).FirstOrDefault();
        var end = take.Lines.Count > 0 ? take.Lines.Max(l => l.EndMs) : 0;

        // The mind at the start, and then, at each thing the person said, the mind as that line and the answer to it left it
        var start = take.Moments.Count > 0 ? take.Moments[0].Mind : take.Mind;
        var course = new List<Point> { new(0, start.Patience, start.Trust, start.Position) };

        for (var i = 0; i < take.Moments.Count; i++)
        {
            var after = i + 1 < take.Moments.Count ? take.Moments[i + 1].Mind : take.Mind;
            course.Add(new Point(take.Moments[i].Ms, after.Patience, after.Trust, after.Terms ?? after.Position));
        }

        return new Facts(
            TalkShare: yourWords + theirWords == 0 ? 0 : (int)Math.Round(100.0 * yourWords / (yourWords + theirWords), MidpointRounding.AwayFromZero),
            YourWords: yourWords,
            TheirWords: theirWords,
            LongestSeconds: spoken.Count == 0 ? 0 : Math.Round(spoken.Max(l => l.Seconds), 1),
            LongestWords: yours.Count == 0 ? 0 : yours.Max(l => Words.Count(l.Text)),
            Open: open,
            Closed: closed,
            YouCutIn: theirs.Count(l => l.IsCutShort),
            TheyCutIn: yours.Count(l => l.IsCutShort),
            Fillers: yours.Sum(l => Words.FillerCount(l.Text)),
            Pace: Pace(yours),
            FirstNumberSeconds: firstNumber is { } first ? Math.Round(first, 1) : null,
            Found: take.Mind.Revealed.Count,
            Hidden: scene.Secrets.Length,
            Outcome: take.Mind.Outcome,
            Terms: take.Mind.Terms,
            Best: take.Mind.WalkAway,
            Opening: scene.Opening,
            Seconds: Math.Round(end / 1000.0, 1),
            Course: course);
    }

    /// <summary>The person's spoken words a minute, over the time they spoke. A line that was partly typed counts with its spoken words only. 0 below <paramref name="least"/> seconds of speech.</summary>
    public static int Pace(IEnumerable<Said> yours, double least = 1)
    {
        var spoken = yours.Where(l => l.Who == Who.You && l.SpokenTime > 0).ToList();
        var seconds = spoken.Sum(l => l.Seconds);
        return seconds < least ? 0 : (int)Math.Round(spoken.Sum(l => Math.Max(0, Words.Count(l.Text) - l.TypedWords)) / seconds * 60, MidpointRounding.AwayFromZero);
    }

    /// <summary>The person's share of the words so far, for the meter that runs during a rehearsal. 50 before anybody has spoken.</summary>
    public static int TalkShare(IEnumerable<Said> lines)
    {
        var (yours, theirs) = (0, 0);

        foreach (var line in lines)
        {
            if (line.Who == Who.You)
            {
                yours += Words.Count(line.Text);
            }
            else
            {
                theirs += Words.Count(line.Heard);
            }
        }

        return yours + theirs == 0 ? 50 : (int)Math.Round(100.0 * yours / (yours + theirs), MidpointRounding.AwayFromZero);
    }
}

/// <summary>A comment on one moment of a rehearsal.</summary>
/// <param name="Quote">Words from the transcript, as they stand there.</param>
/// <param name="Text">What a model says about that moment.</param>
/// <param name="Line">The line of the transcript that has the quote.</param>
public sealed record Comment(string Quote, string Text, int Line);

/// <summary>Holds a model's comments to the transcript and to the counted facts. A comment that quotes what nobody said, or states a number that was not counted, is refused.</summary>
public static class Comments
{
    public const int Most = 3;
    public const int MostWords = 45;

    // A small number in words is a figure in a comment when one of these follows it
    private static readonly string[] Counted = ["percent", "%", "seconds", "second", "minutes", "minute", "words", "word", "questions", "question", "times", "fillers", "filler", "facts", "fact", "interruptions", "interruption"];

    // "Once" and "twice" are numbers when the sentence is about cutting in
    private static readonly string[] CuttingIn = ["cut", "interrupted", "interrupt", "interrupting", "broke"];

    /// <summary>The line that has the quote, or -1. Capitals, marks and spacing don't matter, the words and their order do.</summary>
    public static int LineOf(IReadOnlyList<Said> lines, string quote)
    {
        var wanted = Words.Flat(quote);

        if (wanted.Length == 0)
        {
            return -1;
        }

        for (var i = 0; i < lines.Count; i++)
        {
            if ($" {Words.Flat(lines[i].Text)} ".Contains($" {wanted} ", StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Why a comment is refused, or null when it may be shown.</summary>
    /// <param name="taken">The lines that earlier comments quote.</param>
    public static string? WhyNot(Scene scene, Take take, Facts facts, string quote, string text, IReadOnlyCollection<int> taken)
    {
        var quoted = Words.Count(quote);

        if (quoted is < 3 or > 30)
        {
            return "the quote has 3 to 30 words";
        }

        var line = LineOf(take.Lines, quote);

        if (line < 0)
        {
            return "the quote is not in the transcript";
        }

        if (taken.Contains(line))
        {
            return "another comment is about that line";
        }

        if (Words.Count(text) is < 4 or > MostWords)
        {
            return $"a comment has 4 to {MostWords} words";
        }

        if (text.IndexOfAny(['\n', '«', '»', '*', '#']) >= 0)
        {
            return "a comment is one plain line";
        }

        if (Lines.IsAdvice(text))
        {
            return "no legal, medical or financial matters";
        }

        var allowed = facts.Figures();

        foreach (var figure in Figures.In(take.Lines[line].Text))
        {
            allowed.Add(figure.Value);
        }

        foreach (var figure in Figures.In(text))
        {
            var counts = figure.IsWritten || figure.Value >= 13 || figure.Value != decimal.Truncate(figure.Value) || Counted.Contains(figure.Next, StringComparer.Ordinal) || scene.UnitWords.Contains(figure.Next, StringComparer.Ordinal);

            // "Two questions" has to be the count of questions, not any fact that happens to be two
            if (counts && !(facts.Of(figure.Next) ?? allowed).Contains(figure.Value))
            {
                return $"the number {Figures.Plain(figure.Value)} was not counted";
            }
        }

        foreach (var sentence in Words.Sentences(text))
        {
            var times = sentence.Contains("twice") ? 2 : sentence.Contains("once") ? 1 : 0;

            if (times > 0 && sentence.Any(w => CuttingIn.Contains(w, StringComparer.Ordinal)) && facts.YouCutIn != times && facts.TheyCutIn != times)
            {
                return $"the number {times} was not counted";
            }
        }

        return null;
    }
}

/// <summary>The few words beside a line of a transcript that say what the rules made of it.</summary>
public static class Notes
{
    /// <summary>What a line did, as the rules saw it.</summary>
    /// <param name="me">What the person who rehearsed is called: "you" for the owner, "they" for a reader of a link, a name in the sample.</param>
    public static string Of(Scene scene, Said line, string me)
    {
        if (line.Who == Who.Them)
        {
            var did = line.Move switch
            {
                MoveKind.Concede when line.Amount is { } amount => $"moved to {scene.Say(amount)}",
                MoveKind.Reveal when scene.Secret(line.Secret) is { } secret => $"told {(me == "you" ? "you" : me == "they" ? "them" : me)}: {secret.Title}",
                MoveKind.Agree => "agreed",
                MoveKind.Confirm => "asked whether that was a yes",
                _ => "",
            };

            return string.Join(" · ", new[] { did, line.IsCutShort ? $"{me} cut in" : "" }.Where(n => n.Length > 0));
        }

        var notes = new List<string>();
        var (open, closed) = Words.Questions(line.Text);

        if (open > 0)
        {
            notes.Add(open == 1 ? "open question" : $"{open} open questions");
        }

        if (closed > 0)
        {
            notes.Add(closed == 1 ? "closed question" : $"{closed} closed questions");
        }

        if (Counterpart.OfferIn(scene, line.Text) is { } offer)
        {
            notes.Add($"{me} said {scene.Say(offer)}");
        }

        if (Words.FillerCount(line.Text) is > 0 and var fillers)
        {
            notes.Add(fillers == 1 ? "1 filler" : $"{fillers} fillers");
        }

        if (line.IsCutShort)
        {
            notes.Add($"{scene.Name.Split(' ')[0]} cut in");
        }

        return string.Join(" · ", notes);
    }
}
