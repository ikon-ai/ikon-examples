public class MovesTests
{
    private static readonly Call Van = Talk.Between("Anna", "Ben").Says("Ben", "I'll book the van for Wednesday");

    private static Call WithTask => Van.Then(new Move { Do = "assign", Text = "Book the van", Who = "Ben", When = "Wednesday" }).Call;

    [Fact]
    public void APromiseBecomesATaskWithTheLineItCameFrom()
    {
        var task = Assert.Single(WithTask.Pieces);

        Assert.Equal((Kind.Task, "Book the van", "Ben", "Wednesday"), (task.Kind, task.Title, task.Who, task.When));
        Assert.Equal(Van.Lines[0].Number, Assert.Single(task.Lines));
    }

    [Fact]
    public void ACorrectionChangesTheTaskInsteadOfAddingOne()
    {
        var call = WithTask.Says("Ben", "No, Thursday");
        var moved = call.Then(new Move { Do = "change", Piece = call.Pieces[0].Id, When = "Thursday" });

        var task = Assert.Single(moved.Call.Pieces);
        Assert.Equal(("Book the van", "Ben", "Thursday"), (task.Title, task.Who, task.When));
        Assert.Equal(2, task.Lines.Count);
    }

    [Fact]
    public void AnAnsweredLineMakesNothingAgainEvenWhenItsPieceWasRemoved()
    {
        var removed = WithTask.Then(new Move { Do = "drop", Piece = WithTask.Pieces[0].Id }).Call;

        Assert.Equal(Refusal.NothingNew, removed.Then(new Move { Do = "assign", Text = "Book the van", Who = "Ben" }, after: Van.Lines[0].Number).Refusal);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(6, false)]
    public void ALineThatWasPassedOverCanStillCountForAShortWhile(int linesLater, bool counts)
    {
        var line = Van.Lines[0];
        var call = Enumerable.Range(0, linesLater).Aggregate(Van, (c, _) => c.Says("Anna", "Yes"));
        var moved = call.Then(new Move { Do = "assign", Text = "Book the van", Who = "Ben", Lines = [line.Number], Quote = line.Text }, after: call.Lines[^1].Number);

        Assert.Equal(counts, moved.Refusal == null);
    }

    [Fact]
    public void AMoveWithWordsThatNobodySaidIsRefused() =>
        Assert.Equal(Refusal.NotSaid, Van.Then(new Move { Do = "decide", Text = "Hire a driver", Quote = "let's hire a driver for all of it" }).Refusal);

    [Fact]
    public void WhatTheAiSaidIsNoSource()
    {
        var call = Rules.SayAloud(Van, "The boat costs 900", 20);

        Assert.Equal(Refusal.NothingNew, call.Then(new Move { Do = "decide", Text = "Take the boat" }).Refusal);
        Assert.False(Table.GroundOf(call).HasNumber("900"));
    }

    [Theory]
    [InlineData("Clara", "", "Friday", "")]
    [InlineData("ben", "Ben", "Wednesday", "Wednesday")]
    public void WhoAndWhenStayOpenUnlessTheyWereSaid(string who, string expectedWho, string when, string expectedWhen)
    {
        var task = Van.Then(new Move { Do = "assign", Text = "Book the van", Who = who, When = when }).Call.Pieces[0];

        Assert.Equal((expectedWho, expectedWhen), (task.Who, task.When));
    }

    [Fact]
    public void ATranslatedDayCountsWhenItsWordsWereSaid()
    {
        var call = Talk.Between("Aino").Says("Aino", "Minä varaan auton torstaina");
        var move = new Move { Do = "assign", Text = "Book the car", Who = "Aino", When = "on Thursday", Facts = [new Fact { Written = "Thursday", Said = "torstaina" }] };

        Assert.Equal("on Thursday", call.Then(move).Call.Pieces[0].When);
        move.Facts[0].Said = "perjantaina";
        Assert.Equal("", call.Then(move).Call.Pieces[0].When);
    }

    [Fact]
    public void TheSameThingDoesNotComeTwice()
    {
        var call = WithTask.Says("Ben", "So I book the van for Wednesday");

        Assert.Equal(Refusal.AlreadyThere, call.Then(new Move { Do = "assign", Text = "Book the van" }).Refusal);
    }

    [Fact]
    public void ADecisionThatIsSaidInFullReplacesItsShortForm()
    {
        var call = Talk.Between("Anna", "Ben").Says("Anna", "We take the van");
        call = call.Then(new Move { Do = "decide", Text = "We take the van" }).Call.Says("Ben", "Yes, the van for 80 on Friday");
        call = call.Then(new Move { Do = "decide", Text = "We take the van for 80 on Friday" }).Call;

        Assert.Equal("We take the van for 80 on Friday", Assert.Single(call.Pieces).Title);
        Assert.Equal(2, call.Says("Ben", "And we take the boat").Then(new Move { Do = "decide", Text = "We take the boat" }).Call.Pieces.Count);
    }

    [Fact]
    public void NothingIsChangedUnderTheHandsOfSomebodyWhoEditsIt()
    {
        var call = WithTask.Says("Ben", "No, Thursday");
        var id = call.Pieces[0].Id;

        Assert.Equal(Refusal.BeingEdited, call.Then(new Move { Do = "change", Piece = id, When = "Thursday" }, 0, id).Refusal);
    }

    [Fact]
    public void ANumberThatNobodySaidBecomesAQuestionInTheText()
    {
        var call = Van.Then(new Move { Do = "write", Form = "text", Text = "Letter" }).Call;
        var letter = Table.Written(call, call.Pieces[0], "The van comes on Wednesday and costs 300.", [], []);

        Assert.Equal($"The van comes on Wednesday and costs {Grounding.AskNumber}.", letter.Body);
    }

    [Fact]
    public void TheNameOfATableIsNotItsFirstRow()
    {
        var call = Van.Then(new Move { Do = "write", Form = "table", Text = "Vans" }).Call;
        var table = Table.Written(call, call.Pieces[0], "", [["Vans"], ["Van", "Day"], ["Van", "Wednesday"]], []);

        Assert.Equal(["Van", "Day"], table.Rows[0]);
    }

    [Fact]
    public void AnUnknownPieceOrMoveChangesNothing()
    {
        Assert.Equal(Refusal.NoSuchPiece, Van.Then(new Move { Do = "change", Piece = "p99", Text = "Book the van" }).Refusal);
        Assert.Equal(Refusal.NoSuchMove, Van.Then(new Move { Do = "send", Text = "Book the van" }).Refusal);
    }

    [Fact]
    public void NewWordsForAnAnsweredQuestionChangeItsAnswer()
    {
        var call = Rules.Write(Talk.Between("Anna", "Ben"), "q", "", 0, new Piece("q", Kind.Question, "Who is going?", Body: "Anna")).Says("Ben", "I'm going too");
        var question = call.Then(new Move { Do = "change", Piece = "q", Text = "Anna and Ben" }).Call.Find("q")!;

        Assert.Equal(("Who is going?", "Anna and Ben"), (question.Title, question.Body));
    }
}
