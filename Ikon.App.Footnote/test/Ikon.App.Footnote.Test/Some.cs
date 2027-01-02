/// <summary>Documents that the tests share.</summary>
public static class Some
{
    private static readonly DocLimits Loose = new(Least: 1);

    public static Doc Doc(string text, string name = "Rules", string id = "d1") => Layout.FromText(id, name, text, Loose);

    public static Indexed Indexed(string text, string name = "Rules", string id = "d1") => new(Doc(text, name, id));

    public static Doc Sample(Sample sample) => Layout.FromText(sample.Id, sample.Name, File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "samples", Path.GetFileName(sample.Path))));

    public static IReadOnlyList<Indexed> Shelf { get; } = [.. Samples.All.Select(s => new Indexed(Sample(s)))];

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

    public static Checker Checker(string question, IReadOnlyList<Indexed> shelf) => new(question, [.. shelf.SelectMany(d => d.Passages)], shelf);
}
