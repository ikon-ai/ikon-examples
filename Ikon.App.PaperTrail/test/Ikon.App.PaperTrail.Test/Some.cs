/// <summary>Receipts for the tests, each right unless a test makes it wrong.</summary>
public static class Some
{
    public static readonly DateOnly Today = new(2026, 12, 23);

    /// <summary>A café receipt with prices that include 12 % VAT, bought on a Tuesday, that adds up.</summary>
    public static Reading Cafe => new("Brygga Kaffe", "SE556913340701", "2026-12-15", "SEK", true, Categories.Meals,
        [
            new ReadLine("Cappuccino", "2", "42.00", "84.00", "12", false),
            new ReadLine("Cheese sandwich", "1", "68.00", "68.00", "12", false),
        ],
        "", [new ReadVat("12", "135.71", "16.29")], "152.00");

    /// <summary>An invoice with prices before VAT at 25 %, that adds up.</summary>
    public static Reading Invoice => new("Nordlager AB", "SE556000111201", "2026-12-14", "EUR", false, Categories.Office,
        [
            new ReadLine("Paper A4, box", "3", "12.50", "37.50", "25", false),
            new ReadLine("Toner", "1", "40.00", "40.00", "25", false),
        ],
        "77.50", [new ReadVat("25", "77.50", "19.38")], "96.88");

    public static Receipt Of(Reading read, params (string Key, string Value)[] fixes) => new("r", read, fixes.ToDictionary(f => f.Key, f => f.Value));

    public static IReadOnlyList<Finding> Audit(Reading read, params (string Key, string Value)[] fixes) => global::Audit.Check(Of(read, fixes).Figures(), Today);

    public static IReadOnlyList<Breach> Policy(Reading read, params Earlier[] before) => global::Policy.Check(Of(read).Figures(), Today, before);
}
