namespace Ikon.App.Chalk.Test;

/// <summary>What is still taught when the check of the facts finds something, or can't be done.</summary>
public sealed class FactsTests
{
    private static readonly Step Moon = new("orbit", "Here is [moon] the Moon. It makes [ring=3] its own light. We see {lit} percent of it.", "Make it full.", "lit == 100", "Move it round.", "The Sun lit it all. That took a month.");

    [Fact]
    public void Every_sentence_of_a_step_is_checked() =>
        Assert.Equal(["Here is [moon] the Moon.", "It makes [ring=3] its own light.", "We see {lit} percent of it.", "Make it full.", "Move it round.", "The Sun lit it all.", "That took a month."], Facts.Sentences(Moon));

    [Fact]
    public void A_step_without_mistakes_stays_as_it_was() => Assert.Same(Moon, Facts.Mend(Moon, []));

    [Fact]
    public void Only_the_false_sentence_is_put_right()
    {
        var step = Facts.Mend(Moon, [new Slip(2, "It throws back [ring=3] the Sun's light."), new Slip(6, "The Sun shone on all of it.")])!;

        Assert.Equal("Here is [moon] the Moon. It throws back [ring=3] the Sun's light. We see {lit} percent of it.", step.Say);
        Assert.Equal("The Sun shone on all of it. That took a month.", step.Praise);
        Assert.Equal((Moon.Ask, Moon.Hint, Moon.Goal), (step.Ask, step.Hint, step.Goal));
    }

    [Theory]
    [InlineData("It throws back the Sun's light.", "[ring=3]It throws back the Sun's light.")]
    [InlineData("It throws [sun] back {made_up} light.", "[ring=3]It throws  back  light.")]
    [InlineData("", "[ring=3]")]
    [InlineData("  ", "[ring=3]")]
    public void A_correction_without_the_right_marks_never_brings_the_false_sentence_back(string right, string expected)
    {
        var step = Facts.Mend(Moon, [new Slip(2, right)])!;

        Assert.Equal($"Here is [moon] the Moon. {expected} We see {{lit}} percent of it.", step.Say);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    public void When_nobody_can_say_which_sentence_is_false_none_is_taught(int number) => Assert.Equal(Facts.Unchecked(Moon), Facts.Mend(Moon, [new Slip(number, "Something true.")]));

    [Fact]
    public void What_nobody_could_check_is_not_said_but_the_drawing_and_its_goal_stay()
    {
        var step = Facts.Unchecked(Moon)!;

        Assert.Equal(("[moon][ring=3]", "Make it full.", "lit == 100", "", ""), (step.Say, step.Ask, step.Goal, step.Hint, step.Praise));
        Assert.Null(Facts.Unchecked(new Step("orbit", "Here is [moon] the Moon.")));
    }

    [Fact]
    public void A_goal_goes_with_the_words_that_ask_for_it()
    {
        var step = Facts.Mend(Moon, [new Slip(4, "")])!;

        Assert.False(step.HasGoal);
        Assert.Equal(("", "", ""), (step.Ask, step.Hint, step.Praise));
        Assert.Equal(Moon.Say, step.Say);
    }

    [Fact]
    public void A_step_whose_every_word_is_false_is_left_out() => Assert.Null(Facts.Mend(new Step("orbit", "The Moon [moon] is cheese. It is green."), [new Slip(1, ""), new Slip(2, "")]));

    [Fact]
    public void Numbers_and_scripts_without_spaces_are_cut_at_the_right_places()
    {
        Assert.Equal(["It is 3.5 metres.", "Really?", "Yes!"], Facts.Sentences(new Step("", "It is 3.5 metres. Really? Yes!")));
        Assert.Equal(["空は青い。", "夕日は赤い。"], Facts.Sentences(new Step("", "空は青い。夕日は赤い。")));
    }

    [Fact]
    public void The_drawing_ends_where_it_would_have_without_the_mistake()
    {
        var plank = Scene.Read("balance left=6 left_at=2 right=3 right_at=2");
        var step = new Step("", "Put [beam] a plank here. Now [left=4] it is lighter than air. Fine.");
        var mended = Script.Read(Facts.Mend(step, [new Slip(2, "")])!.Say, plank, plank.Start, []);

        Assert.Equal(Script.Read(step.Say, plank, plank.Start, []).End, mended.End);
        Assert.Equal("Put a plank here. Fine.", mended.Text);
    }

    [Theory]
    [InlineData("violence", 0.99, true)]
    [InlineData("sexual", 0.5, true)]
    [InlineData("sexual/minors", 0.4, false)]
    [InlineData("hate", 0.6, false)]
    [InlineData("something new", 0.6, false)]
    public void School_subjects_are_fit_and_the_rest_is_not(string category, double score, bool isFit) => Assert.Equal(isFit, Facts.IsFit([("harassment", 0.01), (category, score)]));
}
