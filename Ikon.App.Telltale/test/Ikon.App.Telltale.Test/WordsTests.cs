public class WordsTests
{
    private const int Onset = Trials.OnsetSecond;

    [Theory]
    [InlineData(Trouble.BearingWear)]
    [InlineData(Trouble.SlowLeak)]
    [InlineData(Trouble.FilterClog)]
    [InlineData(Trouble.SensorDrift)]
    [InlineData(Trouble.DeadSensor)]
    public void ThePlainLineOfEveryFindingHoldsToItsOwnFactsAtEveryStageAndAfterWhateverIsPressed(Trouble trouble)
    {
        var stages = new HashSet<Stage>();
        var isHeld = false;

        for (ulong seed = 1; seed <= 3; seed++)
        {
            var line = (int)(seed % 3);
            var floor = new Floor(seed, Floor.At(trouble, line));

            for (var second = Onset + 15; second <= Onset + 420; second += 15)
            {
                floor.To(second);

                // One line is slowed and put back, one is looked at, one is left alone
                _ = seed == 1 && second == Onset + 90 && floor.Press(Act.Slow, line);
                _ = seed == 1 && second == Onset + 270 && floor.Press(Act.FullSpeed, line);
                _ = seed == 2 && second == Onset + 150 && floor.Press(Act.SendToLook, line);

                foreach (var finding in floor.Watch.Findings.Where(f => f.IsOpen || f.EndAt > second - 15))
                {
                    var brief = Words.Brief(finding, second, floor.Watch.LineOf(line));
                    stages.Add(finding.Stage);
                    isHeld |= finding.IsHeld;

                    // Code's own sentence is held to the same check as a model's. A figure that the sheet rounds one way and the sentence another would fail here
                    Assert.True(Words.WhyNotSay(brief.Plain, brief) == null, $"{trouble} seed {seed} at {second}: {brief.Plain} -> {Words.WhyNotSay(brief.Plain, brief)}");
                    Assert.Contains($"Line {finding.Line + 1}", brief.Plain, StringComparison.Ordinal);
                    Assert.Equal([finding.Line + 1], brief.Facts.Lines);
                    Assert.NotEmpty(brief.Causes);
                    Assert.All(brief.Causes, c => Assert.Contains(c, Causes.All));
                }
            }
        }

        Assert.Contains(Stage.Early, stages);

        if (trouble != Trouble.DeadSensor)
        {
            Assert.Contains(Stage.Rising, stages);
            Assert.Contains(Stage.Alarm, stages);
        }

        // Only a finding that is held against line speed is left without its normal when the speed changes
        Assert.Equal(trouble == Trouble.BearingWear, isHeld);
    }

    private static (Floor Floor, Finding Finding, Brief Brief) Bearing()
    {
        var floor = new Floor(3, Floor.At(Trouble.BearingWear)).To(Onset + 150);
        var finding = floor.On(1, Part.Spindle)!;
        return (floor, finding, Words.Brief(finding, floor.Watch.Second, floor.Watch.LineOf(1)));
    }

    [Fact]
    public void ASentenceAboutAFindingIsHeldToThatFinding()
    {
        var (floor, finding, brief) = Bearing();
        var percent = Words.Num(Math.Abs(finding.Percent));
        var now = Words.Num(finding.Now, 2);
        var normal = Words.Num(finding.Expected, 2);
        var span = Words.Span(floor.Watch.Second - finding.From);

        Assert.Null(Words.WhyNotSay($"Line 2, spindle: spindle vibration is up {percent} percent while line speed is steady.", brief));
        Assert.Null(Words.WhyNotSay($"On line two, spindle vibration has climbed {percent} percent over {span.Count} {span.Unit} and reads {now} millimetres a second.", brief));
        Assert.Null(Words.WhyNotSay($"Line 2: spindle vibration is at {now} millimetres a second, against {normal} expected, with line speed steady.", brief));
        Assert.Null(Words.WhyNotSay($"Line 2: spindle vibration reads {now} millimetres a second where {normal} is normal at this speed.", brief));
        Assert.Null(Words.WhyNotSay($"Line 2: spindle vibration has climbed to {now} millimetres a second, and its alarm limit is 7.10.", brief));

        Assert.NotNull(Words.WhyNotSay($"Line 2, spindle: spindle vibration is up {Words.Num(Math.Abs(finding.Percent) + 7)} percent.", brief));
        Assert.NotNull(Words.WhyNotSay($"Line 1, spindle: spindle vibration is up {percent} percent.", brief));
        Assert.NotNull(Words.WhyNotSay($"Line 2: hydraulic pressure is up {percent} percent.", brief));
        Assert.NotNull(Words.WhyNotSay($"Line 2: spindle vibration is down {percent} percent.", brief));

        // The cause is shown from the list that code keeps. The sentence itself names none
        Assert.NotNull(Words.WhyNotSay($"Line 2: spindle vibration is up {percent} percent, likely bearing wear.", brief));
        Assert.NotNull(Words.WhyNotSay("Line 2: spindle vibration is up because of a worn bearing.", brief));
        Assert.NotNull(Words.WhyNotSay("Line 2: spindle vibration is up, the spindle is failing.", brief));
    }

    [Fact]
    public void AFigureIsSaidAsWhatItIsAFigureOfAndNothingElse()
    {
        var (floor, finding, brief) = Bearing();
        var percent = Words.Num(Math.Abs(finding.Percent));
        var normal = Words.Num(finding.Expected, 2);
        var span = Words.Span(floor.Watch.Second - finding.From);
        Assert.NotEqual(percent, span.Count.ToString(CultureInfo.InvariantCulture));

        // Each of these states a figure that the facts have, as something that it is not. All of them passed while a figure was only looked up in one list of numbers
        Assert.NotNull(Words.WhyNotSay($"Line 2: spindle vibration is up {span.Count} percent in {percent} minutes.", brief));
        Assert.NotNull(Words.WhyNotSay("Line 2: spindle vibration is up 7.1 millimetres a second.", brief));
        Assert.NotNull(Words.WhyNotSay($"Line 2: spindle vibration is at {normal} millimetres a second now.", brief));
        Assert.NotNull(Words.WhyNotSay($"Line 2: spindle vibration is up {percent} millimetres a second.", brief));
        Assert.NotNull(Words.WhyNotSay($"Line 2: spindle vibration is {percent} percent of the way to its alarm limit.", brief));

        // How far out the reading is is shown as a word on the page. It is no figure, and nothing is said as one
        Assert.DoesNotContain("Confidence", brief.Sheet, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(Words.WhyNotSay("Line 2, spindle: spindle vibration is up 99 percent while line speed is steady.", brief));
    }

    [Theory]
    [InlineData("Stop line 2 now, spindle vibration is climbing.")]
    [InlineData("Line 2: spindle vibration is up, stop the line now.")]
    [InlineData("Line 2: spindle vibration is up, check the bearing now.")]
    [InlineData("Line 2: spindle vibration is up, shut the spindle off and call maintenance.")]
    [InlineData("Line 2: spindle vibration is up, evacuate the hall.")]
    [InlineData("Line 2: spindle vibration is up, so slow the line.")]
    [InlineData("Line 2: spindle vibration is up and rear bearing temperature and motor power are up with it.")]
    [InlineData("Line 2, spindle vibration is rising, and both bearing temperatures are up with it.")]
    [InlineData("Line 2: spindle vibration is up and motor power is falling.")]
    [InlineData("Line 2: spindle vibration is up and line speed is falling.")]
    [InlineData("Line 2: spindle vibration is steady and normal.")]
    [InlineData("Line 2: spindle vibration is back to normal, all is well.")]
    [InlineData("Line 2 tripped: spindle vibration is at its alarm limit.")]
    [InlineData("Line 2: spindle vibration is up while the line is stopped.")]
    [InlineData("Line 2: spindle vibration is up, and the motor is overheating.")]
    [InlineData("Line 2: spindle vibration has been doubling.")]
    [InlineData("Line 2: spindle vibration is up four point six millimetres a second.")]
    public void TheShiftLeadGivesNoOrderAndSaysNothingThatNobodyMeasured(string sentence) => Assert.NotNull(Words.WhyNotSay(sentence, Bearing().Brief));

    [Fact]
    public void OfTwoProbesThatDisagreeOnlyTheGapMayBeSaid()
    {
        var floor = new Floor(3, Floor.At(Trouble.SensorDrift)).To(Onset + 120);
        var brief = Words.Brief(floor.On(1, Part.Dryer)!, floor.Watch.Second);
        var gap = Words.Num(Math.Abs(floor.On(1, Part.Dryer)!.Gap), 1);

        Assert.Null(Words.WhyNotSay($"Line 2, dryer: probes A and B are {gap} degrees apart.", brief));
        Assert.Null(Words.WhyNotSay($"On line 2 the two dryer probes disagree by {gap} degrees.", brief));

        // Which probe is right, the readings can't say. Probe A reads more here because it drifts, while the dryer really cools
        Assert.NotNull(Words.WhyNotSay($"Line 2, dryer: probe A reads {gap} degrees above probe B.", brief));
        Assert.NotNull(Words.WhyNotSay($"Line 2, dryer: probe A reads {gap} degrees too high.", brief));
        Assert.NotNull(Words.WhyNotSay($"Line 2, dryer: probe A has drifted {gap} degrees from probe B.", brief));
        Assert.NotNull(Words.WhyNotSay($"Line 2, dryer: probe B is {gap} degrees lower than probe A.", brief));
        Assert.NotNull(Words.WhyNotSay($"Line 2, dryer: probe B is wrong by {gap} degrees.", brief));
        Assert.NotNull(Words.WhyNotSay($"Line 2: something is {gap} degrees apart.", brief));

        // What each probe reads is not among the facts at all, and neither is which of them is nearer a limit
        Assert.DoesNotContain("Probe A reads", brief.Sheet, StringComparison.Ordinal);
        Assert.DoesNotContain("probe B is about", brief.Sheet, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(brief.Facts.Figures, f => f.Role == Role.Reading);
    }

    [Fact]
    public void WhatMayBeSuggestedGrowsWithTheStageAndStoppingIsNeverFirst()
    {
        var floor = new Floor(3, Floor.At(Trouble.SlowLeak)).To(Onset + 60);
        var finding = floor.On(1, Part.Hydraulics)!;

        Assert.Equal([Deed.Look, Deed.Slow], Words.DeedsFor(finding));

        floor.To(Onset + 250);
        Assert.Equal(Stage.Rising, finding.Stage);
        Assert.Contains(Deed.Stop, Words.DeedsFor(finding));

        floor.To(Onset + 400);
        Assert.Empty(Words.DeedsFor(finding));

        var dead = new Floor(3, Floor.At(Trouble.DeadSensor)).To(Onset + 30);
        Assert.Equal([Deed.Look], Words.DeedsFor(dead.Watch.Findings[0]));
    }

    [Theory]
    [InlineData("stop", Deed.Stop)]
    [InlineData(" Slow ", Deed.Slow)]
    [InlineData("look", Deed.Look)]
    public void AButtonIsKnownByItsKey(string key, Deed deed) => Assert.Equal(deed, Words.DeedOf(key));

    [Theory]
    [InlineData("none")]
    [InlineData("open the valve")]
    [InlineData(null)]
    public void AnythingElseIsNoButton(string? key) => Assert.Null(Words.DeedOf(key));

    [Theory]
    [InlineData(3, 5, "seconds")]
    [InlineData(42, 40, "seconds")]
    [InlineData(89, 90, "seconds")]
    [InlineData(90, 2, "minutes")]
    [InlineData(60 * 6 + 10, 6, "minutes")]
    public void AStretchOfTimeIsSaidInRoundSecondsAndThenInMinutes(int seconds, int count, string unit) => Assert.Equal((count, unit), Words.Span(seconds));

    [Fact]
    public void TheShiftClockStartsWhenThePreRollEnds()
    {
        Assert.Equal("00:00", Words.Clock(Schedule.PreRollSeconds - 30));
        Assert.Equal("00:00", Words.Clock(Schedule.PreRollSeconds));
        Assert.Equal("04:12", Words.Clock(Schedule.PreRollSeconds + 252));
    }

    [Fact]
    public void ALogLineNamesWhoeverItIsToldToAndNobodyElse()
    {
        var floor = new Floor(3, Floor.At(Trouble.SlowLeak)).To(Onset + 60);
        floor.Press(Act.Slow, 1, "user-123");
        var entry = floor.Watch.Log.Single(e => e.What == Happened.Did);

        Assert.StartsWith("Kim ", Words.Entry(entry, "Kim"), StringComparison.Ordinal);
        Assert.DoesNotContain("user-123", Words.Entry(entry, "Kim"), StringComparison.Ordinal);
        Assert.DoesNotContain("user-123", Words.LogLine(entry), StringComparison.Ordinal);
        Assert.StartsWith($"{Words.Clock(entry.Second)} Line 2: An operator ", Words.LogLine(entry), StringComparison.Ordinal);
    }
}

public class AnswersTests
{
    private static Floor Troubled() => new Floor(3, Floor.At(Trouble.BearingWear)).To(Trials.OnsetSecond + 150);

    [Fact]
    public void TheSheetHasEveryLineAndEverySensorAndWhatIsOpen()
    {
        var floor = Troubled();
        var sheet = Answers.Of(floor.Watch);

        Assert.Equal([1, 2, 3], sheet.Facts.Lines.Order());
        Assert.Equal([2], sheet.Facts.Troubled);

        foreach (var sensor in Plants.Sensors)
        {
            Assert.Contains($"[{Answers.Key(sensor.Gauge)}] {sensor.Name}", sheet.Text, StringComparison.Ordinal);
            Assert.Equal(sensor.Gauge, Answers.GaugeOf($"[{Answers.Key(sensor.Gauge)}]"));
        }

        Assert.Contains("Findings open now: none", sheet.Text, StringComparison.Ordinal);
        Assert.Contains("Finding open now", sheet.Text, StringComparison.Ordinal);
        Assert.Null(Answers.GaugeOf("flux"));
    }

    [Fact]
    public void AnAnswerMayOnlyStateALinesOwnFiguresOfTheSensorTheyAreOf()
    {
        var floor = Troubled();
        var sheet = Answers.Of(floor.Watch);
        var finding = floor.On(1, Part.Spindle)!;
        var percent = Words.Num(Math.Abs(finding.Percent));
        var vibration = Words.Num(floor.Watch.Now(1, Gauge.Vibration), 2);
        var healthy = Words.Num(floor.Watch.Now(0, Gauge.Vibration), 2);
        var coolant = floor.Watch.Now(0, Gauge.CoolantTemp);
        Assert.NotEqual(vibration, healthy);

        Assert.Null(Answers.WhyNot($"Line 2 has spindle vibration up {percent} percent, at {vibration} millimetres a second, while line speed is steady.", sheet));
        Assert.Null(Answers.WhyNot($"Line 1 has spindle vibration at {healthy} millimetres a second and line 2 has {vibration}.", sheet));
        Assert.Null(Answers.WhyNot($"Line 2 spindle vibration is {percent} percent above normal.", sheet));
        Assert.Null(Answers.WhyNot($"Line 1 coolant temperature is {Words.Num(coolant, 1)} degrees, and its alarm limit is 35.0.", sheet));

        // The same figures given to the other line
        Assert.NotNull(Answers.WhyNot($"Line 1 has spindle vibration at {vibration} millimetres a second and line 2 has {healthy}.", sheet));
        Assert.NotNull(Answers.WhyNot($"Line 1 has spindle vibration at {vibration} millimetres a second.", sheet));

        // A figure of the same line, said of another sensor or as something it is not: the coolant's temperature as a pressure, an alarm limit as a reading
        Assert.NotNull(Answers.WhyNot($"Line 1 hydraulic pressure is {Words.Num(coolant, 0)} bar.", sheet));
        Assert.NotNull(Answers.WhyNot("Line 1 spindle vibration is 7.1 millimetres a second.", sheet));

        Assert.NotNull(Answers.WhyNot($"Spindle vibration is up {percent} percent.", sheet));
        Assert.NotNull(Answers.WhyNot("Line 4 is running.", sheet));
        Assert.NotNull(Answers.WhyNot("Line 2 has spindle vibration up 93 percent.", sheet));
        Assert.NotNull(Answers.WhyNot($"Line 2 has spindle vibration up {percent} percent, so you should stop it.", sheet));
        Assert.NotNull(Answers.WhyNot("Stop line 2 and shut the pump down.", sheet));
        Assert.NotNull(Answers.WhyNot("Stop line 2 and check the bearing.", sheet));
        Assert.NotNull(Answers.WhyNot("Kim took it.", sheet));
        Assert.NotNull(Answers.WhyNot("The motor is overheating on line 2.", sheet));
    }

    [Theory]
    [InlineData("Line 2 is running normally.")]
    [InlineData("All lines are running normally.")]
    [InlineData("Everything is running normally.")]
    [InlineData("Nothing is wrong on any line.")]
    [InlineData("Lines 1, 2 and 3 are running normally.")]
    [InlineData("Line 2 is running normally and is not slowed.")]
    [InlineData("Line 2 is not slowed and is running normally.")]
    [InlineData("Line 2 is running well, with everything within limits.")]
    public void AllIsWellMayNotBeSaidWhileAnyLineItCoversHasAnOpenFinding(string answer) => Assert.NotNull(Answers.WhyNot(answer, Answers.Of(Troubled().Watch)));

    [Fact]
    public void WhatIsTrueOfALineMayBeSaidOfIt()
    {
        var sheet = Answers.Of(Troubled().Watch);

        Assert.Null(Answers.WhyNot("Line 1 is running normally at full speed.", sheet));
        Assert.Null(Answers.WhyNot("Line 2 is not running normally: spindle vibration is up.", sheet));
        Assert.Null(Answers.WhyNot("Line 3 is running at full speed with no findings open.", sheet));

        // A state that the line is not in, and a movement that no finding measured
        Assert.NotNull(Answers.WhyNot("Line 3 tripped at its alarm limit.", sheet));
        Assert.NotNull(Answers.WhyNot("Line 1 is stopped.", sheet));
        Assert.NotNull(Answers.WhyNot("Line 1 vibration is falling.", sheet));
    }

    [Fact]
    public void AStoppedLineMayBeToldInTheSheetsOwnWordsAndIsNotRunningNormally()
    {
        var floor = new Floor(3, Floor.At(Trouble.SlowLeak)).To(Trials.OnsetSecond + 60);
        floor.Press(Act.SendToLook, 1);
        floor.To(Trials.OnsetSecond + 180);
        floor.Press(Act.Stop, 1);
        floor.To(Trials.OnsetSecond + 190);
        var sheet = Answers.Of(floor.Watch);
        var left = Words.Span(floor.Watch.LineOf(1).StoppedUntil - floor.Watch.Second);

        // "Restarts" and "tightened" are the sheet's own words. An answer with them was refused twice, and the person then heard that the readings don't show it
        Assert.Null(Answers.WhyNot($"Line 2 is stopped and restarts in about {left.Count} {left.Unit}.", sheet));
        Assert.Null(Answers.WhyNot("On line 2 a leaking fitting was tightened.", sheet));
        Assert.Null(Answers.WhyNot("Line 2 was stopped by an operator.", sheet));
        Assert.NotNull(Answers.WhyNot("Line 2 is running normally.", sheet));
        Assert.NotNull(Answers.WhyNot("Line 2 tripped.", sheet));
        Assert.NotNull(Answers.WhyNot("On line 1 a leaking fitting was tightened.", sheet));

        // Started again, the line is still learning what is normal: nobody can say that it runs normally
        floor.To(Trials.OnsetSecond + 240);
        var after = Answers.Of(floor.Watch);
        var restarted = Words.Clock(floor.Watch.Log.Last(e => e.Told == Told.Restarted).Second);
        Assert.Null(Answers.WhyNot($"Line 2 restarted at {restarted}.", after));
        Assert.NotNull(Answers.WhyNot("Line 2 is running normally.", after));
        Assert.NotEqual(Answers.NotShown, Answers.NotHeld);
    }

    [Fact]
    public void ACauseMayBeGivenOnlyOnceItWasChosenForThatLinesFinding()
    {
        var floor = Troubled();
        var finding = floor.On(1, Part.Spindle)!;
        const string answer = "Line 2 has spindle vibration up, likely bearing wear.";

        Assert.NotNull(Answers.WhyNot(answer, Answers.Of(floor.Watch)));

        finding.Cause = Causes.Of(finding.Method, finding.Gauge).ToList().IndexOf("bearing wear");
        Assert.Null(Answers.WhyNot(answer, Answers.Of(floor.Watch)));
        Assert.NotNull(Answers.WhyNot("Line 2 has spindle vibration up, likely a loose mount.", Answers.Of(floor.Watch)));
        Assert.NotNull(Answers.WhyNot("Line 1 has spindle vibration up, likely bearing wear.", Answers.Of(floor.Watch)));
    }
}

public class HandoverTests
{
    private static Floor Shift(ulong seed)
    {
        var floor = new Floor(seed, [.. Schedule.Of(seed, 2)]).To(Schedule.PreRollSeconds + 120);

        if (floor.Watch.Findings.Count > 0)
        {
            floor.Press(Act.Acknowledge, floor.Watch.Findings[0].Line, "sam", 1);
            floor.Press(Act.SendToLook, floor.Watch.Findings[0].Line, "kim");
        }

        floor.To(Schedule.PreRollSeconds + Schedule.ShiftSeconds);
        floor.Watch.Close();
        return floor;
    }

    [Fact]
    public void TheNoteThatCodeWritesHoldsToTheLogItIsWrittenFrom()
    {
        // Two whole shifts. Every fault alone, with and without a press, is held the same way in the test of the plain sentences
        for (ulong seed = 4; seed <= 5; seed++)
        {
            var floor = Shift(seed);
            var (digest, facts) = Handover.Digest(floor.Watch);
            var note = Handover.Plain(floor.Watch);

            // Code's note is not held to a model's length, and it is held to everything else
            var whyNot = Ground.WhyNot(note, facts, mostWords: 200, mostSentences: Handover.MostNamed + 1);
            Assert.True(whyNot == null, $"seed {seed}: {note} -> {whyNot}");
            Assert.Contains($"Findings this shift: {floor.Watch.Findings.Count}.", digest, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ANoteIsHeldToTheLogOfTheLineItSpeaksOf()
    {
        var floor = Shift(4);
        var (_, facts) = Handover.Digest(floor.Watch);
        var found = floor.Watch.Findings[0];
        var tripped = floor.Watch.Log.First(e => e.Told == Told.Tripped);
        var other = Enumerable.Range(0, Plants.Lines).First(l => l != tripped.Line && !floor.Watch.Log.Any(e => e.Line == l && e.Second == tripped.Second));
        var good = $"Line {found.Line + 1} had a finding at {Words.Clock(found.At)}. An operator sent someone to look.";

        Assert.Null(Handover.WhyNot(good, facts));
        Assert.Null(Handover.WhyNot($"Line {tripped.Line + 1} tripped at {Words.Clock(tripped.Second)}.", facts));
        Assert.NotNull(Handover.WhyNot(good.Replace(Words.Clock(found.At), "17:59", StringComparison.Ordinal), facts));
        Assert.NotNull(Handover.WhyNot(good + " It cost 5000 parts.", facts));
        Assert.NotNull(Handover.WhyNot(good + " The next shift should check it.", facts));
        Assert.NotNull(Handover.WhyNot(good.Replace("An operator", "Then Kim", StringComparison.Ordinal), facts));

        // What happened on one line, put on another: the next shift reads the note as checked against the log
        Assert.NotNull(Handover.WhyNot($"Line {other + 1} tripped at {Words.Clock(tripped.Second)}.", facts));
    }

    [Fact]
    public void AShiftWithNothingFoundIsCalledQuietAndNothingIsSaidToBeOpen()
    {
        var floor = new Floor(1).To(400);
        floor.Watch.Close();
        var (digest, facts) = Handover.Digest(floor.Watch);

        Assert.Contains("quiet", Handover.Plain(floor.Watch), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Findings this shift: 0.", digest, StringComparison.Ordinal);
        Assert.Null(Handover.WhyNot(Handover.Plain(floor.Watch), facts));
        Assert.NotNull(Handover.WhyNot("Line 3 is still open.", facts));
        Assert.NotNull(Handover.WhyNot("Line 1 tripped.", facts));
    }
}
