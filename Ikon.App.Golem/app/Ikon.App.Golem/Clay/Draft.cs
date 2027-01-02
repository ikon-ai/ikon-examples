/// <summary>What can be read of a figure while the AI is still writing it.</summary>
/// <param name="Lines">Only whole lines.</param>
public sealed partial record Draft(string Name, string Paper, string Face, IReadOnlyList<string> Lines)
{
    /// <param name="json">The beginning of the AI's answer, cut anywhere.</param>
    public static Draft Of(string json)
    {
        var start = Parts().Match(json);
        var lines = start.Success ? Text().Matches(json[(start.Index + start.Length)..]).Select(m => Plain(m.Groups[1].Value)).ToList() : [];
        return new Draft(Field(json, "Name"), Field(json, "Paper"), Field(json, "Face"), lines);
    }

    private static string Field(string json, string name) => Regex.Match(json, $"\"{name}\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"") is { Success: true } m ? Plain(m.Groups[1].Value) : "";

    private static string Plain(string text) => JsonSerializer.Deserialize<string>($"\"{text}\"") ?? "";

    [GeneratedRegex("\"Parts\"\\s*:\\s*\\[")]
    private static partial Regex Parts();

    // Each match starts where the one before it ended, so the end of the list ends the lumps
    [GeneratedRegex("\\G[\\s,]*\"((?:[^\"\\\\]|\\\\.)*)\"")]
    private static partial Regex Text();
}
