public class RigTests
{
    private static readonly (int R, int G, int B) Nothing = (0, 0, 0);

    /// <summary>A round body in a 400 by 400 cut-out, from 100 to 300 across and 80 to 240 down.</summary>
    private static Sketch Body() => new Sketch(400, 400, Nothing).Blob(200, 160, 100, 80, Sketch.Green);

    /// <summary>The body on two legs, 30 wide, that reach down to 340.</summary>
    private static Sketch OnLegs() => Body().Box(145, 225, 175, 340, Sketch.Green).Box(225, 225, 255, 340, Sketch.Green);

    private static readonly Seen WholeBody = Some.Part(PartKind.Body, 100, 80, 300, 240);
    private static readonly Seen LeftLeg = Some.Part(PartKind.Leg, 140, 238, 180, 345);
    private static readonly Seen RightLeg = Some.Part(PartKind.Leg, 220, 238, 260, 345);

    private static Rig Of(Sketch sketch, params Seen[] seen)
    {
        var (beast, solid) = sketch.CutOut(Nothing);
        return Rig.Of(seen, beast, solid).Rig;
    }

    [Fact]
    public void TwoLegsArePinnedWhereTheyLeaveTheBodyAndTheCreatureWalks()
    {
        var rig = Of(OnLegs(), WholeBody, LeftLeg, RightLeg);

        Assert.False(rig.IsFallback);
        Assert.Equal(Gait.Walk, rig.Gait);
        Assert.Equal(2, rig.Count(PartKind.Leg));
        Assert.Empty(rig.Refused);

        var left = rig.Limbs.Single(l => l.Joint.X < 0.5);
        Assert.InRange(left.Joint.X * 400, 155, 165);
        Assert.InRange(left.Joint.Y * 400, 236, 242);
        Assert.InRange(left.Tip.Y * 400, 335, 341);
        Assert.Equal(-1, left.Parent);
    }

    [Fact]
    public void ABoxThatIsTooSmallForItsLimbStillGivesTheWholeLimb()
    {
        // A model's boxes are 18 wide and stop short of the feet, around legs that are 30 wide and 115 long
        var rig = Of(OnLegs(), WholeBody, Some.Part(PartKind.Leg, 151, 238, 169, 320), Some.Part(PartKind.Leg, 231, 238, 249, 320));

        Assert.Equal(Gait.Walk, rig.Gait);
        Assert.All(rig.Limbs, leg =>
        {
            Assert.InRange(leg.Tip.Y * 400, 335, 341);
            Assert.InRange(leg.Reach * 400, 13, 20);
        });
    }

    [Fact]
    public void WhatItHasDecidesHowItGetsAbout()
    {
        var wings = Body().Box(40, 140, 110, 170, Sketch.Green).Box(290, 140, 360, 170, Sketch.Green);
        var winged = Of(wings, WholeBody, Some.Part(PartKind.Wing, 35, 135, 104, 175), Some.Part(PartKind.Wing, 296, 135, 365, 175));
        var oneLegged = Of(Body().Box(145, 225, 175, 340, Sketch.Green), WholeBody, LeftLeg);
        var plain = Of(Body(), WholeBody);

        Assert.Equal(Gait.Fly, winged.Gait);
        Assert.Equal(Gait.Hop, oneLegged.Gait);
        Assert.Equal(Gait.Hop, plain.Gait);

        // A creature that has no limbs and was given none is rigged as it is, which is no failure
        Assert.False(plain.IsFallback);
    }

    [Fact]
    public void ALimbThatNobodyPointedAtIsFoundWhenItIsLikeOneThatWasFound()
    {
        // The model gave one leg of two. The other is as large, as long and in the same place under the body
        var rig = Of(OnLegs(), WholeBody, LeftLeg);

        Assert.Equal(2, rig.Count(PartKind.Leg));
        Assert.Equal(Gait.Walk, rig.Gait);
        Assert.Contains(rig.Limbs, l => l.Joint.X * 400 is > 230 and < 250 && l.Tip.Y * 400 > 330);

        // What sticks out of its side is as large as a leg, and it is no leg: it is not where legs are. A stump of a third of a leg's length is none either
        var more = Of(OnLegs().Box(288, 150, 395, 180, Sketch.Green).Box(190, 230, 210, 268, Sketch.Green), WholeBody, LeftLeg);
        Assert.Equal(2, more.Count(PartKind.Leg));
        Assert.Equal(2, more.Limbs.Count);

        // A short leg that was pointed at and a long thing under the body, three times its length: not one more of the same
        var uneven = Of(Body().Box(145, 225, 175, 280, Sketch.Green).Box(225, 225, 255, 362, Sketch.Green), WholeBody, Some.Part(PartKind.Leg, 140, 238, 180, 284));
        Assert.Single(uneven.Limbs);
    }

    [Fact]
    public void TwoArmsInOneBoxAreTwoArms()
    {
        // Two arms on each side, one above the other. The model gave one box for each pair
        var sketch = OnLegs().Box(30, 120, 112, 136, Sketch.Green).Box(30, 170, 112, 186, Sketch.Green).Box(288, 120, 370, 136, Sketch.Green).Box(288, 170, 370, 186, Sketch.Green);
        var rig = Of(sketch, WholeBody, LeftLeg, RightLeg, Some.Part(PartKind.Arm, 25, 115, 108, 190), Some.Part(PartKind.Arm, 292, 115, 375, 190));

        Assert.Equal(4, rig.Count(PartKind.Arm));
        Assert.Equal(2, rig.Count(PartKind.Leg));
        Assert.Equal(2, rig.Limbs.Count(l => l.Kind == PartKind.Arm && l.Joint.X < 0.5 && l.Tip.X * 400 < 40));
    }

    [Fact]
    public void TwoLobesAreWingsWhateverTheyWereCalled()
    {
        // Wide flat lobes at both sides that hang on the body by a narrower place, each called an arm, as a model calls the wings of an angel
        var lobed = Body().Blob(60, 130, 55, 30, Sketch.Green).Blob(340, 130, 55, 30, Sketch.Green);
        var rig = Of(lobed, WholeBody, Some.Part(PartKind.Arm, 5, 100, 108, 160), Some.Part(PartKind.Arm, 292, 100, 395, 160));

        Assert.Equal(2, rig.Count(PartKind.Wing));
        Assert.Equal(Gait.Fly, rig.Gait);

        // Thin arms stay arms, and thick straight ones too: they are nowhere wider than where they hang on the body
        var thin = Of(Body().Box(30, 140, 112, 156, Sketch.Green).Box(288, 140, 370, 156, Sketch.Green), WholeBody, Some.Part(PartKind.Arm, 25, 135, 108, 160), Some.Part(PartKind.Arm, 292, 135, 375, 160));
        var thick = Of(Body().Box(20, 130, 112, 180, Sketch.Green).Box(288, 130, 380, 180, Sketch.Green), WholeBody, Some.Part(PartKind.Arm, 15, 125, 106, 185), Some.Part(PartKind.Arm, 294, 125, 385, 185));
        Assert.Equal(2, thin.Count(PartKind.Arm));
        Assert.Equal(2, thick.Count(PartKind.Arm));

        // Thin arms that end in round mittens are wider out there than at the body, and still no lobes: they fill little of their length
        var mittens = Of(Body().Box(40, 140, 112, 156, Sketch.Green).Blob(36, 148, 17, 17, Sketch.Green).Box(288, 140, 360, 156, Sketch.Green).Blob(364, 148, 17, 17, Sketch.Green), WholeBody, Some.Part(PartKind.Arm, 15, 128, 108, 168), Some.Part(PartKind.Arm, 292, 128, 385, 168));
        Assert.Equal(2, mittens.Count(PartKind.Arm));
        Assert.Equal(0, mittens.Count(PartKind.Wing));

        // Small round paws are lobes too, and too small to fly with
        var paws = Of(Body().Blob(88, 150, 24, 16, Sketch.Green).Blob(312, 150, 24, 16, Sketch.Green), WholeBody, Some.Part(PartKind.Arm, 60, 130, 104, 170), Some.Part(PartKind.Arm, 296, 130, 340, 170));
        Assert.Equal(2, paws.Count(PartKind.Arm));

        // Wings that grow out of the whole flank are nowhere wider than where they hang on the body, and wide all along
        var flanks = Of(Body().Blob(95, 160, 70, 45, Sketch.Green).Blob(305, 160, 70, 45, Sketch.Green), WholeBody, Some.Part(PartKind.Arm, 20, 112, 100, 208), Some.Part(PartKind.Arm, 300, 112, 380, 208));
        Assert.Equal(2, flanks.Count(PartKind.Wing));
        Assert.Equal(Gait.Hop, thick.Gait);
    }

    [Fact]
    public void ASingleLimbAtTheSideIsATailAndTwoAcrossFromEachOtherAreArms()
    {
        // One thin limb at the right of a creature on two legs, which a model called an arm
        var tailed = Of(OnLegs().Box(288, 150, 370, 166, Sketch.Green), WholeBody, LeftLeg, RightLeg, Some.Part(PartKind.Arm, 292, 145, 375, 170));
        Assert.Equal(1, tailed.Count(PartKind.Tail));
        Assert.Equal(0, tailed.Count(PartKind.Arm));

        // A single bushy one is a tail too, and nothing to fly with
        var bushy = Of(OnLegs().Blob(340, 130, 55, 30, Sketch.Green), WholeBody, LeftLeg, RightLeg, Some.Part(PartKind.Arm, 292, 100, 395, 160));
        Assert.Equal(1, bushy.Count(PartKind.Tail));
        Assert.Equal(Gait.Walk, bushy.Gait);

        // One at each side, both called tails
        var armed = Of(OnLegs().Box(30, 150, 112, 166, Sketch.Green).Box(288, 150, 370, 166, Sketch.Green), WholeBody, LeftLeg, RightLeg, Some.Part(PartKind.Tail, 25, 145, 108, 170), Some.Part(PartKind.Tail, 292, 145, 375, 170));
        Assert.Equal(2, armed.Count(PartKind.Arm));
        Assert.Equal(0, armed.Count(PartKind.Tail));
    }

    [Fact]
    public void WhatHangsUnderTheBodyAndPointsDownIsALegWhateverItWasCalled()
    {
        var rig = Of(OnLegs(), WholeBody, LeftLeg with { Kind = PartKind.Arm }, RightLeg with { Kind = PartKind.Arm });

        Assert.Equal(2, rig.Count(PartKind.Leg));
        Assert.Equal(Gait.Walk, rig.Gait);

        // Fat round legs are lobes, and no wings: nothing flies with what it stands on
        var stout = Of(Body().Blob(150, 262, 28, 45, Sketch.Green).Blob(250, 262, 28, 45, Sketch.Green), WholeBody, Some.Part(PartKind.Arm, 122, 236, 178, 307), Some.Part(PartKind.Arm, 222, 236, 278, 307));
        Assert.Equal(2, stout.Count(PartKind.Leg));
        Assert.Equal(Gait.Walk, stout.Gait);
    }

    [Fact]
    public void ABoxThatHoldsNothingOfTheCreatureIsNoLimb()
    {
        var rig = Of(OnLegs(), WholeBody, LeftLeg, RightLeg, Some.Part(PartKind.Arm, 330, 20, 390, 70));

        Assert.Equal(2, rig.Limbs.Count);
        Assert.Single(rig.Refused);
    }

    [Fact]
    public void ABoxThroughTheMiddleOfTheBodyIsNoLimb()
    {
        // The lower half of the body is called a leg: it hangs on the rest along the body's whole width
        var rig = Of(OnLegs(), WholeBody, LeftLeg, RightLeg, Some.Part(PartKind.Leg, 100, 160, 300, 236));

        Assert.Equal(2, rig.Limbs.Count);
        Assert.Single(rig.Refused);
        Assert.False(rig.IsFallback);
    }

    [Fact]
    public void ALimbIsFoundByItsShapeWhenItsBoxTakesInSomeOfTheBody()
    {
        // A model's boxes for the legs start well inside the body, which is what a quick look gives
        var rig = Of(OnLegs(), WholeBody, Some.Part(PartKind.Leg, 135, 190, 185, 345), Some.Part(PartKind.Leg, 215, 190, 265, 345));

        Assert.Equal(2, rig.Count(PartKind.Leg));
        Assert.All(rig.Limbs, leg =>
        {
            // The pin is where the leg leaves the body, at about 232 to 240 down, and not where the box began
            Assert.InRange(leg.Joint.Y * 400, 226, 246);
            Assert.InRange(leg.Piece.Width, 30, 60);
        });
    }

    [Fact]
    public void LimbsNeverLeaveTheCreatureWithoutABody()
    {
        // A small round body with four long thick limbs: together they are far more of the creature than the body is
        var sketch = new Sketch(400, 400, Nothing).Blob(200, 200, 40, 40, Sketch.Green).Box(182, 0, 218, 170, Sketch.Green).Box(182, 230, 218, 400, Sketch.Green).Box(0, 182, 170, 218, Sketch.Green).Box(230, 182, 400, 218, Sketch.Green);
        var rig = Of(sketch, Some.Part(PartKind.Body, 160, 160, 240, 240), Some.Part(PartKind.Arm, 180, 0, 220, 162), Some.Part(PartKind.Tail, 180, 238, 220, 400), Some.Part(PartKind.Arm, 0, 180, 162, 220), Some.Part(PartKind.Arm, 238, 180, 400, 220));

        Assert.False(rig.IsFallback);
        Assert.Equal(3, rig.Limbs.Count);
        Assert.Single(rig.Refused);
    }

    [Fact]
    public void ATailTakesTheBallAtItsEndWithItThoughTheBallIsThickerThanTheTail()
    {
        // A thin tail to the right of the body with a ball at its end. The model's box stops before the ball
        var sketch = Body().Box(290, 150, 350, 166, Sketch.Green).Blob(362, 158, 22, 22, Sketch.Red);
        var rig = Of(sketch, WholeBody, Some.Part(PartKind.Tail, 296, 146, 345, 170));
        var tail = Assert.Single(rig.Limbs);

        Assert.InRange(tail.Tip.X * 400, 378, 385);
        Assert.InRange(tail.Joint.X * 400, 292, 304);
        Assert.InRange(tail.Piece.Height, 40, 50);
    }

    [Fact]
    public void ALegThatPointsUpIsNoLeg()
    {
        var horned = Body().Box(185, 20, 215, 95, Sketch.Green);
        var asLeg = Of(horned, WholeBody, Some.Part(PartKind.Leg, 180, 15, 220, 84));
        var asArm = Of(horned, WholeBody, Some.Part(PartKind.Arm, 180, 15, 220, 84));

        Assert.Empty(asLeg.Limbs);
        Assert.Single(asArm.Limbs);
    }

    [Fact]
    public void WhenMostOfWhatWasPointedAtIsNotThereTheCreatureIsAHoppingBlob()
    {
        var rig = Of(OnLegs(), WholeBody, LeftLeg, Some.Part(PartKind.Wing, 10, 10, 60, 60), Some.Part(PartKind.Arm, 330, 300, 390, 390), Some.Part(PartKind.Tail, 320, 150, 390, 170));

        Assert.True(rig.IsFallback);
        Assert.Equal(Gait.Hop, rig.Gait);
        Assert.Empty(rig.Limbs);
        Assert.Empty(rig.Features);
    }

    [Fact]
    public void WithoutABodyNothingIsBelieved()
    {
        var rig = Of(OnLegs(), LeftLeg, RightLeg);

        Assert.True(rig.IsFallback);
        Assert.Empty(rig.Limbs);
    }

    [Fact]
    public void EyesAndAMouthMustBeOnTheCreatureAndNotOnALimb()
    {
        var eyed = OnLegs().Blob(170, 140, 10, 10, Sketch.Pen).Blob(230, 140, 10, 10, Sketch.Pen);
        var rig = Of(eyed, WholeBody, LeftLeg, RightLeg,
            Some.Part(PartKind.Eye, 158, 128, 182, 152),
            Some.Part(PartKind.Eye, 218, 128, 242, 152),
            Some.Part(PartKind.Eye, 20, 20, 40, 40),
            Some.Part(PartKind.Eye, 150, 280, 170, 300),
            Some.Part(PartKind.Mouth, 110, 90, 290, 230),
            Some.Part(PartKind.Mouth, 180, 180, 220, 195),
            Some.Part(PartKind.Mouth, 180, 200, 220, 215));

        Assert.Equal(2, rig.Count(PartKind.Eye));
        Assert.Equal(1, rig.Count(PartKind.Mouth));
        Assert.Equal(4, rig.Refused.Count);

        // The lid is the green of the body around the eye, and the line the eye's own black
        var eye = rig.Features.First(f => f.Kind == PartKind.Eye);
        Assert.Equal("#3CA050", eye.Lid);
        Assert.Equal("#1C1C22", eye.Line);
    }

    [Fact]
    public void ACreatureHasNoMoreEyesThanTheMost()
    {
        var eyes = Enumerable.Range(0, 9).Select(i => Some.Part(PartKind.Eye, 120 + i * 18, 150, 132 + i * 18, 162));
        var rig = Of(Body(), [WholeBody, .. eyes]);

        Assert.Equal(Rig.MostEyes, rig.Count(PartKind.Eye));
    }

    [Fact]
    public void AHeadCarriesItsEyesAndWhatGrowsOnIt()
    {
        // A head on a neck above the body, with an ear on the head
        var sketch = new Sketch(400, 400, Nothing).Blob(200, 260, 100, 80, Sketch.Green).Box(190, 140, 210, 185, Sketch.Green).Blob(200, 120, 45, 28, Sketch.Green).Box(222, 40, 240, 102, Sketch.Green).Blob(185, 118, 6, 6, Sketch.Pen);
        var rig = Of(sketch, Some.Part(PartKind.Body, 100, 180, 300, 340), Some.Part(PartKind.Head, 150, 90, 250, 150), Some.Part(PartKind.Arm, 220, 38, 242, 98), Some.Part(PartKind.Eye, 177, 110, 193, 126));
        var head = rig.Limbs.ToList().FindIndex(l => l.Kind == PartKind.Head);

        Assert.Equal(2, rig.Limbs.Count);
        Assert.Equal(-1, rig.Limbs[head].Parent);
        Assert.Equal(head, rig.Limbs.Single(l => l.Kind == PartKind.Arm).Parent);
        Assert.Equal(head, rig.Features.Single().Parent);
    }

    [Fact]
    public void ThePiecesPutBackTogetherAreTheCutOut()
    {
        var sketch = OnLegs().Box(40, 140, 110, 170, Sketch.Green).Box(290, 120, 380, 150, Sketch.Green).Blob(170, 140, 10, 10, Sketch.Pen);
        var (beast, solid) = sketch.CutOut(Nothing);
        var (rig, sheet) = Rig.Of([WholeBody, LeftLeg, RightLeg, Some.Part(PartKind.Arm, 30, 130, 112, 180), Some.Part(PartKind.Tail, 288, 110, 390, 160)], beast, solid);
        var back = new byte[beast.Rgba.Length];

        Assert.Equal(4, rig.Limbs.Count);
        Assert.NotNull(sheet);

        // The browser draws the body's piece and then each limb's where it belongs. With no pin turned, that is the creature and nothing else
        foreach (var piece in rig.Limbs.Select(l => l.Piece).Prepend(rig.Body!))
        {
            for (var y = 0; y < piece.Height; y++)
            {
                for (var x = 0; x < piece.Width; x++)
                {
                    var from = ((piece.Y + y) * sheet.Width + piece.X + x) * 4;

                    if (sheet.Rgba[from + 3] > 0)
                    {
                        sheet.Rgba.AsSpan(from, 4).CopyTo(back.AsSpan(((piece.Top + y) * 400 + piece.Left + x) * 4));
                    }
                }
            }
        }

        var wrong = Enumerable.Range(0, solid.Length).Where(i => !(solid[i] > 0 ? beast.Rgba.AsSpan(i * 4, 4).SequenceEqual(back.AsSpan(i * 4, 4)) : back[i * 4 + 3] == 0)).Select(i => $"pixel {i % 400},{i / 400}").FirstOrDefault();
        Assert.Null(wrong);

        Assert.All(rig.Limbs, limb =>
        {
            // A limb's piece is the limb and the round patch under its pin, not the creature again
            Assert.InRange(limb.Piece.Width * limb.Piece.Height, 1500, 12000);
            Assert.InRange(limb.Reach * 400, 10, 40);

            // Under the pin the piece has pixels of the body too, or a gap would open when it turns
            var (x, y) = ((int)(limb.Joint.X * 400) - limb.Piece.Left, (int)(limb.Joint.Y * 400) - limb.Piece.Top);
            var towardsBody = limb.Kind == PartKind.Leg ? (x, y - 6) : limb.Joint.X < 0.5 ? (x + 6, y) : (x - 6, y);
            Assert.True(sheet.Rgba[((limb.Piece.Y + towardsBody.Item2) * sheet.Width + limb.Piece.X + towardsBody.Item1) * 4 + 3] > 0, $"the {limb.Kind} has a patch of the body under its pin");
        });
    }
}
