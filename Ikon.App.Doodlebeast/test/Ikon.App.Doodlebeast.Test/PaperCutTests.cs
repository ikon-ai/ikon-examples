public class PaperCutTests
{
    /// <summary>A round creature drawn with a pen in the middle of the sheet, 90 wide and 70 tall, with two eyes and a red nose.</summary>
    private static Sketch Creature(Sketch sheet) => sheet
        .Ring(150, 110, 45, 35, 3, Sketch.Pen)
        .Blob(135, 100, 4, 4, Sketch.Pen)
        .Blob(165, 100, 4, 4, Sketch.Pen)
        .Blob(150, 118, 7, 5, Sketch.Red);

    private static int Count(PaperCut cut) => cut.Solid.Count(s => s > 0);

    [Fact]
    public void ADrawingIsCutOutOfItsSheet()
    {
        var (cut, why) = PaperCut.Of(Creature(Sketch.Sheet()).Noise(1, 5).Pixels());

        Assert.Null(why);
        Assert.NotNull(cut);

        // The ellipse is 90 by 70, and the cut has a rim of paper and a small margin around it
        Assert.InRange(cut.Beast.Width, 94, 104);
        Assert.InRange(cut.Beast.Height, 74, 84);

        // The corners are outside the creature, and its middle, which is bare paper inside a closed line, is its own
        Assert.Equal(0, cut.Beast.AlphaAt(1, 1));
        Assert.Equal(255, cut.Beast.AlphaAt(cut.Beast.Width / 2, cut.Beast.Height / 2 - 15));
        Assert.InRange(Count(cut), Math.PI * 45 * 35, Math.PI * 50 * 40);
        Assert.InRange(cut.RimWidth, 3, 4);
    }

    [Fact]
    public void TheCreatureKeepsThePhotosOwnColours()
    {
        var (cut, _) = PaperCut.Of(Creature(Sketch.Sheet()).Pixels());
        var beast = cut!.Beast;
        var nose = ((beast.Height / 2 + 8) * beast.Width + beast.Width / 2) * 4;
        var darkestOnTheLeft = Enumerable.Range(0, beast.Width / 4).Min(x => beast.Rgba[(beast.Height / 2 * beast.Width + x) * 4]);

        Assert.True(beast.Rgba[nose] > 180 && beast.Rgba[nose + 1] < 90 && beast.Rgba[nose + 2] < 90, "the red nose is red");
        Assert.InRange(darkestOnTheLeft, 0, 70);
    }

    [Fact]
    public void AShadowAcrossTheSheetIsTakenOutOfThePaper()
    {
        // The right side of the photo has two thirds of the light of the left side
        var (lit, _) = PaperCut.Of(Creature(Sketch.Sheet()).Pixels());
        var (shaded, why) = PaperCut.Of(Creature(Sketch.Sheet()).Light((x, _) => 1 - x * 0.34).Noise(2, 4).Pixels());

        Assert.Null(why);
        Assert.InRange(Count(shaded!), Count(lit!) * 0.93, Count(lit!) * 1.07);

        // Bare paper inside the creature comes out as light on the dark side as on the light side
        var beast = shaded!.Beast;
        var (left, right) = ((beast.Height / 2 - 15) * beast.Width + 15, (beast.Height / 2 - 15) * beast.Width + beast.Width - 15);
        Assert.InRange(beast.Rgba[left * 4], 232, 255);
        Assert.InRange(beast.Rgba[right * 4], 232, 255);
    }

    [Fact]
    public void AHandThatHoldsTheSheetStaysBehind()
    {
        // A thumb comes in from the bottom edge of the photo and lies on the sheet, and a face looks over the top of it
        var photo = Creature(Sketch.Sheet()).Blob(150, 225, 20, 55, Sketch.Skin).Blob(150, 5, 35, 30, Sketch.Skin).Blob(140, 10, 3, 3, Sketch.Pen);
        var (cut, why) = PaperCut.Of(photo.Pixels());
        var (alone, _) = PaperCut.Of(Creature(Sketch.Sheet()).Pixels());

        Assert.Null(why);
        Assert.Equal(Count(alone!), Count(cut!));
        Assert.Equal(alone!.Beast.Height, cut!.Beast.Height);
        Assert.InRange(cut.Beast.Height, 74, 84);
    }

    [Fact]
    public void WritingBesideTheCreatureIsLeftOnTheSheet()
    {
        var withWords = Creature(Sketch.Sheet()).Line(55, 40, 85, 40, 3, Sketch.Pen).Line(55, 47, 75, 47, 3, Sketch.Pen);
        var (cut, _) = PaperCut.Of(withWords.Pixels());
        var (alone, _) = PaperCut.Of(Creature(Sketch.Sheet()).Pixels());

        Assert.Equal(alone!.Beast.Width, cut!.Beast.Width);
        Assert.Equal(Count(alone), Count(cut));
    }

    [Fact]
    public void ASheetWithOnlyAWordOnItGivesNoCreature()
    {
        // HELLO in large capitals, whose O is a closed line as a creature's outline is
        var (cut, why) = PaperCut.Of(Sketch.Sheet().Hello(70, 90, 30, 4, Sketch.Pen).Noise(4, 4).Pixels());

        Assert.Null(cut);
        Assert.Equal(NoCut.OnlyWriting, why);
    }

    [Fact]
    public void ANameWrittenCloseUnderTheCreatureStaysOnTheSheet()
    {
        // The letters are as near as a knob that would belong to the creature, and they are still writing
        var named = Creature(Sketch.Sheet()).Hello(120, 149, 9, 2, Sketch.Pen);
        var (cut, _) = PaperCut.Of(named.Pixels());
        var (alone, _) = PaperCut.Of(Creature(Sketch.Sheet()).Pixels());

        Assert.Equal(alone!.Beast.Height, cut!.Beast.Height);
        Assert.Equal(Count(alone), Count(cut));
    }

    [Fact]
    public void WhatIsWrittenOnTheCreatureBelongsToIt()
    {
        // A creature whose outline is open at the top, as wide as a third of it, with a word on its belly: the word is on it, not beside it
        Sketch Open() => Sketch.Sheet().Ring(150, 110, 70, 50, 3, Sketch.Pen).Box(125, 55, 175, 70, Sketch.Paper);
        var (cut, why) = PaperCut.Of(Open().Hello(118, 104, 12, 2, Sketch.Pen).Pixels());
        var (plain, _) = PaperCut.Of(Open().Pixels());

        Assert.Null(why);
        Assert.True(Count(cut!) > Count(plain!) + 100, "the word came along");
    }

    [Fact]
    public void ARowOfLegsThatThePenDidNotJoinIsNoWriting()
    {
        // Three strokes of different shapes hang a hair's breadth under the creature, as letters of a word would beside each other
        var legs = Creature(Sketch.Sheet()).Line(136, 146, 136, 157, 2, Sketch.Pen).Line(150, 148, 150, 157, 2, Sketch.Pen).Line(150, 157, 156, 157, 2, Sketch.Pen).Ring(166, 151, 4, 6, 2, Sketch.Pen);
        var (cut, _) = PaperCut.Of(legs.Pixels());
        var (alone, _) = PaperCut.Of(Creature(Sketch.Sheet()).Pixels());

        Assert.True(cut!.Beast.Height >= alone!.Beast.Height + 10, "the legs made the cut taller");
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(24, false)]
    public void ALineThatALooseHandLeftOpenStillHoldsItsInside(int gap, bool isClosed)
    {
        // A ring of 180 by 140 whose line is missing for some pixels on the right. A narrow gap is a slip of the pen, a wide one an opening
        var open = Sketch.Sheet().Ring(150, 110, 90, 70, 3, Sketch.Pen).Box(230, 110 - gap / 2, 245, 110 - gap / 2 + gap, Sketch.Paper);
        var cut = PaperCut.Of(open.Pixels()).Cut!;
        var middle = cut.Beast.AlphaAt(cut.Beast.Width / 2, cut.Beast.Height / 2);

        Assert.Equal(isClosed ? 255 : 0, middle);

        if (isClosed)
        {
            Assert.InRange(Count(cut), Math.PI * 90 * 70, Math.PI * 96 * 76);
        }
    }

    [Fact]
    public void ASecondLookCanPointOutWritingBesideTheCreatureAndNothingElse()
    {
        // A scrawl of joined-up letters right under the creature, which no rule takes for writing: one mark, so near that its rim of paper runs into the creature's
        var scrawl = Creature(Sketch.Sheet()).Line(128, 152, 140, 155, 2, Sketch.Pen).Line(140, 155, 152, 152, 2, Sketch.Pen).Line(152, 152, 166, 155, 2, Sketch.Pen);
        var cut = PaperCut.Of(scrawl.Pixels()).Cut!;
        var alone = PaperCut.Of(Creature(Sketch.Sheet()).Pixels()).Cut!;
        Assert.True(Count(cut) > Count(alone) + 50, "the scrawl is in the cut");

        Area InCut(double left, double top, double right, double bottom) => new(left / cut.Beast.Width, top / cut.Beast.Height, right / cut.Beast.Width, bottom / cut.Beast.Height);
        var (w, h) = (cut.Beast.Width, cut.Beast.Height);

        // A model's box is rough: this one is around the right half of the scrawl only, and the scrawl goes all the same
        var without = cut.Without([InCut(w / 2, h * 0.86, w * 0.8, h)]);
        Assert.InRange(Count(without), Count(alone) - 60, Count(alone) + 20);
        Assert.Equal(cut.Beast.Width, without.Beast.Width);
        Assert.Equal(0, without.Beast.AlphaAt(140 - 100, without.Beast.Height - cut.RimWidth - 3));

        // The creature keeps its own rim of paper where the scrawl's ran into it: two pixels under its lowest point
        Assert.Equal(255, without.Beast.AlphaAt(150 - 100, 147 - 70));

        // A box around everything, one that sits on the creature and reaches down to the scrawl, and one beside both take nothing away
        Assert.Same(cut, cut.Without([InCut(0, 0, w, h)]));
        Assert.Same(cut, cut.Without([InCut(w * 0.3, h * 0.3, w * 0.7, h)]));
        Assert.Same(cut, cut.Without([InCut(0, h * 0.86, w * 0.2, h)]));
        Assert.Same(cut, cut.Without([]));

        // A box around everything says nothing about a creature that is hollow in its middle either
        var hollow = PaperCut.Of(Sketch.Sheet().Ring(150, 100, 60, 40, 3, Sketch.Pen).Box(125, 55, 175, 70, Sketch.Paper).Line(130, 147, 142, 150, 2, Sketch.Pen).Line(142, 150, 156, 147, 2, Sketch.Pen).Pixels()).Cut!;
        Assert.Equal(0, hollow.Beast.AlphaAt(hollow.Beast.Width / 2, hollow.Beast.Height / 2));
        Assert.Same(hollow, hollow.Without([new Area(0, 0, 1, 1)]));
        Assert.NotSame(hollow, hollow.Without([new Area(0.3, 0.9, 0.7, 1)]));
    }

    [Fact]
    public void AKnobThatTouchesNothingStillBelongsWhenItIsNear()
    {
        // A dot just above the outline, as the knob of a feeler that the pen didn't join
        var (cut, _) = PaperCut.Of(Creature(Sketch.Sheet()).Blob(150, 68, 3.5, 3.5, Sketch.Pen).Pixels());
        var (alone, _) = PaperCut.Of(Creature(Sketch.Sheet()).Pixels());

        Assert.True(cut!.Beast.Height > alone!.Beast.Height, "the knob made the cut taller");
    }

    [Fact]
    public void ADrawingOnAScreenNeedsNoTable()
    {
        var (cut, why) = PaperCut.Of(Creature(new Sketch(300, 225, (255, 255, 255))).Pixels());

        Assert.Null(why);
        Assert.InRange(cut!.Beast.Width, 94, 104);
    }

    [Fact]
    public void AnEmptySheetHasNoDrawing()
    {
        var (cut, why) = PaperCut.Of(Sketch.Sheet().Noise(3, 5).Pixels());

        Assert.Null(cut);
        Assert.Equal(NoCut.NoDrawing, why);
    }

    [Fact]
    public void APhotoWithoutASheetIsRefused()
    {
        var (dark, whyDark) = PaperCut.Of(new Sketch(300, 225, Sketch.Table).Blob(150, 110, 45, 35, Sketch.Skin).Light((_, _) => 0.5).Pixels());
        var (small, whySmall) = PaperCut.Of(new Sketch(300, 225, Sketch.Table).Box(125, 90, 175, 130, Sketch.Paper).Blob(150, 110, 10, 10, Sketch.Pen).Pixels());

        Assert.Null(dark);
        Assert.Equal(NoCut.NoPaper, whyDark);
        Assert.Null(small);
        Assert.Equal(NoCut.NoPaper, whySmall);
    }

    [Fact]
    public void LightWallsAndBedclothesAreNoSheetOfPaper()
    {
        // A light wall above and a light bed on the left of a dark room, with something dark enclosed where they meet: light, large, and not the shape of a sheet
        var room = new Sketch(300, 225, Sketch.Table).Box(0, 0, 300, 85, Sketch.Paper).Box(0, 85, 115, 225, Sketch.Paper).Blob(60, 55, 25, 20, Sketch.Green);
        var (cut, why) = PaperCut.Of(room.Pixels());

        Assert.Null(cut);
        Assert.Equal(NoCut.NoPaper, why);

        // The same thing on a sheet with a corner under a hand is a drawing on paper
        var held = new Sketch(300, 225, Sketch.Table).Box(30, 20, 270, 205, Sketch.Paper).Blob(150, 110, 25, 20, Sketch.Green).Blob(270, 205, 45, 40, Sketch.Skin);
        Assert.NotNull(PaperCut.Of(held.Pixels()).Cut);
    }

    [Theory]
    [InlineData(0, 0.99, 1.0)]
    [InlineData(75, 0.85, 0.87)]
    [InlineData(125, 0.46, 0.48)]
    public void HowMuchOfItsHullAShapeFills(int notch, double least, double most)
    {
        // A square of 150 with a square corner cut out of it. The hull of what is left is the square without half of the notch
        var shape = Enumerable.Range(0, 200 * 200).Select(i => i % 200 is >= 25 and < 175 && i / 200 is >= 25 and < 175 && !(i % 200 >= 175 - notch && i / 200 >= 175 - notch)).ToArray();

        Assert.InRange(PaperCut.Solidity(shape, 200, 200), least, most);
    }

    [Fact]
    public void ALargePhotoIsWorkedOnSmall()
    {
        // A photo that is wider than the longest side that is worked on, and only a strip high, so that the test is quick
        var large = new Sketch(PaperCut.Longest * 6 / 5, 90, Sketch.Table).Box(20, 5, PaperCut.Longest * 6 / 5 - 20, 85, Sketch.Paper).Ring(600, 45, 150, 30, 6, Sketch.Pen);
        var (cut, _) = PaperCut.Of(large.Pixels());

        // The ring is 300 wide in the photo, which is shrunk by a sixth
        Assert.InRange(cut!.Beast.Width, 250 + 6, 250 + 30);
    }
}
