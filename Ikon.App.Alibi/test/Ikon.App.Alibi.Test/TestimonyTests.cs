public class TestimonyTests
{
    private static readonly Play Play = new(Cases.Case);

    private static string Place(int place) => Cases.Case.Places[place];

    private static Answer Say(string words, params string[] told) => new() { Say = words, Told = [.. told] };

    [Fact]
    public void The_brief_of_the_culprit_does_not_hold_the_truth()
    {
        var truth = Cases.Case.Plot.StoryOf(Cases.Bruno, Cases.Deed, true).Place;
        var day = Testimony.BriefOf(Play, Cases.Bruno).Split('\n').Single(l => l.StartsWith($"- {Cases.Case.Times[Cases.Deed]}", StringComparison.Ordinal));
        Assert.DoesNotContain(Place(truth), day, StringComparison.Ordinal);
        Assert.DoesNotContain(Cases.Case.Ending, Testimony.BriefOf(Play, Cases.Bruno), StringComparison.Ordinal);
        Assert.DoesNotContain(Cases.Case.Suspects[Cases.Bruno].Confession, Testimony.BriefOf(Play, Cases.Bruno), StringComparison.Ordinal);
    }

    [Fact]
    public void An_answer_with_a_place_the_suspect_never_claimed_is_refused()
    {
        var never = Enumerable.Range(0, Cases.Case.Places.Count).First(p => p != Cases.Case.Plot.Scene && Enumerable.Range(0, Plot.Times).All(t => Cases.Case.Plot.StoryOf(Cases.Cleo, t, false).Place != p));
        Assert.NotNull(Testimony.Check(Play, Cases.Cleo, "Where were you?", Say($"I was in the {Place(never)}.")).Refused);
    }

    [Fact]
    public void A_time_counts_only_when_its_place_is_told()
    {
        var time = Cases.Case.Times[0];
        var place = Place(Cases.Case.Plot.StoryOf(Cases.Cleo, 0, false).Place);
        Assert.Empty(Testimony.Check(Play, Cases.Cleo, "Hello", Say($"At {time} I was busy.", time)).Told);
        Assert.Contains(0, Testimony.Check(Play, Cases.Cleo, "Hello", Say($"At {time} I was in the {place}.", time)).Told);
    }

    [Theory]
    [InlineData("Olin rannikolla", "Rannikko", true)]
    [InlineData("Istuin terassilla", "Terassi", true)]
    [InlineData("I will tell you", "Wilma", false)]
    [InlineData("I am terribly sorry", "Terrace", false)]
    [InlineData("温室にいました", "温室", true)]
    public void A_name_is_found_in_the_forms_that_grammar_gives_it(string text, string name, bool isThere)
    {
        Assert.Equal(isThere, Testimony.Mentions(text, name));
    }

    [Theory]
    [InlineData("At 4:30 in Gazebo, somebody hid the tuba.", "At 4:30 in the gazebo, somebody hid the tuba.")]
    [InlineData("I ran from Cellar to Gazebo.", "I ran from the cellar to the gazebo.")]
    [InlineData("I was in the Gazebo with Gazebo Joe.", "I was in the Gazebo with Gazebo Joe.")]
    public void An_English_place_gets_its_article(string written, string said) =>
        Assert.Equal(said, Wording.WithArticles(written, ["Gazebo", "Cellar"]));
}
