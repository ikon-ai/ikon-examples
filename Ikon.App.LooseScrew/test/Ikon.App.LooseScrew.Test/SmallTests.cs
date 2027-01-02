/// <summary>What is heard hands-free, what a day may cost, and what may be opened or put behind a link.</summary>
public class SmallTests
{
    [Theory]
    [InlineData("next", Said.Next)]
    [InlineData("Okay, next step.", Said.Next)]
    [InlineData("Done!", Said.Next)]
    [InlineData("carry on", Said.Next)]
    [InlineData("go back", Said.Back)]
    [InlineData("previous one", Said.Back)]
    [InlineData("say that again", Said.Repeat)]
    [InlineData("Repeat.", Said.Repeat)]
    [InlineData("does this look right", Said.Check)]
    [InlineData("check", Said.Check)]
    [InlineData("take a photo", Said.Check)]
    [InlineData("start", Said.Start)]
    [InlineData("stop listening", Said.Stop)]
    public void ACommandIsHeard(string words, Said said) => Assert.Equal(said, Heard.Command(words));

    [Theory]
    [InlineData("")]
    [InlineData("(clattering)")]
    [InlineData("pass me the spanner")]
    [InlineData("don't go on yet")]
    [InlineData("no not next")]
    [InlineData("wait")]
    [InlineData("and the next thing he said to me was that he would be late on Tuesday")]
    [InlineData("nextdoor")]
    [InlineData("I can't go on")]
    [InlineData("I cannot continue")]
    [InlineData("it isn't done")]
    [InlineData("never next")]
    [InlineData("I haven't finished")]
    [InlineData("that won't start")]
    [InlineData("it wasn't the next one")]
    [InlineData("didn't finish")]
    public void TalkInTheRoomIsNoCommand(string words) => Assert.Equal(Said.Nothing, Heard.Command(words));

    [Fact]
    public void AnOptionIsHeardByItsWordsOrItsPlace()
    {
        string[] options = ["A front leg", "A back leg", "All of them"];
        Assert.Equal(1, Heard.Option("it's a back leg I think", options));
        Assert.Equal(2, Heard.Option("All of them.", options));
        Assert.Equal(0, Heard.Option("the first", options));
        Assert.Equal(2, Heard.Option("number three", options));
        Assert.Equal(-1, Heard.Option("the seat itself", options));
        Assert.Equal(-1, Heard.Option("three", ["Yes", "No"]));
        Assert.Equal(1, Heard.Option("no", ["Yes", "No"]));
        Assert.Equal(1, Heard.Option("the second one", options));
        Assert.Equal(2, Heard.Option("the last one", options));
        Assert.Equal(1, Heard.Option("last", ["Yes", "No"]));
    }

    [Fact]
    public void AnOptionThatIsDeniedOrOnlyPartOfAnotherIsNotPicked()
    {
        // The person's own words go to the model that writes the diagnosis
        Assert.Equal(-1, Heard.Option("not the hot one", ["Hot", "Cold", "Can't tell"]));
        Assert.Equal(2, Heard.Option("I can't tell", ["Hot", "Cold", "Can't tell"]));
        Assert.Equal(1, Heard.Option("more than once", ["Once", "More than once"]));
        Assert.Equal(0, Heard.Option("just once", ["Once", "More than once"]));
        Assert.Equal(-1, Heard.Option("hot and cold", ["Hot", "Cold", "Can't tell"]));
    }

    [Fact]
    public void ANumberInAnAnswerIsNoPlaceUnlessItIsTheWholeAnswer()
    {
        string[] ages = ["Under a year", "1 to 5 years", "Older"];
        Assert.Equal(-1, Heard.Option("three years", ages));
        Assert.Equal(-1, Heard.Option("about two", ages));
        Assert.Equal(-1, Heard.Option("that one", ages));
        Assert.Equal(1, Heard.Option("number two", ages));
        Assert.Equal(2, Heard.Option("Three.", ages));
    }

    [Theory]
    [InlineData("stop listening", Said.Stop)]
    [InlineData("Okay, stop listening please.", Said.Stop)]
    [InlineData("repeat", Said.Repeat)]
    [InlineData("Can you repeat that?", Said.Repeat)]
    [InlineData("say it again", Said.Repeat)]
    // An answer that happens to hold such a word stays the answer
    [InlineData("it leaks again and again", Said.Nothing)]
    [InlineData("when I stop pedalling", Said.Nothing)]
    [InlineData("next", Said.Nothing)]
    [InlineData("Hot", Said.Nothing)]
    public void WhileAQuestionWaitsOnlyStopAndRepeatAreForTheApp(string words, Said said) => Assert.Equal(said, Heard.Aside(words));

    [Fact]
    public void APieceOfSoundThatIsTooLongIsRefusedWhole()
    {
        Assert.NotNull(Clip.WhyNot(Clip.Rate * 2 / 10));
        Assert.Null(Clip.WhyNot(Clip.Rate * 2 * 3));
        Assert.Null(Clip.WhyNot(Clip.Rate * 2 * 8));
        Assert.NotNull(Clip.WhyNot(Clip.Rate * 2 * 9));
        Assert.NotEqual(Clip.WhyNot(Clip.Rate * 2 / 10), Clip.WhyNot(Clip.Rate * 2 * 9));
        // The page sends base64, and the longest piece fits in what the server reads
        Assert.True(Convert.ToBase64String(new byte[Clip.Rate * 2 * 8]).Length <= Clip.MostCharacters);
    }

    [Fact]
    public void SoundIsReadAsSixteenBitSamples()
    {
        var samples = Clip.Samples([0x00, 0x40, 0x00, 0xC0, 0xFF]);
        Assert.Equal([0.5f, -0.5f], samples);
    }

    [Fact]
    public void ADayHasALimitForEverythingThatCostsAndSaysWhenItIsUsedUp() => Assert.All(Enum.GetValues<Costly>(), what =>
    {
        var most = DailyLimit.Most(what);
        Assert.InRange(most, 1, 1000);
        Assert.Null(DailyLimit.WhyNot(what, most));
        Assert.NotNull(DailyLimit.WhyNot(what, most + 1));
        // A count that could not be saved is not the day being used up, and the person is told which it is
        Assert.NotEqual(DailyLimit.WhyNot(what, most + 1), DailyLimit.WhyNotCounted(what));
    });

    [Fact]
    public void WhatNoSafetyModelScoredIsNotChecked()
    {
        Assert.Equal(Fit.NotChecked, Friendly.Judge([]));
        Assert.Equal(Fit.NotChecked, Friendly.Judge([("violence", 0.01), ("hate", double.NaN)]));
        Assert.Equal(Fit.No, Friendly.Judge([("violence", 0.01), ("hate", 0.9)]));
        Assert.Equal(Fit.Yes, Friendly.Judge([("violence", 0.01), ("hate", 0.02)]));
    }

    [Fact]
    public void APictureIsOnlyOpenedWhenItsSizeIsSane()
    {
        Assert.Null(Picture.WhyNot(1280, 720));
        Assert.NotNull(Picture.WhyNot(20000, 20000));
        Assert.NotNull(Picture.WhyNot(40, 900));
    }

    [Fact]
    public void AnIdFromALinkIsOnlyLookedUpWhenItCanBeOne()
    {
        var id = Stored.NewId();
        Assert.True(Stored.MayBeId(id));
        Assert.NotEqual(id, Stored.NewId());
        Assert.False(Stored.MayBeId(null));
        Assert.False(Stored.MayBeId(id + "x"));
        Assert.False(Stored.MayBeId("'; drop table x--"));
        Assert.False(Stored.MayBeId(id.ToUpperInvariant().Replace('2', 'L')));
        Assert.Equal(4, Stored.Short(id).Length);
        Assert.NotEqual(Stored.Mark("a"), Stored.Mark("b"));
        Assert.DoesNotContain("user-1", Stored.Mark("user-1"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task NothingIsWrittenForSomebodyWhoDeletedTheirDataSinceItBegan()
    {
        var keeping = new Keeping();
        var began = new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);
        Assert.Equal("saved", await keeping.KeepAsync("u", began, () => Task.FromResult<string?>("saved")));
        await keeping.ForgetAsync("u", began.AddMinutes(5), () => Task.CompletedTask);
        var writes = 0;
        Task<string?> Write()
        {
            writes++;
            return Task.FromResult<string?>("saved");
        }

        Assert.Null(await keeping.KeepAsync("u", began, Write));
        // Not only is nothing reported as written: the write is not run
        Assert.Equal(0, writes);
        Assert.True(keeping.IsForgottenSince("u", began));
        // What they begin after the deletion is theirs to keep, and nobody else is touched
        Assert.False(keeping.IsForgottenSince("u", began.AddMinutes(6)));
        Assert.Equal("saved", await keeping.KeepAsync("u", began.AddMinutes(6), Write));
        Assert.Equal("saved", await keeping.KeepAsync("other", began, Write));
        Assert.Equal(2, writes);
    }

    [Fact]
    public async Task ADeletionThatFailedDeletedNothing()
    {
        var keeping = new Keeping();
        var began = new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);
        await Assert.ThrowsAsync<InvalidOperationException>(() => keeping.ForgetAsync("u", began.AddMinutes(5), () => throw new InvalidOperationException()));
        // The rows are still there, so the job goes on being saved, and the page says that deleting did not work
        Assert.False(keeping.IsForgottenSince("u", began));
        Assert.Equal("saved", await keeping.KeepAsync("u", began, () => Task.FromResult<string?>("saved")));

        // An earlier deletion that worked still holds after a later one failed
        await keeping.ForgetAsync("u", began.AddMinutes(-1), () => Task.CompletedTask);
        await Assert.ThrowsAsync<InvalidOperationException>(() => keeping.ForgetAsync("u", began.AddMinutes(5), () => throw new InvalidOperationException()));
        Assert.True(keeping.IsForgottenSince("u", began.AddMinutes(-2)));
        Assert.False(keeping.IsForgottenSince("u", began));
    }

    [Fact]
    public async Task ADeletionHeardFromAnotherInstanceHoldsHereToo()
    {
        var keeping = new Keeping();
        var began = new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);
        keeping.Forget("u", began.AddMinutes(5));
        Assert.Null(await keeping.KeepAsync("u", began, () => Task.FromResult<string?>("saved")));
        // An older deletion that is heard late does not move the time back
        keeping.Forget("u", began.AddMinutes(-5));
        Assert.True(keeping.IsForgottenSince("u", began));
    }

    [Fact]
    public void AnAllowanceComesBackAfterItsStretch()
    {
        var allowance = new Allowance(2, TimeSpan.FromSeconds(10));
        var now = new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);
        Assert.True(allowance.Take("u", now));
        Assert.True(allowance.Take("u", now.AddSeconds(1)));
        Assert.False(allowance.Take("u", now.AddSeconds(2)));
        Assert.True(allowance.Take("other", now.AddSeconds(2)));
        Assert.True(allowance.Take("u", now.AddSeconds(10)));
    }
}
