public class RulesTests
{
    private static readonly Call Letter = Rules.Write(Talk.Between("Anna", "Ben"), "a", "", 1, new Piece("a", Kind.Text, "Letter", Body: "We come on [Which day?]. You pay [Which price?]."));

    [Fact]
    public void SixPeopleFitAndSomebodyWhoIsInCanOpenASecondPage()
    {
        string[] present = ["1", "2", "3", "4", "5", "6"];

        Assert.NotNull(Rules.WhyNotEnter(Letter, "7", present));
        Assert.Null(Rules.WhyNotEnter(Letter, "3", present));
        Assert.Null(Rules.WhyNotEnter(Letter, "6", present[..5]));
    }

    [Fact]
    public void ANameThatCouldNotBeCheckedChangesNothingForSomebodyWhoHasOne()
    {
        Assert.Equal("Anna", Rules.Enter(Letter, "anna", "").PersonOf("anna")!.Name);
        Assert.NotEmpty(Rules.Enter(Letter, "clara", "").PersonOf("clara")!.Name);
    }

    [Fact]
    public void OnlyPeopleOfTheCallChangeThePage()
    {
        Assert.Null(Rules.WhyNotChange(Letter, "anna"));
        Assert.NotNull(Rules.WhyNotChange(Letter, "stranger"));
    }

    [Fact]
    public void AnAgreementEndsWhenTheWordsChange()
    {
        var agreed = Rules.Agree(Letter, "a", "ben");
        Assert.Equal(["ben"], agreed.Find("a")!.Agreed);

        var changed = Rules.Write(agreed, "a", "anna", 2, agreed.Find("a")! with { Body = "We come on Friday." });
        Assert.Empty(changed.Find("a")!.Agreed);
    }

    [Fact]
    public void UndoGoesBackAndCanBeUndone()
    {
        var changed = Rules.Write(Letter, "a", "anna", 2, Letter.Find("a")! with { Body = "Short." });
        var undone = Rules.Undo(changed, changed.Changes[^1].Number, "ben", 3);
        Assert.Equal(Letter.Find("a")!.Body, undone.Find("a")!.Body);

        var again = Rules.Undo(undone, undone.Changes[^1].Number, "ben", 4);
        Assert.Equal("Short.", again.Find("a")!.Body);
    }

    [Fact]
    public void AnOlderChangeCanNotBeUndoneOverANewerOne()
    {
        var first = Rules.Write(Letter, "a", "anna", 2, Letter.Find("a")! with { Body = "One." });
        var second = Rules.Write(first, "a", "ben", 3, first.Find("a")! with { Body = "Two." });

        Assert.NotNull(Rules.WhyNotUndo(second, first.Changes[^1].Number));
        Assert.Same(second, Rules.Undo(second, first.Changes[^1].Number, "anna", 4));
    }

    [Fact]
    public void UndoingANewTextRemovesItAndLeavesNoEmptySheet()
    {
        var empty = Rules.Write(Talk.Between("Anna"), "b", "", 1, new Piece("b", Kind.Text, "List"));
        var written = Rules.Write(empty, "b", "", 2, empty.Find("b")! with { Body = "- Bread" });

        Assert.Empty(Rules.Undo(written, written.Changes[^1].Number, "anna", 3).Pieces);
    }

    [Fact]
    public void ARemovedPieceComesBackAsItWas()
    {
        var removed = Rules.Write(Letter, "a", "anna", 2, null);
        Assert.Empty(removed.Pieces);

        Assert.True(Rules.Undo(removed, removed.Changes[^1].Number, "anna", 3).Find("a")!.SaysTheSameAs(Letter.Find("a")!));
    }

    [Fact]
    public void AnAnswerFillsItsOwnGapAndTheOtherStaysOpen()
    {
        var open = Rules.Open(Letter);
        Assert.Equal(["Which day?", "Which price?"], open.Select(g => g.Question));

        var answered = Rules.Answer(Letter, open[1], "300 euros", "ben", 2);
        Assert.Equal("We come on [Which day?]. You pay 300 euros.", answered.Find("a")!.Body);

        // Ben still sees the page as it was, where the price was the second gap
        Assert.Same(answered, Rules.Answer(answered, open[1], "400 euros", "ben", 3));
    }

    /// <summary>The page draws the title, the text and the table one by one, and each has to count its gaps on from the ones before.</summary>
    [Fact]
    public void TheGapsOfATextAreNumberedAfterThoseOfItsTitle()
    {
        var call = Rules.Write(Talk.Between("Anna"), "o", "", 1, new Piece("o", Kind.Text, "Offer [Which number?]", Body: "Dear [Which name?]"));
        var piece = call.Find("o")!;
        var pressed = Gaps.Of(piece).Single(g => g.Index == Gaps.Before(piece, Piece.BodyField));

        Assert.Equal("Which name?", pressed.Question);
        Assert.Equal(("Offer [Which number?]", "Dear Martha"), (Rules.Answer(call, pressed, "Martha", "anna", 2).Find("o")!.Title, Rules.Answer(call, pressed, "Martha", "anna", 2).Find("o")!.Body));
    }

    [Fact]
    public void TheGapsOfATableAreNumberedAfterThoseOfItsTitle()
    {
        var table = new Piece("g", Kind.Table, "Prices for [Which name?]", Rows: [["Van", "[Which price?]"]]);

        Assert.Equal("Which price?", Gaps.Of(table).Single(g => g.Index == Gaps.Before(table, Piece.BodyField + 1)).Question);
    }

    /// <summary>Saving an edit writes the whole piece as the editor has it, so what somebody answers meanwhile would be lost.</summary>
    [Fact]
    public void NobodyAnswersIntoAPieceThatIsBeingEdited()
    {
        var gap = Rules.Open(Letter)[0];

        Assert.NotNull(Rules.WhyNotAnswer(gap, new HashSet<string> { "a" }));
        Assert.Null(Rules.WhyNotAnswer(gap, new HashSet<string> { "b" }));
    }

    [Fact]
    public void ANumberIsNotSettledInAPieceThatIsBeingEdited()
    {
        var doubt = new Doubt("500", "1,500");
        var call = Talk.Between("Anna");
        (call, var line) = Rules.Say(call, "anna", "the middle one 500", 0, 2, [doubt]);
        call = Rules.Write(call, "d", "", 3, new Piece("d", Kind.Decision, "Take the one for 500", Lines: [line!.Number]));
        Assert.Contains(Amounts.In(call, call.Find("d")!), m => m.Doubt == doubt);

        Assert.NotNull(Rules.WhyNotSettle(call, line.Number, doubt, true, new HashSet<string> { "d" }));
        Assert.Null(Rules.WhyNotSettle(call, line.Number, doubt, false, new HashSet<string> { "d" }));
        Assert.Null(Rules.WhyNotSettle(call, line.Number, doubt, true, new HashSet<string>()));
    }

    /// <summary>The door promises 30 days, also to a team that uses its link again on day 29.</summary>
    [Fact]
    public void ACallThatBeginsAgainIsKeptFromThatDay()
    {
        var again = DateTimeOffset.UnixEpoch.AddDays(Rules.DaysKept - 1);

        Assert.Equal(again.AddDays(Rules.DaysKept), Rules.KeptUntil(Rules.Begin(Letter, again)));
        Assert.Equal(Letter.Pieces, Rules.Begin(Letter, again).Pieces);
    }

    [Fact]
    public void ATableThatCouldNotBeWrittenCanBeWrittenByHand()
    {
        var empty = new Piece("g", Kind.Table, "Prices");
        var edit = Rules.ForEditing(empty);

        Assert.Single(edit.Rows);
        Assert.NotEmpty(edit.Rows[0]);
        // Saved as it was opened, it is still the empty table that waits for its words
        Assert.True(Rules.Trim(edit).IsEmpty);
        Assert.Equal("Van", Rules.Trim(edit with { Rows = edit.Rows.SetItem(0, edit.Rows[0].SetItem(0, "Van")) }).Rows[0][0]);
    }

    [Fact]
    public void DeletedWordsAreGoneAndThePiecesStay()
    {
        var call = Rules.Forget(Letter.Says("Anna", "My secret is out"));

        Assert.Empty(call.Lines);
        Assert.Single(call.Pieces);
        Assert.DoesNotContain("secret", JsonSerializer.Serialize(call), StringComparison.Ordinal);
    }

    [Fact]
    public void NothingOfAnErasedPersonStays()
    {
        var call = Letter.Says("Anna", "Hello Ben").Says("Ben", "I live on Elm Street");
        call = Rules.Write(call, "t", "", 3, new Piece("t", Kind.Task, "Call", Who: "Ben"));
        var stored = JsonSerializer.Serialize(Rules.Without(Rules.Agree(call, "t", "ben"), "ben"));

        Assert.DoesNotContain("Elm Street", stored, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Who\":\"Ben\"", stored, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Name\":\"Ben\"", stored, StringComparison.Ordinal);
        Assert.True(Rules.IsGone(Rules.Without(call, "ben").People[1]));
        Assert.False(Rules.IsGone(call.People[1]));
        Assert.Contains("Hello Ben", stored, StringComparison.Ordinal);
    }

    [Fact]
    public void AnErasedNameLeavesTheTextsButNotTheWordsAroundIt()
    {
        var call = Rules.Write(Letter, "a", "", 3, Letter.Find("a")! with { Body = "Ben and Benita take a bench, says Ben." });

        Assert.Equal("Someone and Benita take a bench, says Someone.", Rules.Without(call, "ben").Find("a")!.Body);
    }

    [Fact]
    public void WhatWasUnderWayForADeletedCallFindsNothingInTheNextOne()
    {
        var old = Letter.Says("Anna", "I'll book the van");
        var next = Rules.Enter(Rules.Empty(old, DateTimeOffset.UnixEpoch), "anna", "Anna").Says("Anna", "Hello again").Says("Anna", "Is Ben here?").Says("Anna", "Not yet");

        Assert.Empty(next.Pieces);
        Assert.Null(next.LineOf(old.Lines[^1].Number));
        Assert.Equal(Refusal.NothingNew, next.Then(new Move { Do = "assign", Text = "Book the van", Lines = [old.Lines[^1].Number] }).Refusal);
    }

    [Fact]
    public void ACallThatIsFullTakesNoMoreWords()
    {
        var full = Letter with { Lines = [.. Enumerable.Repeat(new Line(1, "anna", "Anna", "Yes", 0, 1), Rules.MostLines)] };

        Assert.True(Rules.IsFull(full));
        Assert.Null(Rules.Say(full, "anna", "One more", 1, 2).Line);
    }

    [Fact]
    public void TheListeningOfADayIsUsedUpAndComesBackTheNextDay()
    {
        var used = new Allowance(10).Use(Allowance.MostSeconds - 1);

        Assert.False(used.IsUsedUp);
        Assert.True(used.Use(1).On(10).IsUsedUp);
        Assert.False(used.Use(1).On(11).IsUsedUp);
    }

    [Fact]
    public void APageKeepsEverythingWhenItIsStored()
    {
        var call = Rules.Write(Letter.Says("Anna", "Hello"), "g", "", 2, new Piece("g", Kind.Table, "Prices", Rows: [["A", "B"], ["1", "2"]], Lines: [2]));
        var read = JsonSerializer.Deserialize<Call>(JsonSerializer.Serialize(call))!;

        Assert.Equal("2", read.Find("g")!.Rows[1][1]);
        Assert.Equal([2], read.Find("g")!.Lines);
        Assert.Equal((call.LastNumber, call.Changes.Count, "Hello"), (read.LastNumber, read.Changes.Count, read.Lines[0].Text));
    }

    [Fact]
    public void ATableGetsRowsOfOneLengthWithinTheLimits()
    {
        var rows = Enumerable.Range(0, 30).Select(i => Enumerable.Repeat("x", i % 9).ToImmutableList()).ToImmutableList();
        var table = Rules.Trim(new Piece("g", Kind.Table, "Big", Rows: rows));

        Assert.Equal(Rules.MostRows, table.Rows.Count);
        Assert.All(table.Rows, r => Assert.Equal(Rules.MostColumns, r.Count));
    }

    [Theory]
    [InlineData("Be nice。How many？", "Be nice. How many?")]
    [InlineData("好的，星期四。", "好的，星期四。")]
    public void ChineseMarksStayOnlyInChinese(string heard, string expected) =>
        Assert.Equal(expected, Talk.Between("Anna").Says("Anna", heard).Lines[0].Text);
}
