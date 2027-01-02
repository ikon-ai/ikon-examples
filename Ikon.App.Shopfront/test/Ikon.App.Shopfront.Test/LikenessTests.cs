/// <summary>A glass, 40 wide, with a dark label in the middle, in front of a green room.</summary>
public sealed class LikenessTests
{
    private const int Size = 60;

    private static readonly Pixels Photo = Some.Pixels(Size, Size, (x, y) => IsLabel(x, y) ? (60, 20, 20, 255) : IsGlass(x, y, 10, 50) ? (40, 160, 60, 255) : (0, 0, 0, 0));

    [Fact]
    public void A_clean_glass_of_the_same_shape_is_accepted_and_can_be_seen_through()
    {
        var cleaned = Clean(10, 50, (62, 22, 20));

        Assert.Null(Likeness.Compare(Photo, cleaned));

        var clear = Likeness.Clear(Photo, cleaned);
        Assert.True(clear.AlphaAt(14, 14) < 90);
        Assert.True(clear.AlphaAt(30, 30) > 240);
        Assert.Equal(new byte[] { 60, 20, 20 }, clear.Rgba[((30 * Size + 30) * 4)..((30 * Size + 30) * 4 + 3)]);
    }

    [Fact]
    public void Another_shape_or_colour_is_refused()
    {
        Assert.Equal(Mismatch.Shape, Likeness.Compare(Photo, Clean(18, 42, (60, 20, 20)))?.Kind);
        Assert.Equal(Mismatch.Colours, Likeness.Compare(Photo, Clean(10, 50, (20, 60, 220)))?.Kind);
        Assert.Equal(Mismatch.Shape, Likeness.Compare(Photo, Some.Pixels(Size, Size, (_, _) => (255, 255, 255, 255)))?.Kind);
    }

    [Fact]
    public void The_squares_are_seen_only_through_what_is_clear()
    {
        var shown = Likeness.OnSquares(Some.Pixels(24, 24, (x, _) => x < 12 ? (200, 10, 10, 255) : (200, 10, 10, 0)));

        Assert.Equal(new byte[] { 200, 10, 10, 255 }, shown.Rgba[..4]);
        Assert.NotEqual(new byte[] { 200, 10, 10, 255 }, shown.Rgba[(20 * 4)..(21 * 4)]);
        Assert.All(Enumerable.Range(0, 24 * 24), i => Assert.Equal(255, shown.Rgba[i * 4 + 3]));
    }

    private static Pixels Clean(int from, int to, (int R, int G, int B) label) => Some.Pixels(Size, Size, (x, y) =>
        IsLabel(x, y) ? (label.R, label.G, label.B, 255) : !IsGlass(x, y, from, to) ? (255, 255, 255, 255) : IsGlass(x, y, from + 2, to - 2) ? (250, 250, 250, 255) : (190, 200, 200, 255));

    private static bool IsLabel(int x, int y) => x is >= 20 and < 40 && y is >= 25 and < 40;

    private static bool IsGlass(int x, int y, int from, int to) => x >= from && x < to && y >= from && y < to;
}
