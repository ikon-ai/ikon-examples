public class DrawingTests
{
    [Fact]
    public void Others_get_only_lines_that_were_checked()
    {
        var drawing = new Drawing([]);
        drawing.Take(0, [Line(1), Line(2)]);
        var judged = drawing.Lines;

        // While somebody looks at them, the second one is taken back and another one drawn
        Assert.Equal(Taken.New, drawing.Take(1, []));
        drawing.Take(1, [Line(3)]);
        var kept = drawing.Keep(judged, _ => { });
        Assert.Equal(Ink.Write([Line(1)]), kept.Ink);
        Assert.False(kept.IsWhole);

        var all = drawing.Keep(drawing.Lines, _ => { });
        Assert.Equal((1, true), (all.From, all.IsWhole));
        Assert.Equal(Ink.Write([Line(3)]), all.Added);
    }

    [Fact]
    public void Lines_that_were_taken_back_leave_the_others_too()
    {
        var drawing = new Drawing([Line(1), Line(2)]);
        Assert.Equal(Taken.Back, drawing.Take(1, [Line(3)]));
        var kept = drawing.Keep([], _ => { });
        Assert.Equal((1, true, 0), (kept.From, kept.IsBack, kept.Added.Length));
        Assert.Equal(Ink.Write([Line(1)]), kept.Ink);
        Assert.False(drawing.Keep([], _ => { }).IsBack);
    }

    [Fact]
    public void A_line_after_refused_ones_is_not_taken()
    {
        var drawing = new Drawing([Line(1)]);
        drawing.Take(1, [Line(2)]);
        Assert.Equal(1, drawing.Refuse());

        // It was sent before the page heard of it
        Assert.Equal(Taken.Unknown, drawing.Take(2, [Line(3)]));
        Assert.Single(drawing.Lines);
        Assert.Equal(Taken.New, drawing.Take(1, [Line(3)]));
    }

    [Fact]
    public void Too_much_is_told_and_leaves_the_rest()
    {
        var drawing = new Drawing([.. Enumerable.Repeat(Line(1), Ink.MostStrokes)]);
        Assert.Equal(Taken.Full, drawing.Take(Ink.MostStrokes, [Line(2)]));
        Assert.Equal(Ink.MostStrokes, drawing.Lines.Count);
        Assert.Equal(Taken.Full, new Drawing([]).Take(0, [new Stroke(0, 0, [.. Enumerable.Repeat((1.0, 1.0, 1.0), Ink.MostPoints + 1)])]));
    }

    [Fact]
    public void What_could_not_be_kept_does_not_count_as_seen()
    {
        var drawing = new Drawing([]);
        drawing.Take(0, [Line(1)]);
        Assert.Throws<InvalidOperationException>(() => drawing.Keep(drawing.Lines, _ => throw new InvalidOperationException()));
        Assert.Equal(0, drawing.Refuse());
    }

    private static Stroke Line(int x) => new(0, 0, [(x, 1, 1)]);
}
