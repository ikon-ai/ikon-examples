public class WatchTests
{
    private const int Onset = Trials.OnsetSecond;

    [Fact]
    public void AFindingGoesFromEarlyToRisingToTheAlarmAndEndsWithTheTrip()
    {
        var floor = new Floor(2, Floor.At(Trouble.BearingWear)).To(Onset + 60);
        var finding = floor.On(1, Part.Spindle);

        Assert.NotNull(finding);
        Assert.Equal(Stage.Early, finding.Stage);
        Assert.True(finding.IsOpen);
        Assert.InRange(finding.From, Onset - 5, finding.At);
        Assert.InRange(finding.Percent, 2, 25);
        Assert.True(finding.IsSpeedSteady);

        floor.To(Onset + 300);
        Assert.Equal(Stage.Rising, finding.Stage);
        Assert.InRange(finding.ToLimit ?? -1, 20, 300);
        Assert.True(finding.Spreads > 2 * Sentinel.Trigger);

        floor.To(Onset + 400);
        Assert.Equal(Stage.Alarm, finding.Stage);
        Assert.Equal(Ending.Tripped, finding.End);

        var what = floor.Watch.Log.Where(e => e.Finding == finding.Id).Select(e => e.What).ToList();
        Assert.Equal([Happened.Found, Happened.Rising, Happened.Alarm, Happened.Ended], what);

        // The log reads in the order things happened: at the limit, tripped, ended
        Assert.Equal([Happened.Alarm, Happened.Plant, Happened.Ended], floor.Watch.Log.TakeLast(3).Select(e => e.What));
        Assert.Equal([Stage.Early, Stage.Rising, Stage.Alarm], floor.Watch.TakeNews().Where(n => n.Finding == finding).Select(n => n.Stage));
        Assert.Empty(floor.Watch.TakeNews());
    }

    [Fact]
    public void WhatElseMovesOnThePartJoinsTheFindingInsteadOfBecomingAnother()
    {
        var floor = new Floor(2, Floor.At(Trouble.FilterClog)).To(Onset + 250);

        var finding = Assert.Single(floor.Watch.Findings);
        Assert.Equal(Gauge.FilterDrop, finding.Gauge);
        Assert.Contains(finding.Also, a => a.Gauge == Gauge.CoolantFlow && a.Now < a.Normal - 2);

        // The time to the limit is that of the sensor which gets there first: the flow, not the pressure drop the finding was found on
        Assert.Equal(Gauge.CoolantFlow, finding.NearLimit);
    }

    [Theory]
    [InlineData(Trouble.BearingWear, Gauge.Vibration)]
    [InlineData(Trouble.SlowLeak, Gauge.Pressure)]
    [InlineData(Trouble.FilterClog, Gauge.CoolantFlow)]
    [InlineData(Trouble.SensorDrift, Gauge.DryerB)]
    public void TheAlarmNamesTheSensorThatTripsTheLine(Trouble trouble, Gauge trips)
    {
        var floor = new Floor(2, Floor.At(trouble));

        // To the second in which the line trips, whenever that is
        while (!floor.Watch.LineOf(1).IsTripped && floor.Watch.Second < Onset + 600)
        {
            floor.To(floor.Watch.Second + 1);
        }

        var tripped = floor.Watch.Log.Single(e => e.Told == Told.Tripped);
        var finding = floor.Watch.Findings.Single(f => f.Stage == Stage.Alarm);
        var sensor = Plants.Of(trips);
        var brief = Words.Brief(finding, floor.Watch.Second);

        // What the plant says tripped it is what the alarm says, aloud and in the log. A clogging filter is found on its pressure drop, and it is the coolant flow that trips the line
        Assert.Equal(trips, tripped.Gauge);
        Assert.Equal(trips, finding.AtLimit);
        Assert.Equal(trips, floor.Watch.Log.Single(e => e.What == Happened.Alarm).Gauge);
        Assert.Equal($"Line 2: {sensor.Name} has reached its alarm limit of {sensor.Show(finding.LimitReached)} {sensor.UnitSpoken}.", brief.Plain);
        Assert.Contains(finding.LimitReached, new double?[] { sensor.AlarmLow, sensor.AlarmHigh });
        Assert.Null(Words.WhyNotSay(brief.Plain, brief));
    }

    [Fact]
    public void WhoWasSentToLookIsNotSaidToBeLookingAndNotAfterTheLookIsOver()
    {
        var floor = new Floor(2, Floor.At(Trouble.BearingWear)).To(Onset + 60);
        var finding = floor.On(1, Part.Spindle)!;

        Assert.True(floor.Press(Act.SendToLook, 1, "sam"));
        Assert.Equal("sam", finding.LookBy);
        Assert.True(finding.IsSent);

        // The report came back: a worn bearing. Nobody is looking any more, and somebody can be sent again
        floor.To(Onset + 60 + SimFeed.LookSeconds + 3);
        Assert.Contains(floor.Watch.Log, e => e.Told == Told.BearingWorn);
        Assert.Null(finding.LookBy);
        Assert.True(finding.WasLooked);
        Assert.Equal("sam", finding.AckBy);
        Assert.Null(floor.Watch.WhyNot(Act.Looking, 1));

        Assert.True(floor.Press(Act.Looking, 1, "kim"));
        Assert.Equal("kim", finding.LookBy);
        Assert.False(finding.IsSent);
    }

    [Fact]
    public void TheFirstToTakeAFindingHasItAndItShowsInTheLog()
    {
        var floor = new Floor(2, Floor.At(Trouble.SlowLeak)).To(Onset + 60);
        var finding = floor.On(1, Part.Hydraulics)!;

        Assert.True(floor.Press(Act.Acknowledge, 1, "sam", finding.Id));
        Assert.False(floor.Press(Act.Acknowledge, 1, "kim", finding.Id));
        Assert.Equal("sam", finding.AckBy);
        Assert.Equal("sam", Assert.Single(floor.Watch.Log, e => e.What == Happened.Acknowledged).By);
        Assert.NotNull(floor.Watch.WhyNot(Act.Acknowledge, 1, finding.Id + 5));
    }

    [Fact]
    public void ALookThatMendsItEndsTheFindingAsFixed()
    {
        var floor = new Floor(2, Floor.At(Trouble.SlowLeak)).To(Onset + 60);
        var finding = floor.On(1, Part.Hydraulics)!;

        Assert.True(floor.Press(Act.Looking, 1, "kim"));
        Assert.False(floor.Press(Act.SendToLook, 1, "sam"));
        Assert.Equal("kim", finding.LookBy);
        Assert.Equal("kim", finding.AckBy);

        floor.To(Onset + 60 + SimFeed.LookSeconds + Watch.CalmSeconds + 40);

        Assert.Equal(Ending.Fixed, finding.End);
        Assert.False(floor.Watch.Log.Single(e => e.Told == Told.FittingTightened).DuringStop);
        Assert.Equal(-1, floor.Watch.LineOf(1).LookUntil);
        Assert.Null(floor.Watch.WhyNot(Act.SendToLook, 1));
    }

    [Fact]
    public void StoppingTheLineEndsItsFindingsAndTheLineComesBackWithoutThem()
    {
        var floor = new Floor(2, Floor.At(Trouble.BearingWear)).To(Onset + 90);
        var finding = floor.On(1, Part.Spindle)!;

        Assert.True(floor.Press(Act.Stop, 1, "sam"));
        Assert.Equal(Ending.Stopped, finding.End);
        Assert.Equal("sam", floor.Watch.Log.Last(e => e.What == Happened.Ended).By);
        Assert.NotNull(floor.Watch.WhyNot(Act.Slow, 1));
        Assert.NotNull(floor.Watch.WhyNot(Act.Stop, 1));

        floor.To(Onset + 90 + SimFeed.RepairSeconds + 300);

        Assert.False(floor.Watch.LineOf(1).IsStopped);
        Assert.Contains(floor.Watch.Log, e => e.Told == Told.BearingReplaced);
        Assert.Contains(floor.Watch.Log, e => e.Told == Told.Restarted);

        // What was put right while the line stood is not told as the find of somebody who went to look
        var leak = new Floor(2, Floor.At(Trouble.SlowLeak)).To(Onset + 60);
        leak.Press(Act.Stop, 1);
        leak.To(Onset + 60 + SimFeed.RepairSeconds + 5);
        Assert.True(leak.Watch.Log.Single(e => e.Told == Told.FittingTightened).DuringStop);
        Assert.Single(floor.Watch.Findings);
        Assert.Null(floor.Watch.WhyNot(Act.Slow, 1));
    }

    [Fact]
    public void WhatCanBeDoneFollowsTheStateOfTheLine()
    {
        var floor = new Floor(2).To(150);

        Assert.NotNull(floor.Watch.WhyNot(Act.FullSpeed, 0));
        Assert.True(floor.Press(Act.Slow, 0));
        Assert.NotNull(floor.Watch.WhyNot(Act.Slow, 0));
        Assert.True(floor.Watch.LineOf(0).IsSlowed);
        Assert.False(floor.Watch.LineOf(1).IsSlowed);
        Assert.True(floor.Press(Act.FullSpeed, 0));
        Assert.NotNull(floor.Watch.WhyNot(Act.Stop, 7));
        Assert.NotNull(floor.Watch.WhyNot(Act.Stop, -1));
    }

    [Fact]
    public void PlayingTheSamePressesAtTheSameTicksGivesTheSameShift()
    {
        var first = new Floor(31, [.. Schedule.Of(31, 1)]).To(Schedule.PreRollSeconds + 45);
        first.Press(Act.Acknowledge, first.Watch.Findings[0].Line, "sam", 1);
        first.To(Schedule.PreRollSeconds + 80);
        first.Press(Act.Slow, first.Watch.Findings[0].Line, "kim");
        first.To(Schedule.PreRollSeconds + 200);
        first.Press(Act.Looking, 0, "kim");
        first.Press(Act.SendToLook, 1, "sam");
        first.Press(Act.Stop, 2, "sam");
        first.To(Schedule.PreRollSeconds + 420);

        // A plant that was stopped half-way and is opened again is played from its seed and what was pressed
        var readings = new float[Floor.Each];
        var again = Shifts.Open(new SimFeed(31, Schedule.Of(31, 1)), 0, first.Watch.Tick, first.Taken, Schedule.LastTick, row => row.CopyTo(readings));

        Assert.True(first.Taken.Count >= 5);
        Assert.Equal(first.Watch.Tick, again.Tick);
        Assert.Equal(Floor.Told(first.Watch), Floor.Told(again));
        Assert.Equal(first.Readings, readings);
        Assert.Equal(first.Watch.Findings.Select(f => (f.Id, f.Line, f.Gauge, f.At, f.Stage, f.End, f.AckBy)), again.Findings.Select(f => (f.Id, f.Line, f.Gauge, f.At, f.Stage, f.End, f.AckBy)));
        Assert.Empty(again.TakeNews());
    }

    [Fact]
    public void TwoThingsPressedBeforeTheSameTickArePlayedAgainInTheOrderTheyWerePressedIn()
    {
        // "Slow" and then "Full speed" in the same quarter of a second leave the line at full speed. Played the other way round it would be slowed
        var tick = 200 * Plants.TicksPerSecond;
        List<Taken> pressed = [new(tick, Act.FullSpeed, 0, 0, "kim", Order: 1), new(tick, Act.Slow, 0, 0, "sam", Order: 0)];
        var watch = Shifts.Open(new SimFeed(2, []), 0, tick + 40, Shifts.InOrder(pressed), Schedule.LastTick);

        Assert.Equal([Act.Slow, Act.FullSpeed], Shifts.InOrder(pressed).Select(t => t.Act));
        Assert.False(watch.LineOf(0).IsSlowed);
        Assert.Equal([Deed.Slow, Deed.FullSpeed], watch.Log.Where(e => e.What == Happened.Did).Select(e => e.Deed!.Value));
    }

    /// <summary>A feed as a real plant's would be: it has only its newest readings, can't be played from a beginning, and gives no reading for a sensor that has no new one.</summary>
    private sealed class LiveFeed(ulong seed) : IFeed
    {
        private readonly SimFeed _plant = new(seed, []);
        private readonly List<FeedNote> _unheard = [];
        private int _ticks;

        public bool TakesOrders => false;

        public bool HasPast => false;

        public string Kind => "Live";

        public void Order(Order order)
        {
        }

        public bool Step(Span<float> into, List<FeedNote> notes)
        {
            _plant.Step(into, _unheard);

            // One new reading a second, as a message queue gives them, and none in between
            if (_ticks++ % Plants.TicksPerSecond != 0)
            {
                into.Fill(float.NaN);
            }

            return true;
        }
    }

    [Fact]
    public void AFeedWithoutAPastStartsWhereTheShiftStoodAndLearnsFromWhatComes()
    {
        var stood = Schedule.PreRollTicks + 300 * Plants.TicksPerSecond;
        var watch = Shifts.Open(new LiveFeed(4), 0, stood, [new Taken(stood - 40, Act.Slow, 0, 0, "sam")], Schedule.LastTick, _ => Assert.Fail("Nothing is played of a feed that has no past"));
        var readings = new float[Floor.Each];

        // Not played from the beginning: no pre-roll, and nothing of what was pressed before
        Assert.Equal(stood, watch.Tick);
        Assert.Empty(watch.Log);
        Assert.False(watch.IsSteady(0));

        for (var tick = 0; tick < 200 * Plants.TicksPerSecond; tick++)
        {
            Assert.True(watch.Step(readings));

            // The wall holds the last reading between two that come
            Assert.False(float.IsNaN(readings[0]));
        }

        // A reading that is held is no sensor that stands still: the detectors have learnt, and found nothing
        Assert.True(watch.IsSteady(0));
        Assert.Empty(watch.Findings);
        Assert.NotNull(watch.WhyNot(Act.Stop, 0));
    }

    [Fact]
    public void AWholeShiftFindsEveryFaultOfItsScheduleAndNothingElse()
    {
        for (ulong seed = 20; seed < 26; seed++)
        {
            var faults = Schedule.Of(seed, 2);
            var floor = new Floor(seed, [.. faults]).To(Schedule.PreRollSeconds + Schedule.ShiftSeconds);

            foreach (var fault in faults)
            {
                Assert.Contains(floor.Watch.Findings, f => f.Line == fault.Line && Trials.Explains(fault.Trouble, f, fault.Dead) && f.At * Plants.TicksPerSecond >= fault.Onset);
            }

            Assert.All(floor.Watch.Findings, f => Assert.Contains(faults, fault => fault.Line == f.Line && (Trials.Explains(fault.Trouble, f, fault.Dead) || f.Part == Part.Quality)));
        }
    }

    [Fact]
    public void TheFirstWarningOfAPlantsFirstShiftComesWithinAMinute()
    {
        // Five seeds here. Measured over 200: a bearing is found 10 to 27 seconds into the shift
        for (ulong seed = 100; seed < 105; seed++)
        {
            var floor = new Floor(seed, [.. Schedule.Of(seed, 1)]).To(Schedule.PreRollSeconds + 60);
            var first = Assert.Single(floor.Watch.Findings);

            // Not before anybody looks either: the visitor sees it arrive
            Assert.InRange(first.At - Schedule.PreRollSeconds, 1, 60);
        }
    }

    [Fact]
    public void AReadingPastItsLimitIsAnAlarmEvenWhenNoDetectorSawItComing()
    {
        // A recording in which the pressure steps below its limit at once: nothing slow about it
        var each = Floor.Each;
        var ticks = 300 * Plants.TicksPerSecond;
        var values = new float[ticks * each];
        var healthy = new Floor(1).To(1).Readings;

        for (var tick = 0; tick < ticks; tick++)
        {
            healthy.CopyTo(values, tick * each);
            values[tick * each + Plants.Index(2, Gauge.Speed)] += tick % 2 * 0.1f;
            values[tick * each + Plants.Index(2, Gauge.Pressure)] = (tick < 800 ? 160 : 130) + tick % 3 * 0.1f;
        }

        var watch = new Watch(new ReplayFeed(new Recording(ticks, values)));
        var readings = new float[each];

        while (watch.Step(readings))
        {
        }

        // The other lines of this recording repeat one reading, which is a finding of another kind
        var finding = Assert.Single(watch.Findings, f => f.Line == 2 && f.Gauge == Gauge.Pressure);
        Assert.Equal(Stage.Alarm, finding.Stage);
        Assert.Equal(Method.Limit, finding.Method);
        Assert.InRange(finding.At, 200, 203);
        Assert.True(watch.IsOver);
        Assert.False(watch.TakesOrders);

        // A recording can't be told to slow or stop a line: nothing would start it again. Taking a finding and a look are only noted, so they can
        Assert.NotNull(watch.WhyNot(Act.Stop, 2));

        // The recording ended with the finding open. Closing the shift still gives it its last line, so the log does not leave it without an end
        watch.Close();
        Assert.Equal(Ending.Handover, finding.End);
        Assert.Equal(Ending.Handover, watch.Log.Last(e => e.Finding == finding.Id).Ending);
    }

    [Fact]
    public void ARecordingCanBeLookedAtAndNotSlowedOrStopped()
    {
        var floor = new Floor(1).To(1);
        var values = new float[400 * Floor.Each];

        for (var tick = 0; tick < 400; tick++)
        {
            floor.Readings.CopyTo(values, tick * Floor.Each);
        }

        var watch = new Watch(new ReplayFeed(new Recording(400, values)));
        watch.Step(new float[Floor.Each]);

        Assert.NotNull(watch.WhyNot(Act.Slow, 0));
        Assert.NotNull(watch.WhyNot(Act.FullSpeed, 0));
        Assert.NotNull(watch.WhyNot(Act.Stop, 0));
        Assert.False(watch.Take(new Taken(watch.Tick, Act.Stop, 0, 0, "sam")));
        Assert.False(watch.LineOf(0).IsStopped);
        Assert.Null(watch.WhyNot(Act.SendToLook, 0));
    }

    [Fact]
    public void ClosingTheShiftHandsOverWhatIsOpenAndRefusesWhatComesAfter()
    {
        var floor = new Floor(2, Floor.At(Trouble.SensorDrift)).To(Onset + 100);
        floor.Watch.Close();

        Assert.Equal(Ending.Handover, floor.On(1, Part.Dryer)!.End);
        Assert.False(floor.Press(Act.Slow, 0));
        Assert.False(floor.Watch.Step(new float[Floor.Each]));
    }

    [Fact]
    public void SomebodyWhoDeletesTheirDataLeavesWhatTheyDidAndNotThatTheyDidIt()
    {
        var floor = new Floor(2, Floor.At(Trouble.SlowLeak)).To(Onset + 60);
        var finding = floor.On(1, Part.Hydraulics)!;
        floor.Press(Act.Acknowledge, 1, "sam", finding.Id);
        floor.Press(Act.Slow, 1, "sam");
        floor.Press(Act.Slow, 0, "kim");

        floor.Watch.Forget("sam");

        Assert.DoesNotContain(floor.Watch.Log, e => e.By == "sam");
        Assert.Equal("", finding.AckBy);
        Assert.Equal(2, floor.Watch.Log.Count(e => e.What == Happened.Did));
        Assert.Contains(floor.Watch.Log, e => e.By == "kim");

        // It stays taken: nobody else can take it as if nobody had
        Assert.NotNull(floor.Watch.WhyNot(Act.Acknowledge, 1, finding.Id));
    }
}
