/// <summary>A document that comes with the app.</summary>
/// <param name="Path">Where its text is among the app's private files.</param>
public sealed record Sample(string Id, string Name, string Path);

public static class Samples
{
    public static IReadOnlyList<Sample> All { get; } =
    [
        new("sample-handbook", "Employee handbook", "samples/handbook.txt"),
        new("sample-contract", "Supply agreement", "samples/contract.txt"),
        new("sample-safety", "Warehouse safety policy", "samples/safety.txt"),
    ];

    /// <summary>The question that is already answered when the page opens. Its draft is in samples/first.txt and is checked like any other.</summary>
    public const string First = "What happens if a delivery from the supplier is late?";

    public const string FirstDraft = "samples/first.txt";

    public static IReadOnlyList<string> Questions { get; } =
    [
        First,
        "How much annual leave do I get?",
        "Who may drive a forklift?",
        "When do I need a medical certificate?",
    ];

    public static Sample? Of(string? id) => All.FirstOrDefault(s => s.Id == id);
}
