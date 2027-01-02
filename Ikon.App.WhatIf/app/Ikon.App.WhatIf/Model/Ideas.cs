/// <summary>A question that a button asks, without the AI.</summary>
public sealed record Idea(string Text, Change Change);

/// <summary>What the page offers to try with a business.</summary>
public static class Ideas
{
    /// <summary>The one slider under the picture: the thing that is easiest to see.</summary>
    public static Dial Lever(Business business) => business.Mode switch
    {
        Mode.Stays => Dial.Places,
        Mode.Classes => Dial.Places,
        _ => Dial.Staff,
    };

    /// <summary>More places to stay change nothing where some are always free.</summary>
    private static bool IsNearlyFull(Business b) => b.Mode == Mode.Stays && b[Dial.Visitors] * b[Dial.StayLength] > b[Dial.Places] * 0.7;

    /// <summary>How far a slider goes, with a step that suits the number.</summary>
    public static (double Least, double Most, double Step) Reach(Dial dial, Business business)
    {
        var info = Dials.Of(dial, business.Mode);
        var value = business.Dials.TryGetValue(dial, out var known) ? Math.Max(known.Value, known.High) : info.Default;

        if (info.Unit is Unit.Percent or Unit.Years)
        {
            return (info.Least, info.Most, info.Step);
        }

        if (dial is Dial.Staff or Dial.PartTime or Dial.Owners or Dial.WeekendStaff or Dial.Stations)
        {
            return (info.Least, Math.Clamp(value < 40 ? value * 2 : 6, dial == Dial.Stations ? 4 : 5, info.Most), 1);
        }

        var step = info.Unit == Unit.Money ? NiceStep(value, business.Money.Digits) : value >= 400 ? NiceStep(value, 0) : info.Step;
        var most = Math.Ceiling(Math.Max(value * 2.5, step * 10) / step) * step;
        return (info.Least, Math.Clamp(most, info.Least + step, info.Most), step);
    }

    /// <summary>1, 2 or 5 times a power of ten, about a hundredth of the value.</summary>
    private static double NiceStep(double value, int digits)
    {
        if (value <= 0)
        {
            return 1;
        }

        var rough = value / 60;
        var power = Math.Pow(10, Math.Floor(Math.Log10(rough)));
        var nice = rough / power;
        return Math.Max(digits == 0 ? 1 : 0.05, (nice >= 5 ? 5 : nice >= 2 ? 2 : 1) * power);
    }

    public static IReadOnlyList<Idea> For(Business b)
    {
        var ideas = new List<Idea>();
        var middle = b.From.AddDays(b.DaysLong / 2);
        var month = (From: new DateOnly(middle.Year, middle.Month, 1), To: new DateOnly(middle.Year, middle.Month, DateTime.DaysInMonth(middle.Year, middle.Month)));

        if (b.Mode is Mode.Counter or Mode.Orders)
        {
            Add(new Change.OfDial(Dial.Staff, How.Add, 1, Basis.Said));

            if (b[Dial.Staff] > 1)
            {
                Add(new Change.OfDial(Dial.Staff, How.Add, -1, Basis.Said));
            }
        }

        if (b.Mode == Mode.Classes)
        {
            Add(new Change.OfDial(Dial.Sessions, How.Add, 1, Basis.Said));
        }

        if (IsNearlyFull(b))
        {
            Add(new Change.OfDial(Dial.Places, How.Add, Math.Max(1, Math.Round(b[Dial.Places] / 4)), Basis.Said));
        }

        if (b.Mode != Mode.Orders && b[Dial.RainKeeps] > 0)
        {
            Add(new Change.OfDays(new Twist(TwistKind.Rain, month.From, month.To), Basis.Said));
        }

        if (b[Dial.Price] > 0)
        {
            Add(new Change.OfDial(Dial.Price, How.Set, Dearer(b[Dial.Price], b.Money.Digits), Basis.Said));
        }

        if (b[Dial.Rent] > 0)
        {
            Add(new Change.OfDial(Dial.Visitors, How.Times, 0.75, Basis.Said));
        }

        return ideas;

        void Add(Change change) => ideas.Add(new Idea(change.Say(b), change));
    }

    /// <summary>The day on which a season is best watched: where the two versions differ most, or else a busy one.</summary>
    public static int DayToWatch(SeasonResult now, SeasonResult? then)
    {
        var days = Enumerable.Range(0, now.Days.Count).Where(d => now.Days[d].IsOpen).ToList();

        if (days.Count == 0)
        {
            return 0;
        }

        if (then == null)
        {
            // Neither the best day nor a dull one
            return days.OrderBy(d => now.Days[d].Lost).ThenBy(d => now.Days[d].Served).ElementAt((int)(days.Count * 0.85));
        }

        return days.Where(d => d < then.Days.Count).DefaultIfEmpty(days[0]).MaxBy(d => (Math.Abs(now.Days[d].Lost - then.Days[d].Lost) + Math.Abs(now.Days[d].Served - then.Days[d].Served), Math.Abs(now.Days[d].Till - then.Days[d].Till)));
    }

    /// <summary>About a fifth more, as somebody would write it on a sign.</summary>
    private static double Dearer(double price, int digits)
    {
        var wanted = price * 1.2;
        var step = wanted switch { < 2 => 0.1, < 10 => 0.5, < 50 => 1, < 200 => 5, < 1000 => 10, _ => Math.Pow(10, Math.Floor(Math.Log10(wanted)) - 1) };
        return Math.Max(Math.Round(wanted / (digits == 0 ? Math.Max(1, step) : step)) * (digits == 0 ? Math.Max(1, step) : step), price + step);
    }
}
