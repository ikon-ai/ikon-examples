/// <summary>A file that comes with the app, with a story that was drafted once and is checked against the file again every time the app starts.</summary>
public sealed record Sample(string Id, string Name, string File)
{
    public string Path => $"samples/{File}";
    public string DraftPath => $"samples/{System.IO.Path.GetFileNameWithoutExtension(File)}.json";
}

public static class Samples
{
    public static readonly IReadOnlyList<Sample> All =
    [
        new("shop", "A shop's sales", "shop-sales.csv"),
        new("survey", "A customer survey", "customer-survey.csv"),
        new("budget", "A department budget", "department-budget.csv"),
    ];

    public static Sample? Of(string id) => All.FirstOrDefault(s => s.Id == id);
}
