/// <summary>What can be shown of a script while it is still being written.</summary>
public sealed partial record Telling(string Title, IReadOnlyList<string> Lines)
{
    [GeneratedRegex("\"(?<name>Title|Line|Card)\"\\s*:\\s*(?<value>\"(?:[^\"\\\\]|\\\\.)*\")", RegexOptions.IgnoreCase)]
    private static partial Regex Field { get; }

    /// <param name="json">The script as far as the model has written it.</param>
    public static Telling Of(string json)
    {
        var fields = Field.Matches(json).Select(m => (Name: m.Groups["name"].Value.ToLowerInvariant(), Value: JsonSerializer.Deserialize<string>(m.Groups["value"].Value)!.Trim())).Where(f => f.Value.Length > 0).ToList();
        return new Telling(fields.FirstOrDefault(f => f.Name == "title").Value ?? "", [.. fields.Where(f => f.Name != "title").Select(f => f.Value)]);
    }
}
