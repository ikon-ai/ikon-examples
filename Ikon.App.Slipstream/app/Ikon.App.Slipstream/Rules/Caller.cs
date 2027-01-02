/// <summary>What the commentator does next.</summary>
public abstract record Call
{
    /// <summary>Says a ready phrase about something that has just happened.</summary>
    /// <param name="Interrupts">Stops the line that is being said.</param>
    public sealed record Say(News News, bool Interrupts) : Call;

    /// <summary>It is quiet: a fresh line, or else the ready phrase.</summary>
    public sealed record Fill(News? Otherwise) : Call;
}

/// <summary>Something that is true now and that a fresh line may be about.</summary>
/// <param name="Names">Who it is about.</param>
public sealed record Fact(string Text, IReadOnlyList<string> Names);

/// <summary>A line that an AI has written about one fact.</summary>
/// <param name="Names">Who it is about.</param>
/// <param name="Standing">Their places when it was written. When they have changed, it may no longer be true.</param>
public sealed record FreshLine(string Text, double At, IReadOnlyList<string> Names, string Standing);

/// <summary>Decides when the commentator speaks and about what, so that there is neither silence nor old news. It knows nothing about voices or models.</summary>
public sealed partial class Caller
{
    /// <summary>After this many seconds of quiet, the commentator says something.</summary>
    public const double Silence = 1.6;

    /// <summary>A fresh line is thrown away after this many seconds.</summary>
    public const double FreshFor = 7;

    // How much heavier news has to be to cut a line off
    private const int CutsOff = 25;

    private readonly List<News> _waiting = [];
    private News? _saying;
    private bool _isSpeaking;
    private double _quietSince;

    public void Hear(IEnumerable<News> news) => _waiting.AddRange(news);

    /// <summary>A line starts, or is over.</summary>
    public void Speaks(bool isSpeaking, News? about, double time)
    {
        _isSpeaking = isSpeaking;
        _saying = isSpeaking ? about : null;
        _quietSince = time;
    }

    /// <returns>What to do now, or null to go on as it is.</returns>
    public Call? Next(double time, Func<News?> quiet)
    {
        _waiting.RemoveAll(n => n.Until < time);
        var best = _waiting.OrderByDescending(n => n.Weight).ThenByDescending(n => n.At).FirstOrDefault();

        if (_isSpeaking)
        {
            if (best == null || best.Weight < 60 || best.Weight < (_saying?.Weight ?? 0) + CutsOff)
            {
                return null;
            }

            Take(best);
            return new Call.Say(best, Interrupts: true);
        }

        if (best != null)
        {
            Take(best);
            return new Call.Say(best, Interrupts: false);
        }

        return time > 3 && time - _quietSince > Silence ? new Call.Fill(quiet()) : null;
    }

    /// <summary>Whether a fresh line can still be said.</summary>
    public static bool IsStillTrue(FreshLine line, double time, string standing) => time - line.At <= FreshFor && line.Standing == standing;

    /// <summary>
    /// Whether a line written by an AI keeps to its fact: it has no number that the fact doesn't have, and names nobody else.
    /// </summary>
    /// <param name="words">How many words were asked for. A few more are fine.</param>
    public static bool IsFaithful(string line, Fact fact, IEnumerable<string> everybody, int words)
    {
        if (line.Length == 0 || line.Split(' ').Length > words + 6 || line.Contains('\n'))
        {
            return false;
        }

        // The names themselves may hold numbers, such as "Number 7"
        var (said, known) = (line, fact.Text);

        foreach (var name in fact.Names.OrderByDescending(n => n.Length))
        {
            said = said.Replace(name, " ", StringComparison.OrdinalIgnoreCase);
            known = known.Replace(name, " ", StringComparison.OrdinalIgnoreCase);
        }

        var numbers = Number().Matches(known).Select(m => m.Value.Replace(',', '.')).ToHashSet();
        return Number().Matches(said).All(m => numbers.Contains(m.Value.Replace(',', '.')))
            && everybody.Where(name => !fact.Names.Contains(name)).All(name => !IsNamed(said, name));
    }

    private static bool IsNamed(string line, string name) => Regex.IsMatch(line, $@"(?<!\p{{L}}){Regex.Escape(name)}(?!\p{{L}})", RegexOptions.IgnoreCase);

    // Once this is said, what is no newer would come too late, unless it is big (70 or more)
    private void Take(News news) => _waiting.RemoveAll(n => n == news || (n.At <= news.At && n.Weight < 70));

    [GeneratedRegex(@"\d+(?:[.,]\d+)?")]
    private static partial Regex Number();
}
