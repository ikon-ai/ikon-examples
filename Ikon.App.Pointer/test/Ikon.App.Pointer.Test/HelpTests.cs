public sealed class HelpTests
{
    private static readonly Box Here = new(0.1, 0.1, 0.2, 0.2);
    private static readonly Box There = new(0.7, 0.7, 0.8, 0.8);

    private static Finding Point(string say, Box? at, string praise = "", string warning = "") => new("point", say, say, "Do you see it?", praise, warning, at);

    private static Finding Other(string what, string say = "", string praise = "") => new(what, say, "", "", praise, "", null);

    private static Help Pointing()
    {
        var help = new Help("How do I add a chart?");
        help.Take(Point("Press Insert", Here), Why.Ask);
        return help;
    }

    [Fact]
    public void AStepWithoutAPlaceAsksInsteadOfPointing()
    {
        var move = new Help("How?").Take(Point("Press Insert", null), Why.Ask)!;
        Assert.Equal((Phase.Unsure, "Do you see it?", null), (move.Phase, move.Say, move.Place));
    }

    [Fact]
    public void AFinishedStepIsPraisedAndCounted()
    {
        var help = Pointing();
        var move = help.Take(Point("Press Chart", There, "That's it."), Why.Changed)!;
        Assert.Equal((Phase.Pointing, "That's it.", There), (move.Phase, move.Praise, move.Place));
        Assert.Equal(["Press Insert"], help.Done.Select(s => s.Say));
        Assert.Equal(2, help.Number);
    }

    [Fact]
    public void AChangeThatIsNotTheStepSaysNothing()
    {
        var help = Pointing();
        Assert.Null(help.Take(Other("wait"), Why.Changed));
        Assert.Null(help.Take(Point("Press Insert", Here), Why.Changed));
        Assert.Null(help.Take(Point("Press the word Insert", Here), Why.Changed));
        Assert.Empty(help.Done);
        Assert.Equal(Here, help.Now!.Place);
    }

    [Fact]
    public void SomebodyWhoWentElsewhereGetsANewWayWithoutPraise()
    {
        var help = Pointing();
        var move = help.Take(Point("Press Back", There), Why.Changed)!;
        Assert.Equal(("Press Back", ""), (move.Say, move.Praise));
        Assert.Empty(help.Done);
    }

    [Fact]
    public void NotThereNeverCountsAsDone()
    {
        var help = Pointing();
        help.Take(Point("Press More", There, "That's it."), Why.Lost);
        Assert.Empty(help.Done);
    }

    [Fact]
    public void NextCountsOnlyWhenTheWayGoesOn()
    {
        var help = Pointing();
        help.Take(Point("Press Insert", Here), Why.Next);
        Assert.Empty(help.Done);
        help.Take(Point("Press Chart", There), Why.Next);
        Assert.Single(help.Done);
    }

    [Fact]
    public void AFinalPressIsWarnedOfAndItsPlaceHeldBack()
    {
        var help = Pointing();
        var careful = help.Take(Point("Press Send", There, "That's it.", "The letter goes out."), Why.Changed)!;
        Assert.Equal((Phase.Careful, "The letter goes out.", null), (careful.Phase, careful.Say, careful.Place));

        var shown = help.ShowRisky()!;
        Assert.Equal((Phase.Pointing, There, true), (shown.Phase, shown.Place, shown.IsRisky));
        Assert.Null(help.ShowRisky());
    }

    [Fact]
    public void AWarningAtTheSamePlaceIsNeverPassedOver()
    {
        var help = Pointing();
        Assert.Equal(Phase.Careful, help.Take(Point("Press Pay", Here, warning: "This pays."), Why.Changed)!.Phase);
    }

    [Theory]
    [InlineData(Why.Next)]
    [InlineData(Why.Say)]
    [InlineData(Why.Again)]
    public void AStepThatIsNotDoneYetIsShownAgainAndNotCounted(Why why)
    {
        var help = Pointing();
        var move = help.Take(Other("wait"), why)!;
        Assert.Equal((Phase.Pointing, (Box?)Here), (move.Phase, move.Place));
        Assert.Empty(help.Done);
    }

    [Fact]
    public void AWarningStandsAgainWhenTheScreenWaits()
    {
        var help = Pointing();
        help.Take(Point("Press Pay", There, warning: "This pays."), Why.Changed);
        var move = help.Take(Other("wait"), Why.Say)!;
        Assert.Equal((Phase.Careful, "This pays.", (Box?)null), (move.Phase, move.Say, move.Place));
    }

    [Fact]
    public void AWarningThatWasReadDoesNotComeBackWhenTheButtonLightsUp()
    {
        var help = Pointing();
        help.Take(Point("Press Pay", There, warning: "This pays."), Why.Changed);
        help.ShowRisky();
        Assert.Null(help.Take(Point("Press the Pay button", There, warning: "This pays."), Why.Changed));

        // Another press that can't be taken back is warned of anew
        Assert.Equal(Phase.Careful, help.Take(Point("Press Send", Here, warning: "This sends."), Why.Changed)!.Phase);
    }

    [Fact]
    public void LookingAgainNeverCountsAStepThatNobodyDid()
    {
        var help = Pointing();
        help.Take(Point("Press the word Insert", Here), Why.Again);
        help.Take(Point("Press Chart", There), Why.Again);
        Assert.Empty(help.Done);
    }

    [Fact]
    public void ADoubtWithoutWordsStillAsksSomething()
    {
        Assert.NotEmpty(new Help("How do I add a chart?").Take(Other("ask"), Why.Ask)!.Say);
    }

    [Fact]
    public void AfterLeavingItTheFinalPlaceIsNotShown()
    {
        var help = Pointing();
        help.Take(Point("Press Send", There, "", "The letter goes out."), Why.Next);
        help.Stop();
        Assert.True(help.IsOver);
        Assert.Null(help.ShowRisky());
    }

    [Fact]
    public void AScreenThatKeepsChangingIsNotLookedAtForever()
    {
        var help = Pointing();

        for (var i = 0; i < Help.MostLooksByItself; i++)
        {
            Assert.True(help.MayLook(Why.Changed));
            help.Take(Other("wait"), Why.Changed);
        }

        Assert.False(help.MayLook(Why.Changed));
        Assert.True(help.MayLook(Why.Next));
    }

    [Fact]
    public void NothingIsLookedAtWhileAWarningStandsOrAfterTheEnd()
    {
        var help = Pointing();
        help.Take(Point("Press Send", There, "", "The letter goes out."), Why.Next);
        Assert.False(help.MayLook(Why.Changed));
        help.Take(Other("finished", "Done."), Why.Next);
        Assert.False(help.MayLook(Why.Changed));
    }

    [Fact]
    public void ALongTalkKeepsTheQuestionAndTheLastWords()
    {
        var help = new Help("How do I add a chart?");

        for (var i = 0; i < 20; i++)
        {
            help.Say($"word {i}.");
        }

        var situation = help.Situation(Why.Say);
        Assert.Contains("How do I add a chart?", situation, StringComparison.Ordinal);
        Assert.Contains("word 19.", situation, StringComparison.Ordinal);
        Assert.DoesNotContain("word 3.", situation, StringComparison.Ordinal);
    }
}
