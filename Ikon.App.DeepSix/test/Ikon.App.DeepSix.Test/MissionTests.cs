/// <summary>Missions: every one that is played has been survived by a computer crew first.</summary>
public class MissionTests
{
    private const int Dives = 4;

    public static TheoryData<string> Ready => [.. ReadyMissions.All.Select(m => m.Id)];

    [Theory]
    [MemberData(nameof(Ready))]
    public void ASteadyCrewSurvivesEveryReadyMissionInFiveToEightMinutes(string id)
    {
        foreach (var seed in Enumerable.Range(1, Dives))
        {
            var result = Trial.Run(ReadyMissions.Of(id), Skill.Steady, seed);
            Assert.Equal(Ending.Surfaced, result.Ending);
            Assert.InRange(result.Seconds, 300, 480);
        }
    }

    [Fact]
    public void ACarelessBeginnerCrewSurvivesTheFirstMissionMoreOftenThanNot()
    {
        // Measured over 400 dives: 361 survived. With 24 dives, four standard deviations below that rate is 15.8 dives
        var survived = Enumerable.Range(1, 24).Count(seed => Trial.Run(ReadyMissions.All[0], Skill.Beginner, seed).Ending == Ending.Surfaced);
        Assert.True(survived >= 15, $"{survived} of 24 survived");
    }

    [Fact]
    public void ACarelessBeginnerCrewIsHuntedByThePatrolBoatAndStillGetsPastItMoreOftenThanNot()
    {
        // Measured over 400 dives: all were hunted, 273 survived. With 24 dives, four standard deviations below that rate is 7.3 dives.
        // With a charge every 7 seconds that always holed the hull, none of 300 did
        var dives = Enumerable.Range(1, 24).Select(seed => Trial.Run(ReadyMissions.Of("lamp"), Skill.Beginner, seed)).ToList();
        var survived = dives.Count(d => d.Ending == Ending.Surfaced);
        Assert.All(dives, d => Assert.True(d.WasHunted));
        Assert.True(survived >= 7, $"{survived} of 24 survived");
    }

    [Fact]
    public void ThePatrolBoatSparesASteadyCrewOnlyWhileItsSonarWorks()
    {
        var mission = ReadyMissions.Of("lamp");
        var steady = Trial.Run(mission, Skill.Steady, 3);
        Assert.False(steady.WasHunted);
        Assert.Equal(0, steady.Charges);

        // Nobody names the patrol boat, so the helm neither slows down nor goes under the cold layer. Measured over 200 dives: all were hunted and none survived.
        // At a rate of 1.5%, which 200 dives cannot tell from none, four standard deviations above it is 1.3 of 6
        var deaf = Enumerable.Range(1, 6).Select(seed => Trial.Run(mission, Skill.Steady, seed, nobodyAt: Station.Sonar)).ToList();
        Assert.All(deaf, d => Assert.True(d.WasHunted));
        Assert.True(deaf.Count(d => d.Ending == Ending.Surfaced) <= 1, $"{deaf.Count(d => d.Ending == Ending.Surfaced)} of 6 survived without sonar");
    }

    private static MissionDesign Design(Goal goal, Length length) => new() { Goal = goal, Length = length, Trouble = 5, Deep = 3, HasRocks = true, HasWhale = true, First = First.Salty, Second = Second.Herring };

    [Fact]
    public void AMissionFromADesignIsProvedBeforeItIsPlayed()
    {
        // Repair has the steady crew dive it five times, and returns it only when they all got home
        var mission = Proof.Repair(MissionMaker.Build(Design(Goal.Wreck, Length.Long), 7, "made"));
        Assert.NotNull(mission);
        Assert.Equal("The Salty Herring", mission.Name);
        Assert.InRange(mission.Par, Proof.Shortest, Proof.Longest);
        Assert.Equal(LegKind.Surface, mission.Legs[^1].Kind);
    }

    [Theory]
    [InlineData(Goal.Patrol, Length.Medium)]
    [InlineData(Goal.Storm, Length.Short)]
    public void AMissionFromADesignHasWhatItsGoalNeedsAndEndsOnTheSurface(Goal goal, Length length)
    {
        var mission = MissionMaker.Build(Design(goal, length), 7, "made");
        Assert.Equal("The Salty Herring", mission.Name);
        Assert.Equal(LegKind.Surface, mission.Legs[^1].Kind);
        Assert.Equal(goal == Goal.Patrol, mission.Things.Any(t => t.Kind == Kind.Patrol));
        Assert.Equal(goal == Goal.Patrol, mission.Layer > 0);
        Assert.Equal(goal == Goal.Storm, mission.Storm != null);
        Assert.Equal(goal == Goal.Storm, mission.Legs.Any(l => l.Kind == LegKind.Snorkel));
        Assert.InRange(mission.Hazards.Count, 1, MissionRules.MostHazards);
    }

    // With six big leaks in the first minute no crew gets home in time
    private static Mission Deadly => Stands.Calm(legs: [new Leg(LegKind.Transit, 0, 900, 60, 90)]) with
    {
        Hazards = [.. Enumerable.Range(0, 6).Select(i => new Hazard(HazardKind.Leak, 25 + i, (Space)(i % 4), 0.7))],
    };

    [Fact]
    public void AMissionThatNoCrewSurvivesIsMadeEasierUntilOneDoes()
    {
        Assert.False(Proof.Try(MissionRules.Check(Deadly)).IsSurvivable);
        var repaired = Proof.Repair(Deadly);
        Assert.NotNull(repaired);
        Assert.True(repaired.Hazards.Count < 6 || repaired.Legs[0].Y < 900, $"{repaired.Hazards.Count} hazards left, and the point is at {repaired.Legs[0].Y}");
        Assert.True(Proof.Try(repaired).IsSurvivable);
    }

    [Fact]
    public void AMissionThatIsNotSavedInTimeIsRefused() => Assert.Null(Proof.Repair(Deadly, attempts: 1));

    [Fact]
    public void AMissionThatTakesTooLongIsMadeShorter()
    {
        var far = Stands.Calm(legs: [new Leg(LegKind.Transit, 0, 1800, 60, 90), new Leg(LegKind.Transit, 900, 0, 60, 90), new Leg(LegKind.Transit, -900, 1800, 60, 90)]);
        Assert.True(Proof.Try(MissionRules.Check(far)).IsTooLong);
        var repaired = Proof.Repair(far);
        Assert.NotNull(repaired);
        Assert.True(repaired.Legs[0].Y < 1800, $"the first point is at {repaired.Legs[0].Y}");
        Assert.InRange(repaired.Par, Proof.Shortest, Proof.Longest);
    }

    [Fact]
    public void WhateverADesignAsksForIsBroughtWithinTheLimits()
    {
        var wild = new Mission("wild", "Wild", "", [new Leg(LegKind.Transit, 99999, -5, 900, 5000, 9999)], [.. Enumerable.Range(0, 30).Select(i => new Hazard(HazardKind.Leak, -50, (Space)9, 40))],
            [.. Enumerable.Range(0, 30).Select(_ => new Thing(Kind.Patrol, 0, 0, 0, 0, 900))], Layer: 9000, Seabed: 3, Storm: new Storm(0, 99, 40, 0), StartDepth: 4000, StartBattery: -5, StartAir: 2, ReactorCap: 0, Par: 1);
        var mission = MissionRules.Check(wild);
        Assert.Equal(2, mission.Legs.Count);
        Assert.Equal(LegKind.Surface, mission.Legs[^1].Kind);
        Assert.True(mission.Legs[0].DepthMax <= MissionRules.DeepestOrder);
        Assert.True(mission.Legs[0].DepthMin < mission.Legs[0].DepthMax);
        Assert.Equal(MissionRules.MostHazards, mission.Hazards.Count);
        Assert.All(mission.Hazards, h => Assert.InRange(h.Size, 0.15, 0.7));
        Assert.All(mission.Hazards, h => Assert.True(Enum.IsDefined(h.Where)));
        Assert.Equal(MissionRules.MostThings, mission.Things.Count);
        Assert.All(mission.Things, t => Assert.InRange(t.Knots, 1, 7));
        Assert.InRange(mission.StartDepth, 5, 100);
        Assert.InRange(mission.StartAir, 17, 21);
        Assert.True(mission.Seabed > Dive.Feel.CrushDepth);
        Assert.InRange(mission.Storm!.Strength, 0.2, 1);
        Assert.Equal(0, mission.Storm.ToLeg);
    }

    [Fact]
    public void AStationWithoutAPersonIsWorkedByAHandThatOnlyKnowsWhatSonarHasNamed()
    {
        // Rocks on the way, and nobody at sonar: the helm's hand runs into them. With sonar's hand, it climbs over
        var mission = Stands.Calm([new Thing(Kind.Rocks, 0, 400, 0, 0, 0, Top: 30)], startDepth: 60);
        var random = new Random(1);
        var (blind, seeing) = (new Dive(mission, 1), new Dive(mission, 1));
        var helm = new Hand(Station.Helm, Skill.Steady, random);
        var (helmToo, sonar) = (new Hand(Station.Helm, Skill.Steady, random), new Hand(Station.Sonar, Skill.Steady, random));
        var (hitBlind, hitSeeing) = (false, false);

        for (var i = 0; i < 4000; i++)
        {
            helm.Act(blind);
            helmToo.Act(seeing);
            sonar.Act(seeing);
            hitBlind |= blind.Step().Any(h => h.What == What.RockHit);
            hitSeeing |= seeing.Step().Any(h => h.What == What.RockHit);
        }

        Assert.True(hitBlind);
        Assert.False(hitSeeing);
    }
}
