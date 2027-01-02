/// <summary>Says numbers, days and times the way they stand on the page.</summary>
public static class Words
{
    private static readonly CultureInfo English = CultureInfo.InvariantCulture;

    public static string Number(double value) => Math.Abs(value) >= 100 ? value.ToString("#,0", English) : value.ToString("0.##", English);

    public static string Clock(int minutes) => $"{minutes / 60 % 24}:{minutes % 60:00}";

    public static string Date(DateOnly date) => date.ToString("d MMMM", English);

    public static string ShortDate(DateOnly date) => date.ToString("ddd d MMM", English);

    public static string Month(int month) => English.DateTimeFormat.GetMonthName(month);

    /// <summary>"all July", "every weekend in June and July", "from 3 July to 9 July" or "all season".</summary>
    public static string Span(Twist twist, DateOnly first, DateOnly last)
    {
        var (from, to) = (twist.From, twist.To);
        var isAll = from <= first && to >= last;
        var often = Often(twist);

        if (isAll)
        {
            return often.Length > 0 ? often : last.DayNumber - first.DayNumber >= 299 ? "all year" : "all season";
        }

        if (from.Day == 1 && to.AddDays(1).Day == 1 && to.DayNumber - from.DayNumber < 366)
        {
            var next = from.AddMonths(1);
            var months = from.Month == to.Month ? Month(from.Month) : next.Month == to.Month ? $"{Month(from.Month)} and {Month(to.Month)}" : $"{Month(from.Month)} to {Month(to.Month)}";
            return often.Length > 0 ? $"{often} in {months}" : $"all {months}";
        }

        var when = from == to ? $"on {Date(from)}" : $"from {Date(from)} to {Date(to)}";
        return often.Length > 0 ? $"{often} {when}" : when;
    }

    /// <summary>"every weekend", "every other Monday", or empty for every day.</summary>
    private static string Often(Twist twist)
    {
        var every = twist.Every switch { <= 1 => "every", 2 => "every other", var n => $"every {n}{(n == 3 ? "rd" : "th")}" };

        if (twist.Weekdays == 0)
        {
            return twist.Every <= 1 ? "" : $"{every} day";
        }

        var days = Week.Where(d => (twist.Weekdays & 1 << (int)d) != 0).ToList();
        var name = twist.Weekdays == Twist.Weekend ? "weekend" : days is [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday] ? "weekday" : string.Join(" and ", days.Select(d => English.DateTimeFormat.GetDayName(d)));
        return days.Count == 7 ? twist.Every <= 1 ? "" : $"{every} week" : $"{every} {name}";
    }

    private static readonly DayOfWeek[] Week = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];

    public static string Days(IReadOnlyList<bool> openOn)
    {
        var open = Week.Where(d => openOn[(int)d]).ToList();

        if (open.Count is 7 or 0)
        {
            return open.Count == 7 ? "every day" : "never";
        }

        var first = Array.IndexOf(Week, open[0]);
        var isRow = open.Select((d, i) => Array.IndexOf(Week, d) == first + i).All(same => same);
        return isRow && open.Count > 2 ? $"{Short(open[0])} to {Short(open[^1])}" : string.Join(", ", open.Select(Short));

        static string Short(DayOfWeek day) => English.DateTimeFormat.GetAbbreviatedDayName(day);
    }

    /// <summary>What happened to the ones who paid nothing, as it stands after a number.</summary>
    public static string LostOnes(Mode mode, long count = 0) => mode switch
    {
        Mode.Orders => count == 1 ? "order was cancelled" : "orders were cancelled",
        Mode.Stays or Mode.Classes => $"{(count == 1 ? "person" : "people")} found no free place",
        _ => $"{(count == 1 ? "person" : "people")} left without buying",
    };

    /// <summary>What stands on a dial's card, in the business's own words.</summary>
    public static string Name(Dial dial, Business business) => dial == Dial.StartCost && business.Bought.Length > 0 ? $"Paid once for {business.Bought}" : InItsWords(Dials.Of(dial, business.Mode).Name, business);

    public static string ShortName(Dial dial, Business business) => InItsWords(ShortName(dial, business.Mode), business);

    /// <summary>The names say "session" where a business has a word of its own.</summary>
    private static string InItsWords(string name, Business business)
    {
        var many = Nouns.Many(business.Session);

        if (business.Climate.IsSnowy(business.From, business.To))
        {
            name = name.Replace("it rains", "it snows", StringComparison.Ordinal).Replace("in rain", "in snow", StringComparison.Ordinal);
        }

        return name.Replace("Sessions", char.ToUpperInvariant(many[0]) + many[1..], StringComparison.Ordinal).Replace("session", business.Session, StringComparison.Ordinal);
    }

    private static string ShortName(Dial dial, Mode mode) => dial switch
    {
        Dial.Visitors => mode == Mode.Orders ? "Orders a day" : mode == Mode.Stays ? "Requests a day" : mode == Mode.Classes ? "People for each session" : "Customers a day",
        Dial.RainKeeps => "Stay away in rain",
        Dial.WarmBrings => "More on a warm day",
        Dial.WeekendBrings => "More at weekends",
        Dial.PriceSense => "Fewer at a higher price",
        Dial.Items => "Bought by one",
        Dial.ServeMinutes => mode == Mode.Orders ? "Work on an order" : "Time to serve",
        Dial.Patience => "Patience",
        Dial.Staff => "People working",
        Dial.WeekendStaff => "Extra at weekends",
        Dial.PartTime => "Part time",
        Dial.Owners => "Working without a wage",
        Dial.Stations => "Served at once",
        Dial.SitShare => "Want a seat",
        Dial.StayLength => mode == Mode.Stays ? "Nights" : mode == Mode.Classes ? "Length of each session" : "Time they stay",
        Dial.GoodsCost => mode == Mode.Stays ? "Costs of each night" : mode == Mode.Classes ? "Costs for each person" : "Goods and supplies",
        Dial.Stock => "Ready each day",
        Dial.Wage => "Wage",
        Dial.Rent => "Rent",
        Dial.OtherCosts => "Other bills",
        Dial.StartCost => "To get started",
        Dial.Life => "Years for the starting cost",
        Dial.SalesTax => "Sales tax",
        Dial.IncomeTax => "Tax on profit",
        _ => Dials.Of(dial, mode).Name,
    };

    /// <summary>A dial's value with its unit.</summary>
    public static string Of(Dial dial, Business business) => Of(dial, business, business[dial]);

    public static string Of(Dial dial, Business business, double value) => dial switch
    {
        Dial.Stock when value == 0 => "as needed",
        Dial.Stations when value >= 40 => "no limit",
        _ => Dials.Of(dial, business.Mode).Unit switch
        {
            Unit.Money => business.Money.Exact(business.Money.ToSmall(value)),
            Unit.Percent => $"{Number(value)}%",
            Unit.Minutes => Minutes(value),
            Unit.Days => value == 1 ? "1 day" : $"{Number(value)} days",
            Unit.Years => value == 1 ? "1 year" : $"{Number(value)} years",
            Unit.Nights => value == 1 ? "1 night" : $"{Number(value)} nights",
            _ => Number(value),
        },
    };

    public static string Minutes(double value) => value switch
    {
        < 1 => $"{Math.Round(value * 60).ToString("0", English)} s",
        < 120 => $"{(value < 10 ? Math.Round(value, 1) : Math.Round(value)).ToString("0.#", English)} min",
        < 2880 => $"{(value / 60).ToString("0.#", English)} h",
        _ => $"{(value / 1440).ToString("0.#", English)} days",
    };
}
