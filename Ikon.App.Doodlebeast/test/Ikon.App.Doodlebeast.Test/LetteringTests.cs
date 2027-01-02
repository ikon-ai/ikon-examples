public class LetteringTests
{
    private const int Width = 400;

    /// <summary>The mark of a shape in a picture 400 wide.</summary>
    private static Mark Of(Func<int, int, bool> isIn) => Mark.Of([.. Enumerable.Range(0, Width * 200).Where(i => isIn(i % Width, i / Width))], Width);

    private static Mark Bar(int x, int y, int tall = 30) => Of((px, py) => px >= x && px < x + 4 && py >= y && py < y + tall);

    private static Mark Ell(int x, int y, int tall = 30) => Of((px, py) => px >= x && px < x + 18 && py >= y && py < y + tall && (px < x + 4 || py >= y + tall - 4));

    private static Mark Ring(int x, int y, int tall = 30) => Of((px, py) =>
    {
        var (dx, dy) = ((px - x - 9.0) / 9, (py - y - tall / 2.0) / (tall / 2.0));
        return dx * dx + dy * dy <= 1 && (px - x - 9.0) * (px - x - 9.0) / 25 + (py - y - tall / 2.0) * (py - y - tall / 2.0) / ((tall / 2.0 - 4) * (tall / 2.0 - 4)) > 1;
    });

    private static Mark Cross(int x, int y, int tall = 30) => Of((px, py) => px >= x && px < x + 18 && py >= y && py < y + tall && (Math.Abs(px - x - 9) < 2 || Math.Abs(py - y - 10) < 2));

    [Fact]
    public void AMarkKnowsItsBoxItsPenAndItsShape()
    {
        var bar = Bar(50, 20);
        var blob = Of((px, py) => (px - 100) * (px - 100) + (py - 100) * (py - 100) <= 400);

        Assert.Equal((50, 20, 54, 50), (bar.Left, bar.Top, bar.Right, bar.Bottom));
        Assert.InRange(bar.Pen, 3, 5);

        // A disc of 40 across has no pen's width: all of it is ink
        Assert.InRange(blob.Pen, 15, 45);
        Assert.True(Lettering.AreAlike(Ell(0, 0), Ell(200, 100)), "the same letter twice");
        Assert.True(Lettering.AreAlike(Ell(0, 0), Of((px, py) => px < 18 && py < 30 && (px >= 14 || py >= 26))), "a letter and its mirror image");
        Assert.False(Lettering.AreAlike(Ell(0, 0), Ring(0, 0)));
        Assert.False(Lettering.AreAlike(Ell(0, 0), Ell(0, 0, 60)), "the same letter twice as tall");
    }

    [Fact]
    public void DifferentStrokesOfOneHeightBesideEachOtherAreALineOfWriting()
    {
        // Five letters, a blot, and a stroke that hangs under the word and is no letter of it
        var marks = new[] { Cross(40, 50), Ell(70, 52), Ring(100, 49), Bar(130, 51), Ell(150, 50), Of((px, py) => (px - 300) * (px - 300) + (py - 140) * (py - 140) <= 900), Bar(85, 95) };
        var line = Assert.Single(Lettering.LinesOf(marks));

        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, line.Order().ToArray());
    }

    [Fact]
    public void WritingDownASheetThatLiesOnItsSideIsWritingToo()
    {
        // The same letters turned a quarter: each is 30 wide and they stand under each other
        Mark Turned(Mark mark, int x, int y) => mark with { Left = x, Top = y, Right = x + mark.Height, Bottom = y + mark.Width };
        var marks = new[] { Turned(Cross(0, 0), 50, 10), Turned(Ell(0, 0), 51, 40), Turned(Ring(0, 0), 49, 70), Turned(Bar(0, 0), 50, 100) };

        Assert.Single(Lettering.LinesOf(marks));
    }

    [Fact]
    public void TheSameThingInARowIsNoWriting()
    {
        // Four legs or five spikes in a row: one like the next
        Assert.Empty(Lettering.LinesOf([Ell(40, 50), Ell(70, 50), Ell(100, 51), Ell(130, 50)]));
        Assert.Empty(Lettering.LinesOf([Bar(40, 50), Bar(52, 50), Bar(64, 51), Bar(76, 50), Bar(88, 50)]));
    }

    [Fact]
    public void WhatIsColouredInIsNoLetter()
    {
        // A row of three filled shapes of one height: a triangle on its base, a ball, a triangle on its point
        var up = Of((px, py) => py is >= 50 and < 80 && Math.Abs(px - 55) * 2 <= py - 50);
        var ball = Of((px, py) => (px - 90) * (px - 90) + (py - 65) * (py - 65) <= 225);
        var down = Of((px, py) => py is >= 50 and < 80 && Math.Abs(px - 125) * 2 <= 80 - py);

        Assert.False(Lettering.AreAlike(up, ball));
        Assert.Empty(Lettering.LinesOf([up, ball, down]));
    }

    [Fact]
    public void TwoLettersOrLettersThatStandApartOrOffTheLineAreNotTakenForWriting()
    {
        Assert.Empty(Lettering.LinesOf([Cross(40, 50), Ring(70, 50)]));

        // Further apart than a space between words
        Assert.Empty(Lettering.LinesOf([Cross(40, 50), Ell(110, 50), Ring(180, 50)]));

        // Up and down by more than half their height: marks strewn about, not a line
        Assert.Empty(Lettering.LinesOf([Cross(40, 50), Ell(70, 85), Ring(100, 40), Bar(130, 90)]));

        // A large one among small ones is no letter of their word
        Assert.Empty(Lettering.LinesOf([Cross(40, 50), Ell(70, 0, 110), Ring(100, 50)]));
    }
}
