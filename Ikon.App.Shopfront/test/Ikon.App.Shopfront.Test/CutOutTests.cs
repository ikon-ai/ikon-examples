public sealed class CutOutTests
{
    private const int Size = 100;

    private static readonly Area Middle = new(0.3, 0.3, 0.7, 0.7);

    /// <summary>A red square on a blue table.</summary>
    private static readonly Pixels Photo = Some.Pixels(Size, Size, (x, y) => IsSquare(x, y) ? (200, 20, 20, 255) : (20, 40, 200, 255));

    [Fact]
    public void The_product_keeps_its_own_pixels_and_loses_the_table()
    {
        var cut = CutOut.Of(Photo, [Some.Mask(Size, Size, IsSquare)], Middle, isFurry: false)!;
        var middle = (cut.Product.Height / 2 * cut.Product.Width + cut.Product.Width / 2) * 4;

        Assert.Equal(new byte[] { 200, 20, 20, 255 }, cut.Product.Rgba[middle..(middle + 4)]);
        Assert.Equal(0, cut.Product.AlphaAt(0, 0));
        Assert.Equal(0, cut.CutOff);

        // No blue at the edge, where a rim of the table would show
        for (var i = 0; i < cut.Product.Rgba.Length; i += 4)
        {
            Assert.False(cut.Product.Rgba[i + 3] > 0 && cut.Product.Rgba[i + 2] > 100, $"Pixel {i / 4} is still blue");
        }
    }

    [Fact]
    public void Both_of_a_pair_are_taken_and_the_cup_beside_them_is_not()
    {
        var cut = CutOut.Of(Photo, [Some.Mask(Size, Size, (x, y) => IsSquare(x, y) && x < 48), Some.Mask(Size, Size, (x, y) => IsSquare(x, y) && x > 52), Some.Mask(Size, Size, (x, y) => x > 85 && y > 40 && y < 60)], Middle, isFurry: false)!;

        Assert.InRange(cut.Box.Right - cut.Box.Left, 0.4, 0.55);
    }

    [Fact]
    public void Specks_go_and_pinholes_are_filled_but_a_handles_hole_stays()
    {
        var mask = Some.Mask(Size, Size, (x, y) => IsSquare(x, y) && !(x == 50 && y == 40) && !(x is > 55 and < 65 && y is > 45 and < 60) || x == 5 && y == 5);
        var cut = CutOut.Of(Photo, [mask], new Area(0, 0, 1, 1), isFurry: false)!;
        var (left, top) = ((int)Math.Round(cut.Box.Left * Size), (int)Math.Round(cut.Box.Top * Size));

        Assert.True(left > 10);
        Assert.Equal(255, cut.Product.AlphaAt(50 - left, 40 - top));
        Assert.Equal(0, cut.Product.AlphaAt(60 - left, 52 - top));
    }

    [Fact]
    public void A_product_that_leaves_the_photo_is_noticed()
    {
        var cut = CutOut.Of(Photo, [Some.Mask(Size, Size, (x, y) => x < 40 && y is > 30 and < 70)], new Area(0, 0.3, 0.4, 0.7), isFurry: false)!;

        Assert.True(cut.CutOff > 0.9);
    }

    [Fact]
    public void Nothing_is_left_when_no_object_is_where_the_product_was_seen() =>
        Assert.Null(CutOut.Of(Photo, [Some.Mask(Size, Size, (x, y) => x > 85)], Middle, isFurry: false));

    [Fact]
    public void Only_cuts_that_really_differ_are_compared_and_the_largest_is_first()
    {
        var whole = Cut(1000);
        var nearlyWhole = Cut(980);
        var half = Cut(500);

        Assert.Equal([whole, half], CutOut.Different([half, nearlyWhole, whole]));

        static CutOut Cut(int seen) => new(Some.Pixels(1000, 1, (x, _) => (200, 20, 20, x < seen ? 255 : 0)), Middle, new Span(0, 1), 0, new Colour(200, 20, 20));
    }

    private static bool IsSquare(int x, int y) => x is >= 30 and < 70 && y is >= 30 and < 70;
}
