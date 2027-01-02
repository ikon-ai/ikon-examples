/// <summary>The way a drawing looks. A creature walks the way it faces.</summary>
public enum Facing { Left, Right, Front }

/// <summary>A creature: its cut-out, the puppet made of it and who it is.</summary>
/// <param name="Id">Hard to guess, because it is the key to the creature's page.</param>
/// <param name="Owner">A hash of the person who drew it.</param>
/// <param name="Picture">Where the cut-out is in the public files.</param>
/// <param name="Url">The address of the cut-out, which is filled in when the creature is read.</param>
/// <param name="Parts">Where the sheet of the puppet's pieces is. Empty for a creature without limbs.</param>
/// <param name="Born">The name it was made with, which a model or the list gave it. Null only in a file that was written without it, as an example's is.</param>
/// <param name="NamedIn">A hash of the meadow in which its maker typed the name it has now. Null when nobody has typed one.</param>
public sealed record Beast(string Id, string Owner, string Picture, string Url, string Parts, string PartsUrl, int Width, int Height, Facing Facing, Rig Rig, Nature Nature, DateTimeOffset MadeAt, string? Born = null, string? NamedIn = null)
{
    /// <summary>
    /// The creature as a place shows it. A name that its maker typed stays in the meadow where it was typed: on its own page and in every
    /// other meadow the creature has the name it was made with, so that nothing a person typed travels with a link.
    /// </summary>
    /// <param name="meadow">A hash of the meadow, or null for the creature's own page.</param>
    public Beast In(string? meadow) => NamedIn == null || (meadow != null && NamedIn == meadow) ? this : this with { Nature = Nature with { Name = Born ?? Nature.Of(null, null, null, null, null, SeedOf(Id)).Name } };

    /// <summary>The same creature with a name that its maker typed in a meadow.</summary>
    public Beast Named(string name, string meadow) => this with { Nature = Nature with { Name = name }, Born = Born ?? Nature.Name, NamedIn = meadow };

    /// <summary>A number of the creature's own, for everything that is random about it and must stay the same.</summary>
    public static int SeedOf(string id) => id.Aggregate(17, (sum, c) => unchecked(sum * 31 + c));

    [JsonIgnore]
    public Dweller Dweller => new(Id, Rig.Gait, Nature.Traits);
}
