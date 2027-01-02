public class ChecksTest
{
    [Theory]
    [InlineData("sexual", 0.31, false)]
    [InlineData("harassment", 0.29, true)]
    [InlineData("violence", 0.7, true)]
    [InlineData("violence/graphic", 0.51, false)]
    public void SillyThreatsPassAndTheRestIsStrict(string category, double score, bool isFine) => Assert.Equal(isFine, Checks.IsForAllAges([("violence", 0.1), (category, score)]));

    [Theory]
    [InlineData("call 040 123 4567", true)]
    [InlineData("write to me@home.example", true)]
    [InlineData("see www.home.example", true)]
    [InlineData("a pea from 1998 and 12 ducks", false)]
    public void ContactDetailsAreNeverShown(string text, bool isPrivate) => Assert.Equal(isPrivate, Checks.IsPrivate(text));

    [Fact]
    public void AGuardThatAnswersForAnotherNumberOfDraftsLetsNothingThrough()
    {
        Assert.Empty(Checks.Allowed(["a", "b"], [true]));
        Assert.Empty(Checks.Allowed(["a", "b"], null));
        Assert.Equal(["b"], Checks.Allowed(["a", "b"], [false, true]));
    }
}
