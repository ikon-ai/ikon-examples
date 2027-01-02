/// <summary>What the browser sends when a star is taken.</summary>
public sealed class StarData
{
    [JsonPropertyName("stars")]
    public int Stars { get; set; }
}

/// <summary>What the browser sends when a cheat stopped working.</summary>
public sealed class BrokenData
{
    [JsonPropertyName("cheat")]
    public string Cheat { get; set; } = "";
}

/// <summary>The game, drawn and played in the browser by frontend-node/src/lib/cheatcode.</summary>
public static class GameNodes
{
    /// <param name="round">A new number starts the game over.</param>
    /// <param name="busy">A cheat is being written, so the keys go back to the game.</param>
    public static void CheatGame(this UIView view, IReadOnlyList<Cheat> cheats, int round, bool busy, Func<int, Task> onStar, Func<string, Task> onBroken, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "cheat-game",
            new Dictionary<string, object?>
            {
                ["rules"] = Cheats.Rules,
                ["cheats"] = Cheats.ForGame(cheats),
                ["round"] = round,
                ["busy"] = busy,
                ["total"] = Cheats.Stars,
                ["starId"] = view.CreateAction<StarData>(args => onStar(args.Value.Stars)),
                ["brokenId"] = view.CreateAction<BrokenData>(args => onBroken(args.Value.Cheat)),
            },
            file: file,
            line: lineNumber);
}
