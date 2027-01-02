public sealed class CareTests
{
    private const string Bin = "The bin icon at the top right";

    [Theory]
    [InlineData("deletes")]
    [InlineData("other")]
    public void ADangerWithoutWordsStillGetsAWarning(string danger)
    {
        Assert.NotEmpty(Care.WarningOf(danger, " ", Bin));
    }

    [Theory]
    [InlineData("")]
    [InlineData("None.")]
    public void NoDangerGetsNoWarning(string danger)
    {
        Assert.Empty(Care.WarningOf(danger, "It opens a menu", Bin));
    }

    [Fact]
    public void TheModelsOwnWordsAreShownWhenItHasSome()
    {
        Assert.Equal("This deletes the photo", Care.WarningOf("deletes", "This deletes the photo", Bin));
    }

    [Theory]
    [InlineData("The dark button \"Pay now\" at the bottom right")]
    [InlineData("\"Delete\" in the open menu")]
    [InlineData("A paper plane next to the button 'Send'")]
    [InlineData("The trash can icon that says Delete layer")]
    [InlineData("The button \"Lähetä\" under the letter")]
    [InlineData("The button «Supprimer»")]
    public void AFinalPressIsKnownByItsWords(string control)
    {
        Assert.True(Care.IsFinal(control));
    }

    [Theory]
    [InlineData("The \"Format\" menu at the top")]
    [InlineData("The \"Transfer\" tab")]
    [InlineData("The folder \"Sent\"")]
    [InlineData("The \"Cancel\" button beside Delete")]
    [InlineData("The \"Save\" button, left of the one that says Send")]
    [InlineData("The link \"Unsubscribe\"")]
    public void AWordNearbyIsNoReasonToWarn(string control)
    {
        Assert.False(Care.IsFinal(control));
    }
}
