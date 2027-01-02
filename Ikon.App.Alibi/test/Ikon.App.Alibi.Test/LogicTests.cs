public class LogicTests
{
    [Fact]
    public void Two_people_who_were_both_alone_in_one_place_contradict_each_other()
    {
        Assert.Equal(Cases.Ada, Logic.Liar(Cases.Plot, Cases.Nobody, Card.Of(Cases.Cleo, Cases.Deed), Card.Of(Cases.Ada, Cases.Deed)));
    }

    [Fact]
    public void Two_people_in_different_places_can_both_be_right()
    {
        Assert.False(Logic.IsContradiction(Cases.Plot, Cases.Nobody, Card.Of(Cases.Bruno, Cases.Deed), Card.Of(Cases.Cleo, Cases.Deed)));
    }

    [Fact]
    public void The_same_place_at_another_time_is_no_contradiction()
    {
        Assert.False(Logic.IsContradiction(Cases.Plot, Cases.Nobody, Card.Of(Cases.Cleo, 2), Card.Of(Cases.Ada, Cases.Deed)));
    }

    [Fact]
    public void People_who_name_each_other_agree()
    {
        // Ada and Bruno were in the greenhouse together at the first time
        Assert.False(Logic.IsContradiction(Cases.Plot, Cases.Nobody, Card.Of(Cases.Ada, 0), Card.Of(Cases.Bruno, 0)));
    }

    [Fact]
    public void A_thing_catches_a_story_that_leaves_somebody_out()
    {
        // The card has Cleo in the library, where Ada says that she was alone
        Assert.Equal(Cases.Ada, Logic.Liar(Cases.Plot, Cases.Nobody, Card.OfThing(1), Card.Of(Cases.Ada, Cases.Deed)));
    }

    [Fact]
    public void A_place_that_was_empty_catches_whoever_claims_it()
    {
        var plot = Cases.Plot with { Lies = [.. Cases.Plot.Lies, new Lie(Cases.Cleo, 0, Cases.Pond)] };
        Assert.Equal(Cases.Cleo, Logic.Liar(plot, Cases.Nobody, Card.OfThing(0), Card.Of(Cases.Cleo, 0)));
    }

    [Fact]
    public void The_culprit_is_safe_until_somebody_else_has_owned_up()
    {
        var (lie, story) = (Card.Of(Cases.Bruno, Cases.Deed), Card.Of(Cases.Ada, Cases.Deed));
        Assert.Null(Logic.Liar(Cases.Plot, Cases.Nobody, lie, story));
        Assert.Equal(Cases.Bruno, Logic.Liar(Cases.Plot, new HashSet<int> { Cases.Ada }, lie, story));
    }

    [Fact]
    public void The_case_leads_to_one_culprit()
    {
        Assert.Equal(2, Logic.Solve(Cases.Plot)[Cases.Bruno]);
        Assert.Equal([Cases.Bruno], Suspicion.WhoCould(Cases.Plot, new HashSet<int> { Cases.Ada, Cases.Bruno }));
        Assert.True(Suspicion.WhoCould(Cases.Plot, Cases.Nobody).Count > 1);
    }

    [Fact]
    public void A_case_whose_culprit_can_be_caught_at_once_is_refused()
    {
        Assert.Equal(Unfair.CulpritCaughtAtOnce, Logic.WhyNotFair(Cases.Plot with { Proofs = [new Proof(Cases.Deed, Cases.Pantry, Cases.Bruno)] }));
    }

    [Fact]
    public void A_case_with_a_lie_that_nothing_catches_is_refused()
    {
        // Nobody was in the greenhouse at the time of the deed to say that Ada wasn't there
        Assert.Equal(Unfair.LieNeverCaught, Logic.WhyNotFair(Cases.Plot with { Lies = [new Lie(Cases.Bruno, Cases.Deed, Cases.Pond), new Lie(Cases.Ada, Cases.Deed, Cases.Greenhouse)] }));
    }

    [Fact]
    public void A_thing_that_proves_something_false_is_refused()
    {
        Assert.Equal(Unfair.FalseProof, Logic.WhyNotFair(Cases.Plot with { Proofs = [new Proof(0, Cases.Greenhouse, null)] }));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Every_new_plot_can_be_solved_in_one_way_and_by_following_the_hints(int people)
    {
        for (var seed = 0; seed < 2; seed++)
        {
            var plot = Plotter.Make(people, new Random(seed));
            Assert.Null(Logic.WhyNotFair(plot));

            var play = new Play(Cases.Case with { Plot = plot, Suspects = [.. Enumerable.Repeat(Cases.Case.Suspects[0], people)] });
            var hint = Rules.HintFor(play);

            for (var step = 0; hint.Kind != HintKind.Name; step++)
            {
                Assert.True(step < 40, "The hints go round in circles");
                play = hint.Kind switch
                {
                    HintKind.Ask => Rules.TurnUp(play, [Card.Of(hint.Suspect, hint.Index)]),
                    HintKind.Look => Rules.TurnUp(play, [Card.OfThing(hint.Index)]),
                    _ => Rules.Lay(play, Logic.FindLie(plot, play.CaughtSet, play.Board)!.Value.A, Logic.FindLie(plot, play.CaughtSet, play.Board)!.Value.B).Play,
                };
                hint = Rules.HintFor(play);
            }

            Assert.Contains(plot.Culprit, play.Caught);
        }
    }
}
