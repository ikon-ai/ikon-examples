public class InkTests
{
    private static readonly Stroke Line = new(1, 3, [(10, 20.5, 1), (459.25, 700, 0)]);

    [Fact]
    public void Ink_is_the_same_after_its_way_as_bytes()
    {
        var read = Ink.Read(Ink.Write([Line, Line]))!;
        Assert.Equal(2, read.Count);
        Assert.Equal((Line.Pen, Line.Color), (read[1].Pen, read[1].Color));
        Assert.Equal(Line.Points, read[1].Points);
    }

    /// <summary>The browser writes and reads the same bytes (ink-code.ts).</summary>
    [Fact]
    public void The_bytes_are_what_the_browser_expects() => Assert.Equal([1, 3, 1, 0, 0x80, 0x02, 0x20, 0x05, 255], Ink.Write([new Stroke(1, 3, [(10, 20.5, 1)])]));

    public static TheoryData<byte[]> Broken => new()
    {
        new byte[] { 1, 3 },
        new byte[] { 1, 3, 2, 0, 0, 0, 0, 0, 0 },
        new byte[] { 9, 3, 1, 0, 0, 0, 0, 0, 0 },
        new byte[] { 1, 8, 1, 0, 0, 0, 0, 0, 0 },
        new byte[] { 1, 3, 0, 0 },
        new byte[] { 1, 3, 1, 0, 0xFF, 0xFF, 0, 0, 0 },
    };

    [Theory]
    [MemberData(nameof(Broken))]
    public void Anything_else_is_refused(byte[] bytes) => Assert.Null(Ink.Read(bytes));

    [Fact]
    public void More_than_a_signature_may_have_is_refused()
    {
        Assert.NotNull(Ink.Read(Ink.Write(Enumerable.Repeat(Line, Ink.MostStrokes))));
        Assert.Null(Ink.Read(Ink.Write(Enumerable.Repeat(Line, Ink.MostStrokes + 1))));
    }
}
