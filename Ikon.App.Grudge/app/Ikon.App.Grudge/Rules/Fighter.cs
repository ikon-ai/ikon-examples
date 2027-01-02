/// <summary>Somebody in the arena.</summary>
/// <param name="id">What tells people apart. Two may have the same name for a moment.</param>
public sealed class Fighter(int seat, string id, string name)
{
    public int Seat { get; } = seat;
    public string Id { get; } = id;
    public string Name { get; set; } = name;
    public Body Body { get; } = new();
    public Hands Hands { get; set; }

    /// <summary>0 to 1. When it is full the leap is ready.</summary>
    public double Charge { get; set; }

    /// <summary>Damage done in this round.</summary>
    public double Damage { get; set; }

    /// <summary>Falls that nobody helped with.</summary>
    public int Falls { get; set; }

    public int Helps { get; set; }

    /// <summary>The step of the next throw.</summary>
    public int NextThrow { get; set; }

    /// <summary>Nothing hits this fighter before this step.</summary>
    public int SafeUntil { get; set; }

    /// <summary>Does nothing for a while, so the fight goes on without them.</summary>
    public bool IsAway { get; set; }

    /// <summary>What they did in this round.</summary>
    public Tally Tally { get; set; } = new();

    public bool IsDown => Body.Stance == Stance.Flung;

    /// <summary>Counted, aimed at and hit.</summary>
    public bool IsIn => !IsAway;
}
