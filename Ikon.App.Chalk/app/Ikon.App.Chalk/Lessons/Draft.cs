/// <summary>What can be read of an answer while the AI is still writing it, so that the teacher starts to talk before the lesson is finished.</summary>
public static class Draft
{
    /// <summary>The text of a field, once it has been written to its end.</summary>
    public static string? Field(string json, string name) =>
        Regex.Match(json, $"\"{name}\"\\s*:\\s*(\"(?:[^\"\\\\]|\\\\.)*\")") is { Success: true } m ? JsonSerializer.Deserialize<string>(m.Groups[1].Value) : null;

    /// <summary>The objects of a list that have been written to their end, up to the first one that can't be read.</summary>
    public static IReadOnlyList<T> Whole<T>(string json, string list)
    {
        var found = new List<T>();
        var start = Regex.Match(json, $"\"{list}\"\\s*:\\s*\\[");

        if (!start.Success)
        {
            return found;
        }

        var (depth, from, isText) = (0, 0, false);

        for (var i = start.Index + start.Length; i < json.Length; i++)
        {
            var c = json[i];

            if (isText)
            {
                // What follows a backslash is part of the text
                i += c == '\\' ? 1 : 0;
                isText = c != '"';
            }
            else if (c == '"')
            {
                isText = true;
            }
            else if (c is '{' or '[')
            {
                from = depth++ == 0 ? i : from;
            }
            else if (c is '}' or ']')
            {
                if (--depth < 0)
                {
                    break;
                }

                if (depth == 0)
                {
                    try
                    {
                        found.Add(JsonSerializer.Deserialize<T>(json[from..(i + 1)])!);
                    }
                    catch (JsonException)
                    {
                        // The AI made a slip in its writing. The finished answer, which is mended, has the rest
                        break;
                    }
                }
            }
        }

        return found;
    }
}
