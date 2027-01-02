public class FinishTests
{
    private static readonly Shape Ball = new(new Lump().Pack());

    [Fact]
    public void What_an_AI_asks_for_is_brought_within_what_can_be_drawn()
    {
        var wild = new Finish("  <b>Tea  pot!!</b> of the very long and never ending name ", "blue", "#12ab", (Pattern)99, 7, (Surface)(-1),
            [.. Enumerable.Range(0, 9).Select(i => new Detail(DetailKind.Knob, i % 4 == 0 ? 9999 : i, "red", 50))]);

        var finish = FinishRules.Check(wild, Ball.Grains);

        Assert.Equal("bTea potb of the very lo", finish.Name);
        Assert.Equal(FinishRules.Ember, finish.Color);
        Assert.Equal("#FFFFFF", finish.Second);
        Assert.Equal(Pattern.Plain, finish.Pattern);
        Assert.Equal(1, finish.Scale);
        Assert.Equal(Surface.Clear, finish.Surface);
        Assert.Equal(FinishRules.MostDetails, finish.Details.Count);
        Assert.All(finish.Details, d => Assert.True(d is { Grain: >= 0 and < 9999, Color: "#FFFFFF", Size: 1 }));
    }

    [Fact]
    public void A_good_finish_stays_as_it_is()
    {
        var good = new Finish("Blue Teapot", "#2A5BD7", "#FFFFFF", Pattern.Spots, 0.4, Surface.Pearly, [new Detail(DetailKind.Spout, 12, "#2A5BD7", 0.7)]);

        var finish = FinishRules.Check(good, Ball.Grains);

        Assert.Equal(good, finish with { Details = good.Details });
        Assert.Equal(good.Details, finish.Details);
        var read = FinishRules.FromJson(FinishRules.ToJson(finish), Ball.Grains);
        Assert.Equal(good, read with { Details = good.Details });
        Assert.Equal(good.Details, read.Details);
    }

    [Fact]
    public void Parts_sit_on_the_grain_that_sticks_out_farthest_on_their_side()
    {
        var parts = FinishRules.Place(Ball, [new DetailWish(DetailKind.Knob, Side.Top, "#FFFFFF", 0.5), new DetailWish(DetailKind.Spout, Side.Left, "#FFFFFF", 0.5)]);

        var highest = Enumerable.Range(0, Ball.Grains).MaxBy(i => Ball.At(i).Y);
        var leftmost = Enumerable.Range(0, Ball.Grains).MinBy(i => Ball.At(i).X);
        Assert.Equal([highest, leftmost], parts.Select(p => p.Grain));
    }

    [Fact]
    public void Two_eyes_on_one_side_sit_beside_each_other_and_no_two_parts_share_a_grain()
    {
        var wishes = Enumerable.Repeat(new DetailWish(DetailKind.Eye, Side.Front, "#FFFFFF", 0.5), 2).Concat(Enumerable.Repeat(new DetailWish(DetailKind.Bead, Side.Top, "#FFFFFF", 0.5), 9));

        var parts = FinishRules.Place(Ball, wishes);

        Assert.Equal(FinishRules.MostDetails, parts.Count);
        Assert.Equal(parts.Count, parts.Select(p => p.Grain).Distinct().Count());
        var (left, right) = (Ball.At(parts[0].Grain), Ball.At(parts[1].Grain));
        Assert.InRange(Math.Sqrt(Math.Pow(left.X - right.X, 2) + Math.Pow(left.Z - right.Z, 2)), 0.2, 0.5);
        Assert.InRange(Math.Abs(left.Y - right.Y), 0, 0.1);
        Assert.True(left.Z > 0.25 && right.Z > 0.25, $"The eyes are {left.Z:0.00} and {right.Z:0.00} to the front");
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"pattern\":\"Zigzag\"}")]
    [InlineData("null")]
    public void A_finish_that_can_not_be_read_is_raw_glass(string json) => Assert.Equal(Finish.Raw, FinishRules.FromJson(json, Ball.Grains));
}

public class ShapeTests
{
    [Fact]
    public void A_lump_is_the_same_after_it_was_kept_as_bytes()
    {
        var shape = new Shape(new Lump().Pack());

        var read = Shape.FromBytes(shape.ToBytes(), shape.Grains)!;

        Assert.Equal(shape.Numbers, read.Numbers);
        Assert.Null(Shape.FromBytes(shape.ToBytes().AsSpan(3), shape.Grains));
    }

    [Fact]
    public void The_picture_for_the_AI_shows_the_form()
    {
        var round = new Lump();
        var cut = new Lump();
        cut.Apply([5, 0, 0, 0, 0, 100, 0, 0], seat: 0);
        cut.Settle(4);

        var one = new Shape(round.Pack());
        var two = new Shape(cut.Pack());

        Assert.Equal(1, one.Pieces);
        Assert.Equal(2, two.Pieces);
        Assert.StartsWith("one piece, round", one.Describe(), StringComparison.Ordinal);
        Assert.StartsWith("two pieces", two.Describe(), StringComparison.Ordinal);
        // The middle row of two halves has a gap, and that of a ball has none
        string Middle(Shape shape) => shape.Picture().Split('\n') is var rows ? rows[rows.Length / 2].Trim() : "";
        Assert.DoesNotContain(' ', Middle(one));
        Assert.Contains(' ', Middle(two));
    }
}
