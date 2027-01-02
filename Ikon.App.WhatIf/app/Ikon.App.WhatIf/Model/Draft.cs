/// <param name="Quote">The person's own words that give the number, or empty when it is a guess.</param>
public sealed record DraftNumber(Dial Dial, double Value, double Low, double High, string Quote);

/// <summary>What brings a business most of its money.</summary>
public enum Income
{
    EachCustomer,
    Trading,
    Investments,
    Licences,
    Subscriptions,
    Commissions,
    Adverts,
    LongContracts,
    Other,
}

/// <summary>How customers reach a business.</summary>
public enum Reached
{
    AtAPlace,
    ByOrder,
    Neither,
}

/// <summary>What the AI makes of a description. Nothing in it is believed before <see cref="Drafting"/> has checked it.</summary>
/// <param name="Income">With the next three: how the business that was described really is, whether or not the blocks can show it.</param>
/// <param name="CustomersADay">On an ordinary day.</param>
/// <param name="PeopleAtWork">At the same time.</param>
/// <param name="Nearest">One sentence that offers what the rest of the draft is, when the described business doesn't fit. Else empty.</param>
/// <param name="Session">For Classes: the English word for what a group comes for, such as cruise.</param>
/// <param name="Bought">What most of the money at the start goes to, such as "the boat".</param>
/// <param name="Country">ISO 3166, two letters.</param>
/// <param name="Reply">One sentence for the person, when there is no business to make.</param>
/// <param name="CannotModel">One sentence about what the blocks can't show, or empty.</param>
/// <param name="Opens">Hours, such as 9.5. Closing after midnight is more than 24.</param>
public sealed record Draft(
    bool IsBusiness, bool IsHarmful, string Reply, Income Income, Reached Reached, double CustomersADay, double PeopleAtWork, string CannotModel, string Nearest, string Name, Mode Mode, string Session, string Bought, Premises Premises, Ground Ground, Goods Goods, CrowdShape Crowd, int Awning, int Wall,
    string Currency, Trade Trade, string Country, string Town, double Latitude, double Longitude, int FromMonth, int FromDay, int ToMonth, int ToDay, string SeasonQuote,
    bool IsOpenMonday, bool IsOpenTuesday, bool IsOpenWednesday, bool IsOpenThursday, bool IsOpenFriday, bool IsOpenSaturday, bool IsOpenSunday, double Opens, double Closes, string HoursQuote,
    IReadOnlyList<DraftNumber> Numbers);

/// <summary>Turns a draft into a business that can be simulated, whatever the draft says.</summary>
public static class Drafting
{
    public const int LongestName = 28;
    public const int LongestDescription = 600;
    private const int LongestTown = 40;
    private const int LongestQuote = 80;

    /// <summary>A guess that claims to know better than this is not believed.</summary>
    private const double SurestGuess = 0.1;

    private static readonly HashSet<Dial> Counts = [Dial.Staff, Dial.PartTime, Dial.WeekendStaff, Dial.Owners, Dial.Stations, Dial.Places, Dial.Sessions];

    private const int LongestShift = 12 * 60;

    // A guess of these may have no range, because they differ little between places or a rule sets them
    private static readonly HashSet<Dial> MayBeSure = [Dial.Staff, Dial.PartTime, Dial.WeekendStaff, Dial.Owners, Dial.Stations, Dial.Places, Dial.Sessions, Dial.Items, Dial.SalesTax, Dial.IncomeTax, Dial.Stock, Dial.StartCost];

    /// <summary>Why no business can be made of it, or null.</summary>
    public static string? WhyNot(Draft draft)
    {
        if (!draft.IsBusiness || draft.IsHarmful)
        {
            return draft.IsHarmful ? "That isn’t a business What If can help with." : "Tell me what you sell or do, and where.";
        }

        var needed = new[] { Dial.Visitors, Dial.Price }.Where(d => draft.Numbers.All(n => n.Dial != d)).ToList();
        return needed.Count > 0 ? "Numbers must have " + string.Join(" and ", needed) : null;
    }

    /// <summary>Why the blocks can't carry the described business, in a sentence, or null when they can. The AI says what the business is like, and this decides.</summary>
    public static string? WhyUnfit(Draft draft)
    {
        // Every result is a sum over customers who come and pay, so without them each number would be made up
        var income = draft.Income switch
        {
            Income.EachCustomer => null,
            Income.Trading => "I can’t model money that comes from trading.",
            Income.Investments => "I can’t model money that comes from investments.",
            Income.Licences => "I can’t model money that comes from licences.",
            Income.Subscriptions => "I can’t model subscriptions.",
            Income.Commissions => "I can’t model commissions on other people’s sales.",
            Income.Adverts => "I can’t model money that comes from adverts.",
            Income.LongContracts => "I can’t model a few big contracts.",
            _ => "I can only model businesses that earn from each customer.",
        };

        if (income != null)
        {
            return income;
        }

        if (draft.Reached is not (Reached.AtAPlace or Reached.ByOrder))
        {
            return "I can only model businesses that customers come to or order from.";
        }

        var mode = Enum.IsDefined(draft.Mode) ? draft.Mode : Mode.Counter;
        return IsMore(draft.CustomersADay, Dial.Visitors) || IsMore(draft.PeopleAtWork, Dial.Staff) ? "I can’t model a business this big." : null;

        bool IsMore(double value, Dial dial) => !double.IsFinite(value) || value > Dials.Of(dial, mode).Most;
    }

    public static Business Make(Draft draft, string words, DateOnly today)
    {
        var mode = Enum.IsDefined(draft.Mode) ? draft.Mode : Mode.Counter;
        var (from, to) = Season(draft, today);
        var opens = Math.Clamp((int)Math.Round((double.IsFinite(draft.Opens) ? draft.Opens : 9) * 60), 0, 23 * 60);
        var closes = (int)Math.Round((double.IsFinite(draft.Closes) ? draft.Closes : 17) * 60);
        closes = closes <= opens ? closes + 1440 : closes;
        closes = Math.Clamp(closes, opens + 60, Math.Min(opens + 1440, 30 * 60));
        var hours = Known(draft.HoursQuote, words);

        // Guests sleep there day and night, but nobody is paid for all those hours
        if (mode == Mode.Stays && hours.Basis == Basis.Guess && closes - opens > LongestShift)
        {
            (opens, closes) = (9 * 60, 17 * 60);
        }

        IReadOnlyList<bool> openOn = [draft.IsOpenSunday, draft.IsOpenMonday, draft.IsOpenTuesday, draft.IsOpenWednesday, draft.IsOpenThursday, draft.IsOpenFriday, draft.IsOpenSaturday];
        var dials = Numbers(draft, mode, words);
        var latitude = double.IsFinite(draft.Latitude) ? Math.Clamp(draft.Latitude, -85, 85) : 50;

        return new Business
        {
            Name = Short(draft.Name, LongestName) is { Length: > 0 } name ? name : "Your business",
            Mode = mode,
            Session = Nouns.Session(draft.Session),
            Bought = Nouns.Start(draft.Bought),
            Look = new Look(draft.Premises, draft.Ground, draft.Goods, draft.Awning, draft.Wall).Fit(mode, draft.Trade),
            Currency = Money.Of(draft.Currency).Code,
            Town = Short(draft.Town, LongestTown),
            From = from,
            To = to,
            Season = Known(draft.SeasonQuote, words),
            OpenOn = openOn.Any(o => o) ? openOn : [true, true, true, true, true, true, true],
            Opens = opens,
            Closes = closes,
            Hours = hours,
            Crowd = draft.Crowd,
            Dials = dials,
            Anchor = new Anchor(dials[Dial.Price].Value, opens, closes),
            Climate = Climate.Guess(latitude),
        };
    }

    private static Dictionary<Dial, Assumption> Numbers(Draft draft, Mode mode, string words)
    {
        var dials = new Dictionary<Dial, Assumption>();

        foreach (var number in draft.Numbers)
        {
            if (!Dials.For(mode).Contains(number.Dial) || dials.ContainsKey(number.Dial) || Dials.Allowed(number.Dial, mode, number.Value) is not { } value)
            {
                continue;
            }

            if (number.Quote.Length > 0 && Quotes.Gives(number.Quote, value, words, Counts.Contains(number.Dial)))
            {
                dials[number.Dial] = Assumption.Said(value, Short(number.Quote, LongestQuote));
                continue;
            }

            var room = MayBeSure.Contains(number.Dial) ? 0 : Math.Abs(value) * SurestGuess;
            var low = Dials.Allowed(number.Dial, mode, Math.Min(number.Low, value - room)) ?? value;
            var high = Dials.Allowed(number.Dial, mode, Math.Max(number.High, value + room)) ?? value;
            dials[number.Dial] = Assumption.Guess(value, low, high);
        }

        // What nobody mentioned is on a card as well, as a guess
        foreach (var dial in Dials.For(mode).Where(d => !dials.ContainsKey(d)))
        {
            var usual = Dials.Of(dial, mode).Default;
            dials[dial] = Assumption.Guess(usual, usual, usual);
        }

        TidyStaff(dials, mode);
        Caution.Apply(dials, mode, draft.Trade);
        return dials;
    }

    private static void TidyStaff(Dictionary<Dial, Assumption> dials, Mode mode)
    {
        var (staff, owners, partTime) = (dials[Dial.Staff], dials[Dial.Owners], dials[Dial.PartTime]);

        // "Me and one part-timer" are two, also when the draft counts only one of them
        if (partTime.Basis == Basis.Said && staff.Value < owners.Value + partTime.Value)
        {
            staff = Assumption.Said(Dials.Allowed(Dial.Staff, mode, owners.Value + partTime.Value) ?? staff.Value, partTime.Note);
            dials[Dial.Staff] = staff;
        }

        // Who said how many work has not left anybody out
        if (staff.Basis == Basis.Said && dials[Dial.WeekendStaff].Basis == Basis.Guess)
        {
            dials[Dial.WeekendStaff] = Assumption.Guess(0, 0, 0);
        }

        if (owners.Value > staff.Value)
        {
            dials[Dial.Owners] = staff;
        }

        if (partTime.Basis == Basis.Guess && partTime.Value > staff.Value - dials[Dial.Owners].Value)
        {
            dials[Dial.PartTime] = Assumption.Guess(0, 0, 0);
        }
    }

    /// <summary>The next season that isn't over yet. One without real dates is a whole year.</summary>
    private static (DateOnly From, DateOnly To) Season(Draft draft, DateOnly today)
    {
        var year = new DateOnly(today.Year + 1, 1, 1);

        if (Day(today.Year, draft.FromMonth, draft.FromDay) is not { } from || Day(today.Year, draft.ToMonth, draft.ToDay) is not { } to)
        {
            return (year, year.AddYears(1).AddDays(-1));
        }

        to = to < from ? Day(today.Year + 1, draft.ToMonth, draft.ToDay)!.Value : to;

        if (to.DayNumber - from.DayNumber >= 360)
        {
            return (year, year.AddYears(1).AddDays(-1));
        }

        return from < today ? (Day(from.Year + 1, draft.FromMonth, draft.FromDay)!.Value, Day(to.Year + 1, draft.ToMonth, draft.ToDay)!.Value) : (from, to);
    }

    /// <summary>A day of a year, or null. The last day of a month is taken when there are fewer.</summary>
    public static DateOnly? Day(int year, int month, int day) => month is >= 1 and <= 12 && day is >= 1 and <= 31 ? new DateOnly(year, month, Math.Min(day, DateTime.DaysInMonth(year, month))) : null;

    private static Assumption Known(string quote, string words) => Quotes.IsIn(quote, words) ? Assumption.Said(0, Short(quote, LongestQuote)) : new Assumption(0, 0, 0, Basis.Guess);

    private static string Short(string? text, int longest)
    {
        var line = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim('"', '«', '»', '“', '”');
        return line.Length <= longest ? line : line[..longest].TrimEnd();
    }
}
