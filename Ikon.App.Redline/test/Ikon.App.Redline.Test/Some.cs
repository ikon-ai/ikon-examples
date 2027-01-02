/// <summary>Contracts that the tests share.</summary>
public static class Some
{
    private static readonly SourceLimits Loose = new(Least: 1);

    public static Source Version(string text, string name = "Contract") => Reading.FromText(name, text, Loose);

    public static Comparison Compared(string before, string after) => Align.Run(Version(before), Version(after));

    public static string SampleText(string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "samples", file));

    public static Comparison Sample { get; } = Align.Run(Version(SampleText("supply-v1.txt")), Version(SampleText("supply-v2.txt")));

    /// <summary>The pair of the comparison whose clause carries this label in the old version.</summary>
    public static Pair Old(this Comparison compared, string label) => compared.Pairs.Single(p => p.Old >= 0 && compared.Old[p.Old].Label == label && compared.Old[p.Old].Number.Length > 0);

    public static Pair New(this Comparison compared, string label) => compared.Pairs.Single(p => p.New >= 0 && compared.New[p.New].Label == label && compared.New[p.New].Number.Length > 0);

    /// <summary>What a sentence about a change of words is checked against.</summary>
    public static Ground Ground(string before, string after, string beside = "", params string[] names) =>
        new(before, after, before.Length > 0 && after.Length > 0 ? Words.Diff(before, after) : null, beside, names.Select(Figures.Key).ToHashSet());
}
