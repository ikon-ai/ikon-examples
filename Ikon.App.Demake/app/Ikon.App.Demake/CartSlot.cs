namespace Ikon.App.Demake;

/// <summary>
/// One entry in the console's ROM directory — everything the kickstart needs
/// to draw a cartridge without running it. This is a header, not a cart: it is
/// readable while some other ROM is mapped, which is the whole point.
/// </summary>
public readonly record struct CartSlot(
    string Id,
    string Title,
    string Blurb,
    int BestScore,
    string BestBy)
{
    /// <summary>True for a cart the Maker forged rather than one burned at the factory.</summary>
    public bool IsMade { get; init; }
}
