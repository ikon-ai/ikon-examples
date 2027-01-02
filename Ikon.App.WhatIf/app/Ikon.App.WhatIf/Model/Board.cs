/// <summary>A version that somebody saved to compare.</summary>
public sealed record Saved(string Id, string Name, Business Business, long Low, long Middle, long High, int Losing, int Seasons);

/// <summary>What everybody in the room shares and can undo.</summary>
/// <param name="WhatIf">The change that stands beside the business, or null.</param>
public sealed record Board(Business Business, WhatIf? WhatIf, IReadOnlyList<Saved> Versions)
{
    public const int MostVersions = 8;

    public static Board Of(Business business) => new(business, null, []);

    /// <summary>The business with the change, or null.</summary>
    [JsonIgnore]
    public Business? Then => WhatIf?.Apply(Business);

    /// <summary>Makes the change a part of the business.</summary>
    public Board Keep() => Then is { } then ? this with { Business = then, WhatIf = null } : this;

    public Board Save(Saved version) => this with { Versions = [.. Versions.TakeLast(MostVersions - 1), version] };
}

/// <param name="What">What was done, in a few words, for the undo button.</param>
public sealed record Step(Board Board, string What);

/// <summary>The board with everything that can be undone.</summary>
public sealed record History(IReadOnlyList<Step> Steps, int At)
{
    public const int MostSteps = 40;

    public static History Of(Board board) => new([new Step(board, "")], 0);

    [JsonIgnore]
    public Board Now => Steps[At].Board;

    [JsonIgnore]
    public string? CanUndo => At > 0 ? Steps[At].What : null;

    [JsonIgnore]
    public string? CanRedo => At < Steps.Count - 1 ? Steps[At + 1].What : null;

    /// <summary>Adds a step after the current one. What was undone before is gone.</summary>
    /// <param name="isSameStep">The last step goes on, as while a slider is dragged, so that one undo takes all of it back.</param>
    public History Add(Board board, string what, bool isSameStep = false)
    {
        var before = Steps.Take(isSameStep && At > 0 ? At : At + 1);
        var steps = before.Append(new Step(board, what)).TakeLast(MostSteps).ToList();
        return new History(steps, steps.Count - 1);
    }

    /// <summary>Changes the board of every step, for what nobody did and nobody can undo, such as better sources that arrive later.</summary>
    public History Each(Func<Board, Board> change) => this with { Steps = [.. Steps.Select(s => s with { Board = change(s.Board) })] };

    public History Undo() => this with { At = Math.Max(0, At - 1) };

    public History Redo() => this with { At = Math.Min(Steps.Count - 1, At + 1) };
}
