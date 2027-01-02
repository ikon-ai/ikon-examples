/// <param name="What">What was changed, in a few words, for the tooltip of undo.</param>
/// <param name="Id">Finds the step again, for a change whose parts come one after another.</param>
public sealed record Step(Campaign Campaign, string What, string Id = "");

/// <summary>The campaign with everything that can be undone.</summary>
public sealed record History(IReadOnlyList<Step> Steps, int At)
{
    public const int MostSteps = 25;

    public static History Of(Campaign campaign) => new([new Step(campaign, "")], 0);

    [JsonIgnore]
    public Campaign Now => Steps[At].Campaign;

    [JsonIgnore]
    public string? CanUndo => At > 0 ? Steps[At].What : null;

    [JsonIgnore]
    public string? CanRedo => At < Steps.Count - 1 ? Steps[At + 1].What : null;

    /// <summary>Adds a change after the current one. What was undone before is gone.</summary>
    public History Add(Campaign campaign, string what, string id = "")
    {
        var steps = Steps.Take(At + 1).Append(new Step(campaign, what, id)).TakeLast(MostSteps).ToList();
        return new History(steps, steps.Count - 1);
    }

    /// <summary>Adds the rest of a change to its step and to the ones after it, so that one undo takes all of it back.</summary>
    /// <param name="change">Gets a step and the step the change began with, by which it sees what somebody did in between.</param>
    public History Finish(string id, Func<Campaign, Campaign, Campaign> change)
    {
        var from = Steps.ToList().FindIndex(s => s.Id == id);
        return from < 0 ? this : this with { Steps = [.. Steps.Select((s, i) => i >= from ? s with { Campaign = change(s.Campaign, Steps[from].Campaign) } : s)] };
    }

    /// <summary>Changes every step, for what belongs to all of them and can't be undone, such as a cleaner cut-out.</summary>
    public History Each(Func<Campaign, Campaign> change) => this with { Steps = [.. Steps.Select(s => s with { Campaign = change(s.Campaign) })] };

    public History Undo() => this with { At = Math.Max(0, At - 1) };

    public History Redo() => this with { At = Math.Min(Steps.Count - 1, At + 1) };
}
