using Planet.Voice;

namespace Planet.Test;

// The wall listens through its own narration so that it can be interrupted. What it refuses to hear
// is the whole price of that, and this is where it is paid.
public class SelfHearingTest
{
    [Fact]
    public void RecognisesAPassageOfWhatIsBeingSaid()
    {
        const string spoken = "Southern Iceland. Lava from the new fissure reached the coastal "
                              + "road overnight. The sources agree.";

        Assert.True(SelfHearing.IsEcho("lava from the new fissure reached the coastal road", spoken));
    }

    [Fact]
    public void IgnoresPunctuationAndCasing()
    {
        Assert.True(SelfHearing.IsEcho(
            "THE SOURCES BROADLY LINE UP, FROM FOUR REPORTS",
            "The sources broadly line up from four reports. Imagery from this morning."));
    }

    // The failure this guards is the one that matters: a person must be able to cut the wall off
    // using the same words the wall is in the middle of saying.
    [Theory]
    [InlineData("stop")]
    [InlineData("quiet")]
    [InlineData("show me Iceland")]
    [InlineData("closer")]
    public void NeverSwallowsAShortInstruction(string heard)
    {
        const string spoken = "Southern Iceland. Lava reached the coastal road overnight. "
                              + "Closer to the coast the smoke is reported as worse. Stop.";

        Assert.False(SelfHearing.IsEcho(heard, spoken));
    }

    [Fact]
    public void AnythingHeardWhileSilentIsNotAnEcho()
    {
        Assert.False(SelfHearing.IsEcho("what is happening in the south china sea right now", ""));
    }

    [Fact]
    public void DifferentWordsOfSimilarLengthAreNotAnEcho()
    {
        Assert.False(SelfHearing.IsEcho(
            "show me the fires in northern california",
            "Southern Iceland. Lava reached the coastal road overnight."));
    }
}
