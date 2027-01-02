/// <summary>Two cards against each other, shown to everybody.</summary>
/// <param name="Liar">Who is caught by them, or null when both can be true.</param>
/// <param name="Words">What the one who is caught bursts out with.</param>
public sealed record Moment(int Number, CardOnScreen A, CardOnScreen B, int? Liar, string Words, string By);

/// <summary>Somebody who plays. They get the name of an animal, so nobody has to write one.</summary>
public sealed record Detective(string Id, string Name, Cloth Color)
{
    private static readonly IReadOnlyList<(string Name, Cloth Color)> Names =
    [
        ("Owl", Cloth.Plum), ("Fox", Cloth.Poppy), ("Heron", Cloth.Sky), ("Badger", Cloth.Teal), ("Hare", Cloth.Leaf), ("Otter", Cloth.Butter), ("Lynx", Cloth.Pink), ("Moth", Cloth.Plum),
        ("Newt", Cloth.Leaf), ("Crow", Cloth.Teal), ("Seal", Cloth.Sky), ("Toad", Cloth.Poppy),
    ];

    public static Detective Next(string id, IReadOnlyList<Detective> others)
    {
        for (var i = 0; ; i++)
        {
            var (name, color) = Names[i % Names.Count];
            var free = i < Names.Count ? name : $"{name} {i / Names.Count + 1}";

            if (others.All(o => o.Name != free))
            {
                return new Detective(id, free, color);
            }
        }
    }
}
