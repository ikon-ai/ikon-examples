public class TeachingTests
{
    private static readonly Scene Plank = Scene.Read("balance left=6 left_at=2 right=3 right_at=2 later=distances");

    [Fact]
    public void Marks_leave_the_words_and_keep_their_place()
    {
        var script = Script.Read("Put [beam] a plank here. Now [left=4] it is {left_turn} [nonsense] kilos.", Plank, Plank.Start, []);
        Assert.Equal("Put a plank here. Now it is 8 kilos.", script.Text);
        Assert.Contains(new Mark(1, Act.Draw, "beam"), script.Marks);
        Assert.Contains(new Mark(5, Act.Turn, "left", 4), script.Marks);
        Assert.Equal(4, script.End["left"]);
        Assert.DoesNotContain("distances", script.Shown);
    }

    [Fact]
    public void A_part_that_is_there_is_pointed_at_and_one_that_is_not_mentioned_is_drawn_first()
    {
        var script = Script.Read("Look at [beam] this and [beam] this", Plank, Plank.Start, ["stone"]);
        Assert.Equal([Act.Draw, Act.Point], script.Marks.Where(m => m.Target == "beam").Select(m => m.Act));
        Assert.Equal(["left", "right"], script.Marks.TakeWhile(m => m.Target != "beam").Select(m => m.Target));
    }

    [Fact]
    public void Words_get_the_time_at_which_they_are_heard()
    {
        Heard[] heard = [new("Here's", 100, 300), new("4", 400, 500), new("kilos", 600, 900), new("of", 950, 1000), new("salt.", 1000, 1500)];
        Assert.Equal([100, 400, 600, 950, 1000], Timing.Align(["Here's", "four", "kilos", "of", "salt."], heard, 1600).Select((t, i) => i == 1 ? 400 : t));
        var four = Timing.Align(["Here's", "four", "kilos", "of", "salt."], heard, 1600)[1];
        Assert.InRange(four, 101, 599);
    }

    [Fact]
    public void Without_a_recogniser_the_words_share_the_time()
    {
        var times = Timing.Align(["one", "two", "six", "ten"], [], 4000);
        Assert.Equal([0, 1000, 2000, 3000], times);
    }

    [Fact]
    public void Times_never_go_back()
    {
        Heard[] heard = [new("a", 500, 600), new("b", 300, 400), new("c", 900, 950)];
        var times = Timing.Align(["a", "b", "c", "d"], heard, 1000);
        Assert.Equal(times.Order(), times);
    }

    [Fact]
    public void Japanese_is_timed_letter_by_letter() => Assert.Equal(["空", "は", "青", "い", "。"], Script.WordsOf("空は青い。"));

    [Fact]
    public void Strokes_follow_each_other_and_begin_just_before_their_word()
    {
        var script = Script.Read("Take [stone] a stone and then [beam] a long plank and [left=9] load it", Plank, Plank.Start, ["left", "right"]);
        var times = script.Words.Select((_, i) => 400 + (i * 400)).ToArray();
        var cues = Timing.Cues(script, times, 6000);
        Assert.Equal(["stone", "beam", "left"], cues.Select(c => c.Target));
        Assert.Equal(400 + 400 - 180, cues[0].At);
        Assert.All(cues.Zip(cues.Skip(1)), pair => Assert.True(pair.First.At + pair.First.Length <= pair.Second.At));
    }

    [Fact]
    public void Going_on_starts_from_the_sentence_that_was_cut()
    {
        string[] words = ["One.", "Two", "three.", "Four", "five."];
        int[] times = [0, 1000, 1500, 2000, 2500];
        Assert.Equal(820, Timing.SentenceStart(words, times, 1700));
        Assert.Equal(1820, Timing.SentenceStart(words, times, 2600));
        Assert.Equal(0, Timing.SentenceStart(words, times, 500));
    }

    [Fact]
    public void A_goal_that_the_goal_before_it_has_reached_already_is_dropped()
    {
        var plank = Scene.Read("balance left=20 left_at=2 right=3 right_at=2");
        var first = Steps.Accept(new StepDraft { Board = "balance left=20 left_at=2 right=3 right_at=2", Say = "Look", Ask = "Tip it over", Goal = "tilt > 0" }, null, out _);
        var after = Steps.After(first, plank, Script.Read(first.Say, plank, plank.Start, []));

        // Not reached before the first goal, and reached by the answer to it
        Assert.True(Steps.Accept(new StepDraft { Say = "Now", Ask = "Nearly balance it", Goal = "tilt > -10" }, plank, out _).HasGoal);
        Assert.False(Steps.Accept(new StepDraft { Say = "Now", Ask = "Nearly balance it", Goal = "tilt > -10" }, after, out _).HasGoal);
    }

    [Fact]
    public void A_goal_that_cannot_be_reached_is_dropped_and_the_step_stays()
    {
        var step = Steps.Accept(new StepDraft { Board = "balance left=6 right=3", Say = "Look", Ask = "Do it", Goal = "tilt > 9000" }, null, out var problem);
        Assert.False(step.HasGoal);
        Assert.NotNull(problem);
    }

    [Fact]
    public void A_goal_starts_from_where_the_words_left_the_drawing()
    {
        // The teacher has balanced it already, so there is nothing left for the learner to do
        var step = Steps.Accept(new StepDraft { Board = "balance left=6 left_at=2 right=3 right_at=2", Say = "Now [right_at=4] look", Ask = "Balance it", Goal = "tilt == 0" }, null, out _);
        Assert.False(step.HasGoal);
    }

    [Fact]
    public void Steps_are_read_while_the_rest_is_being_written()
    {
        const string json = """{"Title":"A \"b\"","Steps":[{"Board":"x {y}","Say":"One ] }"},{"Board":"","Say":"Two"},{"Boa""";
        Assert.Equal("A \"b\"", Draft.Field(json, "Title"));
        Assert.Equal(["One ] }", "Two"], Draft.Whole<StepDraft>(json, "Steps").Select(s => s.Say));
        Assert.Null(Draft.Field("{\"Title\":\"A b", "Title"));
    }

    [Theory]
    [InlineData("moon")]
    [InlineData("sky")]
    [InlineData("seesaw")]
    public void A_ready_lesson_can_be_taught_to_its_end(string id)
    {
        var lesson = JsonSerializer.Deserialize<Lesson>(typeof(TeachingTests).Assembly.GetManifestResourceStream(id)!)!;
        Scene? scene = null;
        IReadOnlySet<string> shown = new HashSet<string>();

        foreach (var step in lesson.Steps)
        {
            if (step.Board.Length > 0)
            {
                (scene, shown) = (Scene.Read(step.Board), new HashSet<string>());
            }

            var script = Script.Read(step.Say, scene!, scene!.Start, shown);
            Assert.Equal(Regex.Count(step.Say, @"\[\w+(=[\d.]+)?\]"), script.Marks.Count(m => step.Say.Contains($"[{m.Target}")));
            Assert.DoesNotContain("  ", script.Text, StringComparison.Ordinal);
            (scene, shown) = (scene.From(script.End), script.Shown);

            if (step.HasGoal)
            {
                scene = scene.From(Goal.Of(step.Goal, scene).Solution);
            }
        }

        Assert.Empty(scene!.Parts.Except(shown));
        Assert.True(lesson.ToRemember > 0);
    }

    [Fact]
    public void A_slip_in_an_unfinished_answer_keeps_the_steps_before_it()
    {
        const string json = """{"Steps":[{"Say":"One"},{"Say":"Two" "Ask":"x"},{"Say":"Three"}]""";
        Assert.Equal(["One"], Draft.Whole<StepDraft>(json, "Steps").Select(s => s.Say));
    }
}
