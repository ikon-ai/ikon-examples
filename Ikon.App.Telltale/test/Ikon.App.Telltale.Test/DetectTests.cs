public class DetectTests
{
    [Fact]
    public void AWindowFitsTheLineThatItsBaseReadingsLieOn()
    {
        var window = new Window(baseSeconds: 20, shortSeconds: 5, gapSeconds: 3);

        // Readings on y = 3 + 2x, and then five that jump away, which belong to the short window only
        for (var i = 0; i < 40; i++)
        {
            window.Push(i, 3 + 2 * i);
        }

        for (var i = 40; i < 45; i++)
        {
            window.Push(i, 1000);
        }

        Assert.True(window.IsFull);
        Assert.Equal(2, window.Slope, 6);
        Assert.Equal(0, window.Scatter, 6);
        Assert.Equal(1000, window.ShortY, 6);
        Assert.Equal(3 + 2 * 42.0, window.Expected(42), 6);

        // The base window is the 20 readings that ended 8 ago: x from 17 to 36
        Assert.Equal(26.5, window.BaseX, 6);
    }

    [Fact]
    public void AWindowsRunningSumsAgreeWithCountingAfresh()
    {
        var window = new Window(30, 10, 5);
        var dice = new Dice(3);
        var xs = new List<double>();
        var ys = new List<double>();

        // Far more pushes than the window recounts after, so both ways of keeping the sums are used
        for (var i = 0; i < 2000; i++)
        {
            xs.Add(60 + dice.Bell());
            ys.Add(2.8 + 0.05 * xs[^1] + 0.1 * dice.Bell());
            window.Push(xs[^1], ys[^1]);
        }

        var baseX = xs.Skip(2000 - 45).Take(30).ToList();
        var baseY = ys.Skip(2000 - 45).Take(30).ToList();
        var meanX = baseX.Average();
        var meanY = baseY.Average();
        var slope = baseX.Zip(baseY, (x, y) => (x - meanX) * (y - meanY)).Sum() / baseX.Sum(x => (x - meanX) * (x - meanX));

        Assert.Equal(meanY, window.BaseY, 9);
        Assert.Equal(slope, window.Slope, 7);
        Assert.Equal(ys.TakeLast(10).Average(), window.ShortY, 9);
    }

    [Theory]
    [InlineData(Trouble.BearingWear, Method.Relation, Gauge.Vibration)]
    [InlineData(Trouble.SlowLeak, Method.Rate, Gauge.Pressure)]
    [InlineData(Trouble.FilterClog, Method.Rate, Gauge.FilterDrop)]
    [InlineData(Trouble.SensorDrift, Method.Twin, Gauge.DryerA)]
    public void EachFaultIsFoundByItsDetectorMinutesBeforeTheAlarmLimit(Trouble trouble, Method method, Gauge gauge)
    {
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var lead = Trials.Run(trouble, seed);

            Assert.Equal(method, lead.Method);
            Assert.True(lead.Gauge == gauge || Plants.Of(gauge).Twin == lead.Gauge, $"found on {lead.Gauge}");
            Assert.InRange(lead.FoundAfter, 5, 75);

            // Measured over 200 seeds each: between 306 and 369 seconds early
            Assert.True(lead.Early >= 240, $"{trouble} seed {seed}: only {lead.Early} s early");
            Assert.Equal(0, lead.Others);
        }
    }

    [Fact]
    public void ADeadSensorIsFoundWithinSecondsWhicheverItIs()
    {
        foreach (var dead in new[] { Gauge.CoolantTemp, Gauge.BearingRear, Gauge.CoolantFlow, Gauge.Rejects, Gauge.DryerA, Gauge.Vibration })
        {
            // A dead sensor never trips its line, so the plant is watched for a minute only. Measured over 200 seeds: found after 11 seconds in each
            for (ulong seed = 1; seed <= 2; seed++)
            {
                var lead = Trials.Run(Trouble.DeadSensor, seed, dead: dead, seconds: 60);

                Assert.Equal(Method.FlatLine, lead.Method);
                Assert.Equal(dead, lead.Gauge);
                Assert.InRange(lead.FoundAfter, Sentinel.FlatSeconds, Sentinel.FlatSeconds + 2);

                // Nothing else is read into the value it stopped at
                Assert.Equal(0, lead.Others);
            }
        }
    }

    public static TheoryData<Trouble, Trials.Doing> EveryFaultAndWhatIsDoneAboutIt()
    {
        var all = new TheoryData<Trouble, Trials.Doing>();

        foreach (var trouble in Enum.GetValues<Trouble>())
        {
            foreach (var doing in Enum.GetValues<Trials.Doing>())
            {
                all.Add(trouble, doing);
            }
        }

        return all;
    }

    private static readonly Gauge[] CanDie = [Gauge.CoolantTemp, Gauge.BearingRear, Gauge.CoolantFlow, Gauge.Rejects];

    private static void NothingFalseAfter(Trouble trouble, Trials.Doing doing, ulong seed)
    {
        var outcome = Trials.Acted(trouble, doing, seed, CanDie[seed % 4]);

        // A finding is the app's promise also after somebody acted on it: slowing, stopping, starting again and mending raise no finding of their own,
        // nothing ends as "back to normal" while its fault goes on, and what was mended does not stay open
        Assert.True(outcome.FalseFindings == 0, $"a false finding: {outcome.What}");
        Assert.True(outcome.FalseEndings == 0, $"back to normal while the fault went on: {outcome.What}");
        Assert.True(outcome.NeverEnded == 0, $"mended and still open: {outcome.What}");
    }

    [Theory]
    [MemberData(nameof(EveryFaultAndWhatIsDoneAboutIt))]
    public void WhateverIsDoneAboutAFaultNothingFalseIsFoundAndNothingEndsWhileItGoesOn(Trouble trouble, Trials.Doing doing)
    {
        // Seeds 5 and 10 act 135 and 110 seconds in. The same over 100 seeds is the sweep's test below
        NothingFalseAfter(trouble, doing, 5);
        NothingFalseAfter(trouble, doing, 10);
    }

    [ExtraTheory]
    [MemberData(nameof(EveryFaultAndWhatIsDoneAboutIt))]
    public void TheSameOverAHundredSeeds(Trouble trouble, Trials.Doing doing)
    {
        for (ulong seed = 1; seed <= 100; seed++)
        {
            NothingFalseAfter(trouble, doing, seed);
        }
    }

    [Theory]
    [InlineData(Gauge.CoolantTemp)]
    [InlineData(Gauge.CoolantFlow)]
    [InlineData(Gauge.Rejects)]
    [InlineData(Gauge.BearingRear)]
    public void ADeadSensorThatIsChangedLeavesNoFindingBehind(Gauge dead)
    {
        // While it was dead, the value it stood at is not what is normal for the sensor that replaces it
        var floor = new Floor(3, Floor.At(Trouble.DeadSensor, dead: dead)).To(Trials.OnsetSecond + 60);
        Assert.True(floor.Press(Act.SendToLook, 1));
        floor.To(Trials.OnsetSecond + 60 + SimFeed.LookSeconds + 400);

        var finding = Assert.Single(floor.Watch.Findings);
        Assert.Equal(Ending.Fixed, finding.End);
        Assert.InRange(finding.EndAt, Trials.OnsetSecond + 60 + SimFeed.LookSeconds, Trials.OnsetSecond + 60 + SimFeed.LookSeconds + 4);

        // The figure of a sensor that stood still is the value it stood at, also in the seconds in which it moved again
        Assert.Equal(finding.Normal, finding.Now);
    }

    [Fact]
    public void ASlowedLineDoesNotCloseAWornBearingAsBackToNormal()
    {
        // Seed 3, slowed 60 seconds into the wear: the reading falls with the speed, and the bearing goes on wearing.
        // Held against what was normal at full speed, it looked "down 8 percent" and was closed as back to normal by itself
        var floor = new Floor(3, Floor.At(Trouble.BearingWear)).To(Trials.OnsetSecond + 60);
        var finding = floor.On(1, Part.Spindle)!;
        var before = finding.Percent;
        Assert.True(floor.Press(Act.Slow, 1));
        floor.To(Trials.OnsetSecond + 400);

        Assert.True(finding.IsOpen);
        Assert.True(finding.IsHeld);
        Assert.True(floor.Feed.IsDeveloping(1, Trouble.BearingWear));
        Assert.Single(floor.Watch.Findings);

        // Nothing is said about how far it is from a normal that nobody measured: the last figure that could be measured is kept, as what it was
        Assert.Equal(0, finding.Percent);
        Assert.InRange(finding.LastPercent, before - 3, before + 12);
        Assert.Contains("before the line changed speed", Words.Brief(finding, floor.Watch.Second).Plain, StringComparison.Ordinal);

        // Back at the speed it was found at, it is held against what was normal there, and it is still up
        Assert.True(floor.Press(Act.FullSpeed, 1));
        floor.To(Trials.OnsetSecond + 460);
        Assert.False(finding.IsHeld);
        Assert.True(finding.Percent > before);
    }

    [Fact]
    public void ALineLearnsAnOperatingStateOnceAndKnowsItWhenItComesBack()
    {
        // The line runs slowed while nothing is wrong, and later a bearing wears at full speed. When it is slowed again, what is normal at that speed is known,
        // so the finding is held against it and is not left without a figure
        var floor = new Floor(9, Floor.At(Trouble.BearingWear, second: 700)).To(150);
        floor.Press(Act.Slow, 1);
        floor.To(450);
        floor.Press(Act.FullSpeed, 1);
        floor.To(780);
        var finding = floor.On(1, Part.Spindle)!;
        floor.Press(Act.Slow, 1);
        floor.To(850);

        Assert.False(finding.IsHeld);
        Assert.True(finding.Percent > 5, $"{finding.Percent}");
        Assert.True(finding.IsOpen);
    }

    [Fact]
    public void TwoHoursOfAHealthyPlantGiveNoFinding()
    {
        // Measured with the same code over a simulated week (seed 1) and over 40 further days (seeds 2 to 41): no finding in any of them
        Assert.Equal(0, Trials.FalseAlarms(1, 2 * 60 * 60));
    }

    [Fact]
    public void AWanderingLineSpeedIsNotTakenForAFaultOfWhatFollowsIt()
    {
        // With seed 11, line 1's speed wanders further in five minutes than it had while the detector learnt. A line fitted to the narrow stretch says little out there,
        // and before the detector allowed for that, it called motor power a finding
        var floor = new Floor(11).To(600);

        Assert.Empty(floor.Watch.Findings);
    }

    [Fact]
    public void ChangingSpeedAndStoppingAreNotFindings()
    {
        var floor = new Floor(6).To(200);
        Assert.True(floor.Press(Act.Slow, 0));
        floor.To(420);
        Assert.True(floor.Press(Act.FullSpeed, 0));
        floor.To(640);
        Assert.True(floor.Press(Act.Stop, 2));
        floor.To(900);

        Assert.Empty(floor.Watch.Findings);
        Assert.True(floor.Watch.IsSteady(0));
        Assert.True(floor.Watch.IsSteady(2));
    }

    [Fact]
    public void TheDetectorsWaitUntilTheyKnowWhatIsNormal()
    {
        var floor = new Floor(6).To(Sentinel.BaseSeconds);
        Assert.False(floor.Watch.IsSteady(0));

        floor.To(Sentinel.BaseSeconds + Sentinel.GapSeconds + Sentinel.ShortSeconds + 1);
        Assert.True(floor.Watch.IsSteady(0));

        // After a change of speed they wait again, for the line to settle and then for a new normal
        floor.Press(Act.Slow, 0);
        floor.To(floor.Watch.Second + 20);
        Assert.False(floor.Watch.IsSteady(0));
        Assert.True(floor.Watch.IsSteady(1));
    }

    [Fact]
    public void ABearingIsStillFoundOnALineThatRunsSlowed()
    {
        var floor = new Floor(9, Floor.At(Trouble.BearingWear, second: 500)).To(100);
        floor.Press(Act.Slow, 1);
        floor.To(900);

        var finding = floor.On(1, Part.Spindle);
        Assert.NotNull(finding);
        Assert.Equal(Method.Relation, finding.Method);
        Assert.InRange(finding.At, 510, 700);
    }

    [Theory]
    [InlineData(5.9, "faint")]
    [InlineData(6, "clear")]
    [InlineData(-11.9, "clear")]
    [InlineData(12, "very clear")]
    [InlineData(double.NaN, "")]
    public void HowFarOutAMeasureIsHasAWordAndNoPercentage(double spreads, string word) => Assert.Equal(word, Sentinel.Clarity(spreads));
}
