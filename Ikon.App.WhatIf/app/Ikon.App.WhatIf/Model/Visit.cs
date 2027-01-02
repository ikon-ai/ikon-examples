/// <summary>How somebody's visit ended.</summary>
public enum Fate
{
    Served,

    /// <summary>Saw the line and didn't join it.</summary>
    WalkedOn,

    /// <summary>Waited and left.</summary>
    GaveUp,

    SoldOut,

    /// <summary>No seat, no place in the class, no room for the night.</summary>
    NoPlace,

    /// <summary>Still waiting when the season ended.</summary>
    Unfinished,
}

/// <summary>One person's visit, as it is shown on the watched day. Times are minutes from that day's midnight, and may lie before or after the day.</summary>
/// <param name="Leaves">When they go. For somebody who is served, after eating or sleeping there.</param>
/// <param name="Server">Who serves them, or -1.</param>
/// <param name="Place">Their seat, mat or room, or -1.</param>
/// <param name="Who">Their seed, which also decides what they look like.</param>
public readonly record struct Visit(double Arrives, double Starts, double Ends, double Leaves, int Server, int Place, Fate Fate, long Paid, ulong Who);

/// <param name="LongestLine">For stays the places that are taken, and for orders the ones still waiting at the end of the day.</param>
/// <param name="Waited">Minutes, all served customers together.</param>
/// <param name="Till">What customers paid, sales tax included.</param>
/// <param name="Result">What is left of the day before the tax on the profit, with the day's part of the rent and the bills.</param>
public readonly record struct DayResult(DateOnly Date, bool IsOpen, DayWeather Weather, int Came, int Served, int WalkedOn, int GaveUp, int SoldOut, int NoPlace, int LongestLine, double Waited, long Till, long Result)
{
    public int Lost => WalkedOn + GaveUp + SoldOut + NoPlace;
}

/// <summary>Where the money went, in the smallest unit of the currency.</summary>
/// <param name="Start">This season's part of what was paid once.</param>
public sealed record Ledger(long Till, long SalesTax, long Goods, long Wages, long Rent, long Other, long Start, long IncomeTax)
{
    public long BeforeTax => Till - SalesTax - Goods - Wages - Rent - Other - Start;

    public long Result => BeforeTax - IncomeTax;
}

public sealed class SeasonResult(DayResult[] days, Ledger ledger, double ownerHours, IReadOnlyList<Visit> watched)
{
    public IReadOnlyList<DayResult> Days => days;

    public Ledger Ledger => ledger;

    /// <summary>Hours that the owners worked without a wage, all of them together.</summary>
    public double OwnerHours => ownerHours;

    /// <summary>The visits of the day that was asked for.</summary>
    public IReadOnlyList<Visit> Watched => watched;

    public int Came { get; } = days.Sum(d => d.Came);

    public int Served { get; } = days.Sum(d => d.Served);

    public int Lost { get; } = days.Sum(d => d.Lost);

    /// <summary>Orders that nobody had done yet when the season ended.</summary>
    public int Unfinished => Came - Served - Lost;

    /// <summary>The usual wait of somebody who was served, in minutes.</summary>
    public double Wait => Served == 0 ? 0 : days.Sum(d => d.Waited) / Served;

    public int LongestLine { get; } = days.Max(d => d.LongestLine);
}
