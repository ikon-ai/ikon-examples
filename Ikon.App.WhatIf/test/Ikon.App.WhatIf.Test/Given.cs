/// <summary>Businesses to try things on.</summary>
public static class Given
{
    private static readonly Climate Steady = new([.. Enumerable.Repeat(0.3, 12)], [.. Enumerable.Repeat(18.0, 12)], 3, 0.2, Basis.Guess);

    public static readonly bool[] EveryDay = [true, true, true, true, true, true, true];

    /// <summary>An ice cream kiosk with two people, open from June to August.</summary>
    public static Business Kiosk(params (Dial Dial, double Value)[] dials) => Make(Mode.Counter, new DateOnly(2027, 6, 1), new DateOnly(2027, 8, 31), 11 * 60, 20 * 60,
    [
        (Dial.Visitors, 220), (Dial.Price, 3.5), (Dial.PriceSense, 8), (Dial.ServeMinutes, 3), (Dial.Patience, 8), (Dial.Staff, 2), (Dial.Owners, 2), (Dial.GoodsCost, 1.1),
        (Dial.Rent, 900), (Dial.OtherCosts, 250), (Dial.Wage, 16), (Dial.SalesTax, 14), (Dial.IncomeTax, 20), (Dial.RainKeeps, 60), (Dial.WarmBrings, 25), (Dial.WeekendBrings, 40), .. dials,
    ]);

    /// <summary>Nothing but a line: people come evenly all day and night, wait for ever, and neither weather nor weekend matters.</summary>
    public static Business Line(double perHour, double minutes, int servers) => Make(Mode.Counter, new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 1), 0, 1440,
    [
        (Dial.Visitors, perHour * 24), (Dial.ServeMinutes, minutes), (Dial.Patience, 1e9), (Dial.Staff, servers), (Dial.Price, 1), (Dial.RainKeeps, 0), (Dial.WarmBrings, 0), (Dial.WeekendBrings, 0),
    ]);

    public static Business Make(Mode mode, DateOnly from, DateOnly to, int opens, int closes, params (Dial Dial, double Value)[] dials)
    {
        var known = new Dictionary<Dial, Assumption>();

        foreach (var (dial, value) in dials)
        {
            known[dial] = Assumption.Said(value);
        }

        return new Business
        {
            Name = "Test",
            Mode = mode,
            Look = new Look(Premises.Kiosk, Ground.Beach, Goods.IceCream, 0, 0).Fit(mode),
            Currency = "EUR",
            From = from,
            To = to,
            OpenOn = EveryDay,
            Opens = opens,
            Closes = closes,
            Crowd = CrowdShape.Even,
            Dials = known,
            Anchor = new Anchor(known.GetValueOrDefault(Dial.Price)?.Value ?? 0, opens, closes),
            Climate = Steady,
        };
    }
}
