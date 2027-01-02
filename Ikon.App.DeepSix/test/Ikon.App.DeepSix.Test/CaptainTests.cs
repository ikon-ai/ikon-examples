/// <summary>The captain: what he wants, when he speaks, and what he may say.</summary>
public class CaptainTests
{
    private static Dive Leaking(Space where = Space.Bow)
    {
        var dive = Stands.Dive(Stands.Calm() with { Hazards = [new Hazard(HazardKind.Leak, 0, where, 0.4)] });
        dive.Run(1);
        return dive;
    }

    [Fact]
    public void ALeakIsAnOrderToRepairsThatNamesTheCompartment()
    {
        var order = Assert.Single(Captain.Orders(Leaking(Space.Reactor)), o => o.Need == Need.Leak);
        Assert.Equal(Station.Repairs, order.To);
        Assert.Contains("reactor room", Captain.Ready(order, new Random(1)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Kind.Rocks, "rocks", "a rocks")]
    [InlineData(Kind.Whale, "a whale", "a a whale")]
    public void WhatSonarHasNamedIsSaidAsASentenceHasIt(Kind kind, string said, string never)
    {
        var order = Captain.About(new Happening(What.NamedRight, (int)kind))!;

        foreach (var seed in Enumerable.Range(1, 8))
        {
            var line = Captain.Ready(order, new Random(seed));
            Assert.Contains(said, line, StringComparison.Ordinal);
            Assert.DoesNotContain(never, line, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void TheWorstComesFirst()
    {
        var dive = Stands.Dive(Stands.Calm(startDepth: 100) with { Hazards = [new Hazard(HazardKind.Leak, 0, Space.Bow, 0.4), new Hazard(HazardKind.Fire, 0, Space.Aft, 0.4)] });
        dive.Set(Control.Telegraph, 0);
        dive.Set(Control.Ballast, 1);
        dive.Run(60);
        var orders = Captain.Orders(dive);
        Assert.Equal(Need.TooDeep, orders[0].Need);
        Assert.True(orders.Select(o => o.Urgency).SequenceEqual(orders.Select(o => o.Urgency).OrderByDescending(u => u)));
    }

    [Fact]
    public void TheCaptainAsksTheEngineForPumpsWhenRepairsHasNone()
    {
        var dive = Stands.Dive(Stands.Calm() with { Hazards = [new Hazard(HazardKind.Leak, 0, Space.Control, 0.7)] });
        dive.Set(Control.Pumps, 0);
        dive.Run(60);
        Assert.Contains(Captain.Orders(dive), o => o is { Need: Need.PumpsStarved, To: Station.Engine });
        dive.Set(Control.Pumps, 1);
        dive.Run(1);
        Assert.Contains(Captain.Orders(dive), o => o is { Need: Need.Flooding, To: Station.Repairs });
    }

    [Fact]
    public void NearANamedPatrolBoatTheCaptainTellsWhoeverIsLoudToBeQuiet()
    {
        var dive = Stands.Dive(Stands.Calm([new Thing(Kind.Patrol, 0, 600, 0, 600, 0)]));
        dive.Set(Control.Telegraph, 0);
        dive.Set(Control.Bearing, 0);
        dive.Run(1);
        dive.Set(Control.Name, (int)Kind.Patrol);
        dive.Set(Control.Vent, 1);
        dive.Run(8);
        Assert.Contains(Captain.Orders(dive), o => o is { Need: Need.TooLoudVent, To: Station.Engine });
    }

    [Fact]
    public void TheCaptainAsksSonarAboutWhatIsNotNamedAndNeverSaysWhatItIs()
    {
        var dive = Stands.Dive(Stands.Calm([new Thing(Kind.Whale, 0, 300, 0, 300)]));
        dive.Set(Control.Telegraph, 0);
        dive.Run(20);
        var order = Assert.Single(Captain.Orders(dive), o => o.Need == Need.Unknown);
        Assert.Equal(Station.Sonar, order.To);

        foreach (var seed in Enumerable.Range(0, 6))
        {
            Assert.DoesNotContain("whale", Captain.Ready(order, new Random(seed)), StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain("whale", Facts.Of(dive), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheBridgeDoesNotRepeatAnOrderAtOnceAndLeavesAPauseAfterALine()
    {
        var dive = Leaking();
        var bridge = new Bridge();
        var first = bridge.Next(dive, _ => true);
        Assert.Equal(Need.Leak, first?.Need);
        dive.Run(1);
        Assert.Null(bridge.Next(dive, _ => true));
        dive.Run(8);
        Assert.NotEqual(Need.Leak, bridge.Next(dive, _ => true)?.Need);
        dive.Run(20);
        Assert.Equal(Need.Leak, bridge.Next(dive, _ => true)?.Need);
    }

    [Fact]
    public void AnOrderToAPersonComesBeforeOneToAComputerHand()
    {
        // Too shallow, which is for the helm, and something unnamed in the water, which is for sonar and a little more pressing
        var dive = Stands.Dive(Stands.Calm([new Thing(Kind.Whale, 0, 300, 0, 300)], startDepth: 5));
        dive.Set(Control.Telegraph, 0);
        dive.Run(20);
        var orders = Captain.Orders(dive);
        Assert.True(orders.First(o => o.Need == Need.Unknown).Urgency > orders.First(o => o.Need == Need.Depth).Urgency);
        Assert.Equal(Need.Unknown, new Bridge().Next(dive, _ => false)?.Need);
        Assert.Equal(Need.Unknown, new Bridge().Next(dive, _ => true)?.Need);
        Assert.Equal(Need.Depth, new Bridge().Next(dive, s => s == Station.Helm)?.Need);
    }

    [Fact]
    public void WhatHappensIsRemarkedOnOnce()
    {
        var dive = Stands.Dive();
        var bridge = new Bridge();
        bridge.Hear(new Happening(What.Scram));
        Assert.Equal(Need.TrippedNow, bridge.Next(dive, _ => false)?.Need);
        dive.Run(30);
        Assert.NotEqual(Need.TrippedNow, bridge.Next(dive, _ => false)?.Need);
    }

    [Fact]
    public void EveryReadyLineIsShortAndFilledIn()
    {
        foreach (var need in Enum.GetValues<Need>())
        {
            // The longest words that can fill a gap: a contact with its article, a station's name and three digits
            var order = new Order(need, Station.Repairs, 5, need.ToString(), new Dictionary<string, string> { ["space"] = "a patrol boat", ["n"] = "360" });

            foreach (var line in Lines.Of(need))
            {
                var filled = Captain.Fill(line, order);
                Assert.True(filled.Length <= Lines.Longest, filled);
                Assert.DoesNotContain('{', filled);
                Assert.DoesNotContain('}', filled);
            }
        }
    }

    [Theory]
    [InlineData("Repairs, there is water in the bow. Patch it now.", true)]
    [InlineData("Helm, there is water in the bow.", false)]
    [InlineData("Repairs and Engine, water in the bow.", false)]
    [InlineData("Repairs, 40 litres a second in the bow.", false)]
    [InlineData("Repairs, mind the whale, and patch the bow.", false)]
    [InlineData("Repairs, patch the bow. {to}", false)]
    [InlineData("Repairs, patch the bow, and patch it well, and when it is patched, patch it again, for a patch that holds is a patch that was put on twice, I always say.", false)]
    [InlineData("Repairs, the facts say there is water in the bow.", false)]
    public void AWrittenLineIsOnlySaidWhenItKeepsToItsOrder(string say, bool mayBeSaid)
    {
        var dive = Leaking();
        var order = Captain.Orders(dive).First(o => o.Need == Need.Leak);
        Assert.Equal(mayBeSaid, Lines.MayBeSaid(say, order, dive));
    }

    [Fact]
    public void AWrittenLineKeepsTheNumbersOfItsOrderAndNoOthers()
    {
        var dive = Stands.Dive(Stands.Calm(startDepth: 5));
        dive.Set(Control.Telegraph, 0);
        dive.Run(1);
        var order = Captain.Orders(dive).First(o => o.Need == Need.Depth);
        Assert.Equal("60", order.Words["n"]);
        Assert.True(Lines.MayBeSaid("Helm, take her down to 60 metres.", order, dive));
        Assert.False(Lines.MayBeSaid("Helm, take her down to 160 metres.", order, dive));
    }

    [Fact]
    public void AnAnswerToTheCrewMayOnlyHoldNumbersOfTheBoatAndNothingUnnamed()
    {
        var dive = Stands.Dive(Stands.Calm([new Thing(Kind.Patrol, 0, 600, 0, 600, 0)], startDepth: 62));
        dive.Set(Control.Telegraph, 0);
        dive.Run(1);
        var depth = Math.Round(dive.Depth).ToString(CultureInfo.InvariantCulture);
        Assert.True(Lines.MayBeSaid($"Helm, we are at {depth} metres, and that is fine.", null, dive));
        Assert.False(Lines.MayBeSaid("Helm, we are at 999 metres.", null, dive));
        Assert.False(Lines.MayBeSaid("Sonar, that will be a patrol boat.", null, dive));
        dive.Set(Control.Bearing, 0);
        dive.Run(1);
        dive.Set(Control.Name, (int)Kind.Patrol);
        dive.Run(1);
        Assert.True(Lines.MayBeSaid("Sonar, that is a patrol boat. Well heard.", null, dive));
        Assert.False(Lines.MayBeSaid(new string('a', Lines.LongestAnswer + 1), null, dive));

        // The boat has moved on since the answer was written: the numbers it was told still count, and only those
        HashSet<string> told = ["48"];
        Assert.True(Lines.MayBeSaid("Sonar, we were at 48 metres when you asked.", null, dive, told));
        Assert.False(Lines.MayBeSaid($"Sonar, we are at {depth} metres.", null, dive, told));
    }

    [Fact]
    public void AWrittenLineIsDroppedWhenItsOrderNoLongerStands()
    {
        var dive = Leaking();
        var order = Captain.Orders(dive).First(o => o.Need == Need.Leak);
        Assert.True(Bridge.IsCurrent(order, dive));
        dive.Set(Control.GoTo, (int)Space.Bow);
        dive.Set(Control.Patch, 1);
        dive.Run(30);
        Assert.False(Bridge.IsCurrent(order, dive));
    }
}
