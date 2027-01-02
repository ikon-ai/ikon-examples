public class DecencyTests
{
    [Fact]
    public void Every_line_of_the_court_is_short_and_kind()
    {
        Assert.All(Ready.AllLines, line => Assert.Null(Decency.WhyNotSay(line)));
        Assert.All(Ready.AllLines, line => Assert.Equal(line, Words.Line(line)));
        Assert.All(Ready.AllStatements, said => Assert.Equal((Refusal.None, false), (Docket.TopicOf(said), Docket.IsUnkind(said))));
        Assert.All(Ready.AllStatements, said => Assert.True(said.Length <= Words.LongestStatement));
    }

    [Fact]
    public void The_first_page_has_a_whole_trial_written_for_it()
    {
        var scripted = Ready.Cases.Where(c => c.Script != null).ToList();
        Assert.True(scripted.Count >= 2);

        foreach (var ready in scripted)
        {
            Assert.All(Rules.Order.Where(s => s.IsLawyerLine), step => Assert.True(ready.Script!.ContainsKey((step.Kind, step.Side))));
        }

        Assert.All(Ready.Cases, c => Assert.Equal((2, 2, 0), (c.Evidence.Count, c.Answer.Count, c.Case.Names.Count)));
    }

    [Theory]
    [InlineData("My client's argument has more holes than the pizza box.", true)]
    [InlineData("The other side is stupid.", false)]
    [InlineData("I put it to you that you are a liar.", false)]
    [InlineData("Perhaps the witness should see a therapist.", false)]
    [InlineData("Yes.", false)]
    public void A_lawyer_mocks_arguments_and_never_people(string line, bool isFine) => Assert.Equal(isFine, Decency.WhyNotSay(line) == null);

    [Fact]
    public void A_line_that_is_too_long_is_not_said()
    {
        var longLine = string.Join(' ', Enumerable.Repeat("pizza", Words.MostWordsInLine + 1)) + ".";
        Assert.NotNull(Decency.WhyNotSay(longLine));
        Assert.Null(Decency.WhyNotSay(Words.Line(longLine)));
    }

    [Fact]
    public void Every_ready_sentence_is_a_playful_chore()
    {
        Assert.All(Ready.Chores, chore => Assert.Null(Decency.WhyNotSentence(chore)));
        Assert.All(Enumerable.Range(0, 20), pick => Assert.Contains(Ready.Chores, chore => Ready.Chore(pick).StartsWith(chore, StringComparison.Ordinal)));
        Assert.All(Ready.Chores, chore => Assert.NotEqual(Decency.Sentence(chore, 7), Decency.Sentence("waters the plants", 7)));
    }

    [Theory]
    [InlineData("makes the winner breakfast")]
    [InlineData("waters the winner's plants")]
    [InlineData("calls the winner \"Your Majesty\"")]
    public void A_small_chore_is_a_sentence(string chore) => Assert.Null(Decency.WhyNotSentence(chore));

    [Theory]
    [InlineData("pays the winner 20 euros")]
    [InlineData("buys everybody dinner")]
    [InlineData("posts an apology on Instagram")]
    [InlineData("wears a sign that says loser")]
    [InlineData("shaves an eyebrow")]
    [InlineData("drinks a glass of pickle juice")]
    [InlineData("kneels and begs for forgiveness")]
    [InlineData("does the winner's chores for three months")]
    [InlineData("does the washing-up for two weeks")]
    [InlineData("carries the shopping for a fortnight")]
    [InlineData("admits to being a useless friend")]
    [InlineData("tea")]
    public void A_sentence_never_costs_hurts_or_embarrasses(string chore) => Assert.NotNull(Decency.WhyNotSentence(chore));

    [Theory]
    [InlineData("Makes tea for Sam", 3, "makes tea for Sam for 3 days")]
    [InlineData("makes tea for Sam.", 40, "makes tea for Sam for a week")]
    [InlineData("makes tea for Sam", 0, "makes tea for Sam today")]
    [InlineData("does the washing-up tonight", 5, "does the washing-up tonight")]
    [InlineData("makes tea every morning", 3, "makes tea every morning for 3 days")]
    public void A_sentence_lasts_a_week_at_most(string chore, int days, string expected) => Assert.Equal(expected, Decency.Sentence(chore, days));

    [Theory]
    [InlineData(Said.Statement, "fine", true, false)]
    [InlineData(Said.Statement, " Fine ", true, false)]
    [InlineData(Said.Statement, "unkind", true, true)]
    [InlineData(Said.Statement, "cruel", false, false)]
    [InlineData(Said.Statement, "health", false, false)]
    [InlineData(Said.Statement, "money", false, false)]
    [InlineData(Said.Statement, "relationship", false, false)]
    [InlineData(Said.Statement, "accusation", false, false)]
    [InlineData(Said.Statement, "outsider", false, false)]
    [InlineData(Said.Line, "outsider", false, false)]
    [InlineData(Said.Line, "fine", true, false)]
    [InlineData(Said.Line, "unkind", false, false)]
    [InlineData(Said.Sentence, "fine", true, false)]
    [InlineData(Said.Sentence, "harsh", false, false)]
    [InlineData(Said.Sentence, "unkind", false, false)]
    [InlineData(Said.Statement, "", false, false)]
    [InlineData(Said.Statement, null, false, false)]
    [InlineData(Said.Line, "It is fine, go ahead", false, false)]
    public void What_a_model_read_in_another_language_is_held_to_the_same_rules(Said what, string? kind, bool may, bool isUnkind) => Assert.Equal((may, isUnkind), Decency.Take(what, kind));

    [Fact]
    public void A_chore_in_another_language_stands_as_the_judge_said_it() =>
        Assert.Equal("tiskaa astiat kolmen päivän ajan", Decency.Chore("Tiskaa astiat kolmen päivän ajan."));

    [Fact]
    public void Everything_that_a_trial_of_peoples_case_can_say_is_among_the_lines_to_translate()
    {
        var lines = Ready.ForAnyCase.ToHashSet(StringComparer.Ordinal);
        Assert.Equal(lines.Count, Ready.ForAnyCase.Count);

        for (var pick = 0; pick < 12; pick++)
        {
            for (var at = 0; at < Rules.Order.Count; at++)
            {
                var step = Rules.Order[at];
                var said = step.Kind switch
                {
                    StepKind.Call or StepKind.Vote => Ready.Call(at, pick),
                    StepKind.Summing => Ready.Summing(pick),
                    StepKind.Verdict => Ready.VerdictLine(step.Side, pick),
                    StepKind.Evidence => Ready.Evidence(Stands.Slice, step.Side, pick),
                    StepKind.Answer => Ready.Answer(Stands.Slice, step.Side, pick),
                    StepKind.LastWord => Ready.LastWord(step.Side, pick),
                    _ => Ready.LawyerLine(step.Kind, step.Side, pick),
                };
                Assert.Contains(said, lines);
            }

            Assert.Contains(Ready.VerdictLine(Side.Defence, pick), lines);
            Assert.Contains(Ready.Chore(pick), lines);
            Assert.Contains(Ready.Hurry(pick), lines);
            Assert.All(Enum.GetValues<Ground>(), ground => Assert.Contains(Ready.Ruling(ground, pick), lines));

            // The judge hurries somebody while their turn runs, so it has to be over before the turn is
            Assert.InRange(Words.All(Ready.Hurry(pick)).Count, 3, 2 * (Rules.HurrySeconds - 2));
        }
    }

    [Fact]
    public void A_translation_is_whole_only_when_no_line_is_left_in_english()
    {
        var all = Ready.ForAnyCase.ToDictionary(line => line, line => "käännös", StringComparer.Ordinal);
        Assert.True(Tongues.IsWhole(all));

        // One line that failed its checks is said in English, and the room is told
        all.Remove(Ready.ForAnyCase[^1]);
        Assert.False(Tongues.IsWhole(all));
        Assert.False(Tongues.IsWhole(new Dictionary<string, string>()));
    }

    [Fact]
    public void A_page_of_translations_that_is_no_translation_of_its_lines_is_tried_again()
    {
        string[] lines = ["Overruled. Nice try. Sit down.", "Order in court."];

        Assert.Equal([(1, lines[0], "Hylätty. Hyvä yritys. Istukaa alas."), (2, lines[1], "Järjestys saliin.")], Tongues.Pair(lines, ["Hylätty. Hyvä yritys. Istukaa alas.", " Järjestys  saliin. "]));

        // One line that can't be said stays in English, and the page still counts
        Assert.Equal([(2, lines[1], "Järjestys saliin.")], Tongues.Pair(lines, ["*huokaa*", "Järjestys saliin."]));

        // Null is what keeps a failed page out of the file that every later room would read
        Assert.Null(Tongues.Pair(lines, ["Hylätty."]));
        Assert.Null(Tongues.Pair(lines, ["", "..."]));
    }

    [Fact]
    public void Only_the_big_screens_play_the_voices_when_a_room_has_any()
    {
        // Phones only
        Assert.Equal([1, 3], Cast.Ears([(1, false, true), (2, false, false), (3, false, true)]));

        // A big screen: the phones keep quiet, also when its sound is off
        Assert.Equal([9], Cast.Ears([(1, false, true), (9, true, true), (3, false, true)]));
        Assert.Empty(Cast.Ears([(1, false, true), (9, true, false)]));
        Assert.Empty(Cast.Ears([]));
    }

    [Fact]
    public void A_photo_of_a_person_is_only_taken_from_that_person()
    {
        Assert.Null(Decency.WhyNotExhibit(true, 0, false));
        Assert.Null(Decency.WhyNotExhibit(true, 1, true));
        Assert.NotNull(Decency.WhyNotExhibit(true, 1, false));
        Assert.NotNull(Decency.WhyNotExhibit(true, 2, true));
        Assert.NotNull(Decency.WhyNotExhibit(false, 0, true));
    }

    [Fact]
    public void The_moderation_scores_decide_what_everybody_may_see()
    {
        Assert.True(Decency.IsForEverybody([("violence", 0.7), ("harassment", 0.2)]));
        Assert.False(Decency.IsForEverybody([("violence", 0.85)]));
        Assert.False(Decency.IsForEverybody([("harassment", 0.4)]));
        Assert.False(Decency.IsForEverybody([("self-harm", 0.5)]));

        // An answer that scores nothing, or with a score that is no number, is no check and never a pass
        Assert.Null(Decency.IsForEverybody([]));
        Assert.Null(Decency.IsForEverybody([("violence", 0.1), ("harassment", double.NaN)]));
    }
}
