/// <summary>What can be read of an answer while the AI is still writing it, so that a piece grows on the table instead of appearing when it is finished.</summary>
public static class Draft
{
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

    /// <summary>A text field as far as it has been written.</summary>
    public static string Growing(string json, string name)
    {
        var field = Regex.Match(json, $"\"{name}\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\u[0-9a-fA-F]{{4}}|\\\\[^u])*)");

        if (!field.Success)
        {
            return "";
        }

        try
        {
            return JsonSerializer.Deserialize<string>($"\"{field.Groups[1].Value}\"") ?? "";
        }
        catch (JsonException)
        {
            // A line break that the AI forgot to escape. The finished answer is mended
            return "";
        }
    }

    /// <summary>Whether a text field has been written to its end.</summary>
    public static bool HasEnded(string json, string name) => Regex.IsMatch(json, $"\"{name}\"\\s*:\\s*\"(?:[^\"\\\\]|\\\\.)*\"");

    /// <summary>The object of a list that is being written now, from its first field on.</summary>
    public static string Last(string json, string firstField) => json[Math.Max(0, json.LastIndexOf($"\"{firstField}\"", StringComparison.Ordinal))..];

    /// <summary>The shape of a text without its words, for the time until it has been checked.</summary>
    public static string Veil(string text) => Regex.Replace(text, @"\S", "x");
}
