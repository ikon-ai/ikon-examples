/// <summary>An offer that comes with the app.</summary>
/// <param name="Path">Where its text is among the app's private files.</param>
/// <param name="Claims">Where the findings for the ready requirements are, written as a model writes them and proven by the same code.</param>
public sealed record Sample(string Id, string Name, string Path, string Claims);

/// <summary>The comparison that the first page shows: a request for 40 laptops with three years of support, and three offers from invented companies.
/// One hides a yearly fee in its terms, one names no delivery date, and one quotes in pounds with VAT.</summary>
public static class Samples
{
    public static IReadOnlyList<Sample> All { get; } =
    [
        new("sample-kestrel", "Kestrel Systems", "samples/kestrel.txt", "samples/kestrel.claims.txt"),
        new("sample-bramhall", "Bramhall & Pike", "samples/bramhall.txt", "samples/bramhall.claims.txt"),
        new("sample-sandvall", "Sandvall IT", "samples/sandvall.txt", "samples/sandvall.claims.txt"),
    ];

    public static Terms Terms { get; } = new(Quantity: 40, Months: 36, Currency: "EUR");

    public static IReadOnlyList<Requirement> Requirements { get; } = global::Requirements.Tidy(
    [
        global::Requirements.Tidy("Total cost of 40 laptops with support", Kind.Price, 5, false, "", null),
        global::Requirements.Tidy("Delivery date", Kind.Date, 3, false, "", null),
        global::Requirements.Tidy("Warranty", Kind.Higher, 2, false, "months", null),
        global::Requirements.Tidy("Memory", Kind.Higher, 1, true, "GB", 16m),
        global::Requirements.Tidy("On-site repair on the next business day", Kind.YesNo, 3, false, "", null),
        global::Requirements.Tidy("Payment term", Kind.Higher, 1, false, "days", null),
    ]);

    public static Sample? Of(string? id) => All.FirstOrDefault(s => s.Id == id);
}
