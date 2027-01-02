/// <summary>What a model's draft must look like to become a job card, and what the app can draw.</summary>
public class CardTests
{
    private static DraftStep Step(string action = "Loosen the nut.", string result = "The nut is off.", int minutes = 2, string? caution = null) => new(action, result, minutes, "loosen", "nut", "clockwise", 1, "spanner", caution);

    private static Draft Draft(int steps = 3, string fault = "The washer is worn.") => new(fault, ["Spanner", "spanner", " "], ["Washer"], [.. Enumerable.Range(0, steps).Select(_ => Step())]);

    [Fact]
    public void AGoodDraftBecomesACardWithToolsBeforeParts()
    {
        var (card, fault) = Cards.From(Draft());
        Assert.Null(fault);
        Assert.Equal([("Spanner", false), ("Washer", true)], card!.Items.Select(i => (i.Name, i.IsPart)));
        Assert.Equal(3, card.Steps.Count);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(30)]
    public void ACardWithTooFewOrTooManyStepsIsRefusedWholeAndNeverCut(int steps)
    {
        var (card, fault) = Cards.From(Draft(steps));
        Assert.Null(card);
        Assert.NotNull(fault);
    }

    [Fact]
    public void TheMostStepsStillMakeACard() => Assert.NotNull(Cards.From(Draft(Cards.MostSteps)).Card);

    [Theory]
    [InlineData("Loosen the nut. Then pull the valve out.")]
    [InlineData("Loosen the nut; lift the handle")]
    [InlineData("Pull the old cartridge out, then fit the new one.")]
    [InlineData("Loosen the nut and THEN lift the handle")]
    [InlineData("")]
    [InlineData("Line one\nline two")]
    public void AStepIsOneSentenceWithoutAThen(string action) => Assert.Null(Cards.From(Draft() with { Steps = [Step(), Step(action)] }).Card);

    [Fact]
    public void AFullStopInsideANumberEndsNoSentence() => Assert.NotNull(Cards.From(Draft() with { Steps = [Step(), Step("Fit the 1.5 mm washer.")] }).Card);

    [Fact]
    public void AStepThatIsTooLongIsNotShortened()
    {
        var long_ = new string('a', Cards.LongestLine + 1);
        Assert.Null(Cards.From(Draft() with { Steps = [Step(), Step(long_)] }).Card);
        Assert.Null(Cards.From(Draft() with { Steps = [Step(), Step(result: long_)] }).Card);
        Assert.Null(Cards.From(Draft() with { Steps = [Step(), Step(caution: long_)] }).Card);
        Assert.Null(Cards.From(Draft(fault: long_)).Card);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(null)]
    public void ACardWithoutAFaultIsNoCard(string? fault)
    {
        var (card, why) = Cards.From(Draft() with { Fault = fault });
        Assert.Null(card);
        Assert.StartsWith("fault", why, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    [InlineData(61)]
    public void AStepTakesFromOneMinuteToAnHour(int minutes) => Assert.Null(Cards.From(Draft() with { Steps = [Step(), Step(minutes: minutes)] }).Card);

    [Fact]
    public void TooManyToolsOrPartsAreNotDropped()
    {
        Assert.Null(Cards.From(Draft() with { Tools = [.. Enumerable.Range(0, Cards.MostTools + 1).Select(i => $"Tool {i}")] }).Card);
        Assert.Null(Cards.From(Draft() with { Parts = [.. Enumerable.Range(0, Cards.MostParts + 1).Select(i => $"Part {i}")] }).Card);
    }

    [Fact]
    public void TheSampleJobsHaveTheShapeOfACard() => Assert.All(Samples.All, sample =>
    {
        var draft = new Draft(sample.Card.Fault, [.. sample.Card.Items.Where(i => !i.IsPart).Select(i => i.Name)], [.. sample.Card.Items.Where(i => i.IsPart).Select(i => i.Name)],
            [.. sample.Card.Steps.Select(s => new DraftStep(s.Do, s.Result, s.Minutes, s.Diagram.Act.ToString(), s.Diagram.Part.ToString(), s.Diagram.Way.ToString(), s.Diagram.Count, s.Diagram.Tool.ToString(), s.Caution))]);
        var (card, fault) = Cards.From(draft);
        Assert.Null(fault);
        Assert.Equal(sample.Card.Steps, card!.Steps);
        Assert.Equal(2, sample.Seen.Questions.Count);
    });

    [Fact]
    public void TighteningIsClockwiseWhateverAModelSays()
    {
        Assert.Equal(Way.Clockwise, Diagram.From("Tighten", "Nut", "anticlockwise", 2, "spanner").Way);
        Assert.Equal(Way.Anticlockwise, Diagram.From("loosen", "screw", "up", 1, "").Way);
        Assert.Equal(Way.Clockwise, Diagram.From("turn", "valve", "left", 1, "").Way);
        Assert.Equal(Way.Anticlockwise, Diagram.From("turn", "valve", "Anti-clockwise", 1, "").Way);
        Assert.Equal(Way.Up, Diagram.From("lift", "handle", "up", 1, "").Way);
    }

    [Fact]
    public void WhatTheAppCannotDrawBecomesThePlainMarker()
    {
        var diagram = Diagram.From("weld", "flux capacitor", "sideways", 99, "laser");
        Assert.Equal(new Diagram(Act.Do, Part.Thing, Way.None, Diagram.MostParts, Tool.Hand), diagram);
        Assert.Equal(1, Diagram.From(null, null, null, -4, null).Count);
        Assert.Equal(Tool.AllenKey, Diagram.From("", "", "", 1, "Allen key").Tool);
    }

    [Fact]
    public void WhatAModelSawKeepsTwoQuestionsAndOnlyWholeSetsOfOptions()
    {
        var seen = Cards.Seen("A tap", "It drips.", [("One?", ["a", "b", "c"]), ("", ["x"]), ("Two?", [new string('o', Cards.LongestOption + 1), "ok"]), ("Three?", [])])!;
        Assert.Equal(["One?", "Two?"], seen.Questions.Select(q => q.Text));
        Assert.Equal(["a", "b", "c"], seen.Questions[0].Options);
        // One answer does not fit a button: offering only the other would steer the person, so the question is asked without any
        Assert.Empty(seen.Questions[1].Options);
        Assert.Empty(Cards.Seen("A tap", "It drips.", [("One?", ["a", "b", "c", "d"])])!.Questions[0].Options);
    }

    [Fact]
    public void WithoutItsOwnWordsAboutTheThingAModelIsNotSure()
    {
        Assert.Null(Cards.Seen("", "It drips.", []));
        Assert.Null(Cards.Seen("A tap", " ", []));
        Assert.Null(Cards.Seen(new string('t', Cards.LongestThing + 1), "It drips.", []));
        Assert.Null(Cards.Seen("A tap", new string('s', Cards.LongestSaying + 1), []));
        Assert.Null(Cards.Seen(null, null, null));
    }
}
