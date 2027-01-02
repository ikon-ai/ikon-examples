/// <summary>Offers and requirements that the tests share.</summary>
public static class Some
{
    private static readonly DocLimits Loose = new(Least: 1);

    public static Doc Doc(string text, string name = "Offer", string id = "d1") => Layout.FromText(id, name, text, Loose);

    public static Indexed Indexed(string text, string name = "Offer", string id = "d1") => new(Doc(text, name, id));

    public static Offer Offer(string text, string name = "Offer", string id = "d1") => new(Doc(text, name, id));

    public static string SampleText(string path) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "samples", Path.GetFileName(path)));

    public static Offer Sample(Sample sample) => new(Layout.FromText(sample.Id, sample.Name, SampleText(sample.Path)));

    public static IReadOnlyList<Offer> Shelf { get; } = [.. Samples.All.Select(Sample)];

    /// <summary>The ready comparison, put together as the app does at its start.</summary>
    public static Table SampleTable(Terms? terms = null)
    {
        var board = Board.Empty with { Requirements = Samples.Requirements, Terms = terms ?? Samples.Terms };

        foreach (var sample in Samples.All)
        {
            board = board.With(sample.Id, Samples.Requirements, Draft.Read(SampleText(sample.Claims), isEnded: true));
        }

        return Table.Of(board, Shelf);
    }

    public static Requirement Req(string text, Kind kind, int weight = 1, bool isMust = false, string unit = "", decimal? limit = null) => Requirements.Tidy(text, kind, weight, isMust, unit, limit)!;

    /// <summary>A short set of house rules with numbers, a date and names in it.</summary>
    public const string House = """
        # House rules

        ## Leave

        Full-time employees earn 25 days of paid annual leave in each calendar year. Up to five unused days may be carried over, and they must be taken by 31 March.

        ## Deliveries

        The Supplier pays a penalty of 0.5% of the value of the late goods for each working day of delay, up to a maximum of 10% of that value.

        Invoices are paid within 45 days. Orders over 10 000 euros need the signature of Marta Lindqvist.

        ## Safety

        Only trained staff may enter the battery room. The eye-wash station is tested every Monday.
        """;
}
