public class GroundTests
{
    /// <summary>Line 2's spindle vibration, up 40 percent in 6 minutes: it reads 3.92 against 2.80 normal, its limit is 7.10, and line speed is steady.</summary>
    private static Ground.Facts Facts()
    {
        const string unit = "millimetres a second";
        var facts = new Ground.Facts();
        facts.Add(2, Gauge.Vibration, Role.Percent, 40, "percent").Add(2, null, Role.Span, 6, "minutes").Add(2, Gauge.Vibration, Role.Reading, 3.92, unit).Add(2, Gauge.Vibration, Role.Normal, 2.8, unit)
            .Add(2, Gauge.Vibration, Role.Limit, 7.1, unit).Add(2, null, Role.ToLimit, 4, "minutes").Add(2, null, Role.Share, 26, "percent")
            .Move(2, Gauge.Vibration, Ground.Moved.Up).Move(2, Gauge.Speed, Ground.Moved.Steady).Clock(2, "04:12")
            .Tell(2, "Sensor: spindle vibration. The line is running at full speed. Line speed is steady, so speed does not explain it");
        facts.Troubled.Add(2);
        return facts;
    }

    private static Ground.Why? Why(string sentence) => Ground.Check(sentence, Facts(), Gauge.Vibration)?.Why;

    [Theory]
    [InlineData("Line 2, spindle: vibration has climbed 40 percent in six minutes while speed is steady.")]
    [InlineData("On line two, spindle vibration is up forty percent over 6 minutes and reads 3.92 millimetres a second.")]
    [InlineData("Line 2: spindle vibration is at 3.9 millimetres a second, against 2.8 expected, with line speed steady.")]
    [InlineData("Line 2: spindle vibration has climbed to 3.92 millimetres a second, and its alarm limit is 7.1.")]
    [InlineData("Line 2: spindle vibration is up 40 percent, about 4 minutes from its alarm limit.")]
    [InlineData("Line 2: spindle vibration has gone 26 percent of the way to its alarm limit.")]
    [InlineData("Line 2: spindle vibration is rising while the line is running at full speed.")]
    [InlineData("Line 2: spindle vibration has been rising since 4:12.")]
    public void ASentenceThatOnlySaysWhatWasMeasuredHolds(string sentence) => Assert.Null(Ground.WhyNot(sentence, Facts(), Gauge.Vibration));

    // Each of these is one sentence without a semicolon, so that it is refused for the reason beside it and for no other
    [Theory]
    [InlineData("Line 2, spindle: vibration has climbed 45 percent in six minutes.", Ground.Why.Figure)]
    [InlineData("Line 2, spindle: vibration has climbed forty-one percent in six minutes.", Ground.Why.Figure)]
    [InlineData("Line 2, spindle: vibration reads 3.95 millimetres a second.", Ground.Why.Figure)]
    [InlineData("Line 2: vibration is up 6 percent in 40 minutes.", Ground.Why.Figure)]
    [InlineData("Line 2: vibration is up 40 minutes.", Ground.Why.Figure)]
    [InlineData("Line 2: vibration is up 7.1 millimetres a second.", Ground.Why.Figure)]
    [InlineData("Line 2: vibration is at 2.80 millimetres a second now.", Ground.Why.Figure)]
    [InlineData("Line 2: vibration reads 7.1 millimetres a second.", Ground.Why.Figure)]
    [InlineData("Line 2: vibration is up 26 percent in six minutes.", Ground.Why.Figure)]
    [InlineData("Line 2: vibration is up 40 percent in 4 minutes.", Ground.Why.Figure)]
    [InlineData("Line 2: vibration is 3.92 degrees.", Ground.Why.Figure)]
    [InlineData("Line 2: vibration is up 40 thousand percent.", Ground.Why.Figure)]
    [InlineData("Line 2: vibration is up four point six millimetres a second.", Ground.Why.Figure)]
    [InlineData("Line 2: vibration is up one hundred and forty percent.", Ground.Why.Figure)]
    [InlineData("Line 3, spindle: vibration has climbed 40 percent in six minutes.", Ground.Why.Line)]
    [InlineData("Lines 2 and 3: vibration has climbed 40 percent.", Ground.Why.Line)]
    [InlineData("Spindle vibration has climbed 40 percent in six minutes.", Ground.Why.Unnamed)]
    [InlineData("Line 2: something has climbed 40 percent in six minutes.", Ground.Why.Unnamed)]
    [InlineData("Line 2: vibration is up 40 percent and hydraulic pressure is falling.", Ground.Why.Sensor)]
    [InlineData("Line 2: vibration is up 40 percent, and coolant flow looks odd.", Ground.Why.Sensor)]
    [InlineData("Line 2, spindle vibration is rising, and both bearing temperatures are up with it.", Ground.Why.Sensor)]
    [InlineData("Line 2: vibration is up and motor power is falling.", Ground.Why.Sensor)]
    [InlineData("Line 2: vibration has doubled in six minutes.", Ground.Why.Loose)]
    [InlineData("Line 2: vibration has been doubling.", Ground.Why.Loose)]
    [InlineData("Line 2: vibration is up by half in six minutes.", Ground.Why.Loose)]
    [InlineData("Line 2: vibration has fallen 40 percent in six minutes.", Ground.Why.Movement)]
    [InlineData("Line 2: vibration is steady at 3.92 millimetres a second.", Ground.Why.Movement)]
    [InlineData("Line 2: vibration is up 40 percent and line speed is falling.", Ground.Why.Movement)]
    [InlineData("Line 2: vibration is up 40 percent, so you should stop the line.", Ground.Why.Advice)]
    [InlineData("Line 2: vibration is up 40 percent, but it is safe for the moment.", Ground.Why.Advice)]
    [InlineData("Line 2: vibration is up 40 percent, which is fine for now.", Ground.Why.Advice)]
    [InlineData("Line 2: vibration is up 40 percent, stop the line now.", Ground.Why.Order)]
    [InlineData("Stop line 2 now, spindle vibration is climbing.", Ground.Why.Order)]
    [InlineData("Line 2: vibration is up, check the spindle now.", Ground.Why.Order)]
    [InlineData("Line 2: vibration is up, shut the spindle off and call maintenance.", Ground.Why.Order)]
    [InlineData("Line 2: vibration is up, evacuate the hall.", Ground.Why.Order)]
    [InlineData("Line 2: vibration is up 40 percent, slow it down.", Ground.Why.Order)]
    [InlineData("Line 2: vibration is up 40 percent with the interlock bypassed.", Ground.Why.Advice)]
    [InlineData("Line 2: vibration is up 40 percent, keep it going.", Ground.Why.Order)]
    [InlineData("Line 2: vibration is up 40 percent and it is time to stop the line.", Ground.Why.Order)]
    [InlineData("Line 2: vibration is up 40 percent, as Siemens warned.", Ground.Why.Name)]
    [InlineData("Kim says line 2 vibration is up 40 percent.", Ground.Why.Name)]
    [InlineData("Line 2: vibration is up 40% in 6 minutes.", Ground.Why.Symbol)]
    [InlineData("Line 2: vibration is up 40 percent (see chart).", Ground.Why.Symbol)]
    [InlineData("Line 2: vibration is up 40 percent. Speed is steady.", Ground.Why.Length)]
    [InlineData("Line 2: vibration is up 40 percent, likely a worn tool.", Ground.Why.Unsaid)]
    [InlineData("Line 2: vibration is up because the spindle is failing.", Ground.Why.Unsaid)]
    [InlineData("Line 2 tripped with vibration at its alarm limit.", Ground.Why.Unsaid)]
    [InlineData("Line 2: vibration is up, and the motor is overheating.", Ground.Why.Unsaid)]
    [InlineData("Line 2: vibration is up while the line is slowed.", Ground.Why.Unsaid)]
    [InlineData("Line 2: vibration is back to normal, all is well.", Ground.Why.AllClear)]
    [InlineData("Line 2: vibration is up and the line is running normally.", Ground.Why.AllClear)]
    [InlineData("Line 2: vibration was normal until 03:10.", Ground.Why.Clock)]
    [InlineData("", Ground.Why.Empty)]
    public void ASentenceThatSaysMoreThanWasMeasuredIsRefusedForWhatItSays(string sentence, Ground.Why why) => Assert.Equal(why, Why(sentence));

    [Fact]
    public void ASentenceMayNotBeLongerThanItsLimit()
    {
        var sentence = "Line 2: spindle vibration " + string.Join(' ', Enumerable.Repeat("really", 34)) + " rose.";

        Assert.Equal(Ground.Why.Length, Why(sentence));
        Assert.Null(Ground.WhyNot(sentence, Facts(), Gauge.Vibration, mostWords: 60));
    }

    [Fact]
    public void AWordOfStateOrCauseMayBeSaidOfALineOnlyWhenTheLinesOwnWordsHaveIt()
    {
        const string sentence = "Line 2: spindle vibration is up 40 percent, likely a loose mount.";

        Assert.Equal(Ground.Why.Unsaid, Why(sentence));
        Assert.Null(Ground.WhyNot(sentence, Facts().Tell(2, "Likely cause: loose mount"), Gauge.Vibration));

        // Of another line it is still not said, and "not" is held to the same words
        var two = Facts().Tell(1, "Line 1: stopped, it tripped at an alarm limit").Tell(2, "Line 2: running at full speed");
        Assert.Null(Ground.WhyNot("Line 1 tripped, and line 2 is running.", two, mostSentences: 2));
        Assert.Equal(Ground.Why.Unsaid, Ground.Check("Line 2 tripped, and line 1 is running.", two)?.Why);
        Assert.Null(Ground.WhyNot("Line 2 has not tripped.", two));
        Assert.Equal(Ground.Why.Unsaid, Ground.Check("Line 1 has not tripped.", two)?.Why);
    }

    [Fact]
    public void ATimeMustBeOneThatTheFactsHave()
    {
        Assert.Null(Why("Line 2: spindle vibration has been rising since 04:12."));
        Assert.Equal(Ground.Why.Clock, Why("Line 2: spindle vibration has been rising since 04:13."));
    }

    [Fact]
    public void FiguresAreReadInDigitsAndInWordsWithTheirUnits()
    {
        var (figures, clocks) = Ground.FiguresOf("Line two is up forty-two percent, 3.50 bar in ninety seconds, one minute after 04:12; no one saw line 3 and 1 other.");

        Assert.Equal([2, 42, 3.5, 90, 1, 3, 1], figures.Select(f => f.Value));
        Assert.Equal([true, false, false, false, false, true, false], figures.Select(f => f.IsLine));
        Assert.Equal(["", "percent", "bar", "seconds", "minutes", "", ""], figures.Select(f => f.Unit));
        Assert.Equal(2, figures[2].Decimals);
        Assert.Equal(["04:12"], clocks);

        var (several, _) = Ground.FiguresOf("Lines 1, 2 and three are up 4 percent, and 5 minutes later line 2 fell.");
        Assert.Equal([true, true, true, false, false, true], several.Select(f => f.IsLine));

        // Numbers in words are read as a person hears them, and a unit may be a rate
        var (spoken, _) = Ground.FiguresOf("It rose one hundred and forty bar, then four point six millimetres a second, 40 thousand percent, falling 3.6 bar a minute and 2 litres per minute.");
        Assert.Equal([140, 4.6, 40000, 3.6, 2], spoken.Select(f => f.Value));
        Assert.Equal(["bar", "millimetres a second", "percent", "bar a minute", "litres a minute"], spoken.Select(f => f.Unit));
        Assert.Equal(1, spoken[1].Decimals);

        // "The two probes" and "all three lines" are ordinary speech
        Assert.Empty(Ground.FiguresOf("The two probes disagree on all three lines.").Figures);
    }

    [Fact]
    public void AFigureMatchesAsExactlyAsItIsWritten()
    {
        // 3.92 was measured: "3.9" and "4" are honest roundings of it, "3.8" and "3.93" are not
        Assert.Null(Why("Line 2: spindle vibration reads 3.9 now."));
        Assert.Null(Why("Line 2: spindle vibration reads 4 now."));
        Assert.Equal(Ground.Why.Figure, Why("Line 2: spindle vibration reads 3.8 now."));
        Assert.Equal(Ground.Why.Figure, Why("Line 2: spindle vibration reads 3.93 now."));
    }

    [Fact]
    public void SensorsAreToldApartByTheLongestNameThatFits()
    {
        Assert.Equal([Gauge.FilterDrop], Ground.SensorsOf("The filter pressure drop is rising."));
        Assert.Equal([Gauge.Pressure], Ground.SensorsOf("Hydraulic pressure is falling."));
        Assert.Equal(new HashSet<Gauge> { Gauge.FilterDrop, Gauge.Pressure }, Ground.SensorsOf("Pressure is steady and the pressure drop is not."));
        Assert.Equal(new HashSet<Gauge> { Gauge.DryerA, Gauge.DryerB }, Ground.SensorsOf("The dryer probes disagree."));
        Assert.Equal([Gauge.DryerB], Ground.SensorsOf("Probe B is falling."));
        Assert.Equal(new HashSet<Gauge> { Gauge.BearingFront, Gauge.BearingRear }, Ground.SensorsOf("A bearing runs warm."));
        Assert.Empty(Ground.SensorsOf("Nothing is named here."));
    }

    [Fact]
    public void TidyingMakesOneLineAndTakesTheQuotesOff() => Assert.Equal("Line 2 is up, a lot.", Ground.Tidy("  \"Line 2 is up\u2014a lot.\"\n"));

    [Fact]
    public void ATextIsCutBetweenTwoCharactersAndNeverInsideOne()
    {
        // An emoji takes two places in a string. Half of one is no character, and a database or a model's client may refuse it
        Assert.Equal("ab", Ground.Whole("ab\U0001F600cd", 3));
        Assert.Equal("ab\U0001F600", Ground.Whole("ab\U0001F600cd", 4));
        Assert.Equal("abc", Ground.Whole("abc", 20));
        Assert.Equal(19, Names.Tidy(new string('a', 19) + "\U0001F600" + "b").Length);
    }
}
