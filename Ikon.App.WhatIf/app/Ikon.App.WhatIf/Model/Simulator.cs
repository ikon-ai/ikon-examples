/// <summary>
/// Runs a season of a business, customer by customer. The same business and seed always give the same season.
/// Each kind of business has its own part: Simulator.Counter.cs, Simulator.Classes.cs, Simulator.Stays.cs and Simulator.Orders.cs.
/// </summary>
public sealed partial class Simulator
{
    private const int MostPerHour = 4000;
    private const int PeopleKind = 13;

    private readonly Business _business;
    private readonly ulong _people;
    private readonly DayWeather[] _weather;
    private readonly DayResult[] _days;
    private readonly int _watch;
    private readonly List<Visit> _visits = [];
    private readonly double[] _minutes = new double[MostPerHour];
    private readonly ulong[] _whos = new ulong[MostPerHour];

    private readonly double[] _perHour;
    private readonly double _demand;
    private readonly long _price;
    private readonly long _goods;
    private readonly long _wage;
    private readonly double _salesTax;
    private readonly int _staff;
    private readonly int _partTime;
    private readonly int _weekendStaff;
    private readonly int _owners;
    private readonly double _spread;
    private readonly bool _isPatienceEqual;

    // Of the day that is being run
    private int _came, _served, _walkedOn, _gaveUp, _soldOut, _noPlace, _longest;
    private double _waited, _paidMinutes, _overtime;
    private long _till, _tax, _bought;

    // Of the season
    private long _allTax, _allGoods, _allWages;
    private double _ownerMinutes;

    private Simulator(Business business, ulong seed, int watch, double spread, bool isPatienceEqual)
    {
        _business = business;
        _people = Chance.Mix(seed, PeopleKind);
        _weather = Weather.Of(business, seed);
        _days = new DayResult[_weather.Length];
        _watch = watch;
        _spread = spread;
        _isPatienceEqual = isPatienceEqual;
        var (from, to) = business.Mode == Mode.Orders ? (0, 1440) : (business.Anchor.Opens, business.Anchor.Closes);
        _perHour = Crowd.PerHour(business.Crowd, business[Dial.Visitors], from, to);
        _demand = PriceEffect(business);
        _price = business.Money.ToSmall(business[Dial.Price]);
        _goods = business.Money.ToSmall(business[Dial.GoodsCost]);
        _wage = business.Money.ToSmall(business[Dial.Wage] * (1 + business[Dial.SideCosts] / 100));
        _salesTax = business[Dial.SalesTax] / 100;
        _staff = (int)business[Dial.Staff];
        _partTime = (int)business[Dial.PartTime];
        _weekendStaff = (int)business[Dial.WeekendStaff];
        _owners = (int)business[Dial.Owners];
    }

    /// <param name="watch">The day, counted from the first one, whose visits are wanted.</param>
    /// <param name="spread">How much the time to serve differs: 0 is always the same, 1 is exponential.</param>
    /// <param name="isPatienceEqual">Everybody waits exactly as long as the dial says.</param>
    public static SeasonResult Run(Business business, ulong seed, int watch = -1, double spread = 0.5, bool isPatienceEqual = false) => new Simulator(business, seed, watch, spread, isPatienceEqual).Run();

    /// <summary>How many times as many people come at this price as at the one their number was told for.</summary>
    private static double PriceEffect(Business business)
    {
        var (price, usual) = (business[Dial.Price], business.Anchor.Price);

        if (usual <= 0 || price <= 0)
        {
            return 1;
        }

        // The dial says what a rise of a tenth does. Two such rises do it twice
        var steps = Math.Log(price / usual) / Math.Log(1.1);
        return Math.Clamp(Math.Pow(1 - Math.Min(business[Dial.PriceSense], 95) / 100, steps), 0, 4);
    }

    private SeasonResult Run()
    {
        switch (_business.Mode)
        {
            case Mode.Classes:
                RunDays(RunClasses);
                break;
            case Mode.Stays:
                RunStays();
                break;
            case Mode.Orders:
                RunOrders();
                break;
            default:
                RunDays(RunCounter);
                break;
        }

        return Close();
    }

    private void RunDays(Action<int> run)
    {
        for (var day = 0; day < _days.Length; day++)
        {
            Begin();

            if (IsOpen(day))
            {
                run(day);
            }

            End(day);
        }
    }

    private bool IsOpen(int day)
    {
        var date = _business.From.AddDays(day);

        if (day < 0 || day >= _days.Length || !_business.OpenOn[(int)date.DayOfWeek])
        {
            return false;
        }

        foreach (var twist in _business.Twists)
        {
            if (twist.Kind == TwistKind.Closed && twist.Covers(date))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsWeekend(DateOnly date) => date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    private int StaffOn(int day) => StaffOn(_business.From.AddDays(day), _staff, _partTime, _owners, _weekendStaff);

    /// <summary>How many work on a day that is open.</summary>
    public static int StaffOn(Business b, DateOnly date) => StaffOn(date, (int)b[Dial.Staff], (int)b[Dial.PartTime], (int)b[Dial.Owners], (int)b[Dial.WeekendStaff]);

    private static int StaffOn(DateOnly date, int staff, int partTime, int owners, int weekendStaff)
    {
        // Goes by the date, so that another season or a closed day doesn't move anybody's days. An owner who works part time is not modelled
        var away = date.DayNumber % 2 == 0 ? 0 : Math.Min(partTime, Math.Max(0, staff - owners));
        return Math.Max(1, staff - away) + (IsWeekend(date) ? weekendStaff : 0);
    }

    /// <summary>How many times as many people come as on an ordinary day.</summary>
    private double Busy(int day)
    {
        var date = _business.From.AddDays(day);
        var weather = _weather[day];
        var busy = _demand;

        if (weather.IsRainy)
        {
            busy *= 1 - _business[Dial.RainKeeps] / 100;
        }

        busy *= Math.Clamp(1 + _business[Dial.WarmBrings] / 100 * weather.Unusual / 5, 0.1, 3);

        if (IsWeekend(date))
        {
            busy *= 1 + _business[Dial.WeekendBrings] / 100;
        }

        foreach (var twist in _business.Twists)
        {
            if (twist.Kind == TwistKind.Crowd && twist.Covers(date))
            {
                busy *= Math.Max(0, twist.Factor);
            }
        }

        return busy;
    }

    private ulong HourSeed(int day, int hour) => Chance.Mix(Chance.Mix(_people, _business.From.DayNumber + day), hour);

    private double Service(ulong who, double usual) => usual * (1 - _spread + _spread * Chance.Exponential(who, Draw.Service));

    /// <summary>What one customer buys. Between two whole numbers, some buy the smaller and some the larger one.</summary>
    private static int ItemsOf(ulong who, double usual)
    {
        var whole = (int)Math.Floor(usual);
        return whole + (Chance.Unit(who, Draw.Items) < usual - whole ? 1 : 0);
    }

    private long Sell(int items)
    {
        var paid = _price * items;
        _till += paid;

        // The tax is a part of what is paid, and is rounded on each receipt
        _tax += (long)Math.Round(paid * _salesTax / (1 + _salesTax), MidpointRounding.AwayFromZero);
        return paid;
    }

    private void Lose(Fate fate)
    {
        switch (fate)
        {
            case Fate.WalkedOn:
                _walkedOn++;
                break;
            case Fate.GaveUp:
                _gaveUp++;
                break;
            case Fate.SoldOut:
                _soldOut++;
                break;
            case Fate.NoPlace:
                _noPlace++;
                break;
        }
    }

    private void Begin()
    {
        (_came, _served, _walkedOn, _gaveUp, _soldOut, _noPlace, _longest) = (0, 0, 0, 0, 0, 0, 0);
        (_waited, _paidMinutes, _overtime) = (0, 0, 0);
        (_till, _tax, _bought) = (0, 0, 0);
    }

    private void End(int day)
    {
        var staff = StaffOn(day);
        var owners = Math.Min(_owners, staff);

        // Hours after closing are shared like the others
        var minutes = _paidMinutes * staff + _overtime;
        var wages = (long)Math.Round(minutes / 60 * _wage * (staff - owners) / staff, MidpointRounding.AwayFromZero);
        var goods = _bought * _goods;
        _ownerMinutes += minutes * owners / staff;
        _allTax += _tax;
        _allGoods += goods;
        _allWages += wages;
        _days[day] = new DayResult(_business.From.AddDays(day), IsOpen(day), _weather[day], _came, _served, _walkedOn, _gaveUp, _soldOut, _noPlace, _longest, _waited, _till, _till - _tax - goods - wages);
    }

    private SeasonResult Close()
    {
        var months = _business.DaysLong / (365.25 / 12);
        var money = _business.Money;
        var rent = money.ToSmall(_business[Dial.Rent] * months);
        var other = money.ToSmall(_business[Dial.OtherCosts] * months);

        // What is bought once serves for years. A business that is open for a season has one season in each of them
        var start = money.ToSmall(_business[Dial.StartCost] / _business[Dial.Life]);
        var shared = rent + other + start;
        var till = 0L;

        for (var i = 0; i < _days.Length; i++)
        {
            // The parts are rounded so that together they are the whole
            var part = (long)((Int128)shared * (i + 1) / _days.Length - (Int128)shared * i / _days.Length);
            till += _days[i].Till;
            _days[i] = _days[i] with { Result = _days[i].Result - part };
        }

        var ledger = new Ledger(till, _allTax, _allGoods, _allWages, rent, other, start, 0);
        var incomeTax = ledger.BeforeTax > 0 ? (long)Math.Round(ledger.BeforeTax * (_business[Dial.IncomeTax] / 100), MidpointRounding.AwayFromZero) : 0;
        return new SeasonResult(_days, ledger with { IncomeTax = incomeTax }, _ownerMinutes / 60, _visits);
    }
}
