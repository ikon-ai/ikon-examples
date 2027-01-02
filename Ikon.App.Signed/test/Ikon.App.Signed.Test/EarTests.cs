public class EarTests
{
    [Theory]
    [InlineData("en", "through", "blue", true)]
    [InlineData("en", "bow", "now", true)]
    [InlineData("en", "though", "cough", false)]
    [InlineData("en", "station", "nation", true)]
    [InlineData("en", "bus", "box", false)]
    [InlineData("fi", "keittiössä", "löylyssä", true)]
    [InlineData("fi", "pullaa", "sulaa", true)]
    [InlineData("fi", "pullaa", "koti", null)]
    public void Rhymes_are_heard_and_doubt_is_told(string language, string first, string second, bool? rhyme) => Assert.Equal(rhyme, Ear.For(language, [first, second]).Rhymes(first, second));

    [Theory]
    [InlineData("en", "I ran, you held the bus for me", 8)]
    [InlineData("en", "every timetable", 6)]
    [InlineData("fi", "Liisa jää eläkkeelle", 7)]
    [InlineData("fi", "työyö", 2)]
    public void Syllables_are_counted(string language, string line, int count) => Assert.InRange(Ear.For(language, [line]).Syllables(line)!.Value, count - 1, count + 1);
}
