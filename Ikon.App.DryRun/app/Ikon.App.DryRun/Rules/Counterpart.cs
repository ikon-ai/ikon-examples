/// <summary>How a rehearsal ended, or that it has not.</summary>
public enum Outcome
{
    Open,
    Deal,
    NoDeal,
}

/// <summary>What the other side does in one turn. A model proposes it, and <see cref="Counterpart.WhyNot"/> decides whether it happens.</summary>
public enum MoveKind
{
    /// <summary>Says something and gives nothing.</summary>
    Hold,

    /// <summary>Moves its number towards the person.</summary>
    Concede,

    /// <summary>Tells one of the things it keeps to itself.</summary>
    Reveal,

    /// <summary>Takes the person's offer.</summary>
    Agree,

    /// <summary>Asks whether the person has just taken its number. Code makes this move, never a model.</summary>
    Confirm,
}

/// <param name="Amount">The new number, for a concession.</param>
/// <param name="Secret">The key of what is told, for a reveal.</param>
public sealed record Move(MoveKind Kind, decimal? Amount = null, string? Secret = null);

/// <summary>What the rules made of one thing the person said. All of it is read from the words and the clock, none of it by a model.</summary>
/// <param name="Asked">The keys of the secrets that a question of theirs touched.</param>
/// <param name="Offer">The number they put on the table, or null. Never the number the other side has on the table: repeating that is no offer.</param>
/// <param name="Accepts">Whether they took the other side's number.</param>
/// <param name="CutThemOff">They began to speak while the other side was speaking.</param>
/// <param name="WasCutIn">They spoke for so long that the other side broke in.</param>
public sealed record Heard(int Words, double Seconds, int Open, int Closed, IReadOnlyList<string> Asked, decimal? Offer, Taking Accepts, bool Acknowledges, bool Presses, bool CutThemOff, bool WasCutIn);

/// <summary>
/// Everything the other side has in mind and never shows: how patient it still is, how much it trusts the person, where its number stands, how far it would go,
/// what it has been asked and what it has told. It only changes through <see cref="Counterpart"/>, and two minds with the same content are equal, so a moment that is restored can be checked.
/// </summary>
/// <param name="WalkAway">The furthest this rehearsal's other side goes.</param>
/// <param name="Offer">The person's standing offer.</param>
/// <param name="Repeats">How often the person has said that same offer again.</param>
/// <param name="Earned">The person has given something since the last concession: a question, a move of their own, or a sign that they listened.</param>
/// <param name="CutIns">How often the other side has broken into a long speech.</param>
/// <param name="Terms">The number that was agreed.</param>
/// <param name="Unsure">The person's last words may have taken the number on the table. The other side asks before it does anything else.</param>
/// <param name="Confirming">The other side has just asked whether they agree on its number. Only a clear yes to that is a deal.</param>
public sealed record Mind(
    int Patience, int Trust, decimal Position, decimal WalkAway, decimal? Offer, int Repeats, bool Earned, IReadOnlyList<string> Asked, IReadOnlyList<string> Revealed,
    int Concessions, int CutIns, int Turns, Outcome Outcome, decimal? Terms, bool Unsure = false, bool Confirming = false)
{
    public bool IsOver => Outcome != Outcome.Open;

    public bool Equals(Mind? other) =>
        other != null && Patience == other.Patience && Trust == other.Trust && Position == other.Position && WalkAway == other.WalkAway && Offer == other.Offer && Repeats == other.Repeats && Earned == other.Earned
        && Asked.SequenceEqual(other.Asked) && Revealed.SequenceEqual(other.Revealed) && Concessions == other.Concessions && CutIns == other.CutIns && Turns == other.Turns && Outcome == other.Outcome && Terms == other.Terms
        && Unsure == other.Unsure && Confirming == other.Confirming;

    public override int GetHashCode() => HashCode.Combine(Patience, Trust, Position, WalkAway, Offer, Turns, Asked.Count, Revealed.Count);
}

/// <summary>Why the state refuses a move. The same words go to the model that proposed it.</summary>
public static class Why
{
    public const string Over = "the conversation is over";
    public const string NoAmount = "a concession needs its new number";
    public const string WrongWay = "a concession moves towards the person";
    public const string PastLimit = "that is past the walk-away point";
    public const string NoOffer = "the person has named no number, and nobody bids against themselves";
    public const string NotEarned = "the person has given nothing since the last concession";
    public const string OffStep = "numbers move in steps of";
    public const string TooGenerous = "that gives more than the person asked for";
    public const string TheirOffer = "that is the person's own offer: agree to it";
    public const string TooFar = "one concession goes no further than";
    public const string NoSuchFact = "there is no such thing to tell";
    public const string Told = "that has been told already";
    public const string NotAsked = "the person has not asked about that";
    public const string NoTrust = "there is not enough trust to tell that yet";
    public const string NothingToTake = "the person has made no offer";
    public const string OfferPastLimit = "the person's offer is past the walk-away point";
    public const string NothingToCheck = "the person has said nothing that needs checking";
    public const string AskFirst = "first ask whether they agree";
    public const string NoSuchMove = "no such move";
}

/// <summary>
/// The other side of the table as a state machine. The person's words change it by fixed rules, a model proposes each move, and only a move the state allows is made:
/// the other side never goes past its walk-away point, never tells what it was not asked, and never agrees twice. A deal exists only when one side clearly takes a number that the other
/// put on the table: the other side by its move, the person by words that take it. Naming, questioning or refusing a number takes nothing, and when the words are unclear the other side asks.
/// </summary>
public static class Counterpart
{
    public const int Most = 8;
    public const int FirstPatience = 6;
    public const int FirstTrust = 2;

    /// <summary>A speech of more than this many words, or this many seconds, costs patience.</summary>
    public const int LongWords = 70;
    public const double LongSeconds = 30;

    /// <summary>The other side breaks into a speech at most this often in one rehearsal.</summary>
    public const int MostCutIns = 2;

    /// <param name="roll">Any number. It moves the walk-away point by one step either way or leaves it, so that somebody who knows the scene still doesn't know its limit.</param>
    public static Mind Begin(Scene scene, int roll)
    {
        var shift = (Math.Abs(roll % 3) - 1) * scene.Step;
        return new Mind(FirstPatience, FirstTrust, scene.Opening, scene.WalkAway + shift, null, 0, false, [], [], 0, 0, 0, Outcome.Open, null);
    }

    /// <summary>Reads one thing the person said.</summary>
    /// <param name="mind">The other side's mind as the words reach it.</param>
    /// <param name="seconds">How long they spoke, or 0 when they typed.</param>
    /// <param name="theirLast">What the other side said last, or nothing. "Deal" takes a number only when that line named it.</param>
    public static Heard Read(Scene scene, Mind mind, string text, double seconds, string theirLast = "", bool cutThemOff = false, bool wasCutIn = false)
    {
        var (open, closed) = Words.Questions(text);
        var asked = new List<string>();

        foreach (var sentence in Words.Sentences(text))
        {
            if (Words.Ask(sentence) == Asking.None)
            {
                continue;
            }

            var words = sentence.Where(Figures.IsWord).ToList();
            var flat = string.Join(' ', words);

            foreach (var secret in scene.Secrets)
            {
                if (!asked.Contains(secret.Key) && secret.Asks.Any(a => Touches(words, flat, a)))
                {
                    asked.Add(secret.Key);
                }
            }
        }

        var offers = Offers(scene, text);
        var counter = Last(offers.Where(o => o.Value != mind.Position));

        // The other side's own number said back by itself ("thirty-eight a thousand") may be a yes. Said inside a sentence about something else, it is only mentioned
        var namesTheirs = offers.Any(o => o.Value == mind.Position && o.IsBare);
        var saysTheirs = Figures.In(text).Any(f => f.Value == mind.Position);
        var takes = Words.Takes(text);
        Taking accepts;

        if (counter != null)
        {
            // "Deal at 48" is an offer of 48, whatever word goes with it
            accepts = Taking.No;
        }
        else if (mind.Confirming)
        {
            accepts = Words.SaysYes(text) ? Taking.Yes : Taking.No;
        }
        else if (takes != Taking.No && saysTheirs || takes == Taking.Yes && Figures.In(theirLast).Any(f => f.Value == mind.Position))
        {
            // The words take it and the sentence is about the number: they say it themselves, or the other side has just said it
            accepts = Taking.Yes;
        }
        else
        {
            accepts = takes != Taking.No || namesTheirs ? Taking.Maybe : Taking.No;
        }

        return new Heard(Words.Count(text), seconds, open, closed, asked, counter, accepts, Words.Acknowledges(text), Words.Presses(text), cutThemOff, wasCutIn);
    }

    /// <summary>A word of the question begins with the asked word, or the question has the asked phrase.</summary>
    private static bool Touches(List<string> words, string flat, string ask) =>
        ask.Contains(' ', StringComparison.Ordinal) ? $" {flat} ".Contains($" {ask}", StringComparison.Ordinal) : words.Any(w => w.StartsWith(ask, StringComparison.Ordinal));

    private static readonly string[] Months = ["january", "february", "march", "april", "may", "june", "july", "august", "september", "october", "november", "december", "jan", "feb", "mar", "apr", "jun", "jul", "aug", "sep", "sept", "oct", "nov", "dec"];

    // A number right after one of these is about something else, or is the number that is given up: "not fifty", "up 15 percent", "from 52"
    private static readonly string[] NotThis = ["not", "from", "than", "by", "up", "down", "last", "next", "every", "these", "those", "all", "another", "over", "under", "above", "below", "past"];

    // After the number and its unit these make it a measure of something else: "8 percent faster", "30 percent of"
    private static readonly string[] Measures = ["faster", "slower", "better", "cheaper", "of", "higher", "lower", "growth", "up", "down", "over", "above", "below", "under", "late", "ago"];

    // What may follow a number that has no unit and is still an offer. Any other word after it is the thing that was counted: "30 pallets", "2 questions"
    private static readonly string[] MayFollow =
    [
        "or", "then", "for", "with", "if", "today", "now", "maybe", "please", "flat", "max", "tops", "at", "as", "is", "would", "could", "might", "will", "works", "sounds", "okay", "ok", "to", "all", "total", "even",
        "exactly", "instead", "i", "we", "you", "that", "this", "it", "thanks", "thank", "each", "per", "a", "rather", "not",
    ];

    // Words before a number that put it on the table: "I can do", "how about", "let's say", "my price is"
    private static readonly string[] Cues =
    [
        "do", "at", "to", "say", "offer", "offering", "like", "propose", "suggest", "make", "call", "meet", "settle", "take", "accept", "pay", "give", "need", "want", "asking", "ask", "go", "charge", "quote", "about", "with",
        "after", "in", "within", "refund", "price", "number", "be", "it's", "that's", "get", "for",
    ];

    // In a clause that is only a number, these words do not count
    private static readonly string[] Around =
    [
        "okay", "ok", "well", "right", "alright", "yes", "yeah", "no", "so", "then", "please", "flat", "exactly", "maybe", "actually", "fine", "instead", "of", "rather", "than", "not", "from", "now", "today", "each",
        "per", "a", "oh", "hmm", "um", "uh",
    ];

    // A number that is the subject of what follows ("38 is too low", "46 would be fair") is an offer only when what follows speaks for it
    private static readonly string[] Predicates = ["is", "isn't", "are", "aren't", "was", "wasn't", "doesn't", "won't", "wouldn't", "can't", "cannot", "seems", "sounds", "feels", "looks", "would", "could", "works", "will"];
    private static readonly string[] Against = ["too", "less", "more", "low", "high", "far", "below", "above", "short", "little", "much", "few", "long", "many", "unfair", "insulting", "nothing", "why", "hard", "tough"];
    private static readonly string[] InFavour = ["my", "our", "fair", "best", "final", "offer", "price", "number", "what", "where", "okay", "ok", "fine", "good", "reasonable", "right", "possible", "doable", "better", "enough", "work", "works"];

    // A question that begins like this puts a number forward: "how about 45?", "could we do six?"
    private static readonly string[] Proposing = ["how about", "what about", "could we", "can we", "could you", "can you", "would you", "will you", "shall we", "what if", "why not", "could i", "can i", "may i"];

    private static readonly string[] Ends = [",", ";", ":", ".", "!", "?", "(", ")"];
    private static readonly string[] Joins = ["and", "but", "so", "because"];

    /// <param name="HasUnit">The scene's unit goes with it.</param>
    /// <param name="IsBare">It is all that its clause says.</param>
    private readonly record struct Named(decimal Value, bool HasUnit, bool IsBare);

    private static decimal? Last(IEnumerable<Named> offers)
    {
        var all = offers.ToList();

        // The scene's own unit wins over a bare number: "I have 40 and would say 50 euros"
        return all.Count == 0 ? null : (all.Any(o => o.HasUnit) ? all.Last(o => o.HasUnit) : all[^1]).Value;
    }

    /// <summary>
    /// The number the person puts on the table, or null. A number is an offer when it carries the scene's unit or has no other thing after it, and something puts it forward:
    /// words before it ("I can do", "how about", "let's say"), a clause that is only the number, or words after it that speak for it ("would be fair").
    /// A date, a percentage or a count of something else, a number in a refusal ("I can't do 40", "38 is too low") or in a question about it ("why 38?") is no offer.
    /// It has to lie in the range that the scene is about. When several are offers, it is the last with the unit, and without one the last.
    /// </summary>
    public static decimal? OfferIn(Scene scene, string text) => Last(Offers(scene, text));

    private static List<Named> Offers(Scene scene, string text)
    {
        var tokens = Figures.Tokens(text);
        var figures = Figures.In(text);
        var (low, high) = scene.Range;
        var isPercent = scene.UnitWords.Contains("percent", StringComparer.Ordinal);
        var found = new List<Named>();

        // Which tokens are part of a number, so that the "and" in "a hundred and twenty" ends no clause
        var inFigure = new bool[tokens.Count];

        foreach (var figure in figures)
        {
            for (var t = figure.Index; t < figure.End; t++)
            {
                inFigure[t] = true;
            }
        }

        string At(int index) => index >= 0 && index < tokens.Count ? tokens[index] : "";
        bool IsEnd(int index) => index < 0 || index >= tokens.Count || !inFigure[index] && (Ends.Contains(tokens[index], StringComparer.Ordinal) || Joins.Contains(tokens[index], StringComparer.Ordinal));

        for (var f = 0; f < figures.Count; f++)
        {
            var figure = figures[f];
            var (value, end) = (figure.Value, figure.End);

            // "Forty-seven fifty" is a price with cents, not two prices
            if (scene.Per.Length > 0 && !figure.IsWritten && value >= 13 && value == decimal.Truncate(value) && f + 1 < figures.Count && figures[f + 1] is { IsWritten: false } cents && cents.Index == end
                && cents.Value is >= 5 and <= 95 && cents.Value % 5 == 0)
            {
                (value, end) = (value + cents.Value / 100, cents.End);
                f++;
            }

            if (value < low || value > high || value * 2 != decimal.Truncate(value * 2))
            {
                continue;
            }

            // The unit, and where the words after it begin
            var after = end;
            var hasUnit = false;

            if (scene.UnitWords.Contains(At(end), StringComparer.Ordinal))
            {
                (hasUnit, after) = (true, end + 1);
            }
            else if (isPercent && At(end) == "per" && At(end + 1) == "cent")
            {
                (hasUnit, after) = (true, end + 2);
            }
            else if (scene.Per.Length > 0 && At(end) is "a" or "per" or "each" && (scene.Per.Contains(At(end + 1), StringComparer.Ordinal) || At(end + 1) is "a" or "one" && scene.Per.Contains(At(end + 2), StringComparer.Ordinal)))
            {
                (hasUnit, after) = (true, At(end + 1) is "a" or "one" ? end + 3 : end + 2);
            }
            else if (scene.Per.Length > 0 && At(figure.Index - 1) is "€" or "$" or "£")
            {
                hasUnit = true;
            }

            // The clause the number stands in, and the sentence
            var from = figure.Index;

            while (!IsEnd(from - 1))
            {
                from--;
            }

            var to = after;

            while (!IsEnd(to))
            {
                to++;
            }

            var (first, last) = (figure.Index, end);

            while (first > 0 && tokens[first - 1] is not ("." or "!" or "?"))
            {
                first--;
            }

            while (last < tokens.Count && tokens[last] is not ("." or "!" or "?"))
            {
                last++;
            }

            var sentence = tokens.Skip(first).Take(last - first).Append(At(last) == "?" ? "?" : ".").Where(t => t != ".").ToList();
            var words = sentence.Where(Figures.IsWord).ToList();
            var opening = string.Join(' ', words.SkipWhile(w => Around.Contains(w, StringComparer.Ordinal) || w == "and").Take(2));
            var isQuestion = At(last) == "?" || Words.Ask(sentence) != Asking.None;
            var isProposed = Proposing.Contains(opening, StringComparer.Ordinal) || tokens[first] is "is" or "would" or "does" or "will" && first + 1 == figure.Index;

            if (isQuestion && !isProposed)
            {
                continue;
            }

            var before = Enumerable.Range(from, figure.Index - from).Where(i => !inFigure[i]).Select(i => tokens[i]).ToList();
            var behind = Enumerable.Range(after, Math.Max(0, to - after)).Where(i => !inFigure[i]).Select(i => tokens[i]).ToList();
            var just = At(figure.Index - 1) is "€" or "$" or "£" ? At(figure.Index - 2) : At(figure.Index - 1);

            if (Months.Contains(just, StringComparer.Ordinal) || At(end) is "st" or "nd" or "rd" or "th" || At(end) == "of" && Months.Contains(At(end + 1), StringComparer.Ordinal)
                || NotThis.Contains(just, StringComparer.Ordinal) || just == "of" && At(figure.Index - 2) == "instead" || before.Any(Words.IsNo)
                || hasUnit && Measures.Contains(At(after), StringComparer.Ordinal))
            {
                continue;
            }

            // Without the unit, whatever word follows is the thing that was counted
            if (!hasUnit && !IsEnd(end) && !MayFollow.Contains(At(end), StringComparer.Ordinal))
            {
                continue;
            }

            var isSubject = Predicates.Contains(At(after), StringComparer.Ordinal);
            var speaksFor = isSubject && !behind.Any(w => Words.IsNo(w) || Against.Contains(w, StringComparer.Ordinal)) && behind.Any(w => InFavour.Contains(w, StringComparer.Ordinal));

            if (isSubject && !speaksFor)
            {
                continue;
            }

            var isBare = before.Concat(behind).Count(w => Figures.IsWord(w) && !Around.Contains(w, StringComparer.Ordinal)) <= 1 && !isSubject;
            var isCued = before.Any(w => Cues.Contains(w, StringComparer.Ordinal));

            if (isBare || isCued || speaksFor || isProposed)
            {
                found.Add(new Named(value, hasUnit, isBare));
            }
        }

        return found;
    }

    /// <summary>What the person's words do to the other side, before it answers.</summary>
    public static Mind Hear(Scene scene, Mind mind, Heard heard)
    {
        if (mind.IsOver)
        {
            return mind;
        }

        var asked = mind.Asked.Concat(heard.Asked.Where(k => !mind.Asked.Contains(k))).ToList();
        var isNewlyAsked = asked.Count > mind.Asked.Count;
        var (offer, repeats) = (mind.Offer, mind.Repeats);
        var (isWorse, isMove) = (false, false);

        if (heard.Offer is { } said)
        {
            if (mind.Offer is { } before)
            {
                repeats = said == before ? repeats + 1 : 0;
                isWorse = said != before && !scene.IsAsGood(said, before);
                isMove = said != before && scene.IsAsGood(said, before);
            }
            else
            {
                isMove = true;
            }

            offer = said;
        }

        var isLong = heard.Words > LongWords || heard.Seconds > LongSeconds || heard.WasCutIn;
        var trust = mind.Trust + Math.Min(2, (heard.Open > 0 ? 1 : 0) + (isNewlyAsked ? 1 : 0) + (heard.Acknowledges ? 1 : 0)) - (heard.Presses ? 1 : 0);
        var patience = mind.Patience - (isLong ? 1 : 0) - (heard.CutThemOff ? 1 : 0) - (heard.Presses ? 2 : 0) - (isWorse ? 1 : 0) - (heard.Offer != null && repeats >= 2 ? 1 : 0);

        var next = mind with
        {
            Patience = Math.Clamp(patience, 0, Most),
            Trust = Math.Clamp(trust, 0, Most),
            Offer = offer,
            Repeats = repeats,
            Earned = mind.Earned || heard.Open + heard.Closed > 0 || heard.Acknowledges || isMove,
            Asked = asked,
            CutIns = mind.CutIns + (heard.WasCutIn ? 1 : 0),
            Turns = mind.Turns + 1,
            Unsure = false,
            Confirming = false,
        };

        // They clearly take the number that the other side has on the table. A number of their own, however good for the other side, is an offer that it may agree to
        if (heard.Accepts == Taking.Yes)
        {
            return next with { Outcome = Outcome.Deal, Terms = mind.Position };
        }

        if (next.Patience == 0)
        {
            return next with { Outcome = Outcome.NoDeal };
        }

        // An answer to "so we agree?" that was no yes is not asked about again
        return next with { Unsure = heard.Accepts == Taking.Maybe && !mind.Confirming };
    }

    /// <summary>How far one concession may go from where the number stands: a part of what is left to the walk-away point, and more of it the more the other side trusts.</summary>
    public static decimal MostConceded(Scene scene, Mind mind)
    {
        var left = Math.Abs(mind.WalkAway - mind.Position);

        if (left == 0)
        {
            return mind.Position;
        }

        var share = mind.Trust >= 6 ? 0.6m : mind.Trust >= 3 ? 0.4m : 0.25m;
        var step = Math.Max(scene.Step, Math.Ceiling(left * share / scene.Step) * scene.Step);
        var reach = scene.Wants == Wants.Lower ? mind.Position + Math.Min(step, left) : mind.Position - Math.Min(step, left);

        // Never further than the person asked for
        return mind.Offer is { } offer && scene.IsAsGood(offer, reach) && !scene.IsAsGood(offer, mind.Position) ? offer : reach;
    }

    /// <summary>The secrets the other side may tell now: asked for, not yet told, and trusted enough.</summary>
    public static IReadOnlyList<Secret> MayReveal(Scene scene, Mind mind) => [.. scene.Secrets.Where(s => mind.Asked.Contains(s.Key) && !mind.Revealed.Contains(s.Key) && mind.Trust >= s.Trust)];

    /// <summary>Why the state does not allow a move, or null when it does.</summary>
    public static string? WhyNot(Scene scene, Mind mind, Move move)
    {
        if (mind.IsOver)
        {
            return Why.Over;
        }

        // While it is unclear whether the person took the number, the other side asks and does nothing else
        if (mind.Unsure != (move.Kind == MoveKind.Confirm))
        {
            return mind.Unsure ? Why.AskFirst : Why.NothingToCheck;
        }

        switch (move.Kind)
        {
            case MoveKind.Hold or MoveKind.Confirm:
                return null;

            case MoveKind.Concede:
                if (move.Amount is not { } amount)
                {
                    return Why.NoAmount;
                }

                if (amount == mind.Position || scene.IsAsGood(amount, mind.Position))
                {
                    return Why.WrongWay;
                }

                if (!scene.IsAsGood(amount, mind.WalkAway))
                {
                    return Why.PastLimit;
                }

                if (mind.Offer == null)
                {
                    return Why.NoOffer;
                }

                if (!mind.Earned)
                {
                    return Why.NotEarned;
                }

                if (amount / scene.Step != decimal.Truncate(amount / scene.Step))
                {
                    return $"{Why.OffStep} {Figures.Plain(scene.Step)}";
                }

                if (mind.Offer is { } offer && !scene.IsAsGood(amount, offer))
                {
                    return Why.TooGenerous;
                }

                if (mind.Offer == amount)
                {
                    return Why.TheirOffer;
                }

                return scene.IsAsGood(amount, MostConceded(scene, mind)) ? null : $"{Why.TooFar} {Figures.Plain(MostConceded(scene, mind))} now";

            case MoveKind.Reveal:
                if (scene.Secret(move.Secret) is not { } secret)
                {
                    return Why.NoSuchFact;
                }

                if (mind.Revealed.Contains(secret.Key))
                {
                    return Why.Told;
                }

                if (!mind.Asked.Contains(secret.Key))
                {
                    return Why.NotAsked;
                }

                return mind.Trust >= secret.Trust ? null : Why.NoTrust;

            case MoveKind.Agree:
                if (mind.Offer is not { } standing)
                {
                    return Why.NothingToTake;
                }

                return scene.IsAsGood(standing, mind.WalkAway) ? null : Why.OfferPastLimit;

            default:
                return Why.NoSuchMove;
        }
    }

    /// <summary>Makes a move that <see cref="WhyNot"/> allows. A move it refuses changes nothing.</summary>
    public static Mind Make(Scene scene, Mind mind, Move move)
    {
        if (WhyNot(scene, mind, move) != null)
        {
            return mind;
        }

        return move.Kind switch
        {
            MoveKind.Concede => mind with { Position = move.Amount!.Value, Earned = false, Concessions = mind.Concessions + 1 },
            MoveKind.Reveal => mind with { Revealed = [.. mind.Revealed, move.Secret!] },
            MoveKind.Agree => mind with { Outcome = Outcome.Deal, Terms = mind.Offer },
            MoveKind.Confirm => mind with { Unsure = false, Confirming = true },
            _ => mind,
        };
    }

    /// <summary>
    /// What the other side does when no model's proposal passed: what the state alone says. It asks when the person may have taken its number, takes an offer it can live with,
    /// else gives one step when the person has earned one, and else gives nothing.
    /// </summary>
    public static Move Fallback(Scene scene, Mind mind)
    {
        if (mind.Unsure)
        {
            return new Move(MoveKind.Confirm);
        }

        if (WhyNot(scene, mind, new Move(MoveKind.Agree)) == null)
        {
            return new Move(MoveKind.Agree);
        }

        var step = new Move(MoveKind.Concede, scene.Wants == Wants.Lower ? mind.Position + scene.Step : mind.Position - scene.Step);
        return WhyNot(scene, mind, step) == null ? step : new Move(MoveKind.Hold);
    }

    /// <summary>The furthest concession that the state allows now, or null when it allows none. It stops a step short of the person's own offer, which is agreed to and not conceded.</summary>
    public static decimal? Furthest(Scene scene, Mind mind)
    {
        var step = scene.Wants == Wants.Lower ? scene.Step : -scene.Step;
        var amount = MostConceded(scene, mind);

        for (var tries = 0; tries < 400 && amount != mind.Position && !scene.IsAsGood(amount, mind.Position); tries++, amount -= step)
        {
            if (WhyNot(scene, mind, new Move(MoveKind.Concede, amount)) == null)
            {
                return amount;
            }
        }

        return null;
    }

    /// <summary>How long the person may speak in one go before the other side may break in. A patient listener waits longer.</summary>
    public static double CutInAfter(Mind mind) => 8 + 2 * mind.Patience;

    /// <summary>Whether the other side may break into what the person is saying now.</summary>
    /// <param name="seconds">How long they have been speaking without an answer, with the pauses in between.</param>
    public static bool MayCutIn(Mind mind, double seconds) => !mind.IsOver && mind.CutIns < MostCutIns && seconds >= CutInAfter(mind);
}
