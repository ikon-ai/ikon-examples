/// <summary>What a coach and a fighter can agree on. The AI may only pick from these.</summary>
public enum Tactic
{
    GetBehind, KeepAway, PressHard, WaitAndCounter, TireThemOut, SaveBreath, BelieveInYourself,
    UseBelly, UseGrab, UseTickle, UsePies, UseRoll,
    WatchBelly, WatchGrab, WatchPies, WatchRoll,
}

/// <summary>How a tactic changes what a fighter does on their own.</summary>
public static class Tactics
{
    /// <summary>Tactics in effect at once. More than this and a fighter forgets the first.</summary>
    public const int Most = 2;

    /// <summary>How much more often a fighter sees a threat they were told to watch for.</summary>
    public const double Watchful = 0.42;

    /// <summary>The attack that a tactic is about, or null.</summary>
    public static Move? Uses(Tactic tactic) => tactic switch
    {
        Tactic.UseBelly => Move.Belly,
        Tactic.UseGrab => Move.Grab,
        Tactic.UseTickle => Move.Tickle,
        Tactic.UsePies => Move.Pie,
        Tactic.UseRoll => Move.Roll,
        _ => null,
    };

    public static Move? Watches(Tactic tactic) => tactic switch
    {
        Tactic.WatchBelly => Move.Belly,
        Tactic.WatchGrab => Move.Grab,
        Tactic.WatchPies => Move.Pie,
        Tactic.WatchRoll => Move.Roll,
        _ => null,
    };

    public static Tactic Watching(Move attack) => attack switch
    {
        Move.Grab => Tactic.WatchGrab,
        Move.Pie => Tactic.WatchPies,
        Move.Roll => Tactic.WatchRoll,
        _ => Tactic.WatchBelly,
    };

    public static Tactic Using(Move attack) => attack switch
    {
        Move.Grab => Tactic.UseGrab,
        Move.Tickle => Tactic.UseTickle,
        Move.Pie => Tactic.UsePies,
        Move.Roll => Tactic.UseRoll,
        _ => Tactic.UseBelly,
    };

    /// <summary>The tactic that a shouted word comes nearest to, or null for one about feelings.</summary>
    public static Tactic? For(Command command) => command switch
    {
        Command.Behind => Tactic.GetBehind,
        Command.Away => Tactic.SaveBreath,
        Command.Wait => Tactic.WaitAndCounter,
        Command.Now => Tactic.PressHard,
        Command.Duck => Tactic.WatchPies,
        Command.Jump => Tactic.WatchRoll,
        Command.Dodge or Command.Brace => Tactic.WatchBelly,
        Command.Praise => Tactic.BelieveInYourself,
        _ => Moves.Asked(command) is { } move && Moves.IsAttack(move) ? Using(move) : null,
    };

    /// <summary>What a button and the pages call it.</summary>
    public static string Words(Tactic tactic) => tactic switch
    {
        Tactic.GetBehind => "Get behind them",
        Tactic.KeepAway => "Keep away",
        Tactic.PressHard => "Go forward",
        Tactic.WaitAndCounter => "Wait, then strike",
        Tactic.TireThemOut => "Tire them out",
        Tactic.SaveBreath => "Save your breath",
        Tactic.BelieveInYourself => "Believe in yourself",
        Tactic.UseBelly => "Use the belly",
        Tactic.UseGrab => "Throw them",
        Tactic.UseTickle => "Tickle them",
        Tactic.UsePies => "More pies",
        Tactic.UseRoll => "Roll at them",
        Tactic.WatchBelly => "Watch for the belly",
        Tactic.WatchGrab => "Watch the hands",
        Tactic.WatchPies => "Watch for pies",
        _ => "Watch for the roll",
    };
}
