namespace Ikon.App.Demake;

/// <summary>The games that come with the console, in shelf order. The first is the shelf itself.</summary>
internal static class BuiltIn
{
    private static readonly (string Id, Func<Cart> Create)[] Carts =
    [
        ("kickstart", () => new KickstartCart()),
        ("beacon", () => new BeaconCart()),
        ("ikaro", () => new IkaroCart()),
        ("blast", () => new BlastCart()),
        ("rockfall", () => new BoulderCart()),
        ("trails", () => new TrailsCart()),
        ("gemrush", () => new GemRushCart()),
        ("rising", () => new RisingCart()),
        ("gallery", () => new GalleryCart()),
        ("soundstage", () => new SoundStageCart()),
    ];

    public static readonly string[] Ids = Carts.Select(cart => cart.Id).ToArray();

    /// <summary>A new copy of the game behind an id, or null if the console has no such game.</summary>
    public static Cart? Create(string id) => Carts.FirstOrDefault(cart => cart.Id == id).Create?.Invoke();
}
