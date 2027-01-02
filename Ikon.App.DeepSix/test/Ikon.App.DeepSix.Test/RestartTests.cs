/// <summary>Who may begin a dive again while it is going on.</summary>
public class RestartTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);
    private static readonly string[] Three = ["ann", "ben", "cat"];

    private static Mission Next => ReadyMissions.All[1];

    private static Restart BegunBy(string? starter)
    {
        var restart = new Restart();
        restart.Began(starter);
        return restart;
    }

    [Fact]
    public void WhoBeganTheDiveBeginsItAgainWithoutAsking()
    {
        var restart = BegunBy("ann");
        Assert.Equal(Restart.Outcome.Begin, restart.Ask("ann", Next, Three, isOver: false, Noon));
        Assert.Null(restart.Asked);
    }

    [Fact]
    public void SomebodyElseOnlyOpensAVote()
    {
        var restart = BegunBy("ann");
        Assert.Equal(Restart.Outcome.Vote, restart.Ask("ben", Next, Three, isOver: false, Noon));
        Assert.Equal(Next, restart.Asked!.Mission);
        Assert.Equal(["ben"], restart.Asked.Agreed);
    }

    [Fact]
    public void TheDiveBeginsAgainOnlyWhenEverybodyOnBoardHasAgreed()
    {
        var restart = BegunBy("ann");
        restart.Ask("ben", Next, Three, isOver: false, Noon);
        Assert.Equal(Restart.Outcome.None, restart.Answer("cat", isYes: true, Three, Noon.AddSeconds(3)));
        Assert.Equal(Restart.Outcome.Begin, restart.Answer("ann", isYes: true, Three, Noon.AddSeconds(5)));
    }

    [Fact]
    public void OneNoEndsTheVote()
    {
        var restart = BegunBy("ann");
        restart.Ask("ben", Next, Three, isOver: false, Noon);
        Assert.Equal(Restart.Outcome.Refused, restart.Answer("cat", isYes: false, Three, Noon.AddSeconds(2)));
        Assert.Null(restart.Asked);
        Assert.Equal(Restart.Outcome.None, restart.Answer("ann", isYes: true, Three, Noon.AddSeconds(3)));
    }

    [Fact]
    public void AVoteThatNobodyAnswersRunsOut()
    {
        var restart = BegunBy("ann");
        restart.Ask("ben", Next, Three, isOver: false, Noon);
        Assert.Equal(Restart.Outcome.None, restart.Settle(Three, Noon.AddSeconds(Restart.VoteSeconds - 1)));
        Assert.Equal(Restart.Outcome.None, restart.Answer("ann", isYes: true, Three, Noon.AddSeconds(Restart.VoteSeconds)));
        Assert.Equal(Restart.Outcome.Refused, restart.Settle(Three, Noon.AddSeconds(Restart.VoteSeconds)));
        Assert.Null(restart.Asked);
    }

    [Fact]
    public void WhenTheOnesWhoHadNotAnsweredLeaveTheRestHaveAgreed()
    {
        var restart = BegunBy("ann");
        restart.Ask("ben", Next, Three, isOver: false, Noon);
        restart.Answer("cat", isYes: true, Three, Noon.AddSeconds(1));
        Assert.Equal(Restart.Outcome.None, restart.Settle(Three, Noon.AddSeconds(2)));
        Assert.Equal(Restart.Outcome.Begin, restart.Settle(["ben", "cat"], Noon.AddSeconds(3)));
    }

    [Fact]
    public void SomebodyWhoIsNotOnBoardHasNoVote()
    {
        var restart = BegunBy("ann");
        restart.Ask("ben", Next, Three, isOver: false, Noon);
        Assert.Equal(Restart.Outcome.None, restart.Answer("dan", isYes: false, Three, Noon.AddSeconds(1)));
        Assert.NotNull(restart.Asked);
    }

    [Fact]
    public void AskingWhileAVoteIsOpenIsAYesToIt()
    {
        var restart = BegunBy("ann");
        restart.Ask("ben", Next, Three, isOver: false, Noon);
        Assert.Equal(Restart.Outcome.None, restart.Ask("cat", ReadyMissions.All[2], Three, isOver: false, Noon.AddSeconds(1)));
        Assert.Equal(Next, restart.Asked!.Mission);
        Assert.Contains("cat", restart.Asked.Agreed);
    }

    [Theory]
    [InlineData(true, "ann")]
    [InlineData(false, null)]
    public void ADiveThatIsOverOrBeganByItselfIsAnybodysToBeginAgain(bool isOver, string? starter) =>
        Assert.Equal(Restart.Outcome.Begin, BegunBy(starter).Ask("ben", Next, Three, isOver, Noon));

    [Fact]
    public void SomebodyAloneOnBoardNeedsNobodysYes() => Assert.Equal(Restart.Outcome.Begin, BegunBy("ann").Ask("ben", Next, ["ben"], isOver: false, Noon));

    [Fact]
    public void ANewDiveEndsTheVoteAboutTheLastOne()
    {
        var restart = BegunBy("ann");
        restart.Ask("ben", Next, Three, isOver: false, Noon);
        restart.Began("ann");
        Assert.Null(restart.Asked);
        Assert.Equal(Restart.Outcome.None, restart.Answer("cat", isYes: true, Three, Noon.AddSeconds(1)));
    }
}
