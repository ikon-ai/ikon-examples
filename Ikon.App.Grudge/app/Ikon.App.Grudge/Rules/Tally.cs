/// <summary>
/// What one person did in the arena, counted and never guessed. Everything that the boss claims about somebody comes from here.
/// </summary>
public sealed class Tally
{
    /// <summary>Dodges while an attack was coming or striking, by the side they went to.</summary>
    public int Left { get; set; }
    public int Right { get; set; }
    public int Back { get; set; }
    public int In { get; set; }

    /// <summary>Strikes of the boss that this person was in the arena for, and in how many of them they stood behind a pillar.</summary>
    public int Strikes { get; set; }
    public int Hidden { get; set; }

    /// <summary>Things thrown, and how many of them from far away and from close by.</summary>
    public int Throws { get; set; }
    public int FarThrows { get; set; }
    public int CloseThrows { get; set; }

    /// <summary>How often this person helped each friend up. The key is the friend's name.</summary>
    public Dictionary<string, int> Helps { get; set; } = [];

    /// <summary>How often each attack hit.</summary>
    public Dictionary<AttackKind, int> Struck { get; set; } = [];

    public int Dodges => Left + Right + Back + In;

    public void Add(Tally other)
    {
        Left += other.Left;
        Right += other.Right;
        Back += other.Back;
        In += other.In;
        Strikes += other.Strikes;
        Hidden += other.Hidden;
        Throws += other.Throws;
        FarThrows += other.FarThrows;
        CloseThrows += other.CloseThrows;

        foreach (var (friend, count) in other.Helps)
        {
            Helps[friend] = Helps.GetValueOrDefault(friend) + count;
        }

        foreach (var (kind, count) in other.Struck)
        {
            Struck[kind] = Struck.GetValueOrDefault(kind) + count;
        }
    }

    /// <summary>A friend is called something else now.</summary>
    public void Rename(string friend, string name)
    {
        if (friend != name && Helps.Remove(friend, out var count))
        {
            Helps[name] = Helps.GetValueOrDefault(name) + count;
        }
    }

    /// <summary>Where a dodge goes, as seen by somebody who faces the boss.</summary>
    /// <param name="dx">The way of the dodge.</param>
    public static Side SideOf(double x, double z, double dx, double dz, double bossX, double bossZ)
    {
        var far = Mover.Far(bossX - x, bossZ - z);

        if (far < 0.01)
        {
            return Side.Back;
        }

        var (ahead, aside) = ((bossX - x) / far, (bossZ - z) / far);
        var right = -aside * dx + ahead * dz;
        return right > 0.5 ? Side.Right : right < -0.5 ? Side.Left : ahead * dx + aside * dz < 0 ? Side.Back : Side.None;
    }
}
