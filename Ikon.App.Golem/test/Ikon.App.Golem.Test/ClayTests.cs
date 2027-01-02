public class ClayTests
{
    [Fact]
    public void Reads_a_lump_with_its_words_in_any_order()
    {
        var usual = Clay.Read("nose head ball #AA5533 at=0,1.4,.3 size=.2,.1,.2 soft=.04 mirror");
        var other = Clay.Read("nose ball at=0,1.4,.3 mirror size=.2,.1,.2 head soft=.04 color=#AA5533");

        Assert.NotNull(usual);
        Assert.Equal(JsonSerializer.Serialize(usual), JsonSerializer.Serialize(other));
        Assert.Equal(("nose", "head", "ball", "#aa5533", true, false), (usual.Name, usual.On, usual.Shape, usual.Color, usual.Mirror, usual.Cut));
        Assert.Equal([0, 1.4, 0.3], usual.At);
    }

    [Theory]
    [InlineData("nose head ball at=0,1,0")]
    [InlineData("nose wing ball #aa5533 at=0,1,0")]
    [InlineData("nose head blob #aa5533 at=0,1,0")]
    [InlineData("nose head ball #aa5533")]
    [InlineData("arm arm roll #aa5533 pts=0,1,0 r=.1,.1")]
    [InlineData("")]
    public void A_line_without_what_it_needs_is_no_lump(string line) => Assert.Null(Clay.Read(line));

    // Sizes from an AI go straight into the mould, where a huge one would take all the browser's memory
    [Fact]
    public void Wild_numbers_are_held_within_the_table()
    {
        var lump = Clay.Read("x body roll #aa5533 pts=1e9,0,0;NaN,-1e9,0;0,0,0 size=9999,9999,9999 r=500,-3 soft=80")!;

        Assert.All(lump.Points.SelectMany(p => p).Concat(lump.Size), n => Assert.InRange(n, -3, 3));
        Assert.InRange(lump.R, 0.01, 1.5);
        Assert.InRange(lump.R2, 0.01, 1.5);
        Assert.InRange(lump.Soft, 0, 0.4);
    }

    [Fact]
    public void A_face_needs_to_know_where_it_sits()
    {
        Assert.Null(Clay.ReadFace("eyes=2 size=.2"));

        var face = Clay.ReadFace("eyes=9 y=1.5 gap=.3 size=.2 iris=green mouth=1.2 width=.3")!;
        Assert.Equal(3, face.Eyes.Count);
        Assert.StartsWith("#", face.Eyes.Color, StringComparison.Ordinal);
    }

    [Fact]
    public void A_change_replaces_by_name_adds_and_removes_and_leaves_the_rest()
    {
        string[] lines = ["belly body ball #aa5533 at=0,1,0", "beard head ball #ffffff at=0,1,0", "hat head ball #223344 at=0,2,0"];

        var changed = Clay.Change(lines, ["hat head drum #ff66aa at=0,2,0", "tie body box #cc0000 at=0,1,1", "hat nonsense"], ["beard"]);

        Assert.Equal([lines[0], "hat head drum #ff66aa at=0,2,0", "tie body box #cc0000 at=0,1,1"], changed);
    }

    [Fact]
    public void A_figure_never_grows_past_the_most_lumps()
    {
        var many = Enumerable.Range(0, 200).Select(i => $"b{i} body ball #aa5533 at=0,1,0").ToList();
        Assert.Equal(Clay.Most, Clay.Change([], many, []).Count);
        Assert.Equal(Clay.Most, Clay.ReadAll(many).Count);
    }

    [Theory]
    [InlineData("#223344", true)]
    [InlineData("#e8e0d0", false)]
    [InlineData("red; background: url(x)", false)]
    public void Knows_dark_paper(string paper, bool isDark) => Assert.Equal(isDark, Clay.IsDark(paper));

    [Fact]
    public void Raw_clay_is_readable()
    {
        Assert.Equal(Figure.Raw.Parts.Count, Clay.ReadAll(Figure.Raw.Parts).Count);
        Assert.NotNull(Clay.ReadFace(Figure.Raw.Face));
    }

    [Fact]
    public void Only_the_last_lines_of_a_talk_are_kept()
    {
        var figure = Enumerable.Range(0, 50).Aggregate(Figure.Raw, (f, i) => f.Heard(Speaker.Person, $"{i}"));
        Assert.Equal(Figure.Remembered, figure.Talk.Count);
        Assert.Equal("49", figure.Talk[^1].Words);
    }
}
