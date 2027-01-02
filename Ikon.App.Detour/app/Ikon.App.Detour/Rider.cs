/// <summary>Somebody in the room.</summary>
/// <param name="Id">The id of their page.</param>
/// <param name="Color">Index in <see cref="Colors"/>.</param>
public sealed record Rider(int Id, int Color, string Name)
{
    /// <summary>One for each rider. Until a person writes a name, they are called by their colour.</summary>
    public static readonly (string Name, string Hex)[] Colors =
    [
        ("Coral", "#FF6B57"), ("Sky", "#5CC1F2"), ("Lemon", "#FFD84A"), ("Mint", "#6FDBA8"), ("Plum", "#A06BD6"), ("Rose", "#FF9EC0"),
        ("Lime", "#B5DD4B"), ("Navy", "#3E62C4"), ("Cream", "#FFF0D2"), ("Teal", "#2FA7A0"), ("Cherry", "#C92F52"), ("Amber", "#F59A23"),
    ];

    public string Hex => Colors[Color % Colors.Length].Hex;
}

/// <summary>Where the server puts a rider. A higher number replaces the one before it.</summary>
public sealed record Placement(int Number, float X, float Y, float Heading);
