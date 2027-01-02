/// <summary>The computer pilots and the rounds they fly. Add one here and it flies.</summary>
public static class ComputerRounds
{
    /// <param name="Voice">Its voice on the radio, one of the voices of Google Chirp 3.</param>
    /// <param name="Errand">The end of a phrase's key, such as "milk" in "pip.inbound.milk": what it says that it carries.</param>
    public sealed record Computer(string Name, string Voice, string Errand, Func<World, IReadOnlyList<Leg>> Round);

    public static IReadOnlyList<Computer> All { get; } =
    [
        new("Pip", "Puck", "milk", world => [Over(world, "marrow", 330), Land(world, "linnet"), Over(world, "lighthouse", 180), Land(world, "tern"), Over(world, "castle", 260)]),
        new("Juniper", "Leda", "love", world => [.. Heart(-1300, 1500, 760), Over(world, "pell", 240), Over(world, "sisters", 170), Land(world, "linnet")]),
        new("Biscuit", "Charon", "sheep", world => [Over(world, "fennel", 220), Over(world, "windmills", 210), Land(world, "tern"), Over(world, "castle", 300), Land(world, "kite")]),
        new("Dot", "Zephyr", "photos", world => [new Leg(-2300, -5200, 1450), new Leg(-6300, -4300, 1450), Over(world, "pell", 300), Land(world, "kite")]),
    ];

    /// <summary>How many fly, by how many people there are: company for a few, and out of the way of many.</summary>
    public static int CountFor(int people) => people switch
    {
        <= 2 => 4,
        <= 4 => 3,
        <= 7 => 2,
        _ => 0,
    };

    private static Leg Over(World world, string place, float height) => world.Place(place) is { } p ? new Leg(p.X, p.Z, height) : throw new ArgumentException($"There is no place {place}");

    private static Leg Land(World world, string airfield) => world.Airfield(airfield) is { } a ? new Leg(a.X, a.Z, a.Height + 200, a.Id) : throw new ArgumentException($"There is no airfield {airfield}");

    private static IEnumerable<Leg> Heart(float x, float z, float height)
    {
        const int Points = 26;

        for (var i = 0; i <= Points; i++)
        {
            var t = Math.Tau * i / Points;
            var side = 16 * Math.Pow(Math.Sin(t), 3);
            var up = 13 * Math.Cos(t) - 5 * Math.Cos(2 * t) - 2 * Math.Cos(3 * t) - Math.Cos(4 * t);
            yield return new Leg(x + (float)side * 42, z - (float)up * 42, height, HasTrail: i > 0);
        }
    }
}
