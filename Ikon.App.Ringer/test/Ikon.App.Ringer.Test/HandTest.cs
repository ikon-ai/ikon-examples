public class HandTest
{
    private static int[] Circle(int x, int y, int size, int points, double shake = 0, double open = 0) =>
        [.. Enumerable.Range(0, points + 1).SelectMany(i =>
        {
            var turn = i * Math.Tau * (1 - open) / points;
            var off = shake * (i % 2 == 0 ? 1 : -1);
            return new[] { (int)(x + (Math.Cos(turn) * (size + off))), (int)(y + (Math.Sin(turn) * (size + off))) };
        })];

    private static (double Width, double Middle) BoxOf(IReadOnlyList<IReadOnlyList<int>> ink)
    {
        var xs = ink.SelectMany(s => s.Where((_, i) => i % 2 == 0)).ToList();
        return (xs.Max() - xs.Min(), (xs.Max() + xs.Min()) / 2.0);
    }

    [Theory]
    [InlineData(100, 200)]
    [InlineData(300, 500)]
    public void ADrawingGetsTheSizeAndThePlaceOfThePersonsOwn(int size, int x)
    {
        var drawn = BoxOf(Hand.Of([[Circle(x, 500, size, 60)]]).Draw([Circle(500, 500, 400, 12)], new Random(1)));
        Assert.InRange(drawn.Width, Math.Max(250, size * 2) - 60, Math.Max(250, size * 2) + 60);
        Assert.InRange(drawn.Middle, x - 60, x + 60);
    }

    [Fact]
    public void AShakyHandDrawsShakyLines()
    {
        var calm = Hand.Of([[Circle(500, 500, 300, 120)]]);
        var shaky = Hand.Of([[Circle(500, 500, 300, 120, shake: 8)]]);
        Assert.True(shaky.Shake > calm.Shake * 2);
    }

    [Fact]
    public void WhoeverLeavesRingsOpenGetsOpenRings()
    {
        int GapOf(double open)
        {
            var ring = Hand.Of([[Circle(500, 500, 300, 120, open: open)]]).Draw([Circle(500, 500, 300, 40)], new Random(4))[0];
            return (int)Math.Sqrt(Math.Pow(ring[0] - ring[^2], 2) + Math.Pow(ring[1] - ring[^1], 2));
        }

        Assert.True(GapOf(0.15) > GapOf(0) + 60);
    }

    [Fact]
    public void ThePointsOfAPersonAndOfTheRingerLieEquallyFarApart()
    {
        var real = Hand.Even([Circle(500, 500, 300, 700)]);
        var fake = Hand.Of([real]).Draw([Circle(500, 500, 300, 9)], new Random(2));
        Assert.InRange(StepOf(fake[0]), StepOf(real[0]) * 0.8, StepOf(real[0]) * 1.25);

        static double StepOf(IReadOnlyList<int> s) => Enumerable.Range(1, (s.Count / 2) - 1).Average(i => Math.Sqrt(Math.Pow(s[2 * i] - s[(2 * i) - 2], 2) + Math.Pow(s[(2 * i) + 1] - s[(2 * i) - 1], 2)));
    }

    [Fact]
    public void ADrawingStaysOnThePaper()
    {
        var corner = Hand.Of([[Circle(900, 900, 90, 40)]]) with { Size = 900 };
        Assert.All(corner.Draw([Circle(500, 500, 400, 12), [100, 100, 900, 900]], new Random(5)).SelectMany(s => s), v => Assert.InRange(v, 1, 999));
    }
}
