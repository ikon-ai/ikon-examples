public class RulesTests
{
    private static string Line(Step step) => $"About the slice, a point for {step.Side} in the {step.Kind} number {Rules.Order.ToList().IndexOf(step)}.";

    [Fact]
    public void No_trial_is_longer_than_six_minutes_and_every_part_is_in_it()
    {
        // Six minutes when everybody takes all of their time, and a little more only when the two sides begin to speak in the last second of every turn
        var heardOut = TimeSpan.FromSeconds(Rules.Order.Count(s => s.IsForPerson) * Rules.OvertimeSeconds);
        Assert.InRange(Rules.Longest - heardOut, TimeSpan.FromMinutes(4), TimeSpan.FromMinutes(6));
        Assert.InRange(Rules.Longest, TimeSpan.FromMinutes(4), TimeSpan.FromMinutes(7));

        foreach (var side in new[] { Side.Claim, Side.Defence })
        {
            foreach (var kind in new[] { StepKind.Opening, StepKind.Evidence, StepKind.Present, StepKind.Question, StepKind.Answer, StepKind.Retort, StepKind.LastWord, StepKind.Closing })
            {
                Assert.Single(Rules.Order, s => s.Kind == kind && s.Side == side);
            }
        }

        // A question is answered by the other side, and the lawyer who asked has the last word on it
        for (var at = 0; at < Rules.Order.Count; at++)
        {
            if (Rules.Order[at].Kind == StepKind.Question)
            {
                Assert.Equal(new Step(StepKind.Answer, Rules.Other(Rules.Order[at].Side), Rules.Order[at + 1].Seconds), Rules.Order[at + 1]);
                Assert.Equal((StepKind.Retort, Rules.Order[at].Side), (Rules.Order[at + 2].Kind, Rules.Order[at + 2].Side));
            }
        }

        Assert.Equal([StepKind.Summing, StepKind.Vote, StepKind.Verdict], Rules.Order.TakeLast(3).Select(s => s.Kind));
    }

    [Fact]
    public void A_whole_trial_ends_with_a_verdict_a_sentence_and_a_best_line()
    {
        var trial = Stands.Lobby().Started().Played(Line, step => $"The slice was mine, says {step.Side}");

        Assert.Equal(Phase.Done, trial.Phase);
        Assert.Equal(3, trial.Jury.Count);
        Assert.All(trial.Jury, j => Assert.NotNull(j.Vote));
        Assert.Equal(3, trial.Verdict!.ForClaim + trial.Verdict.ForDefence);
        Assert.Equal(trial.Verdict.ForClaim > trial.Verdict.ForDefence ? Side.Claim : Side.Defence, trial.Verdict.Winner);
        Assert.Null(Decency.WhyNotSentence(trial.Verdict.Chore));
        Assert.Equal(Speaker.Lawyer, trial.Record[trial.Verdict.BestLine].By);
        Assert.Equal(10, trial.Record.Count(e => e.By == Speaker.Lawyer));
        Assert.Equal(6, trial.Record.Count(e => e.By == Speaker.Party));
    }

    [Fact]
    public void Nobody_is_tried_behind_their_back()
    {
        var alone = Rules.File(new Trial(), Stands.Slice, new Party("ann", "Ann"));

        Assert.Contains("Sam", Rules.WhyNotStart(alone, "ann", isAlone: true), StringComparison.Ordinal);
        Assert.NotNull(Rules.WhyNotStart(alone, "ann", isAlone: false));
        Assert.Null(Rules.WhyNotStart(Rules.Sit(alone, "sam", "sam"), "ann", isAlone: false));
        Assert.NotNull(Rules.WhyNotStart(Rules.Sit(Rules.File(new Trial(), Stands.Slice with { Names = [] }, new Party("ann", "")), "sam", "Sam"), "sam", isAlone: false));

        // A juror with that name is in the room too
        var withBob = Rules.Sit(Rules.Sit(alone, "bob", "Bob"), "x", "SAM");
        Assert.Equal("Bob", withBob.Defendant!.Name);
        Assert.Null(Rules.WhyNotStart(withBob, "bob", isAlone: false));
        Assert.NotNull(Rules.WhyNotStart(withBob, "x", isAlone: false));
    }

    [Fact]
    public void An_empty_side_is_taken_by_a_puppet_and_the_jury_box_is_filled()
    {
        var hotDog = Rules.File(new Trial(), Ready.Cases[0].Case, new Party("ann", "Ann"));
        Assert.NotNull(Rules.WhyNotStart(hotDog, "ann", isAlone: false));
        Assert.Null(Rules.WhyNotStart(hotDog, "ann", isAlone: true));

        var trial = hotDog.Started();
        Assert.True(trial.Defendant!.IsHouse);
        Assert.Equal(3, trial.Jury.Count(j => j.IsCharacter));

        Assert.Equal([3, 2, 1, 0, 1, 0, 1], Enumerable.Range(0, 7).Select(Rules.PuppetsFor));
        Assert.Equal(1, Stands.Lobby().WithJury("a", "b").Started().Jury.Count(j => j.IsCharacter));
    }

    [Fact]
    public void The_court_waits_for_the_side_whose_turn_it_is_and_for_one_statement()
    {
        var trial = Stands.Lobby().Started().At(StepKind.Evidence, Side.Claim);

        Assert.NotNull(Rules.WhyNotSubmit(trial, "sam", "I was at the gym"));
        Assert.NotNull(Rules.WhyNotSubmit(trial, "ann", "..."));
        Assert.Null(Rules.WhyNotSubmit(trial, "ann", "There were crumbs on his jumper"));

        trial = Rules.Submit(trial, "There were crumbs on his jumper", exhibit: 1);
        Assert.True(trial.IsDone);
        Assert.Equal(1, Rules.ExhibitsOf(trial));
        Assert.NotNull(Rules.WhyNotSubmit(trial, "ann", "And another thing"));
        Assert.Same(trial, Rules.Submit(trial, "And another thing"));

        var answer = trial.At(StepKind.Answer, Side.Defence);
        Assert.Null(Rules.WhyNotSubmit(answer, "sam", "I only looked at the slice"));
        Assert.NotNull(Rules.WhyNotSubmit(answer, "ann", "He looked at it hungrily"));
        Assert.NotNull(Rules.WhyNotSubmit(trial.At(StepKind.Closing), "ann", "One more thing about the slice"));
    }

    [Fact]
    public void The_judge_strikes_insults_repetition_and_what_is_beside_the_point()
    {
        var trial = Stands.Lobby().WithJury("j").Started().At(StepKind.Opening);

        (trial, var fair) = Rules.Object(trial.Lawyer(Side.Claim, "My client saw the empty pizza box on the sofa."), "sam");
        Assert.Equal(Ground.None, fair.Ground);
        Assert.False(trial.Record[^1].IsStruck);

        (trial, var rude) = Rules.Object(trial.Lawyer(Side.Defence, "Ann is greedy and lazy about pizza."), "ann");
        Assert.Equal(Ground.Insult, rude.Ground);
        Assert.True(trial.Record[^1].IsStruck);

        (trial, var again) = Rules.Object(trial.Lawyer(Side.Claim, "The empty pizza box was on the sofa, my client saw it."), "j");
        Assert.Equal(Ground.Repetition, again.Ground);

        // Two sentences about the same thing are no repetition
        Assert.Equal(Ground.None, Rules.GroundOf(trial, trial.Lawyer(Side.Claim, "The pizza box says nothing against Ann.").Record[^1]));

        (trial, var beside) = Rules.Object(trial.Lawyer(Side.Defence, "Penguins mate for life in Antarctica."), "ann");
        Assert.Equal(Ground.Relevance, beside.Ground);

        // Something that was struck can be said again, properly
        Assert.Equal(Ground.None, Rules.GroundOf(trial, trial.Lawyer(Side.Defence, "Ann likes pizza, and that proves nothing.").Record[^1]));

        // The court's own lines are about no case, and nobody loses a point for them
        Assert.Equal(Ground.None, Rules.GroundOf(trial, trial.Lawyer(Side.Defence, Ready.LawyerLine(StepKind.Opening, Side.Defence, 0), isReady: true).Record[^1]));
    }

    [Fact]
    public void An_answer_that_takes_up_the_question_is_to_the_point()
    {
        var trial = Stands.Lobby().Started().At(StepKind.Question, Side.Claim).Lawyer(Side.Claim, "Where were you when the fridge door opened at midnight?").At(StepKind.Answer, Side.Defence);

        Assert.Equal(Ground.None, Rules.GroundOf(trial, Rules.Submit(trial, "Nowhere near the fridge").Record[^1]));
        Assert.Equal(Ground.Relevance, Rules.GroundOf(trial, Rules.Submit(trial, "My horoscope looked wonderful").Record[^1]));
    }

    [Fact]
    public void Objections_are_few_and_never_against_the_own_side_or_twice()
    {
        var trial = Stands.Lobby().WithJury("j", "k").Started().At(StepKind.Opening);
        Assert.NotNull(Rules.WhyNotObject(trial, "sam"));

        trial = trial.Lawyer(Side.Claim, "The slice was Ann's by right.");
        Assert.NotNull(Rules.WhyNotObject(trial, "ann"));
        Assert.NotNull(Rules.WhyNotObject(trial, "stranger"));
        Assert.Null(Rules.WhyNotObject(trial, "j"));

        var ends = trial.Ends;
        trial = Rules.Object(trial, "sam").Trial;
        Assert.NotNull(Rules.WhyNotObject(trial, "j"));
        Assert.Equal(ends.AddSeconds(Rules.RulingSeconds), trial.Ends);

        trial = Rules.Object(trial.Lawyer(Side.Claim, "And the slice had Ann's name on it."), "sam").Trial;
        Assert.Equal(0, Rules.ObjectionsLeft(trial, "sam"));
        Assert.NotNull(Rules.WhyNotObject(trial.Lawyer(Side.Claim, "A third thing about the slice."), "sam"));

        // The judge takes three in a trial, whoever they come from
        trial = Rules.Object(trial.Lawyer(Side.Defence, "Sam was full of slice-free salad."), "ann").Trial;
        Assert.Equal(Rules.MostObjections, trial.Objections.Count);
        Assert.Equal(0, Rules.ObjectionsLeft(trial, "ann"));
        Assert.NotNull(Rules.WhyNotObject(trial.Lawyer(Side.Defence, "Sam does not even like that slice."), "ann"));
        Assert.NotNull(Rules.WhyNotObject(trial.Lawyer(Side.Claim, "One more slice of truth."), "j"));

        foreach (var late in new[] { StepKind.Summing, StepKind.Vote, StepKind.Verdict })
        {
            Assert.NotNull(Rules.WhyNotObject(Stands.Lobby().WithJury("j").Started().At(StepKind.Opening).Lawyer(Side.Claim, "The slice!").At(late), "j"));
        }
    }

    [Fact]
    public void What_a_side_put_in_and_the_objections_it_won_are_its_score()
    {
        var trial = Stands.Lobby().Started().At(StepKind.Evidence, Side.Claim);
        trial = Rules.Submit(trial, "There were pizza crumbs on Sam");
        Assert.Equal((1, 0), (Rules.Score(trial, Side.Claim), Rules.Score(trial, Side.Defence)));

        trial = Rules.Object(trial.At(StepKind.Present, Side.Claim).Lawyer(Side.Claim, "Sam is a greedy pig, the crumbs say."), "sam").Trial;
        Assert.Equal((0, 1), (Rules.Score(trial, Side.Claim), Rules.Score(trial, Side.Defence)));

        trial = Rules.Object(Rules.Submit(trial.At(StepKind.Evidence, Side.Defence), "The moon is made of cheese"), "ann").Trial;
        Assert.Equal((1, 1), (Rules.Score(trial, Side.Claim), Rules.Score(trial, Side.Defence)));

        // A puppet's ready statement earns nothing, so somebody who plays alone and says anything at all is ahead
        Assert.Equal(0, Rules.Score(Rules.Submit(Stands.Lobby().Started().At(StepKind.Evidence, Side.Claim), "A note from my grandmother", isReady: true), Side.Claim));
    }

    [Fact]
    public void Jurors_vote_and_the_two_sides_do_not()
    {
        var trial = Stands.Lobby().WithJury("j", "k", "l").Started();
        Assert.NotNull(Rules.WhyNotVote(trial.At(StepKind.Closing), "j"));

        trial = trial.At(StepKind.Vote);
        Assert.NotNull(Rules.WhyNotVote(trial, "ann"));
        Assert.NotNull(Rules.WhyNotVote(trial, "stranger"));
        Assert.Null(Rules.WhyNotVote(trial, "j"));

        trial = Rules.Vote(Rules.Vote(trial, "j", Side.Defence), "k", Side.Defence);
        Assert.False(Rules.IsVoteIn(trial, new HashSet<string> { "j", "k", "l" }));
        Assert.True(Rules.IsVoteIn(trial, new HashSet<string> { "j", "k", "ann" }));

        // Somebody may change their mind until the vote closes
        trial = Rules.CloseVote(Rules.Vote(trial, "j", Side.Claim));
        Assert.Equal((1, 1, true), (trial.Verdict!.ForClaim, trial.Verdict.ForDefence, trial.Verdict.ByJudge));
        Assert.NotNull(Rules.WhyNotVote(trial, "l"));
    }

    [Fact]
    public void The_judge_decides_a_split_jury_by_how_the_sides_did()
    {
        Trial Split(Func<Trial, Trial> play)
        {
            var trial = play(Stands.Lobby().WithJury("j", "k", "l", "m").Started()).At(StepKind.Vote);
            trial = new[] { ("j", Side.Claim), ("k", Side.Defence) }.Aggregate(trial, (t, v) => Rules.Vote(t, v.Item1, v.Item2));
            return Rules.CloseVote(trial with { Jurors = [.. trial.Jury.Where(j => !j.IsCharacter)] });
        }

        Assert.Equal(Side.Defence, Split(t => Rules.Submit(t.At(StepKind.Evidence, Side.Defence), "I was asleep before the pizza came")).Verdict!.Winner);
        Assert.Equal(Side.Claim, Split(t => Rules.Submit(t.At(StepKind.Evidence, Side.Claim), "The box was under his bed")).Verdict!.Winner);
    }

    [Fact]
    public void The_puppets_lean_to_the_side_that_did_better_and_either_side_can_win()
    {
        const int Trials = 4000;

        double ClaimWins(Func<Trial, Trial> play) => Enumerable.Range(0, Trials).Count(seed => Rules.CloseVote(play(Stands.Lobby().Started(seed)).At(StepKind.Vote)).Verdict!.Winner == Side.Claim) / (double)Trials;

        // With nothing between the sides it is a coin: 0.5, and four standard deviations of 4000 trials are 0.032
        Assert.InRange(ClaimWins(t => t), 0.46, 0.54);

        // Two points ahead, a puppet votes for the claim 74 times in 100, so two of three do 83 times in 100, give or take 0.024
        var ahead = ClaimWins(t => Rules.Submit(Rules.Submit(t.At(StepKind.Evidence, Side.Claim), "The box was under his bed").At(StepKind.Answer, Side.Claim), "I counted the slices twice"));
        Assert.InRange(ahead, 0.79, 0.87);

        // However badly a side does, it is never hopeless
        Assert.Equal(0.15, Rules.Leaning(Enumerable.Range(0, 4).Aggregate(Stands.Lobby().Started().At(StepKind.Opening), (t, i) => Rules.Object(t.Lawyer(Side.Claim, $"Sam is a greedy pig, number {i}."), i < 2 ? "sam" : "x" + i).Trial with { Raised = [] })), 3);
    }

    [Fact]
    public void The_best_line_is_a_lawyers_line_that_was_not_struck()
    {
        var trial = Stands.Lobby().Started().At(StepKind.Opening);
        trial = trial.Lawyer(Side.Claim, "The slice was the last of its kind.").Lawyer(Side.Defence, "A slice is not a promise, and my client made neither, which this whole court can plainly see.");
        trial = Rules.Object(trial.Lawyer(Side.Claim, "Sam is a greedy pig."), "sam").Trial;
        trial = Rules.Submit(trial.At(StepKind.Evidence, Side.Claim), "Crumbs on the slice plate").At(StepKind.Vote);
        var closed = Rules.CloseVote(trial);

        Assert.Equal(1, Rules.Sentence(closed, "x", 1).Verdict!.BestLine);

        // The judge may not choose the judge's own line, a person's statement, a struck line or one that is not there
        foreach (var chosen in new[] { 2, 3, 99, -1 })
        {
            var best = Rules.Sentence(closed, "x", chosen).Verdict!.BestLine;
            Assert.Equal(closed.Verdict!.Winner == Side.Claim ? 0 : 1, best);
        }
    }

    [Fact]
    public void A_new_case_keeps_the_room_and_changes_who_brings_it()
    {
        var done = Stands.Lobby().WithJury("j").Started().Played(Line, _ => "About the slice");
        var next = Rules.File(done, Ready.Cases[1].Case, new Party("sam", "Sam"));

        Assert.Equal((done.Number + 1, Phase.Lobby), (next.Number, next.Phase));
        Assert.Equal(("sam", "ann"), (next.Claimant!.UserId, next.Defendant!.UserId));
        Assert.Equal(["j"], next.Jury.Select(j => j.Id));

        // When a juror brings the next one, nobody loses their seat
        var third = Rules.File(done, Ready.Cases[1].Case, new Party("j", "J"));
        Assert.Equal(("j", "ann", "sam"), (third.Claimant!.UserId, third.Defendant!.UserId, third.Jury.Single().Id));
        Assert.Null(next.Jury[0].Vote);
        Assert.Empty(next.Record);

        // The two sides may change places before the trial
        Assert.Equal("ann", Rules.Swap(next).Claimant!.UserId);
        Assert.NotNull(Rules.WhyNotSwap(next, "j"));
        Assert.NotNull(Rules.WhyNotSwap(next.Started(), "sam"));
    }

    [Fact]
    public void A_side_can_break_the_trial_off_and_the_case_waits()
    {
        var running = Rules.Vote(Rules.Submit(Rules.File(new Trial(), Ready.Cases[0].Case, new Party("ann", "Ann")).Started().WithJury("j").At(StepKind.Evidence), "Bread on both sides").At(StepKind.Vote), "j", Side.Claim);
        Assert.NotNull(Rules.WhyNotStop(running, "j"));
        Assert.Null(Rules.WhyNotStop(running, "ann"));

        var stopped = Rules.Stop(running);
        Assert.NotNull(Rules.WhyNotStop(stopped, "ann"));
        Assert.Equal((Phase.Lobby, running.Case, "ann", null), (stopped.Phase, stopped.Case, stopped.Claimant!.UserId, stopped.Defendant));
        Assert.Equal((0, 0, null), (stopped.Record.Count, stopped.Objections.Count, stopped.Verdict));
        Assert.Equal((null, false), (stopped.Jury.Single().Vote, stopped.Jury.Single().IsCharacter));
        Assert.Null(Rules.WhyNotStart(stopped, "ann", isAlone: true));
    }

    [Fact]
    public void A_seat_goes_to_the_other_side_first_and_then_to_the_jury()
    {
        var trial = Rules.File(new Trial(), Ready.Cases[0].Case, new Party("ann", "Ann"));
        trial = Rules.Sit(Rules.Sit(trial, "sam", "Sam"), "j", "Jo");

        Assert.Equal(Side.Defence, trial.SideOf("sam"));
        Assert.NotNull(trial.JurorOf("j"));
        Assert.NotNull(Rules.WhyNotSit(trial, "k", "jo"));
        Assert.NotNull(Rules.WhyNotSit(trial, "k", "Judge Crumble"));
        Assert.Null(Rules.WhyNotSit(trial, "j", "Jo"));
        Assert.Equal("Joanna", Rules.Sit(trial, "j", "Joanna").JurorOf("j")!.Name);

        // Somebody who comes late sits in the jury box, and a full box takes nobody
        var running = Rules.Sit(trial.Started(), "late", "Late");
        Assert.NotNull(running.JurorOf("late"));
        var full = Enumerable.Range(0, Rules.MostJurors).Aggregate(trial, (t, i) => Rules.Sit(t, $"u{i}", $"U{i}"));
        Assert.NotNull(Rules.WhyNotSit(full, "one-more", "More"));

        // A juror who deletes their data is gone. A side takes its case along, and the others stay in the room
        Assert.Null(Rules.Unseat(trial, "j").JurorOf("j"));
        Assert.Equal(Side.Defence, Rules.Unseat(trial, "j").SideOf("sam"));

        foreach (var before in new[] { trial, Rules.Vote(trial.Started().At(StepKind.Vote), "j", Side.Claim) })
        {
            var after = Rules.Unseat(before, "ann");
            Assert.Equal((Phase.Empty, null, before.Number + 1), (after.Phase, after.Case, after.Number));
            Assert.Equal(["j", "sam"], after.Jury.Select(j => j.Id).Order());
            Assert.All(after.Jury, j => Assert.Null(j.Vote));
            Assert.False(after.IsSeated("ann"));
        }

        // Somebody who took a side and has gone can be put in the jury box, so that nobody waits for them
        var benched = Rules.Bench(trial, Side.Defence);
        Assert.Equal((null, true), (benched.Defendant, benched.JurorOf("sam") != null));
        Assert.Null(Rules.WhyNotStart(benched, "ann", isAlone: true));
        Assert.Same(running, Rules.Bench(running, Side.Defence));

        // Somebody from the jury box can take the side that nobody has
        var next = Rules.File(Rules.Unseat(trial, "ann"), Ready.Cases[0].Case, new Party("j", "Jo"));
        Assert.Null(next.Defendant);
        Assert.NotNull(Rules.WhyNotDefend(next, "stranger"));
        Assert.Null(Rules.WhyNotDefend(next, "sam"));
        next = Rules.Defend(next, "sam");
        Assert.Equal(("Sam", 0), (next.Defendant!.Name, next.Jury.Count));
        Assert.NotNull(Rules.WhyNotDefend(next, "sam"));
    }

    [Fact]
    public void Somebody_who_is_typing_when_the_turn_ends_gets_a_few_seconds_more()
    {
        var trial = Stands.Lobby().Started().At(StepKind.Answer, Side.Defence);
        var seconds = trial.Step!.Seconds;

        // Sam types his first letter a second before his turn ends, or sends a statement or starts a photo then
        var late = Rules.HearOut(trial, "sam", Stands.Noon.AddSeconds(seconds - 1));
        Assert.Equal((true, Stands.Noon.AddSeconds(seconds - 1 + Rules.HearOutSeconds)), (late.IsHeardOut, late.Ends));

        // Sam began to type early and is still typing when the time is up: every letter keeps the turn open, and never more than the eight seconds past its time
        var typing = Rules.HearOut(trial, "sam", Stands.Noon.AddSeconds(seconds - 15));
        Assert.Equal(trial.Ends, typing.Ends);

        for (var second = seconds - 14.0; second < seconds + 30 && Stands.Noon.AddSeconds(second) <= typing.Ends; second += 0.5)
        {
            typing = Rules.HearOut(typing, "sam", Stands.Noon.AddSeconds(second));
        }

        Assert.Equal(trial.Ends.AddSeconds(Rules.HearOutSeconds), typing.Ends);
        Assert.True(typing.Ends <= typing.Latest);

        // A letter that changes nothing changes nothing, only whoever the court waits for is waited for, and never after the turn has ended
        var begun = Rules.HearOut(trial, "sam", Stands.Noon.AddSeconds(2));
        Assert.Same(begun, Rules.HearOut(begun, "sam", Stands.Noon.AddSeconds(3)));
        Assert.Same(trial, Rules.HearOut(trial, "ann", Stands.Noon.AddSeconds(seconds - 1)));
        Assert.Same(trial, Rules.HearOut(trial, "sam", Stands.Noon.AddSeconds(seconds + 1)));

        // Somebody who begins early needs no more time, and the next turn starts afresh
        var early = Rules.HearOut(trial, "sam", Stands.Noon.AddSeconds(2));
        Assert.Equal((true, trial.Ends), (early.IsHeardOut, early.Ends));
        Assert.False(Rules.Open(late, late.At + 1, Stands.Noon).IsHeardOut);

        var answered = Rules.Submit(trial, "I was asleep");
        Assert.Same(answered, Rules.HearOut(answered, "sam", Stands.Noon.AddSeconds(seconds - 1)));
    }

    [Fact]
    public void The_judge_hurries_only_a_person_who_has_not_begun()
    {
        var trial = Stands.Lobby().Started().At(StepKind.Answer, Side.Defence);
        var nearlyOver = trial.Ends.AddSeconds(-Rules.HurrySeconds + 1);

        Assert.False(Rules.IsDawdling(trial, trial.Ends.AddSeconds(-Rules.HurrySeconds - 1)));
        Assert.True(Rules.IsDawdling(trial, nearlyOver));
        Assert.False(Rules.IsDawdling(trial, trial.Ends));
        Assert.False(Rules.IsDawdling(Rules.HearOut(trial, "sam", Stands.Noon.AddSeconds(1)), nearlyOver));
        Assert.False(Rules.IsDawdling(Rules.Submit(trial, "I was asleep"), nearlyOver));

        // Nobody hurries a puppet or a lawyer
        var alone = Rules.File(new Trial(), Ready.Cases[0].Case, new Party("ann", "Ann")).Started().At(StepKind.Answer, Side.Defence);
        Assert.False(Rules.IsDawdling(alone, alone.Ends.AddSeconds(-1)));
        var opening = trial.At(StepKind.Opening);
        Assert.False(Rules.IsDawdling(opening, opening.Ends.AddSeconds(-1)));
    }

    [Fact]
    public void A_name_that_was_misheard_is_put_right_by_one_of_the_two_sides()
    {
        var misheard = Stands.Slice with { Title = "Sim and the Simple Slice", Claim = "Sim ate the last slice", Defence = "sim did not eat it", Names = ["Sim"], Words = "Sim's simple plan was the last slice" };
        var trial = Rules.Sit(Rules.Sit(Rules.File(new Trial(), misheard, new Party("ann", "Ann")), "sam", "Sam"), "j", "Jo");

        Assert.Equal(["Sim"], Rules.Missing(trial));
        Assert.NotNull(Rules.WhyNotStart(trial, "ann", isAlone: false));
        Assert.Null(Rules.WhyNotRename(trial, "ann", "sim", "sam"));
        Assert.Null(Rules.WhyNotRename(trial, "sam", "Sim", "Jo"));

        // Not by the jury, not to somebody who is not here, not a name that is in the room, and not once the trial runs
        Assert.NotNull(Rules.WhyNotRename(trial, "j", "Sim", "Sam"));
        Assert.NotNull(Rules.WhyNotRename(trial, "ann", "Sim", "Bob"));
        Assert.NotNull(Rules.WhyNotRename(trial, "ann", "Ann", "Sam"));
        Assert.NotNull(Rules.WhyNotRename(Rules.Rename(trial, "Sim", "Sam"), "ann", "Sim", "Jo"));

        var right = Rules.Rename(trial, "sim", "sam");
        Assert.Equal(("Sam and the Simple Slice", "Sam ate the last slice", "Sam did not eat it", "Sam's simple plan was the last slice"), (right.Case!.Title, right.Case.Claim, right.Case.Defence, right.Case.Words));
        Assert.Equal(["Sam"], right.Case.Names);
        Assert.Empty(Rules.Missing(right));
        Assert.Null(Rules.WhyNotStart(right, "ann", isAlone: false));
        Assert.NotNull(Rules.WhyNotRename(right.Started(), "ann", "Sam", "Jo"));
        Assert.Same(trial, Rules.Rename(trial, "Sim", "Bob"));
    }

    [Fact]
    public void What_a_model_found_unkind_in_another_language_is_struck_as_an_insult()
    {
        var trial = Stands.Lobby().Started().At(StepKind.Evidence);
        const string Finnish = "Sam on laiska sika joka söi viimeisen palan";

        var (struck, ruling) = Rules.Object(Rules.Submit(trial, Finnish, isUnkind: true), "sam");
        Assert.Equal((Ground.Insult, true), (ruling.Ground, struck.Record[^1].IsStruck));
        Assert.NotEqual(Ground.Insult, Rules.Object(Rules.Submit(trial, Finnish), "sam").Ruling.Ground);
    }

    [Fact]
    public void Somebody_who_holds_the_microphone_when_the_turn_ends_is_heard_and_then_the_court_moves_on()
    {
        var trial = Stands.Lobby().Started().At(StepKind.Answer, Side.Defence);
        var end = trial.Ends;

        // Nobody speaks: the turn is over when its time is
        Assert.Equal(Turn.Wait, Rules.Due(trial, end.AddSeconds(-1)));
        Assert.Equal(Turn.Over, Rules.Due(trial, end));

        // Sam picks up the microphone and holds it past the end: two seconds more, and then it is closed
        var speaking = Rules.Speak(trial, "sam", end.AddSeconds(-3));
        Assert.True(speaking.IsSpeaking);
        Assert.False(Rules.IsDawdling(speaking, end.AddSeconds(-2)));
        Assert.Equal(Turn.Wait, Rules.Due(speaking, end.AddSeconds(Rules.CutSeconds - 0.5)));
        Assert.Equal(Turn.Cut, Rules.Due(speaking, end.AddSeconds(Rules.CutSeconds)));

        // What was heard so far is waited for, and no longer than that
        var cut = Rules.Cut(speaking, end.AddSeconds(Rules.CutSeconds));
        Assert.Equal((false, true, end.AddSeconds(Rules.CutSeconds + Rules.WordsSeconds)), (cut.IsSpeaking, cut.IsCut, cut.Ends));
        Assert.Equal(Turn.Wait, Rules.Due(cut, cut.Ends.AddSeconds(-1)));
        Assert.Equal(Turn.Over, Rules.Due(cut, cut.Ends));
        Assert.Equal(Turn.Over, Rules.Due(Rules.Submit(cut, "I was asleep"), end.AddSeconds(3)));
        Assert.Same(cut, Rules.Speak(cut, "sam", end.AddSeconds(3)));
        Assert.Same(trial, Rules.Cut(trial, end));

        // Letting go in the last second leaves time for the words to be written down and checked
        var letGo = Rules.LetGo(speaking, "sam", end.AddSeconds(-1));
        Assert.Equal((false, end.AddSeconds(Rules.WordsSeconds - 1)), (letGo.IsSpeaking, letGo.Ends));
        Assert.Equal(Turn.Wait, Rules.Due(letGo, end.AddSeconds(2)));

        // Letting go early changes nothing, and pressing again and again never takes a turn past its last moment
        var early = Rules.LetGo(Rules.Speak(trial, "sam", Stands.Noon.AddSeconds(1)), "sam", Stands.Noon.AddSeconds(3));
        Assert.Equal((false, end), (early.IsSpeaking, early.Ends));
        var again = trial;

        for (var second = 0.0; second < 60; second += 0.5)
        {
            var now = Stands.Noon.AddSeconds(second);
            again = Rules.LetGo(Rules.Speak(again, "sam", now), "sam", now.AddSeconds(0.4));
        }

        Assert.Equal(end.AddSeconds(Rules.OvertimeSeconds), again.Ends);
        Assert.True(Rules.HearOut(trial, "sam", end.AddSeconds(-1)).Ends <= trial.Latest);

        // An objection gives the turn its ruling's seconds back, and the microphone stays open as long as the clock says
        var objected = Rules.Object(Rules.Speak(trial.Lawyer(Side.Claim, "Where was the slice at midnight?"), "sam", end.AddSeconds(-3)), "j").Trial;
        Assert.Equal((end.AddSeconds(Rules.RulingSeconds), trial.Latest.AddSeconds(Rules.RulingSeconds)), (objected.Ends, objected.Latest));
        Assert.Equal(Turn.Wait, Rules.Due(objected, objected.Ends.AddSeconds(Rules.CutSeconds - 0.5)));
        Assert.Equal(Turn.Cut, Rules.Due(objected, objected.Ends.AddSeconds(Rules.CutSeconds)));

        // Only whoever the court waits for
        Assert.Same(trial, Rules.Speak(trial, "ann", end.AddSeconds(-3)));
        Assert.Same(speaking, Rules.LetGo(speaking, "ann", end));
        Assert.Same(trial, Rules.Speak(trial, "sam", end.AddSeconds(1)));
    }
}
