namespace Ikon.App.Alongside.Test;

public class CallRulesTests
{
    private static readonly TimeSpan Long = CallRules.Pause + TimeSpan.FromMilliseconds(1);
    private static readonly TimeSpan Short = CallRules.Pause - TimeSpan.FromMilliseconds(1);

    [Fact]
    public void APageThatWasClosedWhileTheMinuteWasCountedGetsNoCall()
    {
        Assert.Equal(Ring.Gone, CallRules.For(screen: 7, onCall: null, hasLeft: true));
        Assert.Equal(Ring.Start, CallRules.For(screen: 7, onCall: null, hasLeft: false));
    }

    [Fact]
    public void APersonHasOneCallOnOneScreen()
    {
        Assert.Equal(Ring.Same, CallRules.For(screen: 7, onCall: 7, hasLeft: false));
        Assert.Equal(Ring.Elsewhere, CallRules.For(screen: 8, onCall: 7, hasLeft: false));
    }

    [Fact]
    public void ACustomerIsAnsweredAfterAPauseAndNotWhileTheyStillSpeak()
    {
        Assert.True(CallRules.IsTurnOver(hasWords: true, isVoiceOnLine: false, Long, isSaidToBeOver: false));
        Assert.False(CallRules.IsTurnOver(hasWords: true, isVoiceOnLine: false, Short, isSaidToBeOver: false));
        Assert.False(CallRules.IsTurnOver(hasWords: true, isVoiceOnLine: true, Long, isSaidToBeOver: false));
    }

    [Fact]
    public void TypedWordsAreAnsweredAtOnceAndSilenceIsNotAnswered()
    {
        Assert.True(CallRules.IsTurnOver(hasWords: true, isVoiceOnLine: true, TimeSpan.Zero, isSaidToBeOver: true));
        Assert.False(CallRules.IsTurnOver(hasWords: false, isVoiceOnLine: false, Long, isSaidToBeOver: true));
    }
}
