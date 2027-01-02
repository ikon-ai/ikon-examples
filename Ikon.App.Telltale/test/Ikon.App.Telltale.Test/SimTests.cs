public class SimTests
{
    [Fact]
    public void TheSameSeedGivesTheSameReadingsAndAnotherSeedDoesNot()
    {
        var one = new Floor(7, Floor.At(Trouble.BearingWear)).To(400).Readings;
        var again = new Floor(7, Floor.At(Trouble.BearingWear)).To(400).Readings;
        var other = new Floor(8, Floor.At(Trouble.BearingWear)).To(400).Readings;

        Assert.Equal(one, again);
        Assert.NotEqual(one, other);
    }

    [Fact]
    public void AHealthyLineStaysWellInsideEveryAlarmLimit()
    {
        var floor = new Floor(3);

        for (var second = 10; second <= 900; second += 10)
        {
            floor.To(second);

            foreach (var sensor in Plants.Sensors)
            {
                var reading = floor.Reading(0, sensor.Gauge);
                Assert.InRange(reading, sensor.Low, sensor.High);
                Assert.False(reading > sensor.AlarmHigh || reading < sensor.AlarmLow, $"{sensor.Name} at {reading}");
            }
        }
    }

    [Theory]
    [InlineData(Trouble.BearingWear, Gauge.Vibration, 1)]
    [InlineData(Trouble.SlowLeak, Gauge.Pressure, -1)]
    [InlineData(Trouble.FilterClog, Gauge.FilterDrop, 1)]
    [InlineData(Trouble.FilterClog, Gauge.CoolantFlow, -1)]
    [InlineData(Trouble.SensorDrift, Gauge.DryerB, -1)]
    public void EachFaultMovesItsOwnSensorAndLeavesTheOtherLinesAlone(Trouble trouble, Gauge gauge, int direction)
    {
        var sensor = Plants.Of(gauge);
        var floor = new Floor(5, Floor.At(trouble, line: 1)).To(Trials.OnsetSecond + 200);
        var healthy = new Floor(5).To(Trials.OnsetSecond + 200);
        var moved = floor.Watch.Now(1, gauge) - healthy.Watch.Now(1, gauge);

        Assert.True(moved * direction > (sensor.High - sensor.Low) * 0.05, $"{sensor.Name} moved {moved}");

        // The other lines have their own dice, so they read exactly what they would have read
        Assert.Equal(healthy.Reading(0, gauge), floor.Reading(0, gauge));
        Assert.Equal(healthy.Reading(2, gauge), floor.Reading(2, gauge));
    }

    [Fact]
    public void ADriftingProbeKeepsReadingTheSetpointWhileTheDryerReallyCools()
    {
        var floor = new Floor(5, Floor.At(Trouble.SensorDrift)).To(Trials.OnsetSecond + 250);

        // That is why a limit on probe A alone never sees it
        Assert.InRange(floor.Watch.Now(1, Gauge.DryerA), 179, 182);
        Assert.True(floor.Watch.Now(1, Gauge.DryerB) < 172);
    }

    [Fact]
    public void ADeadSensorRepeatsItsLastReading()
    {
        var floor = new Floor(5, Floor.At(Trouble.DeadSensor, dead: Gauge.BearingRear)).To(Trials.OnsetSecond + 1);
        var frozen = floor.Reading(1, Gauge.BearingRear);
        floor.To(Trials.OnsetSecond + 30);

        Assert.Equal(frozen, floor.Reading(1, Gauge.BearingRear));
        Assert.InRange(frozen, 50, 60);
    }

    [Fact]
    public void AFaultThatNobodyTouchesTripsItsLineAtTheAlarmLimitAndTheLineStartsAgainMended()
    {
        var floor = new Floor(2, Floor.At(Trouble.SlowLeak)).To(Trials.OnsetSecond + 360);

        Assert.True(floor.Watch.LineOf(1).IsTripped);
        Assert.True(floor.Reading(1, Gauge.Speed) < 5);
        Assert.False(floor.Watch.LineOf(0).IsStopped);

        floor.To(Trials.OnsetSecond + 360 + SimFeed.RepairSeconds + 30);

        Assert.False(floor.Watch.LineOf(1).IsStopped);
        Assert.InRange(floor.Reading(1, Gauge.Pressure), 158, 162);
        Assert.InRange(floor.Reading(1, Gauge.Speed), 55, 65);
    }

    [Theory]
    [InlineData(Trouble.SensorDrift)]
    [InlineData(Trouble.BearingWear)]
    [InlineData(Trouble.FilterClog)]
    public void ALineThatTrippedDoesNotStartAgainPastTheSameLimit(Trouble trouble)
    {
        // A dryer that has cooled takes a while to warm up again. It does so while the line stands, or the line would trip the moment it starts
        var floor = new Floor(2, Floor.At(trouble)).To(Trials.OnsetSecond + 700);

        Assert.Single(floor.Watch.Log, e => e.Told == Told.Tripped);
        Assert.Single(floor.Watch.Log, e => e.Told == Told.Restarted);
        Assert.Single(floor.Watch.Findings);
        Assert.False(floor.Watch.LineOf(1).IsStopped);
    }

    [Fact]
    public void SlowingTheLineBuysABearingTime()
    {
        var left = new Floor(4, Floor.At(Trouble.BearingWear)).To(Trials.OnsetSecond + 60);
        var slowed = new Floor(4, Floor.At(Trouble.BearingWear)).To(Trials.OnsetSecond + 60);
        Assert.True(slowed.Press(Act.Slow, 1));

        left.To(Trials.OnsetSecond + 420);
        slowed.To(Trials.OnsetSecond + 420);

        Assert.Contains(left.Watch.Log, e => e.Told == Told.Tripped);
        Assert.DoesNotContain(slowed.Watch.Log, e => e.Told == Told.Tripped);
        Assert.InRange(slowed.Reading(1, Gauge.Speed), 38, 46);
    }

    [Fact]
    public void ABearingWearsLessOnALineThatRanSlowed()
    {
        var left = new Floor(4, Floor.At(Trouble.BearingWear)).To(Trials.OnsetSecond + 300);
        var slowed = new Floor(4, Floor.At(Trouble.BearingWear)).To(Trials.OnsetSecond + 20);
        slowed.Press(Act.Slow, 1);
        slowed.To(Trials.OnsetSecond + 270);
        slowed.Press(Act.FullSpeed, 1);
        slowed.To(Trials.OnsetSecond + 300);

        // Back at the same speed, the bearing that ran slowed for four minutes shakes far less: it wore at about a third of the pace
        Assert.InRange(slowed.Reading(1, Gauge.Speed), 57, 63);
        Assert.True(slowed.Watch.Now(1, Gauge.Vibration) < left.Watch.Now(1, Gauge.Vibration) - 1, $"{slowed.Watch.Now(1, Gauge.Vibration)} against {left.Watch.Now(1, Gauge.Vibration)}");
    }

    [Fact]
    public void ALookMendsAFilterAndOnlyReportsABearing()
    {
        var filter = new Floor(4, Floor.At(Trouble.FilterClog)).To(Trials.OnsetSecond + 120);
        Assert.True(filter.Press(Act.SendToLook, 1));
        filter.To(Trials.OnsetSecond + 120 + SimFeed.LookSeconds + 5);

        Assert.Contains(filter.Watch.Log, e => e.Told == Told.FilterChanged);
        Assert.False(filter.Feed.IsDeveloping(1, Trouble.FilterClog));
        Assert.InRange(filter.Reading(1, Gauge.FilterDrop), 0.35, 0.45);

        var bearing = new Floor(4, Floor.At(Trouble.BearingWear)).To(Trials.OnsetSecond + 120);
        Assert.True(bearing.Press(Act.Looking, 1));
        bearing.To(Trials.OnsetSecond + 120 + SimFeed.LookSeconds + 5);

        Assert.Contains(bearing.Watch.Log, e => e.Told == Told.BearingWorn);
        Assert.True(bearing.Feed.IsDeveloping(1, Trouble.BearingWear));
    }

    [Fact]
    public void AShiftHasOneOfEachFaultAndOpensWithOneThatShows()
    {
        for (ulong seed = 1; seed <= 40; seed++)
        {
            for (var shift = 1; shift <= 3; shift++)
            {
                var faults = Schedule.Of(seed, shift);

                Assert.Equal(Enum.GetValues<Trouble>().Order(), faults.Select(f => f.Trouble).Order());
                Assert.NotEqual(Trouble.DeadSensor, faults[0].Trouble);
                Assert.Equal(faults.OrderBy(f => f.Onset), faults);
                Assert.All(faults, f => Assert.InRange(f.Line, 0, Plants.Lines - 1));

                // The first begins just before the shift's clock starts, and the last leaves time to be found
                Assert.InRange(faults[0].Onset, Schedule.PreRollTicks - 80, Schedule.PreRollTicks);
                Assert.True(faults[^1].Onset < Schedule.LastTick - 120 * Plants.TicksPerSecond);
                Assert.Equal(faults, Schedule.Of(seed, shift));

                if (shift == 1)
                {
                    Assert.Equal(Trouble.BearingWear, faults[0].Trouble);
                }
            }
        }

        Assert.Contains(Enumerable.Range(1, 40), seed => Schedule.Of((ulong)seed, 2)[0].Trouble != Trouble.BearingWear);
    }

    [Fact]
    public void TheDiceAreBellShaped()
    {
        var dice = new Dice(11);
        double sum = 0, squares = 0, most = 0;
        const int count = 40000;

        for (var i = 0; i < count; i++)
        {
            var value = dice.Bell();
            sum += value;
            squares += value * value;
            most = Math.Max(most, Math.Abs(value));
        }

        // The mean of 40,000 has a spread of 0.005, so these bounds are ten spreads wide
        Assert.InRange(sum / count, -0.05, 0.05);
        Assert.InRange(squares / count, 0.95, 1.05);
        Assert.True(most <= 3.47);
    }
}
