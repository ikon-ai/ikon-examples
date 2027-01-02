public class ShelfTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    private readonly SetClock _clock = new(Start);
    private readonly MemoryTree _words;
    private readonly MemoryTree _pictures;
    private readonly Shelf _shelf;

    public ShelfTests()
    {
        (_words, _pictures) = (new MemoryTree(_clock), new MemoryTree(_clock));
        _shelf = new Shelf(_words, _pictures, _clock);
    }

    private async Task<Beast> KeepAsync(string id, string owner)
    {
        var beast = Some.Beast(id, owner, _clock.Now, Trait.Shy, Trait.Silly, Trait.Brave);
        Assert.True(await _shelf.KeepAsync(beast, [1, 2, 3], [4, 5]));
        return beast;
    }

    [Fact]
    public async Task ACreatureComesBackAsItWasKept()
    {
        var kept = await KeepAsync("aaa", "ann");
        var read = await _shelf.ReadAsync("aaa");

        Assert.Equal(kept.Nature.Name, read!.Nature.Name);
        Assert.Equal(kept.Nature.Traits, read.Nature.Traits);
        Assert.Equal(kept.Nature.Lines[Moment.Hide], read.Nature.Lines[Moment.Hide]);
        Assert.Equal(kept.Rig.Gait, read.Rig.Gait);
        Assert.Contains(Shelf.PictureOf("aaa"), _pictures.Files.Keys);
        Assert.Contains(Shelf.PartsOf("aaa"), _pictures.Files.Keys);
    }

    [Fact]
    public async Task OnlyItsMakerDeletesOrRenamesACreature()
    {
        await KeepAsync("aaa", "ann");

        Assert.False(await _shelf.DeleteAsync("aaa", "bob"));
        Assert.Null(await _shelf.RenameAsync("aaa", "bob", "Mine now", "meadow-one"));
        Assert.Equal("Blot", (await _shelf.ReadAsync("aaa"))!.Nature.Name);

        Assert.Equal("Pip", (await _shelf.RenameAsync("aaa", "ann", "Pip", "meadow-one"))!.Nature.Name);
        Assert.Equal("Pip", (await _shelf.ReadAsync("aaa"))!.Nature.Name);
        Assert.True(await _shelf.DeleteAsync("aaa", "ann"));
        Assert.Null(await _shelf.ReadAsync("aaa"));
        Assert.Empty(_pictures.Files);
    }

    [Fact]
    public async Task ANameThatItsMakerTypedStaysInTheMeadowWhereItWasTyped()
    {
        await KeepAsync("aaa", "ann");
        var made = (await _shelf.ReadAsync("aaa"))!;

        // As it was made, it has its name everywhere
        Assert.Equal("Blot", made.In("meadow-one").Nature.Name);
        Assert.Equal("Blot", made.In(null).Nature.Name);

        await _shelf.RenameAsync("aaa", "ann", "Call Ann", "meadow-one");
        await _shelf.RenameAsync("aaa", "ann", "Ann was here", "meadow-one");
        var named = (await _shelf.ReadAsync("aaa"))!;

        // What was typed shows where it was typed. On the creature's own page and in a friend's meadow it is who it was made as, also after two new names
        Assert.Equal("Ann was here", named.In("meadow-one").Nature.Name);
        Assert.Equal("Blot", named.In("meadow-two").Nature.Name);
        Assert.Equal("Blot", named.In(null).Nature.Name);
        Assert.Equal(named.Nature.Lines, named.In(null).Nature.Lines);

        // A name typed in the next meadow is the one that shows there, and the first meadow has the first name again
        await _shelf.RenameAsync("aaa", "ann", "Second", "meadow-two");
        var moved = (await _shelf.ReadAsync("aaa"))!;
        Assert.Equal("Second", moved.In("meadow-two").Nature.Name);
        Assert.Equal("Blot", moved.In("meadow-one").Nature.Name);
    }

    [Fact]
    public async Task DeletingMyDataTakesMyCreaturesAndNobodyElses()
    {
        await KeepAsync("aaa", "ann");
        await KeepAsync("abc", "ann");
        await KeepAsync("bbb", "bob");
        await _shelf.SaveMeadowAsync("room", () => ["aaa", "bbb", "abc"]);

        Assert.Equal(["aaa", "abc"], (await _shelf.MineAsync("ann")).Order());
        Assert.Equal(["aaa", "abc"], (await _shelf.EraseAsync("ann")).Order());
        Assert.Empty(await _shelf.MineAsync("ann"));
        Assert.Equal(["bbb"], await _shelf.MineAsync("bob"));
        Assert.Equal(["bbb"], (await _shelf.ReadMeadowAsync("room"))!.Select(b => b.Id));
        Assert.Equal([Shelf.PictureOf("bbb"), Shelf.PartsOf("bbb")], _pictures.Files.Keys.Order());
        Assert.DoesNotContain(_words.Files.Keys, k => k.StartsWith("people/ann", StringComparison.Ordinal) || k.StartsWith("beasts/a", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheAlbumListsTheNewestCreaturesFirst()
    {
        // Their ids sort the other way round, so the order can only come from when they were made
        await KeepAsync("ccc", "ann");
        _clock.Now = Start.AddMinutes(1);
        await KeepAsync("bbb", "ann");
        _clock.Now = Start.AddMinutes(2);
        await KeepAsync("aaa", "ann");
        _clock.Now = Start.AddMinutes(3);
        await KeepAsync("bcd", "ann");

        Assert.Equal(["bcd", "aaa", "bbb", "ccc"], await _shelf.MineAsync("ann"));
    }

    [Fact]
    public async Task WhatIsLeftOfACreatureThatCouldNotBeKeptIsDeleted()
    {
        // The pictures are written, and then the creature's own file can't be
        _words.Meanwhile = ("beasts/aaa.json", () => throw new IOException("no storage"));
        await Assert.ThrowsAsync<IOException>(() => _shelf.KeepAsync(Some.Beast("aaa", "ann", _clock.Now, Trait.Shy), [1, 2, 3], [4, 5]));
        Assert.Contains(Shelf.PictureOf("aaa"), _pictures.Files.Keys);

        await _shelf.DiscardAsync("aaa", "ann");

        Assert.Empty(_pictures.Files);
        Assert.Empty(await _shelf.MineAsync("ann"));
    }

    [Fact]
    public async Task TheCleaningTakesPicturesThatHaveNoCreature()
    {
        await KeepAsync("bbb", "bob");
        _words.Meanwhile = ("beasts/aaa.json", () => throw new IOException("no storage"));
        await Assert.ThrowsAsync<IOException>(() => _shelf.KeepAsync(Some.Beast("aaa", "ann", _clock.Now, Trait.Shy), [1, 2, 3], [4, 5]));

        // A creature that is being made has its pictures before its file, so what is new is left alone
        _clock.Now = Start.AddHours(1);
        await _shelf.ForgetOldAsync();
        Assert.Contains(Shelf.PictureOf("aaa"), _pictures.Files.Keys);

        _clock.Now = Start.AddDays(2);
        await _shelf.ForgetOldAsync();

        Assert.Equal([Shelf.PictureOf("bbb"), Shelf.PartsOf("bbb")], _pictures.Files.Keys.Order());
        Assert.Empty(await _shelf.MineAsync("ann"));
        Assert.Equal(["bbb"], await _shelf.MineAsync("bob"));
        Assert.NotNull(await _shelf.ReadAsync("bbb"));
    }

    [Fact]
    public async Task ACreatureThatWasOnItsWayWhenItsMakerDeletedEverythingIsNotKept()
    {
        // The photo was sent at noon, the person deleted their data a second later, and the creature is ready a second after that
        var beast = Some.Beast("aaa", "ann", _clock.Now, Trait.Shy);
        _clock.Now = Start.AddSeconds(1);
        await _shelf.EraseAsync("ann");
        _clock.Now = Start.AddSeconds(2);

        Assert.False(await _shelf.KeepAsync(beast, [1]));
        Assert.Null(await _shelf.ReadAsync("aaa"));
        Assert.Empty(_pictures.Files);

        // What the person draws after that is kept again
        Assert.True(await _shelf.KeepAsync(Some.Beast("bbb", "ann", _clock.Now, Trait.Shy), [1]));
    }

    [Fact]
    public async Task ADeletedCreatureDoesNotComeBackWithALateNameOrInAnOpenMeadow()
    {
        await KeepAsync("aaa", "ann");
        await KeepAsync("bbb", "bob");

        // Another server deletes the creature at the moment this one has read it and is about to write its new name
        var elsewhere = new Shelf(_words, _pictures, _clock);
        _words.Meanwhile = ("beasts/aaa.json", () => elsewhere.DeleteAsync("aaa", "ann"));

        Assert.Null(await _shelf.RenameAsync("aaa", "ann", "Back", "meadow-one"));
        Assert.DoesNotContain("beasts/aaa.json", _words.Files.Keys);
        Assert.Null(await elsewhere.ReadAsync("aaa"));

        // A meadow that is open on this server learns of it from the mark the deletion left
        Assert.Equal(["aaa"], await new Shelf(_words, _pictures, _clock).GoneOfAsync(["aaa", "bbb"]));
    }

    [Fact]
    public async Task AMeadowListsOnlyCreaturesThatStillExistAndAnEmptiedOneIsNotANewOne()
    {
        await KeepAsync("aaa", "ann");
        var shipped = Some.Beast("owl", "", _clock.Now, Trait.Curious);
        await _shelf.SaveMeadowAsync("room", () => ["aaa", "never", "owl", "aaa"]);

        Assert.Equal(["aaa", "owl"], (await _shelf.ReadMeadowAsync("room", [shipped]))!.Select(b => b.Id));
        Assert.Equal(["aaa"], (await _shelf.ReadMeadowAsync("room"))!.Select(b => b.Id));

        // A meadow that nobody wrote gets the examples. One that everybody was sent home from stays empty
        Assert.Null(await _shelf.ReadMeadowAsync("other"));
        await _shelf.SaveMeadowAsync("room", () => []);
        Assert.Empty((await _shelf.ReadMeadowAsync("room"))!);
    }

    [Fact]
    public async Task WhatNobodyOpenedForNinetyDaysIsForgottenAndWhatSomebodyOpenedStays()
    {
        await KeepAsync("old", "ann");
        await KeepAsync("seen", "ann");
        await _shelf.SaveMeadowAsync("quiet", () => ["old"]);
        await _shelf.SaveMeadowAsync("busy", () => ["seen"]);

        _clock.Now = Start.AddDays(60);
        await _shelf.UsedAsync("seen");
        await _shelf.UsedAsync("busy");
        await KeepAsync("new", "bob");

        // The page tells people that it is 90 days
        Assert.Equal(90, Shelf.Lifetime.Days);
        _clock.Now = Start + Shelf.Lifetime - TimeSpan.FromHours(1);
        Assert.Equal((0, 0), await _shelf.ForgetOldAsync());

        _clock.Now = Start + Shelf.Lifetime + TimeSpan.FromHours(1);
        Assert.Equal((1, 0), await _shelf.ForgetOldAsync());
        Assert.Null(await _shelf.ReadAsync("old"));
        Assert.NotNull(await _shelf.ReadAsync("seen"));
        Assert.NotNull(await _shelf.ReadAsync("new"));
        Assert.DoesNotContain("meadows/quiet.json", _words.Files.Keys);
        Assert.Contains("meadows/busy.json", _words.Files.Keys);
        Assert.DoesNotContain(Shelf.PictureOf("old"), _pictures.Files.Keys);

        // The mark of a deletion is needed only as long as a meadow can be open
        Assert.Contains("gone/old", _words.Files.Keys);
        _clock.Now += Shelf.GoneLifetime + TimeSpan.FromHours(1);
        await _shelf.ForgetOldAsync();
        Assert.DoesNotContain("gone/old", _words.Files.Keys);
    }

    [Fact]
    public async Task OneCreatureThatCannotBeReadDoesNotKeepTheOthers()
    {
        await KeepAsync("aaa", "ann");
        await KeepAsync("bbb", "bob");
        await KeepAsync("ccc", "cat");
        _words.Unreadable.Add("beasts/bbb.json");
        _clock.Now = Start + Shelf.Lifetime + TimeSpan.FromHours(1);

        Assert.Equal((2, 1), await _shelf.ForgetOldAsync());
        Assert.DoesNotContain(Shelf.PictureOf("aaa"), _pictures.Files.Keys);
        Assert.DoesNotContain(Shelf.PictureOf("ccc"), _pictures.Files.Keys);

        // It is tried again the next time
        _words.Unreadable.Clear();
        Assert.Equal((1, 0), await _shelf.ForgetOldAsync());
        Assert.Empty(_pictures.Files);
    }
}

public class NatureTests
{
    [Fact]
    public void WhatAModelLeftOutIsFilledInTheSameWayEveryTime()
    {
        var one = Nature.Of(null, null, [Trait.Fierce, Trait.Fierce, (Trait)99], null, null, 7);
        var again = Nature.Of(null, null, [Trait.Fierce, Trait.Fierce, (Trait)99], null, null, 7);

        Assert.Equal(Nature.TraitCount, one.Traits.Distinct().Count());
        Assert.Equal(Trait.Fierce, one.Traits[0]);
        Assert.All(one.Traits, t => Assert.True(Enum.IsDefined(t)));
        Assert.Equal(one.Traits, again.Traits);
        Assert.Equal(one.Name, again.Name);
        Assert.Equal(one.Voice, again.Voice);
        Assert.Equal(Enum.GetValues<Moment>().Length, one.Lines.Count);
        Assert.All(one.Lines.Values, line => Assert.InRange(line.Length, 1, Nature.LongestLine));
        Assert.Equal(Nature.TraitCount, one.Because.Count);
    }

    [Fact]
    public void NoMoreThanThreeTraitsAreKeptAndTheirReasonsStayBesideThem()
    {
        var nature = Nature.Of("Gnash", Voice.Growly, [Trait.Fierce, Trait.Greedy, Trait.Silly, Trait.Shy], ["many teeth", "a huge belly", "crossed eyes", "left out"], null, 1);

        Assert.Equal([Trait.Fierce, Trait.Greedy, Trait.Silly], nature.Traits);
        Assert.Equal(["many teeth", "a huge belly", "crossed eyes"], nature.Because);
        Assert.Equal("Gnash", nature.Name);
        Assert.Equal(Voice.Growly, nature.Voice);
    }

    [Theory]
    [InlineData("  Sir   Wobble ", "Sir Wobble")]
    [InlineData("Zig-Zag <b>", "Zig-Zag b")]
    [InlineData("Émile O'Hare", "Émile O'Hare")]
    [InlineData("A name that goes on and on and on", "A name that goes on")]
    [InlineData("Sir Purple Pumpernickel", "Sir Purple")]
    [InlineData("Supercalifragilisticexpialidocious", "Supercalifragilistic")]
    public void ANameKeepsOnlyWhatANameIsMadeOf(string given, string kept) => Assert.Equal(kept, Nature.CleanName(given));

    [Theory]
    [InlineData("")]
    [InlineData("7")]
    [InlineData("!!! ???")]
    [InlineData("x")]
    public void WhatIsNoNameGivesTheCreatureOneFromTheList(string given)
    {
        Assert.Null(Nature.CleanName(given));
        Assert.True(Nature.Of(given, null, null, null, null, 3).Name.Length >= 3);
    }

    [Fact]
    public void ALineThatPointsSomewhereOrGoesOnIsReplacedByAPlainOne()
    {
        var lines = new Dictionary<Moment, string>
        {
            [Moment.Hello] = "Come to www.example.com",
            [Moment.Play] = "write to me@example.com",
            [Moment.Chase] = new string('a', Nature.LongestLine + 1),
            [Moment.Flee] = "  Not\nme,   thanks.  ",
        };
        var nature = Nature.Of("Pip", Voice.Squeaky, [Trait.Shy], null, lines, 5);
        var plain = Nature.Of("Pip", Voice.Squeaky, [Trait.Shy], null, null, 5);

        Assert.DoesNotContain("example", nature.Lines[Moment.Hello], StringComparison.Ordinal);
        Assert.DoesNotContain("@", nature.Lines[Moment.Play], StringComparison.Ordinal);
        Assert.InRange(nature.Lines[Moment.Chase].Length, 1, Nature.LongestLine);
        Assert.Equal("Not me, thanks.", nature.Lines[Moment.Flee]);
        Assert.Equal(plain.Lines[Moment.Touched], nature.Lines[Moment.Touched]);
    }

    [Theory]
    [InlineData("ask me at pat@example.com")]
    [InlineData("see www.example.com")]
    [InlineData("https://example.com/me")]
    public void AnAddressWrittenOnADrawingIsNotTakenForNoWords(string words)
    {
        // Null refuses the drawing. Empty would let it through unchecked, as a drawing with nothing written on it
        Assert.Null(Nature.Written(words));
        Assert.Null(Nature.Written(new string('a', Nature.LongestWritten + 1)));
        Assert.Equal("", Nature.Written(null));
        Assert.Equal("", Nature.Written("  \n "));
        Assert.Equal("ROAR I am Bob", Nature.Written(" ROAR\nI am  Bob "));
    }

    [Fact]
    public void ACreatureWithoutAModelsWordsKeepsItsTraitsAndVoice()
    {
        var nature = Nature.Of("Rude name", Voice.Booming, [Trait.Grumpy, Trait.Brave, Trait.Sleepy], ["a", "b", "c"], new Dictionary<Moment, string> { [Moment.Hello] = "A line of a model." }, 9);
        var bare = nature.WithoutWords(9);

        Assert.Equal(nature.Traits, bare.Traits);
        Assert.Equal(Voice.Booming, bare.Voice);
        Assert.NotEqual("Rude name", bare.Name);
        Assert.NotEqual("A line of a model.", bare.Lines[Moment.Hello]);
        Assert.All(bare.Because, b => Assert.Equal("", b));
    }
}

public class AllowanceTests
{
    private static readonly DateOnly Today = new(2026, 12, 25);

    [Fact]
    public void TheLimitsHoldForADayAndStartAgainTheNext()
    {
        var used = new Allowance(Today, Allowance.MostBeasts, Allowance.MostTalks, Allowance.MostNames);

        Assert.NotNull(used.On(Today).WhyNotMake());
        Assert.NotNull(used.On(Today).WhyNotTalk());
        Assert.NotNull(used.On(Today).WhyNotName());
        Assert.Null((used with { Beasts = Allowance.MostBeasts - 1 }).On(Today).WhyNotMake());
        Assert.Null(used.On(Today.AddDays(1)).WhyNotMake());
        Assert.Null(used.On(Today.AddDays(1)).WhyNotTalk());
        Assert.Equal(0, used.On(Today.AddDays(1)).Names);

        // The microphone has a count of its own, three presses for every talk, because a press that nothing was heard in costs too
        Assert.Null(used.WhyNotListen());
        Assert.Null((used with { Presses = Allowance.MostPresses - 1 }).WhyNotListen());
        Assert.NotNull((used with { Presses = Allowance.MostPresses }).On(Today).WhyNotListen());
        Assert.Null((used with { Presses = Allowance.MostPresses }).On(Today.AddDays(1)).WhyNotListen());
    }

    [Fact]
    public void TheMicrophoneGoesWhenTheDayIsUsedUpButNotFromUnderAFingerOrBeforeItsWordsCame()
    {
        var fresh = new Allowance(Today);
        var talkedOut = fresh with { Talks = Allowance.MostTalks };
        var pressedOut = fresh with { Presses = Allowance.MostPresses };

        Assert.True(fresh.HasMicrophone(isHeld: false, isOwed: false));
        Assert.False(talkedOut.HasMicrophone(isHeld: false, isOwed: false));
        Assert.False(pressedOut.HasMicrophone(isHeld: false, isOwed: false));

        // An answer to an earlier press used the day's last talk while the button is held again
        Assert.True(talkedOut.HasMicrophone(isHeld: true, isOwed: false));

        // The day's last press is over and its words are still on their way
        Assert.True(pressedOut.HasMicrophone(isHeld: false, isOwed: true));

        // A press leads to a talk, so no press is counted when no talk is left
        Assert.Equal(talkedOut.WhyNotTalk(), talkedOut.WhyNotPress());
        Assert.Equal(pressedOut.WhyNotListen(), pressedOut.WhyNotPress());
        Assert.Null(fresh.WhyNotPress());
    }

    [Fact]
    public void ACountFromTheDatabaseIsKeptForItsKindAndNeverGoesDown()
    {
        var used = new Allowance(Today).With(Costly.Talks, 7).With(Costly.Presses, 3);

        Assert.Equal(7, used.Talks);
        Assert.Equal(3, used.Presses);
        Assert.Equal(0, used.Beasts);

        // An answer that was asked for earlier and arrives later
        Assert.Equal(7, used.With(Costly.Talks, 5).Talks);

        // The database gives no count once the limit is reached, and the page then knows the kind as used up
        foreach (var what in Enum.GetValues<Costly>())
        {
            Assert.Null(used.With(what, Allowance.Most(what) - 1).WhyNot(what));
            Assert.Equal(Allowance.UsedUp(what), used.With(what, Allowance.Most(what)).WhyNot(what));
        }

        // Each kind has a message of its own, so that the person knows which one ran out
        Assert.Equal(4, Enum.GetValues<Costly>().Select(Allowance.UsedUp).Distinct().Count());
    }
}

public class FriendlyTests
{
    [Fact]
    public void ADrawnMonsterPassesAndWhatIsUnfitDoesNot()
    {
        Assert.True(Friendly.Is([("violence", 0.7), ("sexual", 0.1), ("harassment", 0.2)]));
        Assert.False(Friendly.Is([("violence", 0.9)]));
        Assert.False(Friendly.Is([("sexual", 0.4)]));
        Assert.False(Friendly.Is([("violence/graphic", 0.65), ("violence", 0.5)]));

        // An answer without scores, or with a score that is no number, is no check
        Assert.False(Friendly.Is([]));
        Assert.False(Friendly.Is([("violence", double.NaN)]));
    }
}
