/// <param name="Id">Empty for a fighter that nobody owns, and for one that is not stored yet.</param>
public sealed record Fighter(string Id, string Kind, string Name, Career Career)
{
    public Creature Creature => Cast.Of(Kind);
}

/// <summary>What a page knows about one of the two corners.</summary>
/// <param name="Client">The page of the coach, or null when the computer sits there.</param>
/// <param name="Talk">What was said there since the last bell, the newest last.</param>
public sealed record CornerView(Fighter Fighter, int? Client, string Coach, IReadOnlyList<(bool IsCoach, string Words)> Talk, IReadOnlyList<Tactic> Agreed, bool IsThinking, Language Language)
{
    /// <summary>The corner as another page may see it. The talk, the plan and the fighter's memories belong to its own coach.</summary>
    public CornerView For(int client) => client == Client ? this : this with { Talk = [], Agreed = [], Fighter = Fighter with { Career = Fighter.Career.ForOthers() } };
}
