/// <summary>The pieces every campaign has. Their designs are in frontend-node/src/lib/wall/draw.ts.</summary>
public enum PieceId { Hero, Post, Story, Banner, Film, Shop }

/// <param name="Width">Of the file that is downloaded, in pixels.</param>
/// <param name="HasScene">Whether the product stands in a generated picture. The other pieces are drawn in the campaign's colours.</param>
public sealed record Piece(PieceId Id, string Name, int Width, int Height, bool HasScene, IReadOnlyList<Slot> Slots)
{
    public static IReadOnlyList<Piece> All { get; } =
    [
        new(PieceId.Hero, "Hero picture", 2000, 1250, true, [Slot.Headline, Slot.Subline]),
        new(PieceId.Post, "Square post", 1080, 1080, true, [Slot.Post]),
        new(PieceId.Story, "Story", 1080, 1920, true, [Slot.Story, Slot.Call]),
        new(PieceId.Banner, "Banner", 1940, 500, false, [Slot.Banner, Slot.Call]),
        new(PieceId.Film, "Moving ad", 1080, 1350, false, [Slot.FilmOne, Slot.FilmTwo, Slot.Headline]),
        new(PieceId.Shop, "Shop page", 1200, 1500, false, [Slot.Name, Slot.About, Slot.PointOne, Slot.PointTwo, Slot.PointThree]),
    ];

    public static IReadOnlyList<Piece> WithScene { get; } = [.. All.Where(p => p.HasScene)];

    public static Piece Of(PieceId id) => All.First(p => p.Id == id);
}
