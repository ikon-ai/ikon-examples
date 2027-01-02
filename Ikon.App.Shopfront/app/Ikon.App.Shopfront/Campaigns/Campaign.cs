/// <summary>Where the light in the photo comes from. The scenes get the same light, and the shadow falls away from it.</summary>
public enum Light { Even, Left, Right }

/// <summary>How the photo was taken. The scenes are seen from the same angle.</summary>
public enum Angle
{
    [Description("From the side, at the height of the product")] Level,
    [Description("Looking down at it a little, so that its top can be seen")] High,
    [Description("From straight above, lying flat")] Above,
}

/// <summary>Where the product in the pieces comes from.</summary>
public enum Truth
{
    /// <summary>The pixels of the photo, cut out.</summary>
    Photo,

    /// <summary>A model cleaned what is seen through the glass, and the result passed <see cref="Likeness"/>.</summary>
    Cleaned,
}

/// <summary>A picture in the app's public files.</summary>
public sealed record Picture(string Path, string Url, int Width, int Height);

/// <summary>A part of a picture, in fractions of its size.</summary>
public sealed record Area(double Left, double Top, double Right, double Bottom)
{
    public double Size => Math.Max(0, Right - Left) * Math.Max(0, Bottom - Top);

    /// <summary>How much of this area is inside another one, from 0 to 1.</summary>
    public double Inside(Area other) =>
        Size <= 0 ? 0 : new Area(Math.Max(Left, other.Left), Math.Max(Top, other.Top), Math.Min(Right, other.Right), Math.Min(Bottom, other.Bottom)).Size / Size;

    public Area Grow(double by) => new(Math.Max(0, Left - by), Math.Max(0, Top - by), Math.Min(1, Right + by), Math.Min(1, Bottom + by));
}

/// <param name="Photo">As it was uploaded, only smaller.</param>
/// <param name="Cutout">The product alone, on nothing.</param>
/// <param name="Box">Where the cut-out was in the photo.</param>
/// <param name="Foot">Where the product touches the table, in fractions of the cut-out's width.</param>
/// <param name="Seen">What is plainly visible, in plain words.</param>
/// <param name="Label">The words on the product.</param>
public sealed record Product(Picture Photo, Picture Cutout, Area Box, Span Foot, Light Light, Angle Angle, Truth Truth, string Noun, IReadOnlyList<string> Seen, string Label);

public sealed record Span(double From, double To);

/// <summary>What holds the campaign together, in a few plain words.</summary>
/// <param name="Line">The idea in one sentence.</param>
/// <param name="Tone">Two or three words for how it speaks.</param>
/// <param name="Place">Where the pictures are set, for the painter.</param>
public sealed record Idea(string Line, string Tone, string Place);

/// <summary>A whole campaign at one moment. Every change makes a new one, so that undo is only going back.</summary>
/// <param name="Copies">The first language is the one the others are written from.</param>
/// <param name="Scenes">The id of the generated picture of each piece that has one.</param>
/// <param name="Told">What the person said about the product. Only this and <see cref="Product.Seen"/> may be claimed.</param>
public sealed record Campaign(Product Product, Idea Idea, Look Look, IReadOnlyList<Copy> Copies, IReadOnlyDictionary<PieceId, string> Scenes, IReadOnlyList<string> Told, string Price)
{
    public Copy CopyIn(string? language) => Copies.FirstOrDefault(c => c.Language == language) ?? Copies[0];

    /// <summary>What the words may be about.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> Sources => [Product.Noun, Product.Label, .. Product.Seen, .. Told, Price];

    /// <summary>Whether a line written by hand differs from the one that is there.</summary>
    public bool IsRewrite(string language, Slot slot, string text) => Copy.Clean(text, Copy.LongestOf(slot)) != CopyIn(language)[slot];

    public Campaign Rewrite(string language, Slot slot, string text) =>
        this with { Copies = [.. Copies.Select(c => c.Language == language ? c.With(slot, text) : c)] };
}
