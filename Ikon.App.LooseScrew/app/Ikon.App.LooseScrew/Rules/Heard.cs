/// <summary>What somebody with their hands full can say to the app.</summary>
public enum Said
{
    /// <summary>Nothing the app acts on: talk, a radio, a word it does not know.</summary>
    Nothing,
    Next,
    Back,
    Repeat,
    Check,
    Start,
    Stop,
}

/// <summary>Reads a command, or the answer to a question, out of the words a recognizer wrote down. No model is asked.</summary>
public static class Heard
{
    /// <summary>More words than this is talk in the room and no command.</summary>
    public const int MostWords = 6;

    private static readonly string[] First = ["first", "one", "1"];
    private static readonly string[] Second = ["second", "two", "2"];
    private static readonly string[] Third = ["third", "three", "3"];

    // As the words are after folding, with the apostrophe gone
    private static readonly string[] Negations =
    [
        "not", "no", "never", "cannot", "neither", "nor", "dont", "cant", "isnt", "wont", "didnt", "doesnt", "havent", "hasnt", "wasnt", "werent", "arent", "aint", "shouldnt", "couldnt", "wouldnt", "mustnt",
    ];

    private static readonly string[] Politeness = ["please", "ok", "okay", "the", "that", "it", "say", "can", "you", "question"];
    private static readonly string[] BesideAPlace = ["the", "number", "option", "answer"];

    public static Said Command(string words)
    {
        var said = Words(words);

        if (said.Count == 0 || said.Count > MostWords)
        {
            return Said.Nothing;
        }

        bool Has(params string[] any) => said.Any(any.Contains);
        bool HasBoth(string first, string second) => said.Zip(said.Skip(1)).Any(pair => pair.First == first && pair.Second == second);

        // "Don't go on yet" and "I can't continue" are no command to go on
        return said.Any(Negations.Contains) || Has("wait") ? Said.Nothing
            : HasBoth("stop", "listening") ? Said.Stop
            : Has("check", "photo", "picture") || HasBoth("look", "right") ? Said.Check
            : Has("back", "previous") ? Said.Back
            : Has("repeat", "again") ? Said.Repeat
            : Has("next", "continue", "done", "finished") || HasBoth("go", "on") || HasBoth("carry", "on") ? Said.Next
            : Has("start", "begin") ? Said.Start
            : Said.Nothing;
    }

    /// <summary>What is said while a question waits and is not its answer: "stop listening" and "repeat", and only when that is all that was said. Anything else is the answer.</summary>
    /// <returns>Stop, Repeat or Nothing.</returns>
    public static Said Aside(string words)
    {
        List<string> said = [.. Words(words).Where(w => !Politeness.Contains(w))];

        return said switch
        {
            ["stop", "listening"] => Said.Stop,
            ["repeat"] or ["again"] => Said.Repeat,
            _ => Said.Nothing,
        };
    }

    /// <returns>The number of the option that was said, or -1 when the words are an answer of their own.</returns>
    public static int Option(string words, IReadOnlyList<string> options)
    {
        var said = Words(words);
        var named = options.Select((option, i) => (Words: Words(option), At: i)).Where(o => o.Words.Count > 0 && o.Words.All(said.Contains)).OrderByDescending(o => o.Words.Count).ToList();

        if (named.Count > 0)
        {
            // "More than once" also holds every word of "Once": the longer one is meant. Two options that do not hold each other are both named, so neither is picked
            var most = named[0];
            var isOne = named.Skip(1).All(other => other.Words.All(most.Words.Contains));

            // "Not the hot one" names "Hot" and means another. A "no" that is the option's own word denies nothing
            var isDenied = said.Any(w => Negations.Contains(w) && !most.Words.Contains(w));
            return isOne && !isDenied ? most.At : -1;
        }

        // A place counts only when it is the whole answer: "two", "the second", "number two", "the last one". "Three years" is an answer of its own
        List<string> rest = [.. said.Where(w => !BesideAPlace.Contains(w))];

        if (rest is [_, "one"])
        {
            rest.RemoveAt(1);
        }

        var place = rest is not [var word] ? -1 : First.Contains(word) ? 0 : Second.Contains(word) ? 1 : Third.Contains(word) ? 2 : word == "last" ? options.Count - 1 : -1;
        return place < options.Count ? place : -1;
    }

    private static List<string> Words(string words) => [.. Regex.Split(Safety.Fold(words).Replace("'", "", StringComparison.Ordinal).Replace("’", "", StringComparison.Ordinal), @"[^\p{L}\p{Nd}]+").Where(w => w.Length > 0)];
}
