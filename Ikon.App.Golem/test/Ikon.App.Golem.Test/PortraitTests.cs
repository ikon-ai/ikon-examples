public class PortraitTests
{
    private const int Side = 32;
    private const string Paper = "#102030";
    private const string RedBall = "belly body ball #cc2222 at=0,.6,0 size=.8,.8,.8";

    // Without a face line nothing but the lumps is drawn
    private static Figure Of(params string[] parts) => Figure.Raw with { Paper = Paper, Face = "", Parts = parts };

    /// <summary>The colour at a place of one view, both from 0 to 1 with the origin at the top left.</summary>
    private static (int R, int G, int B) At(Portrait.Drawn drawn, int view, double x, double y)
    {
        var i = (((int)(y * Side) * drawn.Width) + (view * Side) + (int)(x * Side)) * 3;
        return (drawn.Rgb[i], drawn.Rgb[i + 1], drawn.Rgb[i + 2]);
    }

    private static bool IsRed((int R, int G, int B) c) => c.R > 80 && c.R > c.G * 2 && c.R > c.B * 2;

    private static bool IsBlue((int R, int G, int B) c) => c.B > 80 && c.B > c.R * 2 && c.B > c.G * 2;

    [Fact]
    public void A_lump_is_drawn_where_it_stands_in_its_colour_on_the_paper()
    {
        var drawn = Portrait.Draw(Of(RedBall), Side);

        Assert.Equal((Side * Portrait.Views, Side), (drawn.Width, drawn.Height));

        for (var view = 0; view < Portrait.Views; view++)
        {
            Assert.True(IsRed(At(drawn, view, 0.5, 0.6)), $"view {view}");
            Assert.Equal((0x10, 0x20, 0x30), At(drawn, view, 0.05, 0.05));
        }
    }

    [Fact]
    public void What_is_behind_shows_from_the_side_and_from_the_back()
    {
        var drawn = Portrait.Draw(Of(RedBall, "pack body ball #2222cc at=0,.6,-.45 size=.5,.5,.5"), Side);

        Assert.True(IsRed(At(drawn, 0, 0.5, 0.6)));
        Assert.True(IsBlue(At(drawn, 2, 0.5, 0.6)));

        // From the side the front is on one edge of the figure and the back on the other
        var row = Enumerable.Range(0, Side).Select(x => At(drawn, 1, (x + 0.5) / Side, 0.6)).ToList();
        Assert.True(row.FindIndex(IsRed) >= 0 && row.FindIndex(IsBlue) >= 0);
        Assert.True(row.FindLastIndex(IsBlue) > row.FindLastIndex(IsRed));
    }

    [Fact]
    public void A_mirrored_lump_is_drawn_on_both_sides()
    {
        var drawn = Portrait.Draw(Of(RedBall, "ear head ball #2222cc at=.55,.6,0 size=.3,.3,.3 mirror"), Side);
        var row = Enumerable.Range(0, Side).Select(x => At(drawn, 0, (x + 0.5) / Side, 0.6)).ToList();

        Assert.True(row.FindIndex(IsBlue) < row.FindIndex(IsRed));
        Assert.True(row.FindLastIndex(IsBlue) > row.FindLastIndex(IsRed));
    }

    [Fact]
    public void Every_shape_and_a_cut_can_be_drawn()
    {
        var plain = Portrait.Draw(Of(RedBall), 16);

        foreach (var line in new[]
        {
            "arm arm roll #2222cc pts=.3,.8,0;.8,.5,.2 r=.1,.07 mirror",
            "crate body box #2222cc at=0,1.2,0 size=.4,.4,.4 r=.05 turn=0,30,10",
            "hat head drum #2222cc at=0,1.2,0 size=0,.4,0 r=.3,.2",
            "belt body ring #2222cc at=0,.6,0 r=.45,.06",
            "hole body ball #2222cc at=0,.6,.4 size=.3,.3,.3 cut",
        })
        {
            Assert.NotEqual(plain.Rgb, Portrait.Draw(Of(RedBall, line), 16).Rgb);
        }
    }

    [Fact]
    public void The_face_is_drawn_on_the_front_only()
    {
        static List<(int, int, int)> All(Portrait.Drawn drawn, int view) => [.. Enumerable.Range(0, Side * Side).Select(i => At(drawn, view, ((i % Side) + 0.5) / Side, ((i / Side) + 0.5) / Side))];

        var blind = Portrait.Draw(Of(RedBall), Side);
        var seeing = Portrait.Draw(Of(RedBall) with { Face = "eyes=2 y=.7 gap=.3 size=.2 iris=#2222cc mouth=.45 width=.3" }, Side);

        Assert.DoesNotContain(All(blind, 0), IsBlue);
        Assert.Contains(All(seeing, 0), IsBlue);
        Assert.Equal(All(blind, 2), All(seeing, 2));
    }

    [Fact]
    public void The_file_is_a_PNG_of_what_was_drawn()
    {
        var drawn = Portrait.Draw(Of(RedBall), Side);
        var png = Portrait.Png(drawn);

        Assert.Equal([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], png[..8]);
        Assert.Equal("IHDR", System.Text.Encoding.ASCII.GetString(png, 12, 4));
        Assert.Equal([0, 0, 0, Side * Portrait.Views, 0, 0, 0, Side, 8, 2, 0, 0, 0], png[16..29]);

        // Every PNG ends with these bytes, the last four being the check sum of "IEND": a reader refuses a file whose sums are wrong
        Assert.Equal([0, 0, 0, 0, 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82], png[^12..]);

        var length = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(33, 4));
        Assert.Equal("IDAT", System.Text.Encoding.ASCII.GetString(png, 37, 4));
        using var rows = new MemoryStream();
        using (var zlib = new System.IO.Compression.ZLibStream(new MemoryStream(png, 41, length), System.IO.Compression.CompressionMode.Decompress))
        {
            zlib.CopyTo(rows);
        }

        var unpacked = rows.ToArray();
        Assert.Equal(drawn.Height * ((drawn.Width * 3) + 1), unpacked.Length);
        Assert.Equal(drawn.Rgb[..(drawn.Width * 3)], unpacked[1..((drawn.Width * 3) + 1)]);
    }
}
