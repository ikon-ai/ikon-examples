/// <summary>The computer animals play like a crowd: well enough that a hall of them is a show, and badly enough that a person matters.</summary>
public class CrowdTests
{
    private static Show Played(uint seed, int bots, out int[] run, out int rope, out int beat, out int muster)
    {
        var show = ShowWith(0, bots, seed);
        show.Start();
        show.StepTo(Phase.Result);
        run = [((Run)show.Game!).Passed];
        show.StepTo(Phase.Result, Kind.Rope);
        rope = ((Rope)show.Game!).Winner;
        show.StepTo(Phase.Result, Kind.Beat);
        beat = ((Beat)show.Game!).Mean;
        show.StepTo(Phase.Result, Kind.Muster);
        muster = ((Muster)show.Game!).Place.Count(p => p > 0);
        show.StepTo(Phase.Final);
        return show;
    }

    [Fact]
    public void ACrowdGetsThroughMostGapsAndNotAll()
    {
        var passed = 0;

        for (var seed = 1u; seed <= 24; seed++)
        {
            var show = ShowWith(0, 60, seed);
            show.Start();
            show.StepTo(Phase.Result);
            passed += ((Run)show.Game!).Passed;
        }

        // Measured over 150 seeds with 60 animals: 6.38 of 8 gaps on average with a spread of 0.91, so the sum of 24 shows is 153 with a
        // spread of 4.5. 192 would be a crowd that never misses
        Assert.InRange(passed, 135, 171);
    }

    [Fact]
    public void AFullHallFindsTheRunHarderThanASmallRoom()
    {
        var passed = 0;

        for (var seed = 1u; seed <= 12; seed++)
        {
            var show = ShowWith(0, 300, seed);
            show.Start();
            show.StepTo(Phase.Result);
            passed += ((Run)show.Game!).Passed;
        }

        // Measured over 150 seeds with 300 animals: 5.25 of 8 gaps on average with a spread of 1.2, so the sum of 12 shows is 63 with a
        // spread of 4.2. With gaps as wide as a small room's, a hall of computer animals got through nearly all 96
        Assert.InRange(passed, 46, 80);
    }

    [Fact]
    public void NeitherSideOfTheRopeIsFavoured()
    {
        var wins = new int[3];

        for (var seed = 1u; seed <= 60; seed++)
        {
            var show = ShowWith(0, 40, seed);
            show.Start();
            show.StepTo(Phase.Result, Kind.Rope);
            wins[((Rope)show.Game!).Winner]++;
        }

        // Measured over 1000 seeds with 40 animals: the sides won 467 and 507 times, and 26 were draws. With 60 shows a side wins 29 with a spread of 3.9
        Assert.InRange(wins[0], 13, 45);
        Assert.InRange(wins[1], 13, 45);
    }

    [Fact]
    public void ACrowdKeepsTheBeatBetterThanChanceAndWorseThanADrummer()
    {
        Played(5, 80, out _, out _, out var beat, out _);

        // Measured over 400 seeds: 60 per cent on average with a spread of 1.6
        Assert.InRange(beat, 52, 68);
    }

    [Fact]
    public void SomeTeamsOfACrowdFindEachOther()
    {
        var together = 0;

        for (var seed = 1u; seed <= 10; seed++)
        {
            Played(seed, 60, out _, out _, out _, out var muster);
            together += muster;
        }

        // Measured over 400 seeds: 2.7 of 4 teams on average with a spread of 0.95, so the sum of 10 shows is 27 with a spread of 3
        Assert.InRange(together, 15, 39);
    }

    [Fact]
    public void TheSameSeedPlaysTheSameShow()
    {
        var one = Played(11, 50, out _, out _, out _, out _);
        var other = Played(11, 50, out _, out _, out _, out _);
        var third = Played(12, 50, out _, out _, out _, out _);

        Assert.Equal(one.Scores, other.Scores);
        Assert.NotEqual(one.Scores, third.Scores);
    }
}
