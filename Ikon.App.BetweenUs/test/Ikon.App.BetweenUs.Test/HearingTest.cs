/// <summary>When the app passes on what it heard, and when it asks first.</summary>
public class HearingTest
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("(coughs)")]
    [InlineData("[music] ...")]
    [InlineData("?!")]
    public void Judge_NoWords_IsNothing(string text) => Assert.Equal(Heard.Nothing, Hearing.Judge(text, [0.99]));

    [Fact]
    public void Judge_ClearSpeech_IsSure() => Assert.Equal(Heard.Sure, Hearing.Judge("Take two tablets", [0.99, 0.97, 0.95]));

    // "can" and "can't" differ by one doubtful word, so one is enough to ask
    [Fact]
    public void Judge_OneDoubtfulWord_IsUnsure() => Assert.Equal(Heard.Unsure, Hearing.Judge("You can eat before", [0.99, Hearing.DoubtfulWord - 0.01, 0.99, 0.99]));

    [Fact]
    public void Judge_MumbledAllThrough_IsUnsure() => Assert.Equal(Heard.Unsure, Hearing.Judge("Take two tablets", [0.8, 0.84, 0.82]));

    [Fact]
    public void Judge_WordsWithoutAnyNumberFromTheRecognizer_AreNotTakenOnTrust()
    {
        Assert.Equal(Heard.Unsure, Hearing.Judge("Take two tablets", []));
        Assert.Equal(Heard.Unsure, Hearing.Judge("Take two tablets", [0.99, double.NaN]));
    }

    // A translation begun on words heard early is used for the line only when the words are the same. A dose with and without its point is not
    [Theory]
    [InlineData("Take 2.5 mg", "Take 25 mg")]
    [InlineData("Room 1 15", "Room 115")]
    [InlineData("we'll go", "well go")]
    [InlineData("दो दिन", "दे दान")]
    [InlineData("Take it.", "Take it?")]
    public void Exactly_DifferentWords_AreDifferent(string one, string other) => Assert.NotEqual(Hearing.Exactly(one), Hearing.Exactly(other));

    [Fact]
    public void Exactly_OnlyCapitalsAndSpaces_AreEvenedOut() => Assert.Equal(Hearing.Exactly("take  two Tablets"), Hearing.Exactly("Take two tablets "));

    [Fact]
    public void Words_LeavesOutWhatTheRecognizerWritesForNoise() =>
        Assert.Equal("Yes thank you", Hearing.Words("Yes (coughs) thank you [door]"));
}
