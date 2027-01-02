/// <summary>What a fighter can be doing. The number is what the pages are told (MOVES in state.ts), so new ones go last.</summary>
public enum Move
{
    Stand, Circle, Away, Duck, Jump, Dodge, Brace, Coil,
    Belly, Grab, Tickle, Pie, Roll,

    // These happen to a fighter
    Reel, Giggle, Fly, Sit, Cheer, Sulk,
}

/// <summary>What a coach can shout.</summary>
public enum Command { Duck, Jump, Dodge, Brace, Behind, Away, Wait, Now, Belly, Grab, Tickle, Pie, Roll, Praise, Calm, Insult }

/// <param name="Windup">Seconds in which everybody can see what is coming.</param>
/// <param name="Strike">Seconds in which it can hit, or in which a defence works.</param>
/// <param name="Recover">Seconds until the fighter can do something else.</param>
/// <param name="Open">Seconds that an attacker who missed stands there helpless.</param>
public sealed record MoveSpec(double Windup, double Strike, double Recover, double Open = 0, double Power = 0, double Breath = 0);

/// <summary>The moves in numbers. This is the place to tune the wrestling.</summary>
public static class Moves
{
    private static readonly Dictionary<Move, MoveSpec> _specs = new()
    {
        [Move.Belly] = new(Windup: 1.45, Strike: 0.5, Recover: 0.45, Open: 1.7, Power: 17, Breath: 13),
        [Move.Grab] = new(Windup: 1.3, Strike: 0.4, Recover: 0.6, Open: 1.4, Power: 19, Breath: 14),
        [Move.Tickle] = new(Windup: 0.8, Strike: 0.45, Recover: 0.4, Open: 0.7, Power: 8, Breath: 6),
        [Move.Pie] = new(Windup: 1.4, Strike: 0.42, Recover: 0.4, Open: 0.9, Power: 10, Breath: 5),
        [Move.Roll] = new(Windup: 1.4, Strike: 0.75, Recover: 0.4, Open: 1.5, Power: 16, Breath: 13),
        [Move.Duck] = new(Windup: 0.06, Strike: 0.85, Recover: 0.15, Breath: 2),
        [Move.Jump] = new(Windup: 0.06, Strike: 0.8, Recover: 0.15, Breath: 4),
        [Move.Dodge] = new(Windup: 0.06, Strike: 0.8, Recover: 0.12, Breath: 3),
        [Move.Brace] = new(Windup: 0.08, Strike: 1.2, Recover: 0.1, Breath: 2),
        [Move.Circle] = new(Windup: 0.05, Strike: 1.15, Recover: 0.05, Breath: 4),
        [Move.Away] = new(Windup: 0.05, Strike: 1.5, Recover: 0.05),
        [Move.Coil] = new(Windup: 0.05, Strike: 2.4, Recover: 0.05, Breath: 1),
    };

    public static readonly Move[] Attacks = [Move.Belly, Move.Grab, Move.Tickle, Move.Pie, Move.Roll];
    public static readonly Move[] Defences = [Move.Duck, Move.Jump, Move.Dodge, Move.Brace];

    /// <summary>The attacks that a coach has time to answer.</summary>
    public static readonly Move[] Threats = [Move.Belly, Move.Grab, Move.Pie, Move.Roll];

    public static MoveSpec Of(Move move) => _specs.TryGetValue(move, out var spec) ? spec : new(0, 0.5, 0);

    public static bool IsAttack(Move move) => Array.IndexOf(Attacks, move) >= 0;

    public static bool IsDefence(Move move) => Array.IndexOf(Defences, move) >= 0;

    /// <summary>Things that happen to a fighter, who can do nothing about them.</summary>
    public static bool IsHelpless(Move move) => move is Move.Reel or Move.Giggle or Move.Fly or Move.Sit;

    /// <summary>Whether a defence saves a fighter from an attack completely.</summary>
    public static bool Beats(Move defence, Move attack) => (defence, attack) switch
    {
        (Move.Duck, Move.Pie) => true,
        (Move.Jump, Move.Roll) => true,
        (Move.Dodge, Move.Belly or Move.Grab or Move.Tickle) => true,
        _ => false,
    };

    /// <summary>What to shout when an attack comes.</summary>
    public static Command Answer(Move attack) => attack switch
    {
        Move.Pie => Command.Duck,
        Move.Roll => Command.Jump,
        _ => Command.Dodge,
    };

    /// <summary>The move that a command asks for, or null for one that is about feelings.</summary>
    public static Move? Asked(Command command) => command switch
    {
        Command.Duck => Move.Duck,
        Command.Jump => Move.Jump,
        Command.Dodge => Move.Dodge,
        Command.Brace => Move.Brace,
        Command.Behind => Move.Circle,
        Command.Away => Move.Away,
        Command.Wait => Move.Coil,
        Command.Belly => Move.Belly,
        Command.Grab => Move.Grab,
        Command.Tickle => Move.Tickle,
        Command.Pie => Move.Pie,
        Command.Roll => Move.Roll,
        _ => null,
    };
}
