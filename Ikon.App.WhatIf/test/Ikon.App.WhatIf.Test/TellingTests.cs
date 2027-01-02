public class TellingTests
{
    private static readonly IReadOnlyList<Fact> Known = [new("gain", "", "€1,200"), new("then_lost", "", "310")];

    [Theory]
    [InlineData("You keep {gain} more, and {then_lost} people still leave.", "You keep €1,200 more, and 310 people still leave.")]
    [InlineData("At 5 euros one of the lines gets shorter.", "At 5 euros one of the lines gets shorter.")]
    [InlineData("Saat {gain} enemmän.", "Saat €1,200 enemmän.")]
    public void Numbers_come_from_the_simulation_or_from_the_person(string written, string shown) => Assert.Equal((shown, null), Telling.Fill(written, Known, "What if I raise the price to 5 euros"));

    [Theory]
    [InlineData("You keep €1,200 more.")]
    [InlineData("You keep {gain} more, about 10% of it all.")]
    [InlineData("It doubles what you earn.")]
    [InlineData("Jono on puolet lyhyempi.")]
    [InlineData("Three people more an hour: {gain}.")]
    [InlineData("You keep {profit} more.")]
    [InlineData("You keep {Gain} more.")]
    [InlineData("You keep {gain more.")]
    [InlineData("You keep {gain} more. The line gets shorter.")]
    [InlineData("You keep {gain} more at 5 euros, and {then_lost} people still leave.")]
    [InlineData("Du får ٣ mer.")]
    [InlineData("")]
    public void A_text_with_a_number_of_its_own_is_refused(string written)
    {
        var (text, problem) = Telling.Fill(written, Known, "What if I raise the price to 5 euros");
        Assert.Null(text);
        Assert.NotNull(problem);
    }

    [Fact]
    public void Every_sentence_the_app_writes_itself_has_its_numbers_from_the_season()
    {
        var kiosk = Given.Kiosk();
        var now = Simulator.Run(kiosk, 1);
        var then = Simulator.Run(new Change.OfDial(Dial.Staff, How.Set, 1, Basis.Said).Apply(kiosk), 1);
        Assert.Contains(kiosk.Money.Round(Math.Abs(then.Ledger.Result - now.Ledger.Result)), Telling.Plain(kiosk, now, then), StringComparison.Ordinal);
        Assert.Contains($"{Words.Number(then.Lost - now.Lost)} more ", Telling.Plain(kiosk, now, then), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Explained.No, false, "", Unsaid.TryAgain)]
    [InlineData(Explained.TooLate, false, "", Unsaid.TryAgain)]
    [InlineData(Explained.No, false, "Live music can’t be shown.", Unsaid.ShowNote)]
    [InlineData(Explained.No, true, "", Unsaid.Nothing)]
    [InlineData(Explained.Yes, false, "", Unsaid.Nothing)]
    public void A_question_never_ends_in_silence(Explained explained, bool hasChange, string cannot, Unsaid what) => Assert.Equal(what, Telling.Without(explained, hasChange, cannot));

    [Theory]
    [InlineData(Mode.Stays, 1, "person ")]
    [InlineData(Mode.Counter, 2, "people ")]
    [InlineData(Mode.Orders, 1, "order ")]
    [InlineData(Mode.Orders, 0, "orders ")]
    public void One_is_one(Mode mode, long count, string who) => Assert.StartsWith(who, Words.LostOnes(mode, count), StringComparison.Ordinal);

    [Fact]
    public void A_question_about_months_has_its_answer_and_an_amount_nobody_said_is_called_a_guess()
    {
        var kiosk = Given.Kiosk();
        var result = Simulator.Run(kiosk, 1);
        var best = result.Days.GroupBy(d => d.Date.Month).Max(m => m.Sum(d => d.Till));
        Assert.Contains(Facts.Of(kiosk, result), f => f.Name == "now_best_month" && f.Text == kiosk.Money.Round(best));
        Assert.EndsWith("(guess)", new WhatIf([new Change.OfDial(Dial.Visitors, How.Times, 0.8, Basis.Guess)]).Say(kiosk), StringComparison.Ordinal);
        Assert.False(new WhatIf([new Change.OfDial(Dial.Visitors, How.Times, 0.8, Basis.Said)]).Say(kiosk).Contains("guess", StringComparison.Ordinal));
    }
}
