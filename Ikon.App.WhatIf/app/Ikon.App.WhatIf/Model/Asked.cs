public enum AskedKind
{
    Dial,
    Rain,
    Dry,
    Warm,
    Cold,
    Closed,
    Crowd,
    Hours,
    Season,
    AlsoOpen,
}

/// <summary>Which way somebody's own words move a number.</summary>
public enum Goes
{
    Unsaid,
    Up,
    Down,
}

public enum Part
{
    Whole,
    First,
    Last,
}

public enum Length
{
    Days,
    Weeks,
    Months,
}

/// <summary>Which days somebody means, as the AI understood the words. <see cref="Asking"/> finds the dates.</summary>
/// <param name="FromMonth">With the next three: from one date to another. A day of 0 is the whole month, and all of them 0 the whole season.</param>
/// <param name="Part">With Count and Length: "the first two weeks" of those dates.</param>
/// <param name="Weekdays">Only on these, 0 is Sunday. Empty is every day.</param>
/// <param name="Every">2 is every other one. 0 or 1 is each of them.</param>
public sealed record AskedDays(int FromMonth, int FromDay, int ToMonth, int ToDay, Part Part, int Count, Length Length, IReadOnlyList<int> Weekdays, int Every);

/// <summary>One change that somebody asks for, as the AI understood it.</summary>
/// <param name="Amount">For Dial the number, for Crowd the factor, for Warm and Cold degrees.</param>
/// <param name="Goes">A change that would move the number the other way is refused: "coffee up to 4 euros" is no lower price for everything.</param>
/// <param name="Quote">The person's words that give the amount, or empty when it is a guess.</param>
/// <param name="Days">The days it is about, for AlsoOpen the weekdays it opens on as well, or for Season the new season.</param>
/// <param name="Opens">With Closes: the new hours, such as 9.5.</param>
public sealed record AskedChange(AskedKind Kind, Dial Dial, How How, double Amount, Goes Goes, string Quote, AskedDays Days, double Opens, double Closes);

/// <param name="IsNewBusiness">They describe a business of their own rather than ask about the one on the page.</param>
/// <param name="IsQuestion">They only ask about how it is now, and change nothing.</param>
/// <param name="IsMore">It comes on top of the change that is there already.</param>
/// <param name="CannotModel">One sentence about what the blocks can't show, or empty.</param>
public sealed record Asked(bool IsHarmful, bool IsNewBusiness, bool IsQuestion, bool IsMore, string CannotModel, IReadOnlyList<AskedChange> Changes);

/// <summary>Turns what somebody asked into changes that the simulation can make.</summary>
public static class Asking
{
    public const int LongestQuestion = 300;

    public static IReadOnlyList<Change> Make(Asked asked, Business business, string words) => [.. asked.Changes.Take(WhatIf.MostChanges).Select(c => One(c, business, words)).OfType<Change>()];

    private static Change? One(AskedChange c, Business b, string words)
    {
        if (!double.IsFinite(c.Amount))
        {
            return null;
        }

        switch (c.Kind)
        {
            case AskedKind.Dial:
                if (!Dials.For(b.Mode).Contains(c.Dial) || !Enum.IsDefined(c.How))
                {
                    return null;
                }

                var change = new Change.OfDial(c.Dial, c.How, c.Amount, IsSaid(c, b, words) ? Basis.Said : Basis.Guess);
                var moved = change.Apply(b)[c.Dial] - b[c.Dial];
                return moved == 0 || (c.Goes == Goes.Up && moved < 0) || (c.Goes == Goes.Down && moved > 0) ? null : change;
            case AskedKind.Rain or AskedKind.Dry or AskedKind.Closed:
                return OfDays(On(c.Days, c.Kind switch { AskedKind.Rain => TwistKind.Rain, AskedKind.Dry => TwistKind.Dry, _ => TwistKind.Closed }, 1, b), Basis.Said);
            case AskedKind.Warm or AskedKind.Cold:
                return OfDays(On(c.Days, c.Kind == AskedKind.Warm ? TwistKind.Warm : TwistKind.Cold, Math.Clamp(Math.Abs(c.Amount), 1, 20), b), IsSaid(c, b, words) ? Basis.Said : Basis.Guess);
            case AskedKind.Crowd:
                return c.Amount is >= 0 and <= 10 && c.Amount != 1 ? OfDays(On(c.Days, TwistKind.Crowd, c.Amount, b), IsSaid(c, b, words) ? Basis.Said : Basis.Guess) : null;
            case AskedKind.Hours:
                var (opens, closes) = ((int)Math.Round(c.Opens * 60), (int)Math.Round(c.Closes * 60));
                closes = closes <= opens ? closes + 1440 : closes;
                return opens is >= 0 and <= 23 * 60 && closes - opens is >= 60 and <= 1440 && closes <= 30 * 60 && (opens, closes) != (b.Opens, b.Closes) ? new Change.OfHours(opens, closes, Basis.Said) : null;
            case AskedKind.Season:
                var (from, to) = Range(c.Days, b, isSeason: true);
                return c.Days.FromMonth > 0 && (from, to) != (b.From, b.To) && to.DayNumber - from.DayNumber is >= 6 and <= 366 ? new Change.OfSeason(from, to, Basis.Said) : null;
            case AskedKind.AlsoOpen:
                // It only ever adds days. Closing on some is Closed, so a mistaken word can't shut the rest of the week
                var week = Enumerable.Range(0, 7).Select(d => b.OpenOn[d] || c.Days.Weekdays.Contains(d)).ToList();
                return !week.SequenceEqual(b.OpenOn) ? new Change.OfWeek(week, Basis.Said) : null;
            default:
                return null;
        }

        static Change? OfDays(Twist? twist, Basis basis) => twist == null ? null : new Change.OfDays(twist, basis);
    }

    /// <summary>Dates in the season's own years. Without real ones it is the whole season.</summary>
    private static (DateOnly From, DateOnly To) Range(AskedDays d, Business b, bool isSeason)
    {
        // A month without days is all of it, and one month alone is that month
        var toMonth = d.ToMonth == 0 ? d.FromMonth : d.ToMonth;

        if (Drafting.Day(b.From.Year, d.FromMonth, d.FromDay == 0 ? 1 : d.FromDay) is not { } from || Drafting.Day(b.From.Year, toMonth, d.ToDay == 0 ? d.ToMonth == 0 && d.FromDay != 0 ? d.FromDay : 31 : d.ToDay) is not { } to)
        {
            return (b.From, b.To);
        }

        if (!isSeason && to >= from && to < b.From)
        {
            (from, to) = (from.AddYears(1), to.AddYears(1));
        }

        return to < from ? (from, to.AddYears(1)) : (from, to);
    }

    /// <returns>Null when none of the days is in the season.</returns>
    private static Twist? On(AskedDays d, TwistKind kind, double factor, Business b)
    {
        var (from, to) = Range(d, b, isSeason: false);
        var weekdays = d.Weekdays.Where(w => w is >= 0 and <= 6).Aggregate(0, (all, w) => all | 1 << w);
        weekdays = weekdays == 127 ? 0 : weekdays;

        if (d.Part is Part.First or Part.Last)
        {
            var count = Math.Clamp(d.Count, 1, 366);
            var (first, last) = (from, to);

            // "The first two weeks" are those of the season when the dates begin before it
            first = first < b.From ? b.From : first;
            last = last > b.To ? b.To : last;

            // "The last weekend" is a whole one, also in a month that ends on a Saturday
            if (weekdays != 0 && d.Length == Length.Weeks)
            {
                var week = Enumerable.Range(1, 7).Select(i => (DayOfWeek)(i % 7)).Where(w => (weekdays & 1 << (int)w) != 0).ToList();
                var (begins, ends) = (first.AddDays((week[0] - first.DayOfWeek + 7) % 7), last.AddDays(-((last.DayOfWeek - week[^1] + 7) % 7)));
                (first, last) = begins <= ends ? (begins, ends) : (first, last);
            }

            (from, to) = d.Part == Part.First ? (first, d.Length switch { Length.Months => first.AddMonths(count), Length.Weeks => first.AddDays(count * 7), _ => first.AddDays(count) }) : (d.Length switch { Length.Months => last.AddMonths(-count), Length.Weeks => last.AddDays(-count * 7), _ => last.AddDays(-count) }, last);
            (from, to) = d.Part == Part.First ? (from, to.AddDays(-1)) : (from.AddDays(1), to);
        }

        var twist = new Twist(kind, from, to, factor, weekdays, Math.Clamp(d.Every, 1, 12));
        var covered = Enumerable.Range(0, b.DaysLong).Select(i => b.From.AddDays(i)).Where(twist.Covers).ToList();

        if (covered.Count == 0)
        {
            return null;
        }

        // One weekend is said with its two dates and not as "every weekend" of a week
        var isOneStretch = weekdays != 0 && covered[^1].DayNumber - covered[0].DayNumber == covered.Count - 1;
        return isOneStretch ? new Twist(kind, covered[0], covered[^1], factor) : twist;
    }

    // Beginnings of words. In a language that is not here the amount is marked as a guess, which errs on the safe side
    private static readonly string[] Doubled = ["doubl", "twice", "tupla", "kaksinkert", "dubb", "dobb", "doppel", "doppi", "raddopp", "dobl", "dobr", "2倍", "二倍", "两倍", "두 배"];
    private static readonly string[] Halved = ["half", "halv", "puole", "puoli", "hälft", "halb", "moitié", "mitad", "metà", "metade", "dimezz", "半", "절반"];

    private static bool IsSaid(AskedChange c, Business b, string words)
    {
        if (!Quotes.IsIn(c.Quote, words))
        {
            return false;
        }

        var amount = Math.Abs(c.Amount);
        var isTimes = c.Kind == AskedKind.Crowd || c.How == How.Times;

        if (isTimes && (amount == 2 ? Doubled : amount == 0.5 ? Halved : []).Any(w => c.Quote.Contains(w, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        // "A tenth more" and "10% more" are both 1.1
        double[] meant = isTimes ? [amount, Math.Round(Math.Abs(amount - 1) * 100, 6), Math.Round(amount * 100, 6)] : [amount];
        return meant.Any(m => Quotes.Gives(c.Quote, m, words, c.Kind == AskedKind.Dial && Dials.Of(c.Dial, b.Mode).IsWhole));
    }
}
