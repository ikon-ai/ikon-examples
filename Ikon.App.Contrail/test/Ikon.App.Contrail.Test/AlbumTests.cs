/// <summary>What is kept of drawings, for whom, and what the picture of one shows.</summary>
public class AlbumTests
{
    private static Dot[] Line(float x, float z, float toX, float toZ, int dots = 20) => [.. Enumerable.Range(0, dots).Select(i => new Dot(x + (toX - x) * i / (dots - 1), 700, z + (toZ - z) * i / (dots - 1), i))];

    private static Album.Page Page(string owner, params (string By, Dot[] Dots)[] strokes) => new("one", owner, Drawing.ToBytes([.. strokes.Select(s => s.Dots)]), [.. strokes.Select(s => s.By)]);

    private static float White(byte[] rgba, int width, float x, float y) => rgba[((int)y * width + (int)x) * 4] / 255f;

    [Fact]
    public void Nothing_is_left_of_the_drawings_of_somebody_deleted() => Assert.Null(Album.Without(Page("guest", ("guest", Line(0, 0, 300, 0)), ("friend", Line(0, 90, 300, 90))), "guest"));

    [Fact]
    public void The_strokes_of_somebody_deleted_leave_the_drawings_of_others_and_the_picture()
    {
        var (mine, theirs) = (Line(0, 0, 300, 0), Line(0, 300, 300, 0));
        var left = Album.Without(Page("me", ("me", mine), ("guest", theirs), ("me", Line(0, 300, 300, 300))), "guest")!;
        Assert.Equal(["me", "me"], left.DrawnBy);
        Assert.Equal([0, 300], Drawing.FromBytes(left.Strokes).Select(s => s[0].Z));
        Assert.True(White(Sketch.Postcard([mine, theirs, Line(0, 300, 300, 300)]), Sketch.Width, 640, 400) > 0.95);
        Assert.True(White(Sketch.Postcard(Drawing.FromBytes(left.Strokes)), Sketch.Width, 640, 400) < 0.8);
    }

    [Fact]
    public void The_picture_shows_the_lines_the_right_way_around()
    {
        // An L seen from above: north is up and east is right
        var picture = Sketch.Postcard([[.. Line(0, -400, 0, 0), .. Line(20, 0, 300, 0)]]);
        var (left, bottom) = (640 - 150 * 1.56f, 400 + 200 * 1.56f);
        Assert.True(White(picture, Sketch.Width, left, 400) > 0.95);
        Assert.True(White(picture, Sketch.Width, 640, bottom) > 0.95);
        Assert.True(White(picture, Sketch.Width, 640 + 150 * 1.5f, 400) < 0.8);
    }

    [Fact]
    public void A_check_sees_a_small_drawing_at_the_end_of_a_long_way()
    {
        var ring = Enumerable.Range(0, 37).Select(i => new Dot(8000 + 100 * MathF.Sin(i * 0.1745f), 700, 100 - 100 * MathF.Cos(i * 0.1745f), 100 + i)).ToArray();
        IReadOnlyList<IReadOnlyList<Dot>> whole = [[.. Line(0, 0, 7980, 0, 300), .. ring]];
        var sheet = Sketch.Sheet(new TrailLook(whole, [ring], 0));

        // From above in the lower right corner: a ring 300 pixels wide with nothing in its middle
        Assert.True(White(sheet, Sketch.SheetSize, 576 - 150, 576) > 0.95);
        Assert.True(White(sheet, Sketch.SheetSize, 576 + 149, 576) > 0.95);
        Assert.True(White(sheet, Sketch.SheetSize, 576, 576) < 0.9);
    }

    [Theory]
    [InlineData("  A heart ", "A heart")]
    [InlineData("<b>{name}</b>", "bnameb")]
    [InlineData("A very long sentence that nobody would ever call a title", "")]
    [InlineData(null, "")]
    public void A_title_is_a_few_plain_words(string? title, string expected) => Assert.Equal(expected, Drawing.CleanTitle(title));
}
