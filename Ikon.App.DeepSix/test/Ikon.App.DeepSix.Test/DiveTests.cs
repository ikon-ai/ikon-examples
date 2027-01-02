/// <summary>The rules of the sea and the boat: what floats, what breaks, what is heard.</summary>
public class DiveTests
{
    [Fact]
    public void ADryBoatWithHalfFullTanksKeepsItsDepth()
    {
        var dive = Stands.Stopped();
        var before = dive.Depth;
        dive.Run(30);
        Assert.InRange(dive.Depth, before - 1, before + 1);
    }

    [Fact]
    public void FloodingTheTanksSinksTheBoatAndBlowingThemBringsItUp()
    {
        var dive = Stands.Stopped();
        var before = dive.Depth;
        dive.Set(Control.Ballast, 1);
        dive.Run(15);
        Assert.True(dive.Depth > before + 5, $"sank from {before} to {dive.Depth}");
        dive.Set(Control.Ballast, -1);
        dive.Run(60);
        Assert.True(dive.Depth < before, $"rose to {dive.Depth}");
    }

    [Fact]
    public void WaterInTheBoatMakesItHeavy()
    {
        var mission = Stands.Calm() with { Hazards = [new Hazard(HazardKind.Leak, 0, Space.Control, 0.7)] };
        var (dry, wet) = (Stands.Stopped(), Stands.Stopped(mission));
        dry.Run(40);
        wet.Run(40);
        Assert.True(wet.WaterIn(Space.Control) > 0.2);
        Assert.True(wet.Depth > dry.Depth + 10, $"dry at {dry.Depth}, wet at {wet.Depth}");
    }

    [Fact]
    public void WaterInTheBowPullsTheBowDown()
    {
        var mission = Stands.Calm() with { Hazards = [new Hazard(HazardKind.Leak, 0, Space.Bow, 0.7)] };
        var dive = Stands.Stopped(mission);
        dive.Run(30);
        Assert.True(dive.Pitch < -1, $"pitch {dive.Pitch}");
    }

    [Fact]
    public void ThePlanesOnlySteerABoatThatMoves()
    {
        var (still, moving) = (Stands.Stopped(), Stands.Dive());
        moving.Set(Control.Telegraph, 3);
        moving.Run(20);
        var (stillBefore, movingBefore) = (still.Depth, moving.Depth);
        still.Set(Control.Planes, -1);
        moving.Set(Control.Planes, -1);
        still.Run(20);
        moving.Run(20);
        Assert.InRange(still.Depth - stillBefore, -1, 1);
        Assert.True(moving.Depth - movingBefore > 8, $"dived {moving.Depth - movingBefore} m");
    }

    [Fact]
    public void ALeakLetsInMoreWaterTheDeeperTheBoatIs()
    {
        Mission At(double depth) => Stands.Calm(startDepth: depth) with { Hazards = [new Hazard(HazardKind.Leak, 0, Space.Aft, 0.3)] };
        var (shallow, deep) = (Stands.Dive(At(10)), Stands.Dive(At(100)));
        shallow.Set(Control.Telegraph, 0);
        deep.Set(Control.Telegraph, 0);
        shallow.Run(10);
        deep.Run(10);
        Assert.True(deep.WaterIn(Space.Aft) > shallow.WaterIn(Space.Aft) * 1.5, $"{shallow.WaterIn(Space.Aft)} shallow, {deep.WaterIn(Space.Aft)} deep");
    }

    [Fact]
    public void BelowTheSafeDepthTheHullWeakensAndAtTheCrushDepthItGivesWay()
    {
        var dive = Stands.Stopped();
        dive.Set(Control.Ballast, 1);
        var happened = dive.Run(60);
        Assert.Equal(1, dive.Integrity);
        happened = dive.Run(400);
        Assert.Contains(happened, h => h.What == What.HullGroan);
        Assert.Equal(Ending.Crushed, dive.Ending);
        Assert.InRange(dive.Depth, Dive.Feel.SafeDepth, Dive.Feel.CrushDepth);
        Assert.True(dive.Integrity < 1);
    }

    [Fact]
    public void AskingForMoreThanTheReactorMakesDrainsTheBatteryAndLessChargesIt()
    {
        var dive = Stands.Dive();
        dive.Set(Control.Rods, 0.1);
        dive.Set(Control.Telegraph, 4);
        var before = dive.Battery;
        dive.Run(20);
        Assert.True(dive.Battery < before - 3, $"from {before} to {dive.Battery}");
        dive.Set(Control.Rods, 0.9);
        dive.Set(Control.Telegraph, 0);
        var low = dive.Battery;
        dive.Run(20);
        Assert.True(dive.Battery > low + 3, $"from {low} to {dive.Battery}");
    }

    [Fact]
    public void WithAFlatBatteryEverybodyGetsLessThanTheyAskFor()
    {
        var dive = Stands.Dive(Stands.Calm() with { StartBattery = 0 });
        dive.Set(Control.Rods, 0.2);
        dive.Set(Control.Telegraph, 4);
        dive.Run(60);
        Assert.True(dive.Supplied < 0.5, $"supplied {dive.Supplied}");
        Assert.True(dive.Speed < 8, $"speed {dive.Speed}");
    }

    [Fact]
    public void AReactorAtFullPowerTripsUnlessItIsVented()
    {
        var (closed, vented) = (Stands.Dive(), Stands.Dive());
        closed.Set(Control.Rods, 1);
        vented.Set(Control.Rods, 1);
        vented.Set(Control.Vent, 1);
        Assert.DoesNotContain(vented.Run(90), h => h.What == What.Scram);
        var waited = 0;

        while (closed.ScramLeft <= 0 && waited++ < 90)
        {
            closed.Run(1);
        }

        Assert.InRange(waited, 20, 89);
        closed.Run(1);
        Assert.Equal(0, closed.Output);
        Assert.Contains(closed.Run(Dive.Feel.ScramSeconds), h => h.What == What.ScramOver);
        Assert.Equal(0, vented.ScramLeft);
        Assert.True(vented.Heat < Dive.Feel.ScramHeat - 10, $"heat {vented.Heat}");
    }

    public static TheoryData<string> Ready => [.. ReadyMissions.All.Select(m => m.Id)];

    [Theory]
    [MemberData(nameof(Ready))]
    public void ABoatThatLiesOnTheSurfaceWithItsMissionUndoneIsCalledHomeWhenTheTimeIsUp(string id)
    {
        // On the surface there is always air, so only the clock ends this dive
        var mission = ReadyMissions.Of(id);
        var dive = new Dive(mission, 1);
        var random = new Random(1);
        Hand[] others = [new(Station.Engine, Skill.StandIn, random), new(Station.Repairs, Skill.StandIn, random)];

        while (dive.Time < mission.Par + Dive.Feel.Overtime - 1)
        {
            dive.Set(Control.Telegraph, 0);
            dive.Set(Control.Ballast, -1);

            foreach (var hand in others)
            {
                hand.Act(dive);
            }

            dive.Step();
        }

        Assert.Equal(Ending.None, dive.Ending);
        Assert.True(dive.Depth < 1, $"at {dive.Depth} m");
        Assert.True(dive.Air > 20, $"air {dive.Air}");
        Assert.Contains(dive.Run(2), h => h.What == What.Ended && h.Where == (int)Ending.OutOfTime);
        Assert.Equal(Ending.OutOfTime, dive.Ending);
        Assert.Empty(dive.Run(5));
    }

    [Theory]
    [MemberData(nameof(Ready))]
    public void ADiveWhoseHelmIsHeldAtFlankAndNeverSteeredStillEnds(string id)
    {
        var mission = ReadyMissions.Of(id);
        var dive = new Dive(mission, 2);
        var random = new Random(2);
        Hand[] others = [new(Station.Engine, Skill.StandIn, random), new(Station.Sonar, Skill.StandIn, random), new(Station.Repairs, Skill.StandIn, random)];

        while (dive.Ending == Ending.None && dive.Time < Trial.LongestSeconds)
        {
            dive.Set(Control.Telegraph, 4);

            foreach (var hand in others)
            {
                hand.Act(dive);
            }

            dive.Step();
        }

        Assert.NotEqual(Ending.None, dive.Ending);
        Assert.NotEqual(Ending.Surfaced, dive.Ending);
        Assert.True(dive.Time <= mission.Par + Dive.Feel.Overtime + Dive.Dt, $"ended after {dive.Time} s");
    }

    [Fact]
    public void TheLongestMissionAllowedEndsWithinTheLongestDive()
    {
        var longest = MissionRules.Check(Stands.Calm() with { Par = 99999 });
        Assert.True(longest.Par + Dive.Feel.Overtime < Trial.LongestSeconds, $"{longest.Par} + {Dive.Feel.Overtime}");
    }

    [Fact]
    public void WithoutPowerForTheScrubbersTheAirGoesBadAndEndsTheDive()
    {
        var (cared, starved) = (Stands.Dive(), Stands.Dive());
        cared.Set(Control.Air, 1);
        starved.Set(Control.Air, 0);
        cared.Run(200);
        starved.Run(200);
        Assert.True(cared.Air > starved.Air + 3, $"{cared.Air} with scrubbers, {starved.Air} without");
        starved.Run(Trial.LongestSeconds);
        Assert.Equal(Ending.NoAir, starved.Ending);
    }

    [Fact]
    public void AFastBoatIsLouderThanASlowOneAndPumpsAndVentAddToIt()
    {
        var (slow, fast) = (Stands.Dive(), Stands.Dive());
        slow.Set(Control.Telegraph, 1);
        fast.Set(Control.Telegraph, 4);
        slow.Run(40);
        fast.Run(40);
        Assert.True(fast.Noise > slow.Noise + 15, $"{slow.Noise} slow, {fast.Noise} fast");
        var quiet = slow.Noise;
        slow.Set(Control.Vent, 1);
        slow.Run(1);
        Assert.True(slow.Noise > quiet + 10);
    }

    [Fact]
    public void APatrolBoatHearsALoudBoatAndNotAQuietOneAndTheLayerHidesIt()
    {
        Thing[] patrol = [new Thing(Kind.Patrol, 0, 500, 0, 500, 0)];
        var (quiet, loud, hidden) = (Stands.Dive(Stands.Calm(patrol)), Stands.Dive(Stands.Calm(patrol)), Stands.Dive(Stands.Calm(patrol, layer: 50)));
        quiet.Set(Control.Telegraph, 1);
        loud.Set(Control.Telegraph, 0);
        loud.Set(Control.Vent, 1);
        hidden.Set(Control.Telegraph, 0);
        hidden.Set(Control.Vent, 1);
        quiet.Run(25);
        var happened = loud.Run(25);
        hidden.Run(25);
        Assert.Equal(0, quiet.Suspicion);
        Assert.Contains(happened, h => h.What == What.Heard);
        Assert.True(loud.IsHunted);
        Assert.True(hidden.Suspicion < loud.Suspicion * 0.5, $"{hidden.Suspicion} under the layer, {loud.Suspicion} above");
    }

    [Fact]
    public void AHuntingPatrolBoatComesOverAndItsChargesOpenTheHull()
    {
        var dive = Stands.Dive(Stands.Calm([new Thing(Kind.Patrol, 0, 500, 0, 500, 5)]));
        dive.Set(Control.Telegraph, 0);
        dive.Set(Control.Vent, 1);
        var happened = dive.Run(120);
        Assert.Contains(happened, h => h.What == What.Charge);
        Assert.True(dive.Integrity < 1);
        Assert.NotEmpty(dive.Leaks);
    }

    [Fact]
    public void SonarCanOnlyNameWhatItPointsAtAndHears()
    {
        var dive = Stands.Dive(Stands.Calm([new Thing(Kind.Whale, 300, 300, 300, 300)]));
        dive.Set(Control.Telegraph, 0);
        dive.Set(Control.Bearing, 220);
        dive.Set(Control.Name, (int)Kind.Whale);
        Assert.Empty(dive.Run(1));
        Assert.False(dive.Contacts[0].IsNamed);

        dive.Set(Control.Bearing, 45);
        dive.Run(1);
        Assert.Same(dive.Contacts[0], dive.Listened);
        dive.Set(Control.Name, (int)Kind.Rocks);
        Assert.Contains(dive.Run(1), h => h.What == What.NamedWrong);
        Assert.False(dive.Contacts[0].IsNamed);

        // A wrong name keeps the operator from guessing through the list
        dive.Set(Control.Name, (int)Kind.Whale);
        dive.Run(1);
        Assert.False(dive.Contacts[0].IsNamed);
        dive.Run(6);
        dive.Set(Control.Name, (int)Kind.Whale);
        Assert.Contains(dive.Run(1), h => h.What == What.NamedRight);
        Assert.True(dive.Contacts[0].IsNamed);
    }

    [Fact]
    public void ANoisyBoatHearsLessAndAWreckIsOnlyHeardFromNearby()
    {
        Dive With(double range, int bell)
        {
            var dive = Stands.Dive(Stands.Calm([new Thing(Kind.Wreck, 0, range, 0, range)]));
            dive.Set(Control.Telegraph, bell);
            dive.Run(bell == 0 ? 20 : 2);
            return dive;
        }

        Assert.True(With(350, 0).Contacts[0].Signal > 0);
        Assert.True(With(1500, 0).Contacts[0].Signal < 0);
        var (quiet, loud) = (With(350, 0), With(350, 4));
        loud.Run(30);
        Assert.True(loud.Contacts[0].Signal < quiet.Contacts[0].Signal - 5, $"{quiet.Contacts[0].Signal} quiet, {loud.Contacts[0].Signal} loud");
    }

    [Fact]
    public void TheHelmDoesNotKnowWhereTheWreckIsUntilSonarNamesIt()
    {
        var mission = Stands.Calm([new Thing(Kind.Wreck, 0, 200, 0, 200)], legs: [new Leg(LegKind.Hold, 0, 200, 40, 80, 5), new Leg(LegKind.Surface, 0, 200, 0, 0)]);
        var dive = Stands.Dive(mission);
        dive.Set(Control.Telegraph, 0);
        dive.Run(1);
        Assert.False(dive.IsWaypointKnown);
        dive.Set(Control.Bearing, 0);
        dive.Run(1);
        dive.Set(Control.Name, (int)Kind.Wreck);
        dive.Run(1);
        Assert.True(dive.IsWaypointKnown);
    }

    [Fact]
    public void ALeakIsOnlyPatchedWhileTheRepairsHandIsThereAndHoldsThePatch()
    {
        var mission = Stands.Calm() with { Hazards = [new Hazard(HazardKind.Leak, 0, Space.Bow, 0.3)] };
        var dive = Stands.Dive(mission);
        dive.Set(Control.Patch, 1);
        dive.Run(12);
        Assert.Single(dive.Leaks);
        Assert.Equal(0, dive.Leaks[0].Patched);

        // On the way there the patch is in the hand and not on the hole
        dive.Set(Control.GoTo, (int)Space.Bow);
        dive.Run(3);
        Assert.False(dive.IsRepairsThere);
        Assert.Equal(0, dive.Leaks[0].Patched);
        var happened = dive.Run(20);
        Assert.Contains(happened, h => h.What == What.LeakPatched);
        Assert.Empty(dive.Leaks);
    }

    [Fact]
    public void AFireGrowsUntilItIsDousedAndEatsTheAir()
    {
        var mission = Stands.Calm() with { Hazards = [new Hazard(HazardKind.Fire, 0, Space.Aft, 0.3)] };
        var (burning, calm) = (Stands.Dive(mission), Stands.Dive());
        burning.Run(20);
        calm.Run(20);
        var size = burning.Fire[(int)Space.Aft];
        Assert.True(size > 0.5, $"fire {size}");
        Assert.True(burning.Air < calm.Air - 0.3);
        burning.Set(Control.Douse, 1);
        Assert.Contains(burning.Run(10), h => h.What == What.FireOut);
    }

    [Fact]
    public void ThePumpEmptiesTheCompartmentItIsSetToAndTheHandPumpWorksWithoutPower()
    {
        var mission = Stands.Calm() with { Hazards = [new Hazard(HazardKind.Leak, 0, Space.Aft, 0.5)] };
        var dive = Stands.Dive(mission);
        dive.Set(Control.Patch, 1);
        dive.Run(25);
        Assert.Empty(dive.Leaks);
        var water = dive.WaterIn(Space.Aft);
        Assert.True(water > 0.05, $"water {water}");

        dive.Set(Control.Crank, 1);
        dive.Run(0.1);
        dive.Set(Control.Crank, 1);
        dive.Run(0.1);
        Assert.Equal(water - Dive.Feel.CrankStroke, dive.WaterIn(Space.Aft), 6);

        dive.Set(Control.Pumps, 1);
        dive.Run(20);
        Assert.Equal(0, dive.WaterIn(Space.Aft));
    }

    [Fact]
    public void OnTheSurfaceInAStormTheWavesOnTheBeamFloodTheControlRoomFarMoreThanWavesOnTheBow()
    {
        Dive Heading(double from)
        {
            var dive = Stands.Dive(Stands.Calm(startDepth: 0, storm: new Storm(0, 0, 0.8, from)));
            dive.Set(Control.Telegraph, 0);
            dive.Set(Control.Ballast, -1);
            dive.Run(40);
            return dive;
        }

        var (bowOn, beamOn) = (Heading(0), Heading(90));
        Assert.True(beamOn.WaterIn(Space.Control) > bowOn.WaterIn(Space.Control) * 3, $"{bowOn.WaterIn(Space.Control)} bow on, {beamOn.WaterIn(Space.Control)} beam on");
    }

    [Fact]
    public void TheDieselChargesTheBatteryOnTheSurfaceOnly()
    {
        var (up, down) = (Stands.Dive(Stands.Calm(startDepth: 0) with { StartBattery = 30 }), Stands.Dive(Stands.Calm(startDepth: 60) with { StartBattery = 30 }));

        foreach (var dive in new[] { up, down })
        {
            dive.Set(Control.Telegraph, 0);
            dive.Set(Control.Rods, 0);
            dive.Set(Control.Hydrophones, 0);
            dive.Set(Control.Air, 0);
            dive.Set(Control.Ballast, dive == up ? -1 : 0);
            dive.Run(30);
        }

        Assert.True(up.Battery > 45, $"battery {up.Battery}");
        Assert.InRange(down.Battery, 29, 31);
    }

    [Theory]
    [InlineData(Control.Planes, 9, 1)]
    [InlineData(Control.Planes, -9, -1)]
    [InlineData(Control.Rods, 4, 1)]
    [InlineData(Control.Rods, -4, 0)]
    [InlineData(Control.Telegraph, 99, 4)]
    [InlineData(Control.Telegraph, 2.4, 2)]
    [InlineData(Control.GoTo, 17, 3)]
    [InlineData(Control.Bearing, 725, 5)]
    [InlineData(Control.Vent, 0.9, 1)]
    public void AControlNeverGoesBeyondItsEnds(Control control, double asked, double set)
    {
        var dive = Stands.Dive();
        dive.Set(control, asked);
        Assert.Equal(set, dive[control]);
    }

    [Fact]
    public void WhatIsNotANumberMovesNothing()
    {
        var dive = Stands.Dive();
        dive.Set(Control.Rods, 0.4);
        dive.Set(Control.Rods, double.NaN);
        dive.Set(Control.Rods, double.PositiveInfinity);
        Assert.Equal(0.4, dive[Control.Rods]);
    }

    [Fact]
    public void TheSameSeedGivesTheSameDive()
    {
        var mission = ReadyMissions.Of("lamp");
        var (a, b) = (Trial.Run(mission, Skill.Beginner, 5), Trial.Run(mission, Skill.Beginner, 5));
        Assert.Equal(a.Seconds, b.Seconds);
        Assert.Equal(a.Happened.Count, b.Happened.Count);
        Assert.Equal(a.Deepest, b.Deepest);
    }

    [Fact]
    public void ThePictureForThePagesHasEveryNumberInItsPlace()
    {
        // state.ts reads these numbers by their place: the head, the levers, four compartments, then the contacts
        var dive = Stands.Dive(ReadyMissions.Of("lamp"));
        dive.Run(1);
        var values = Picture.Of(dive);
        Assert.Equal(Picture.Head + Controls.Count + 4 * Picture.PerSpace + 1 + dive.Contacts.Count * Picture.PerContact, values.Length);
        Assert.Equal((float)dive.Depth, values[2]);
        Assert.Equal((float)dive.Mission.Par, values[Picture.Head - 1]);
        Assert.Equal((float)dive[Control.Rods], values[Picture.Head + (int)Control.Rods]);
        Assert.Equal(dive.Contacts.Count, values[Picture.Head + Controls.Count + 4 * Picture.PerSpace]);
    }
}
