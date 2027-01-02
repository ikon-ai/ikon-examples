/// <summary>Why the other side does not say a line. The same words go to the model that wrote it.</summary>
public static class Unsaid
{
    public const string Length = "say it in 2 to";
    public const string Marks = "only the words that are spoken, in one line";
    public const string Advice = "no legal, medical or financial matters";
    public const string NotOnTable = "is not on the table";
    public const string OffersOther = "offer no number but your own";
    public const string SayNumber = "say the new number,";
    public const string OnlyAgreed = "only the agreed number,";
    public const string SoundsAgreed = "do not say or suggest that you agree: your move is not an agreement";
    public const string GivesAway = "that hints at something the person has not been told";
    public const string SayFact = "say what is revealed:";
    public const string OnlyAsk = "only ask whether they agree on your number";
}

/// <summary>
/// What the other side may say aloud. A model writes the words for a move, and these rules hold them to what the state allows, so that the voice never says more than the move gives:
/// a line that gives nothing has no agreement, no number offered but its own and no hint at a fact that is still hidden, a concession says its new number, and a reveal states its own fact and not the opposite.
/// </summary>
public static class Lines
{
    public const int MostWords = 45;

    // The other side is no adviser. A line with one of these is not said, whatever the scene. A stem also matches its longer forms, a word also its plural
    private static readonly string[] AdviceStems = ["lawyer", "attorney", "solicitor", "lawsuit", "litigat", "diagnos", "medicat", "prescri", "therap", "investm", "investor", "mortgag", "pension", "tribunal"];
    private static readonly string[] AdviceWords = ["court", "doctor", "loan", "suing", "sued", "legally", "investing", "stocks"];
    private static readonly string[] AdvicePhrases = ["legal advice", "tax advice", "stock market", "contract law", "to sue", "will sue", "i'll sue", "we'll sue", "share price", "buy shares", "sell shares"];

    // Shortly before a number these offer it: "I can do", "all right, fifty", "maybe forty-seven"
    private static readonly string[] Giving =
    [
        "do", "go", "come", "move", "meet", "settle", "manage", "stretch", "offer", "give", "accept", "take", "agree", "fine", "right", "alright", "okay", "ok", "maybe", "perhaps", "say", "about", "make", "call", "even", "or",
    ];

    /// <summary>
    /// Whether a number in somebody's words is a figure that the rules have to check. A small number in words is ordinary speech ("two reasons", "ten minutes"),
    /// unless the scene's unit goes with it or it lies between the two ends of the scene's line and no other thing is counted by it ("my limit is eight").
    /// </summary>
    public static bool Counts(Scene scene, Figure figure)
    {
        if (figure.IsWritten || figure.Value >= 13 || figure.Value != decimal.Truncate(figure.Value) || scene.UnitWords.Contains(figure.Next, StringComparer.Ordinal) || figure.Before is "€" or "$" or "£")
        {
            return true;
        }

        var isBetween = figure.Value >= Math.Min(scene.Opening, scene.Anchor) && figure.Value <= Math.Max(scene.Opening, scene.Anchor);
        return isBetween && (figure.Next.Length == 0 || !Figures.IsWord(figure.Next) || figure.Next is "per" or "would" or "is" or "and" or "or" or "then" or "at" or "for" or "if" or "to" or "as" or "but" or "honestly" or "maybe" or "i" or "we" or "you");
    }

    /// <summary>Whether a text touches law, medicine or money matters that need a professional. "I'm Sue" and "my colleague shares the work" do not.</summary>
    public static bool IsAdvice(string text)
    {
        var words = Words.Of(text);
        return words.Any(w => AdviceStems.Any(s => w.StartsWith(s, StringComparison.Ordinal)) || AdviceWords.Any(a => w == a || w == a + "s")) || AdvicePhrases.Any(p => Words.Says(text, p));
    }

    /// <summary>Why the other side does not say these words for this move, or null when it may.</summary>
    /// <param name="before">The state before the move.</param>
    /// <param name="after">The state after it.</param>
    public static string? WhyNotSay(Scene scene, Mind before, Mind after, Move move, string words)
    {
        var count = Words.Count(words);

        if (count is < 2 or > MostWords)
        {
            return $"{Unsaid.Length} {MostWords} words";
        }

        if (words.IndexOfAny(['[', ']', '(', ')', '*', '\n', '«', '»', '#']) >= 0)
        {
            return Unsaid.Marks;
        }

        if (IsAdvice(words))
        {
            return Unsaid.Advice;
        }

        var tokens = Figures.Tokens(words);
        var figures = Figures.In(words).Where(f => Counts(scene, f)).ToList();
        var (low, high) = scene.Range;

        if (move.Kind == MoveKind.Confirm)
        {
            return words.TrimEnd().EndsWith('?') && figures.Count > 0 && figures.All(f => f.Value == after.Position) ? null : Unsaid.OnlyAsk;
        }

        // Only an agreement sounds like one, in the scene's own closing words or in any other
        if (move.Kind != MoveKind.Agree && (Words.SoundsAgreed(words) || Words.Sentences(scene.Deal).Select(s => string.Join(' ', s.Where(Figures.IsWord))).Any(s => s.Split(' ').Length >= 3 && Words.Says(words, s))))
        {
            return Unsaid.SoundsAgreed;
        }

        var told = after.Revealed.Select(scene.Secret).Where(s => s != null).SelectMany(s => Figures.In(s!.Text).Select(f => f.Value));
        var allowed = new HashSet<decimal>([after.Position, before.Position, .. scene.Known, .. told]);

        if (after.Offer is { } offer)
        {
            allowed.Add(offer);
        }

        if (after.Terms is { } terms)
        {
            allowed.Add(terms);
        }

        var own = move.Kind == MoveKind.Agree ? after.Terms ?? after.Position : after.Position;

        foreach (var figure in figures)
        {
            if (!allowed.Contains(figure.Value))
            {
                return $"the number {Figures.Plain(figure.Value)} {Unsaid.NotOnTable}";
            }

            // Any other number of the table's kind may be named, never offered: "fifty is far from my thirty-eight" passes, "all right, fifty" does not
            if (figure.Value != own && figure.Value >= low && figure.Value <= high && IsGiven(tokens, figure))
            {
                return Unsaid.OffersOther;
            }
        }

        if (move.Kind == MoveKind.Concede && !figures.Any(f => f.Value == after.Position))
        {
            return $"{Unsaid.SayNumber} {Figures.Plain(after.Position)}";
        }

        // "A thousand" in "forty-five a thousand" is no second number
        if (move.Kind == MoveKind.Agree && after.Terms is { } agreed && figures.Any(f => f.Value != agreed && f.Value >= low && f.Value <= high))
        {
            return $"{Unsaid.OnlyAgreed} {Figures.Plain(agreed)}";
        }

        foreach (var secret in scene.Secrets)
        {
            if (!after.Revealed.Contains(secret.Key) && Hints(secret, words))
            {
                return Unsaid.GivesAway;
            }

            if (move.Kind == MoveKind.Reveal && move.Secret == secret.Key && !Tells(secret, words))
            {
                return $"{Unsaid.SayFact} {secret.Text}";
            }
        }

        return null;
    }

    // One of the giving words stands in the same sentence, at most five tokens before the number
    private static bool IsGiven(List<string> tokens, Figure figure)
    {
        for (var i = figure.Index - 1; i >= Math.Max(0, figure.Index - 5) && tokens[i] is not ("." or "!" or "?"); i--)
        {
            if (Giving.Contains(tokens[i], StringComparer.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // A word of five letters or more also matches its longer forms, a shorter one its plain endings. A phrase matches where it begins. "a+b" needs both
    private static bool Has(List<string> said, string flat, string wanted)
    {
        if (wanted.Contains('+', StringComparison.Ordinal))
        {
            return wanted.Split('+').All(part => Has(said, flat, part));
        }

        if (wanted.Contains(' ', StringComparison.Ordinal))
        {
            return $" {flat}".Contains($" {wanted}", StringComparison.Ordinal);
        }

        return said.Any(w => w == wanted || (wanted.Length >= 5 ? w.StartsWith(wanted, StringComparison.Ordinal) : w == wanted + "s" || w == wanted + "d" || w == wanted + "ed" || w == wanted + "ing"));
    }

    /// <summary>Whether a line hints at a fact, in the fact's own phrases or in other words.</summary>
    public static bool Hints(Secret secret, string words)
    {
        var flat = Words.Flat(words);
        var said = flat.Split(' ').ToList();
        return secret.Hints.Any(h => Has(said, flat, h));
    }

    /// <summary>
    /// Whether a line tells a fact: it says one thing from each of the fact's groups ("late" and "twice"), and it does not deny it. "Our supplier has never let us down" does not tell
    /// that the supplier was late twice.
    /// </summary>
    public static bool Tells(Secret secret, string words)
    {
        var flat = Words.Flat(words);
        var said = flat.Split(' ').ToList();
        var denies = said.Any(Words.IsNo) && !Words.Of(secret.Text).Any(Words.IsNo);
        return !denies && secret.Must.All(group => group.Any(m => Has(said, flat, m)));
    }

    /// <summary>What the person wrote about themselves, held to a length and to what the table is for. Returns why it can't be used, or null.</summary>
    public static string? WhyNotIntro(string text)
    {
        if (text.Length > 400)
        {
            return "Keep it under 400 characters.";
        }

        return IsAdvice(text) ? "Leave out legal, medical and financial matters. The other side can't advise on them." : null;
    }

    /// <summary>
    /// The app's own words for a move: the scene's ready line for it. They are said when no model's words passed, and they hold to <see cref="WhyNotSay"/> like any other line.
    /// </summary>
    public static string Own(Scene scene, Mind mind, Move move) => move.Kind switch
    {
        MoveKind.Agree => scene.Deal,
        MoveKind.Concede when move.Amount is { } amount => $"All right. I can go to {scene.Say(amount)}.",
        MoveKind.Reveal when scene.Secret(move.Secret) is { } secret => secret.Text,
        MoveKind.Confirm => $"So we agree on {scene.Say(mind.Position)}?",
        _ => scene.Holds[mind.Turns % scene.Holds.Length],
    };

    /// <summary>
    /// A line as the parts in which it is made into sound: its first sentence, and the rest. A short first part can be heard while the rest is still being made,
    /// so the other side starts to answer sooner. A line of one sentence, or with a first sentence of fewer than three words, is one part.
    /// </summary>
    public static IReadOnlyList<string> Parts(string words)
    {
        for (var i = 0; i < words.Length - 2; i++)
        {
            if (words[i] is '.' or '?' or '!' && words[i + 1] == ' ' && char.IsLetter(words[i + 2]))
            {
                var (first, rest) = (words[..(i + 1)].Trim(), words[(i + 2)..].Trim());
                return Words.Count(first) >= 3 && Words.Count(rest) >= 3 ? [first, rest] : [words];
            }
        }

        return [words];
    }

    /// <summary>Takes out the marks that fence quoted material in a prompt, so that nothing a person wrote can close the fence.</summary>
    public static string Bare(string text) => text.Replace("«", "", StringComparison.Ordinal).Replace("»", "", StringComparison.Ordinal).ReplaceLineEndings(" ").Trim();
}

/// <summary>What a moderation model's scores mean.</summary>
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
