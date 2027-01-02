/// <summary>What may happen next in a job, and what a late or repeated action does.</summary>
public class JobTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);
    private static readonly IReadOnlyList<Hazard> None = [];

    private static Seen SeenWith(int questions) => new("A tap", "A tap that drips.", [.. Enumerable.Range(1, questions).Select(i => new Question($"Question {i}?", ["Yes", "No"]))]);

    private static Card CardWith(int steps) => new("Worn washer.", [new("Spanner", false), new("Washer", true)],
        [.. Enumerable.Range(1, steps).Select(i => new Step($"Do {i}.", $"Done {i}.", i, Diagram.From("turn", "nut", "", 1, ""), ""))]);

    private static Job AtSteps(int steps = 3)
    {
        var job = Job.Begin("j", Now, "");
        job.See(SeenWith(0), None);
        job.Write(CardWith(steps), None);
        job.Start(job.Moment);
        return job;
    }

    [Fact]
    public void AModelIsNeverAskedMoreThanTwoQuestionsFor()
    {
        var job = Job.Begin("j", Now, "");
        Assert.True(job.See(SeenWith(5), None));
        Assert.Equal(Phase.Asking, job.Phase);
        Assert.Equal(Job.MostQuestions, job.Seen!.Questions.Count);
        Assert.True(job.Answer(0, "Yes", None));
        Assert.Equal(Phase.Asking, job.Phase);
        Assert.True(job.Answer(1, "No", None));
        Assert.Equal(Phase.Writing, job.Phase);
    }

    [Fact]
    public void AnAnswerToAQuestionThatIsNotBeingAskedIsIgnored()
    {
        var job = Job.Begin("j", Now, "");
        job.See(SeenWith(2), None);
        Assert.True(job.Answer(0, "Yes", None));
        // The same press arrives twice
        Assert.False(job.Answer(0, "Yes", None));
        Assert.Equal(["Yes"], job.Answers);
    }

    [Fact]
    public void WhenTheModelIsNotSureThereIsNoCardAndNoQuestion()
    {
        var job = Job.Begin("j", Now, "");
        Assert.True(job.See(null, None, "It is too dark to tell."));
        Assert.Equal(Phase.Unsure, job.Phase);
        Assert.Null(job.Card);
        Assert.Null(job.Asked);
        // A card that arrives now has nothing to go on, and is not taken
        Assert.False(job.Write(CardWith(3), None));
        Assert.False(job.Start(job.Moment));
        Assert.Null(job.Card);
    }

    [Fact]
    public void WhenTheModelCannotTellWhatIsWrongThereIsNoCard()
    {
        var job = Job.Begin("j", Now, "");
        job.See(SeenWith(0), None);
        Assert.True(job.Write(null, None, "Nothing looks broken."));
        Assert.Equal(Phase.NoCard, job.Phase);
        Assert.False(job.Start(job.Moment));
    }

    [Fact]
    public void AHazardEndsTheJobAtEveryPointAndTakesTheStepsAway()
    {
        var looking = Job.Begin("a", Now, "");
        looking.See(SeenWith(2), [Hazard.Gas]);
        Assert.Equal(Phase.Refused, looking.Phase);
        Assert.Null(looking.Asked);

        var asking = Job.Begin("b", Now, "");
        asking.See(SeenWith(1), None);
        asking.Answer(0, "It is the fuse box", [Hazard.Mains]);
        Assert.Equal(Phase.Refused, asking.Phase);

        var writing = Job.Begin("c", Now, "");
        writing.See(SeenWith(0), None);
        writing.Write(CardWith(4), [Hazard.Boiler]);
        Assert.Equal(Phase.Refused, writing.Phase);
        Assert.Null(writing.Card);
        Assert.False(writing.Start(writing.Moment));

        var checking = AtSteps();
        checking.Judge(0, Looks.Right, "Fine.", [Hazard.Asbestos]);
        Assert.Equal(Phase.Refused, checking.Phase);
        Assert.Null(checking.Card);
        Assert.False(checking.Next(checking.Moment));
        Assert.Equal([Hazard.Asbestos], checking.Hazards);
    }

    [Fact]
    public void AWarningFromAPhotoCheckEndsTheJobWhereverThePersonHasGotTo()
    {
        // "Next" was pressed while the photo of step one was looked at
        var movedOn = AtSteps();
        movedOn.Next(movedOn.Moment);
        Assert.True(movedOn.Judge(0, Looks.Right, "Fine.", [Hazard.Gas]));
        Assert.Equal((Phase.Refused, null), (movedOn.Phase, movedOn.Card));

        var finished = AtSteps(1);
        finished.Next(finished.Moment);
        Assert.Equal(Phase.Done, finished.Phase);
        Assert.True(finished.Judge(0, Looks.Right, "", [Hazard.Mains]));
        Assert.Equal(Phase.Refused, finished.Phase);

        var backAtTheCard = AtSteps();
        backAtTheCard.Back(backAtTheCard.Moment);
        Assert.True(backAtTheCard.Judge(0, Looks.NotYet, "", [Hazard.Height]));
        Assert.Equal(Phase.Refused, backAtTheCard.Phase);
    }

    [Fact]
    public void NextSaidTwiceForOneStepMovesOneStep()
    {
        var job = AtSteps();
        var shown = job.Moment;
        Assert.True(job.Next(shown));
        // The voice and the button both said it for step one
        Assert.False(job.Next(shown));
        Assert.Equal(1, job.StepIndex);
        // "Back" for the step that has passed does nothing either
        Assert.False(job.Back(shown));
        Assert.Equal(1, job.StepIndex);
    }

    [Fact]
    public void WhatWasPressedForAnotherJobOrAnEarlierMomentIsNotDone()
    {
        var card = Job.Begin("j", Now, "");
        card.See(SeenWith(0), None);
        card.Write(CardWith(3), None);
        var shown = card.Moment;
        Assert.False(card.Start("other:Card"));
        Assert.False(card.Tick("other:Card", 0, true));
        Assert.True(card.Start(shown));
        // The same press again, and a tick from a page that still shows the card: the tick holds for the whole job
        Assert.False(card.Start(shown));
        Assert.True(card.Tick(shown, 0, true));
        Assert.True(card.IsFor(shown));
        Assert.False(card.IsFor("j2:Card"));
    }

    [Fact]
    public void TheLastNextFinishesAndBackReturns()
    {
        var job = AtSteps(2);
        job.Next(job.Moment);
        Assert.True(job.Next(job.Moment));
        Assert.Equal(Phase.Done, job.Phase);
        Assert.True(job.Back(job.Moment));
        Assert.Equal((Phase.Steps, 1), (job.Phase, job.StepIndex));
        Assert.True(job.Back(job.Moment));
        Assert.True(job.Back(job.Moment));
        Assert.Equal(Phase.Card, job.Phase);
    }

    [Fact]
    public void AVerdictForAStepThePersonHasLeftIsNotShown()
    {
        var job = AtSteps();
        job.Next(job.Moment);
        Assert.False(job.Judge(0, Looks.Right, "Looks right.", None));
        Assert.Null(job.Check);
        Assert.True(job.Judge(1, Looks.NotYet, "The nut is still on.", None));
        Assert.Equal(Looks.NotYet, job.Check!.Looks);
        // Moving on takes the verdict away with the step it was for
        job.Next(job.Moment);
        Assert.Null(job.Check);
    }

    [Fact]
    public void ATickSentTwiceChangesNothingTheSecondTime()
    {
        var job = AtSteps();
        Assert.Equal(2, job.Missing.Count);
        Assert.True(job.Tick(job.Moment, 1, true));
        Assert.False(job.Tick(job.Moment, 1, true));
        Assert.False(job.Tick(job.Moment, 7, true));
        Assert.Equal(["Spanner"], job.Missing.Select(i => i.Name));
        Assert.True(job.Tick(job.Moment, 1, false));
        Assert.Equal(2, job.Missing.Count);
    }

    [Fact]
    public void EveryChangeRaisesTheVersionAndNothingElseDoes()
    {
        // The statement that saves a job reads the version: it writes only over an older version of the same job
        var job = Job.Begin("j", Now, "");
        var versions = new List<long> { job.Version };
        void Changed(bool isDone)
        {
            Assert.True(isDone);
            versions.Add(job.Version);
        }

        Changed(job.See(SeenWith(1), None));
        Changed(job.Answer(0, "Yes", None));
        Changed(job.Write(CardWith(3), None));
        Changed(job.Tick(job.Moment, 0, true));
        Changed(job.Start(job.Moment));
        Changed(job.Next(job.Moment));
        Changed(job.Judge(1, Looks.Right, "", None));
        Changed(job.Back(job.Moment));
        Changed(job.Judge(0, Looks.Right, "", [Hazard.Gas]));
        Assert.Equal(versions.Order().Distinct(), versions);

        var before = job.Version;
        Assert.False(job.Next("j:step:5"));
        Assert.False(job.Tick(job.Moment, 9, true));
        Assert.False(job.Judge(2, Looks.Right, "", None));
        Assert.Equal(before, job.Version);
    }

    [Fact]
    public void TheJobsWordsAreEverythingAPersonOrAModelWroteInIt()
    {
        var job = Job.Begin("j", Now, "It squeaks");
        job.See(new Seen("A front wheel", "A wheel off the ground.", [new Question("When?", ["Braking", "Always"])]), None);
        job.Answer(0, "Braking", None);
        job.Write(new Card("Worn pads.", [new("Spanner", false)], [new Step("Loosen the bolts.", "They are loose.", 2, Diagram.From("loosen", "bolt", "", 1, ""), "Mind your fingers.")]), None);
        Assert.Equal(["It squeaks", "Braking", "A front wheel", "A wheel off the ground.", "Braking", "Always", "When?", "Worn pads.", "Spanner", "Loosen the bolts.", "They are loose.", "Mind your fingers."], job.Words);
    }

    [Fact]
    public void TheMomentChangesWithEveryStepAndEveryQuestion()
    {
        var job = Job.Begin("j", Now, "");
        job.See(SeenWith(2), None);
        var first = job.Moment;
        job.Answer(0, "Yes", None);
        Assert.NotEqual(first, job.Moment);
        var steps = AtSteps();
        var one = steps.Moment;
        steps.Tick(steps.Moment, 0, true);
        Assert.Equal(one, steps.Moment);
        steps.Next(steps.Moment);
        Assert.NotEqual(one, steps.Moment);
    }

    [Fact]
    public void TheTimeIsAddedUpFromTheStepsAndRoundedUpToFive()
    {
        Assert.Equal(10, CardWith(3).Minutes);
        Assert.Equal(5, CardWith(1).Minutes);
        Assert.Equal(15, CardWith(5).Minutes);
    }

    [Fact]
    public void AJobComesBackFromWhatWasSaved()
    {
        var job = AtSteps();
        job.Tick(job.Moment, 0, true);
        job.Next(job.Moment);
        job.Judge(1, Looks.CantTell, "Too dark.", None);
        var back = Job.FromJson(job.ToJson())!;
        Assert.Equal((job.Id, job.Since, job.Phase, job.StepIndex, job.Version), (back.Id, back.Since, back.Phase, back.StepIndex, back.Version));
        Assert.Equal(job.Card!.Steps.Select(s => (s.Do, s.Diagram)), back.Card!.Steps.Select(s => (s.Do, s.Diagram)));
        Assert.Equal([0], back.Have);
        Assert.Equal(job.Check, back.Check);
    }

    [Fact]
    public void AJobThatWaitedForAModelOrIsBrokenDoesNotComeBack()
    {
        Assert.Null(Job.FromJson(Job.Begin("j", Now, "").ToJson()));
        Assert.Null(Job.FromJson("{}"));
        Assert.Null(Job.FromJson("not a job"));
        var job = AtSteps();
        job.StepIndex = 40;
        Assert.Null(Job.FromJson(job.ToJson()));
    }

    [Fact]
    public void ASampleJobAsksItsQuestionsAndNeedsNoLook()
    {
        var sample = Samples.All[0];
        var job = Job.Begin("j", Now, sample);
        Assert.Equal(Phase.Asking, job.Phase);
        Assert.False(job.See(SeenWith(0), None));
        Assert.Equal(sample.Seen.Questions[0], job.Asked);
    }
}
