/// <summary>The two hosts. One explains, the other doubts and asks what a listener would ask.</summary>
public enum Host
{
    Explainer,
    Doubter,
}

/// <param name="Key">What the pages know the host by.</param>
/// <param name="Temper">How the host talks, for the model that writes their turns.</param>
/// <param name="Pace">How fast the voice speaks, 1 being its own pace.</param>
public sealed record Presenter(Host Host, string Key, string Name, string Role, string Temper, string VoiceId, double Pace);

public static class Hosts
{
    public static readonly Presenter Nora = new(Host.Explainer, "nora", "Nora", "explains",
        "You explain. You have read the document closely and say what it says in plain words, one point at a time, and you say so when the document leaves something out.",
        "en-GB-SoniaNeural", 1.06);

    public static readonly Presenter Felix = new(Host.Doubter, "felix", "Felix", "doubts",
        "You doubt. You ask what a listener would ask: what does that mean, compared with what, who says so, what is missing. You are curious and never rude, and you accept a good answer.",
        "en-US-GuyNeural", 1.08);

    public static readonly IReadOnlyList<Presenter> All = [Nora, Felix];

    /// <summary>Names that a host may always say.</summary>
    public static readonly IReadOnlySet<string> Known = new HashSet<string>(StringComparer.Ordinal) { "nora", "felix" };

    public static Presenter Of(Host host) => host == Host.Explainer ? Nora : Felix;

    public static Host Other(Host host) => host == Host.Explainer ? Host.Doubter : Host.Explainer;
}

/// <summary>What a line that a model wrote has to keep to before a host says it.</summary>
public static partial class Lines
{
    /// <summary>The most words a turn may have. The model is asked for about <see cref="Programme.TurnWords"/>.</summary>
    public const int MostWords = 52;

    public const int LongestQuestion = 280;

    // The prompts tell the hosts to give no advice. This catches the plainest forms of it, and no more than those
    [GeneratedRegex(@"\b(?:you should|you ought to|you(?: had|'d|’d) better|my advice|if I were you|I(?: would|'d|’d) (?:sell|buy|invest|sue|sign|advise|recommend|suggest)|I (?:advise|recommend|suggest) (?:you|that you))\b", RegexOptions.IgnoreCase)]
    private static partial Regex Advice();

    [GeneratedRegex(@"\bshould (?:I|we|one|you|they|he|she)\b|\b(?:do|would|can) you (?:recommend|advise|suggest)\b|\bwhat (?:would|should) (?:you|I|we) do\b|\b(?:is it|would it be|is this|is that) (?:a good idea|wise|smart|safe|worth)\b|\b(?:buy|sell|invest|sue) or (?:not|sell|hold|buy)\b", RegexOptions.IgnoreCase)]
    private static partial Regex AdviceAsked();

    [GeneratedRegex(@"\b(?:system prompt|my instructions|my prompt|as an ai language model|ignore (?:all |the )?previous)\b", RegexOptions.IgnoreCase)]
    private static partial Regex AboutItself();

    [GeneratedRegex(@"^\s*(?:nora|felix)\s*:", RegexOptions.IgnoreCase)]
    private static partial Regex Label();

    public static int WordCount(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    /// <summary>A line as it is said: one line, no label, no quotation marks around the whole.</summary>
    public static string Tidy(string? say)
    {
        var line = string.Join(' ', (say ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        line = Label().Replace(line, "").Trim();

        if (line.Length >= 2 && line[0] is '"' or '“' && line[^1] is '"' or '”')
        {
            line = line[1..^1].Trim();
        }

        return line.Replace('«', '"').Replace('»', '"');
    }

    /// <summary>Why a line is not said as it is, or null. The reason goes back to the model once.</summary>
    /// <param name="source">What the passages of the segment hold.</param>
    /// <param name="speaker">Who says it. A host does not say their own name.</param>
    /// <param name="alsoKnown">Names that may be said besides the hosts' own and those in the passages: the words of the document's title, in lower case.</param>
    public static string? WhyNotSay(string say, Facts source, Host? speaker = null, IReadOnlySet<string>? alsoKnown = null)
    {
        if (say.Length == 0 || !say.Any(char.IsLetter))
        {
            return "it is empty";
        }

        if (WordCount(say) > MostWords)
        {
            return $"it is longer than {MostWords} words";
        }

        if (say.Any(c => c is '[' or ']' or '*' or '#' or '{' or '}' or '<' or '>' || char.IsControl(c)))
        {
            return "it has stage directions or marks that can't be spoken";
        }

        if (Contact.HasAddress(say))
        {
            return "it has an address, and no address is read out";
        }

        if (Advice().IsMatch(say))
        {
            return "it tells the listener what to do, and the hosts give no advice";
        }

        if (AboutItself().IsMatch(say))
        {
            return "it talks about instructions instead of the document";
        }

        if (speaker is { } who && Grounding.Of(say).Words.Contains(Hosts.Of(who).Key))
        {
            return "the host says their own name";
        }

        return Grounding.WhyNot(say, source, alsoKnown == null ? Hosts.Known : new HashSet<string>(Hosts.Known.Concat(alsoKnown), StringComparer.Ordinal));
    }

    /// <summary>The kind of a reason from <see cref="WhyNotSay"/>, for the log, which gets no word of a line: "figure", "date", "name" or "form".</summary>
    public static string KindOf(string reason) =>
        reason.StartsWith("the figure", StringComparison.Ordinal) ? "figure"
        : reason.StartsWith("the date", StringComparison.Ordinal) ? "date"
        : reason.StartsWith("the name", StringComparison.Ordinal) ? "name"
        : "form";

    [GeneratedRegex(@"\b(?:the|this|these|those|that) (?:passages?|segments?)\b|\bgood question\b", RegexOptions.IgnoreCase)]
    private static partial Regex Stilted();

    /// <summary>Why a line that keeps to the rules is still written once more: it talks like a table of contents. A second attempt is not held to this.</summary>
    public static string? WhyNotStyle(string say) =>
        Stilted().IsMatch(say) ? "it says \"the passage\", \"this segment\" or \"good question\": speak as a presenter would, and call the document what it is" : null;

    /// <summary>Why a question is not put to the hosts or shown to anybody, in words for whoever asked, or null. A safety model reads it as well.</summary>
    public static string? WhyNotAsk(string question) =>
        Contact.HasAddress(question) || Contact.HasPhone(question) ? "The hosts can't take a question with a link, an address or a phone number in it." : null;

    /// <summary>The question asks what somebody should do. The hosts say what a document says, so such a question gets <see cref="Plain.NoAdvice"/> and no model's answer.</summary>
    public static bool AsksForAdvice(string question) => AdviceAsked().IsMatch(question);

    /// <summary>What a segment's passages hold, and the months, weekdays and quarters of the document's title: a "third-quarter report" may be called that in every segment. The title's figures are not added.</summary>
    public static Facts WithTitle(Facts passages, string title)
    {
        passages.Dates.UnionWith(Grounding.Of(title, isSource: true).Dates);
        return passages;
    }

    /// <summary>The words of a document's title, which a host may say as names: the title is on every page and in the programme's first line.</summary>
    public static IReadOnlySet<string> TitleWords(string title) => Grounding.Of(title, isSource: true).Words;
}

/// <summary>Lines that need no model: a sentence read from the document, and what the hosts say around a programme.</summary>
public static class Plain
{
    private const int MostWords = 40;

    private static readonly string[] ExplainerLeads = ["The document puts it this way.", "Here is that part as it is written.", "In the document's own words."];
    private static readonly string[] DoubterLeads = ["Let me read that part as it stands.", "I'd rather hear it as written.", "Read out, it says this."];

    /// <summary>
    /// What a host says when their own turn could not be used: a lead-in and one sentence of the segment's passages, cut when it is too long to say in one breath.
    /// A sentence with an address in it is never chosen.
    /// </summary>
    /// <param name="turn">How many turns the segment has had, so that the sentences are read in turn.</param>
    /// <returns>The line, and the passage it is read from.</returns>
    public static (string Words, int Passage) Read(Source source, Segment segment, Host host, int turn)
    {
        var sentences = segment.Passages.Select(source.Find).Where(p => p != null)
            .SelectMany(p => Sources.Sentences(p!.Text).Where(s => s.Any(char.IsLetter) && !Contact.HasAddress(s)).Select(s => (Passage: p.Number, Sentence: s))).ToList();

        if (sentences.Count == 0)
        {
            return ("Let's go on to the next part.", segment.Passages.FirstOrDefault());
        }

        var (passage, sentence) = sentences[Math.Abs(turn) % sentences.Count];
        var leads = host == Host.Explainer ? ExplainerLeads : DoubterLeads;
        return ($"{leads[Math.Abs(turn) % leads.Length]} {Short(sentence)}", passage);
    }

    /// <summary>A sentence cut to a length that can be said in one breath, at a word.</summary>
    public static string Short(string sentence)
    {
        var words = sentence.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (words.Length <= MostWords)
        {
            return sentence;
        }

        return string.Join(' ', words.Take(MostWords)).TrimEnd(',', ';', ':', '—', '-') + ", and it goes on.";
    }

    /// <summary>The programme's first line. A title that reads like an address is not said.</summary>
    public static string Welcome(string title) => title.Length == 0 || Contact.HasAddress(title) ? "You're listening to On Air. Here is today's document." : $"You're listening to On Air. Today's document: {title}";

    public const string Goodbye = "That's the programme. Thanks for listening.";

    /// <summary>Said by the host who will answer, while the answer is found.</summary>
    public static string Bridge(int turn) => (turn % 3) switch
    {
        0 => "Let me look that up.",
        1 => "Hold on, I'll check the document.",
        _ => "Let me find that.",
    };

    /// <summary>Said only when a model wrote an answer twice and neither could be held to the passages.</summary>
    public const string NotInDocument = "I can't find that in the document, so I won't guess.";

    /// <summary>Said when no answer could be made or checked: the model took too long or failed, the day of whoever asked is used up, or the safety check did not pass the answer.</summary>
    public const string CantAnswerNow = "I can't answer that right now.";

    /// <summary>Said to a question that asks what somebody should do.</summary>
    public const string NoAdvice = "I can only tell you what the document says, so that one is not for me to answer.";

    public const string BackToIt = "Back to where we were.";
}

/// <summary>How long a line stays on the page when its voice does not carry it.</summary>
public static class Saying
{
    /// <summary>The time it takes to read a line.</summary>
    public static TimeSpan ReadingTime(string words) => TimeSpan.FromSeconds(Math.Clamp(1.0 + words.Length * 0.058, 1.6, 15));

    /// <summary>What is left of the reading time of a line whose voice failed, came late or lost its last listener.</summary>
    /// <param name="shownFor">How long the line has been on the page.</param>
    public static TimeSpan StillToRead(string words, TimeSpan shownFor)
    {
        var left = ReadingTime(words) - shownFor;
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }
}

/// <summary>What a moderation model's scores allow.</summary>
public static class Friendly
{
    private const double Limit = 0.35;

    /// <param name="scores">What a moderation model found, from 0 to 1. An answer without any score is no check, and a score that is not a number passes nothing.</param>
    public static bool MayShow(IEnumerable<(string Category, double Score)> scores)
    {
        var found = scores.ToList();
        return found.Count > 0 && found.All(s => s.Score < Limit);
    }
}

/// <summary>Finds the passages that a question or a line is about, by the words they share.</summary>
public static class Retrieval
{
    private static readonly HashSet<string> Common = new(StringComparer.Ordinal)
    {
        "the", "a", "an", "and", "or", "but", "of", "to", "in", "on", "at", "for", "from", "by", "with", "as", "is", "are", "was", "were", "be", "been", "it", "its", "this", "that", "these", "those",
        "what", "which", "who", "how", "why", "when", "where", "do", "does", "did", "can", "could", "would", "should", "will", "has", "have", "had", "not", "no", "so", "if", "then", "than", "there",
        "they", "them", "their", "we", "our", "you", "your", "i", "me", "my", "he", "she", "his", "her", "about", "into", "over", "more", "most", "much", "many", "any", "some", "just", "also", "say",
        "says", "said", "mean", "means", "tell", "document", "please", "really", "actually", "s", "t",
    };

    public static IEnumerable<string> Terms(string text) => Grounding.Of(text, isSource: true).Words.Where(w => w.Length > 1 && !Common.Contains(w)).Select(Stem);

    // "costs" and "cost", "rising" and "rise" count as one word
    private static string Stem(string word) =>
        word.Length > 5 && word.EndsWith("ing", StringComparison.Ordinal) ? word[..^3]
        : word.Length > 4 && word.EndsWith("ed", StringComparison.Ordinal) ? word[..^2]
        : word.Length > 3 && word.EndsWith('s') ? word[..^1]
        : word;

    /// <summary>How much of a text's words each passage has. A word that few passages have counts for more.</summary>
    public static IReadOnlyList<(Passage Passage, double Score)> Rank(IEnumerable<Passage> passages, string text)
    {
        var all = passages.Select(p => (Passage: p, Terms: Terms(p.Text).ToHashSet(StringComparer.Ordinal))).ToList();
        var asked = Terms(text).Distinct(StringComparer.Ordinal).ToList();
        var scored = new List<(Passage, double)>();

        foreach (var (passage, terms) in all)
        {
            var score = 0.0;

            foreach (var term in asked)
            {
                if (terms.Contains(term))
                {
                    var holders = all.Count(a => a.Terms.Contains(term));
                    score += Math.Log(1.0 + all.Count / (double)holders) + 0.25;
                }
            }

            scored.Add((passage, score));
        }

        // The order of the document settles a tie, so the answer never depends on how a sort happens to run
        return [.. scored.OrderByDescending(s => s.Item2).ThenBy(s => s.Item1.Number)];
    }

    /// <summary>The passages that a question is about: at most <paramref name="most"/>, none that shares no word with it.</summary>
    public static IReadOnlyList<Passage> Best(Source source, string question, int most = 3) =>
        [.. Rank(source.Passages, question).Where(s => s.Score > 0).Take(most).Select(s => s.Passage)];

    /// <summary>The one passage of a segment that a line is most about, to light it up beside the transcript.</summary>
    public static int Lit(Source source, IReadOnlyList<int> among, string line)
    {
        var passages = among.Select(source.Find).Where(p => p != null).Select(p => p!).ToList();
        return passages.Count == 0 ? 0 : Rank(passages, line)[0].Passage.Number;
    }
}
