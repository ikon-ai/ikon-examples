/// <summary>Writes small numbers into a row of bytes.</summary>
public sealed class Packer
{
    private readonly List<byte> _bytes = new(96);

    public int Length => _bytes.Count;

    /// <summary>The lowest eight bits, so a number from -128 to 127 comes out as a signed byte.</summary>
    public void Byte(int value) => _bytes.Add(unchecked((byte)value));

    public void Short(int value)
    {
        _bytes.Add(unchecked((byte)value));
        _bytes.Add(unchecked((byte)(value >> 8)));
    }

    public void Text(string text)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(text);
        _bytes.Add((byte)bytes.Length);
        _bytes.AddRange(bytes);
    }

    public byte[] ToArray() => [.. _bytes];
}

/// <summary>What goes to the pages. frontend-node/src/lib/stampede/wire.ts reads the same bytes.</summary>
public static class Wire
{
    /// <summary>The bytes before the round's own, in <see cref="State"/>.</summary>
    public const int Header = 36;

    /// <summary>The whole game for everybody: the phase and its clock, the herd's size, the scores and the round. It names nobody.</summary>
    public static byte[] State(Show show)
    {
        var to = new Packer();
        var length = show.PhaseTicks;
        to.Byte((int)show.Phase);
        to.Byte(show.Game is { } game ? (int)game.Kind : 255);
        to.Byte(show.Index);
        to.Byte(Show.Order.Length);
        to.Short(length == 0 ? 0xFFFF : Math.Max(0, length - show.At));
        to.Short(length);
        to.Short(show.Herd.Here);
        to.Short(show.Herd.All.Count(show.IsAwake));

        foreach (var score in show.Scores)
        {
            to.Short(Math.Min(score, 0xFFFF));
        }

        foreach (var gained in show.Gained)
        {
            to.Short(gained);
        }

        foreach (var size in show.Herd.Sizes())
        {
            to.Short(size);
        }

        show.Game?.Write(to);
        return to.ToArray();
    }

    /// <summary>The herd for a big screen: each animal's place, team and kind, and its name when it has one that passed the check.</summary>
    public static byte[] Roster(Herd herd)
    {
        var to = new Packer();
        to.Short(herd.All.Count);

        foreach (var animal in herd.All)
        {
            to.Short(animal.Place);
            to.Byte(animal.Team);
            to.Byte(animal.Species);
            to.Byte((animal.IsHere ? 1 : 0) | (animal.IsBot ? 2 : 0));
            to.Text(animal.Name ?? "");
        }

        return to.ToArray();
    }

    /// <summary>Each place's points of the last round and in all, so that one message serves every phone.</summary>
    public static byte[] Points(Herd herd)
    {
        var last = herd.All.Count == 0 ? -1 : herd.All.Max(a => a.Place);
        var to = new Packer();

        for (var place = 0; place <= last; place++)
        {
            var animal = herd.At(place);
            to.Short(Math.Min(animal?.Gained ?? 0, 0xFFFF));
            to.Short(Math.Min(animal?.Points ?? 0, 0xFFFF));
        }

        return to.ToArray();
    }

    /// <summary>The three animals with the most points, the earlier place first among equals.</summary>
    public static IReadOnlyList<Animal> Best(Herd herd) => [.. herd.All.Where(a => a.Points > 0).OrderByDescending(a => a.Points).ThenBy(a => a.Place).Take(3)];
}
