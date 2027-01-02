public sealed class PracticeTests
{
    private static PracticeLook Look(string tool, double tilt, bool isKept = true, bool isAsking = false, bool isGone = false) => new(tool, tilt, isKept, isAsking, isGone);

    [Fact]
    public void TheWayGoesFromTheToolToTheDialToTheTick()
    {
        Assert.Equal("crop", Practice.Next(Look("", -4.5)).Target);
        Assert.Equal("dial", Practice.Next(Look("crop", -4.5, isKept: false)).Target);
        Assert.Equal("yes", Practice.Next(Look("crop", 0, isKept: false)).Target);
        Assert.Equal("", Practice.Next(Look("", 0)).Target);
    }

    [Fact]
    public void TurningTheWrongWayIsNotLevel()
    {
        Assert.Equal("dial", Practice.Next(Look("crop", -9, isKept: false)).Target);
        Assert.Equal("dial", Practice.Next(Look("crop", 2, isKept: false)).Target);
    }

    [Fact]
    public void EveryDetourLeadsBack()
    {
        Assert.Equal("crop", Practice.Next(Look("warm", -4.5)).Target);
        Assert.Equal("keep", Practice.Next(Look("", -4.5, isAsking: true)).Target);
        Assert.Equal("back", Practice.Next(Look("", -4.5, isGone: true)).Target);
        Assert.Equal("crop", Practice.Next(Look("", 2)).Target);
    }

    [Fact]
    public void OnlyGettingFurtherHasAHigherRank()
    {
        int[] ranks = [Practice.Next(Look("", -4.5)).Rank, Practice.Next(Look("crop", -4.5)).Rank, Practice.Next(Look("crop", 0)).Rank, Practice.Next(Look("", 0)).Rank];
        Assert.Equal(ranks.Order().Distinct(), ranks);
        Assert.Equal(ranks[0], Practice.Next(Look("warm", -4.5)).Rank);
    }
}
