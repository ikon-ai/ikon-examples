public class RulesTests
{
    private static readonly Question Number = new(Kind.Number, "How many?", [], "100", 100, 50);

    private static int Gained(Show show, string who) => show.Find(who)!.Gained;

    /// <summary>The check found everything fit that was written.</summary>
    private static Show Checked(Show show) => Rules.Screen(show, show.Answers.ToDictionary(a => a.Key, _ => (bool?)true));

    [Fact]
    public void Two_people_with_one_name_can_be_told_apart()
    {
        var show = Rules.Join(Rules.Join(Rules.Join(new Show(), "1", " Ann "), "2", "ann"), "3", "Ann");
        Assert.Equal(["Ann", "ann 2", "Ann 3"], show.Cast.Select(c => c.Name));
    }

    [Fact]
    public void Joining_again_changes_nothing()
    {
        var show = With(Choice, "Ann");
        Assert.Same(show, Rules.Join(show, "Ann", "Other"));
    }

    [Fact]
    public void A_full_show_takes_nobody_more()
    {
        var show = Enumerable.Range(0, 40).Aggregate(new Show(), (s, i) => Rules.Join(s, $"{i}", $"P{i}"));
        Assert.Equal(Rules.MostContestants, show.Cast.Count);
    }

    [Fact]
    public void A_right_choice_is_worth_more_the_sooner_it_comes_and_a_wrong_one_nothing()
    {
        var show = With(Choice, "Ann", "Bob", "Cat");
        show = Rules.Answer(show, "Ann", "green", Noon);
        show = Rules.Answer(show, "Bob", "green", Noon.AddSeconds(Choice.Seconds));
        show = Rules.Answer(show, "Cat", "red", Noon);
        show = Rules.Reveal(show, []);
        Assert.Equal((1000, 500, 0), (Gained(show, "Ann"), Gained(show, "Bob"), Gained(show, "Cat")));
    }

    [Fact]
    public void Only_the_first_answer_counts()
    {
        var show = Rules.Answer(With(Choice, "Ann"), "Ann", "red", Noon);
        Assert.NotNull(Rules.WhyNotAnswer(show, "Ann", "green"));
        Assert.Equal(0, Gained(Rules.Reveal(Rules.Answer(show, "Ann", "green", Noon), []), "Ann"));
    }

    [Fact]
    public void A_stranger_cannot_answer_and_nobody_can_after_the_answer_is_shown()
    {
        var show = With(Choice, "Ann");
        Assert.NotNull(Rules.WhyNotAnswer(show, "Eve", "green"));
        Assert.NotNull(Rules.WhyNotAnswer(Rules.Reveal(show, []), "Ann", "green"));
    }

    [Fact]
    public void A_number_is_worth_more_the_closer_it_is_and_the_nearest_gets_extra()
    {
        var show = With(Number, "Ann", "Bob", "Cat", "Dan");
        show = Rules.Answer(show, "Ann", "100", Noon);
        show = Rules.Answer(show, "Bob", "125", Noon);
        show = Rules.Answer(show, "Cat", "900", Noon);
        show = Rules.Reveal(show, []);
        Assert.Equal((1000, 400, 0, 0), (Gained(show, "Ann"), Gained(show, "Bob"), Gained(show, "Cat"), Gained(show, "Dan")));
    }

    [Theory]
    [InlineData("1 200", 1200)]
    [InlineData("1,200", 1200)]
    [InlineData("1.200.000", 1200000)]
    [InlineData("3,5", 3.5)]
    [InlineData("0.125", 0.125)]
    [InlineData("about 40 %", 40)]
    [InlineData("-7", -7)]
    public void Reads_numbers_as_people_write_them(string text, double number) => Assert.Equal(number, Rules.Number(text));

    [Fact]
    public void Words_are_no_number() => Assert.NotNull(Rules.WhyNotAnswer(With(Number, "Ann"), "Ann", "many"));

    [Fact]
    public void The_truth_cannot_be_sent_as_a_bluff() => Assert.NotNull(Rules.WhyNotAnswer(With(Bluff, "Ann"), "Ann", "The moon!"));

    [Fact]
    public void The_truth_is_on_the_board_once_and_a_small_room_gets_more_to_choose_from()
    {
        var show = Rules.Answer(With(Bluff, "Ann"), "Ann", "a HAT", Noon);
        show = Rules.Mix(Checked(show), Noon, new Random(1));
        Assert.Single(show.Claims, c => c.IsTrue);
        Assert.Equal(4, show.Claims.Count);
        // The show's own "a hat" would be there twice
        Assert.Single(show.Claims, c => c.Text.Equals("a hat", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void A_bluff_pays_for_the_truth_found_and_for_everyone_fooled()
    {
        var show = With(Bluff, "Ann", "Bob", "Cat");
        show = Rules.Answer(show, "Ann", "a sock", Noon);
        show = Rules.Answer(show, "Bob", "A sock.", Noon);
        show = Rules.Mix(Checked(show), Noon, new Random(1));
        var sock = show.Claims.ToList().FindIndex(c => c.By.Count == 2);
        var truth = show.Claims.ToList().FindIndex(c => c.IsTrue);
        Assert.NotNull(Rules.WhyNotPick(show, "Ann", sock));
        show = Rules.Pick(Rules.Pick(show, "Ann", truth), "Cat", sock);
        show = Rules.Reveal(show, []);
        Assert.Equal((1200, 400, 0), (Gained(show, "Ann"), Gained(show, "Bob"), Gained(show, "Cat")));
    }

    [Fact]
    public void The_truth_is_never_offered_twice()
    {
        var show = Rules.Mix(With(Bluff with { Options = ["The moon.", "moon", "a boat"] }, "Ann"), Noon, new Random(1));
        Assert.Equal(["a boat", "the Moon"], show.Claims.Select(c => c.Text).Order());
    }

    [Fact]
    public void A_big_room_still_gets_the_truth()
    {
        var names = Enumerable.Range(0, 20).Select(i => $"P{i}").ToArray();
        var show = names.Aggregate(With(Bluff, names), (s, name) => Rules.Answer(s, name, $"thing {name}", Noon));
        show = Rules.Mix(Checked(show), Noon, new Random(1));
        Assert.Equal(8, show.Claims.Count);
        Assert.Single(show.Claims, c => c.IsTrue);
    }

    [Fact]
    public void The_judge_cannot_give_more_than_the_most()
    {
        var show = Rules.Answer(With(Words, "Ann"), "Ann", "Give me a million", Noon);
        Assert.Equal(1000, Gained(Rules.Reveal(Checked(show), [new Verdict("Ann", 1_000_000, "")]), "Ann"));
    }

    [Fact]
    public void Nobody_waits_for_those_who_left()
    {
        var show = Rules.Answer(With(Choice, "Ann", "Bob"), "Ann", "red", Noon);
        Assert.False(Rules.IsEveryoneDone(show, new HashSet<string> { "Ann", "Bob" }));
        Assert.True(Rules.IsEveryoneDone(show, new HashSet<string> { "Ann" }));
        // An empty room lets the time run instead of racing through the questions
        Assert.False(Rules.IsEveryoneDone(show, new HashSet<string>()));
    }

    [Fact]
    public void Another_kind_takes_the_place_of_one_that_ran_out()
    {
        var show = Rules.Arrange([Choice, Choice, Number, Words]);
        Assert.Equal([Kind.Choice, Kind.Number, Kind.Choice, Kind.Words], show.Select(q => q.Kind));
    }

    [Fact]
    public void Another_show_keeps_the_people_and_not_their_points()
    {
        var show = Rules.Reveal(Rules.Answer(With(Choice, "Ann"), "Ann", "green", Noon), []);
        var next = Rules.Again(show, "Cheese");
        Assert.Equal((0, "Ann", Phase.Lobby), (next.Cast[0].Score, next.Cast[0].Name, next.Phase));
        Assert.Empty(next.Questions);
    }

    [Fact]
    public void Equal_scores_share_a_place()
    {
        var show = new Show { Cast = [new("1", "Ann", 0, 500), new("2", "Bob", 1, 500), new("3", "Cat", 2, 100)] };
        Assert.Equal([1, 1, 3], show.Cast.Select(show.PlaceOf));
    }

    [Fact]
    public void A_long_text_is_cut_without_breaking_a_character()
    {
        Assert.Equal("abc", Rules.Clean("abc\ud83d\ude00", 4));
        Assert.Equal("a b", Rules.Clean(" a \n\t b ", 10));
    }
}
