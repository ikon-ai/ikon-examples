/// <summary>The pair of versions that comes with the app, already compared when the page opens.</summary>
public static class Samples
{
    public const string OldName = "Supply agreement, March";
    public const string NewName = "Supply agreement, June";
    public const string OldPath = "samples/supply-v1.txt";
    public const string NewPath = "samples/supply-v2.txt";

    /// <summary>What was written about its changes, once, by hand. It is checked like anything a model writes, so a sentence that the versions no longer bear out is not shown.</summary>
    public const string NotesPath = "samples/supply-notes.txt";

    public static IReadOnlyList<string> Questions { get; } = ["Why does this matter?", "What exactly is different?", "Who gains from this?"];
}
