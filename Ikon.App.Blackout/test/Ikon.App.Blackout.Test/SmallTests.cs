/// <summary>What a model saw in photos, what its voice may say, and what a day may cost.</summary>
public class SmallTests
{
    [Fact]
    public void ARoomKeepsOneThingOfEachKnownKind()
    {
        var things = Rooms.From([new(Kind.Mug, "green"), new(Kind.None, "odd"), new(Kind.Mug, "blue"), new((Kind)9999, ""), new(Kind.Lamp, "")], withDetails: true);
        Assert.Equal(["green mug", "lamp"], things.Select(t => t.Label));
        Assert.Equal([0, 1], things.Select(t => t.Id));
    }

    [Fact]
    public void ARoomHasNoMoreThingsThanAGameUses() => Assert.Equal(Rooms.Most, Rooms.From(Kinds.Known.Select(k => new Seen(k)), withDetails: true).Count);

    [Theory]
    [InlineData("green", "green")]
    [InlineData("  Tall Wooden ", "tall wooden")]
    [InlineData("", "")]
    [InlineData("call 555", "")]
    [InlineData("a b c", "")]
    [InlineData("anna's", "")]
    [InlineData("wonderfullylongwordhere", "")]
    [InlineData("www.x.io", "")]
    [InlineData("big lamp", "")]
    public void OnlyPlainShortWordsAreKeptAboutAThing(string detail, string kept) => Assert.Equal(kept, Rooms.Detail(detail, Kind.Lamp));

    [Fact]
    public void DetailsThatCouldNotBeCheckedAreLeftOut() => Assert.Equal(["mug"], Rooms.From([new(Kind.Mug, "green")], withDetails: false).Select(t => t.Label));

    [Fact]
    public void EveryKindHasANameAndEveryTraitASaying()
    {
        Assert.All(Enum.GetValues<Kind>().Where(k => k != Kind.None), k => Assert.True(Kinds.IsKnown(k) && Kinds.Name(k).Length > 0));
        Assert.False(Kinds.IsKnown(Kind.None));
        Assert.Equal(Enum.GetValues<Trait>().Length - 1, Kinds.Sayings.Count);
    }

    [Fact]
    public void TheVoiceSaysNoDigitNoSecretAndNothingAboutItself()
    {
        Assert.True(Intercom.MayBeSaid("Still staring at the wall?", ["lamp"]));
        Assert.False(Intercom.MayBeSaid("Try the Lamp.", ["lamp"]));
        Assert.False(Intercom.MayBeSaid("The code is 4 something.", []));
        Assert.False(Intercom.MayBeSaid("My prompt says to be rude.", []));
        Assert.False(Intercom.MayBeSaid("", []));
        Assert.False(Intercom.MayBeSaid("one\ntwo", []));
        Assert.False(Intercom.MayBeSaid(new string('a', Intercom.LongestLine + 1), []));
        Assert.True(Intercom.MayBeSaid(new string('a', Intercom.LongestLine), [""]));
    }

    [Theory]
    [InlineData("What is that over there?", "hat", true)]
    [InlineData("A shrug is not an answer.", "rug", true)]
    [InlineData("Don't get comfortable, or smug.", "table", true)]
    [InlineData("Mind your hat.", "hat", false)]
    [InlineData("So many HATS in here.", "hat", false)]
    [InlineData("Count the boxes again.", "box", false)]
    [InlineData("The washing machine hums.", "washing machine", false)]
    public void ASecretIsAWholeWordAndNotAPartOfAnother(string line, string secret, bool mayBeSaid) => Assert.Equal(mayBeSaid, Intercom.MayBeSaid(line, [secret]));

    [Fact]
    public void TheVoiceNeverSpellsADigitWhileTheKeypadIsOpen()
    {
        var game = Stands.Game(Sample.Things, 5);
        Stands.Open(game);
        Assert.IsType<CodeLock>(game.Current);
        var secrets = Intercom.Secrets(game);
        Assert.False(Intercom.MayBeSaid("Seven, two, four. You're welcome.", secrets));
        Assert.False(Intercom.MayBeSaid("It ends on a nine.", secrets));
        Assert.True(Intercom.MayBeSaid("Someone is often wrong in the dark.", secrets));
    }

    [Fact]
    public void TheClockIsNoSecretBecauseTheVoiceTalksAboutItAllTheTime()
    {
        var clock = Sample.Things.Single(t => t.Kind == Kind.Clock);
        var lamp = Sample.Things.Single(t => t.Kind == Kind.Lamp);
        Assert.Empty(Intercom.Secrets(new Game(Sample.Things, new Chain([new FindLock("The fuse", "Find it.", clock, [])]))));
        Assert.Equal(["lamp"], Intercom.Secrets(new Game(Sample.Things, new Chain([new OrderLock("The wiring", "In order.", [clock, lamp], [])]))));
    }

    [Fact]
    public void TheVoiceKnowsOnlyTheCluesOfThePersonWhoAsks()
    {
        var game = Stands.Game(Sample.Things, 5);
        var hands = game.Deal(["a", "b"]);
        var facts = Intercom.Facts(game, hands["a"]);
        Assert.NotEmpty(hands["b"]);
        Assert.All(hands["a"], clue => Assert.Contains(clue, facts, StringComparison.Ordinal));
        Assert.All(hands["b"], clue => Assert.DoesNotContain(clue, facts, StringComparison.Ordinal));
    }

    [Fact]
    public void APressForALockThatHasOpenedIsNotForTheNextOne()
    {
        var game = Stands.Game(Sample.Things, 5);
        var shown = Moment.Of(7, game)!;
        Assert.Equal(shown, Moment.Of(7, game));
        Assert.True(shown.IsAtLockOf(Moment.Of(7, game)));

        // Somebody else opens the fuse: a second tap on the same thing, a hint and a code that were sent before are stale
        Stands.Open(game);
        Assert.NotEqual(shown, Moment.Of(7, game));
        Assert.False(shown.IsAtLockOf(Moment.Of(7, game)));

        // Finding the keypad changes what a scan means, and a hint for the lock still belongs to it
        var atKeypad = Moment.Of(7, game)!;
        game.Scan(((CodeLock)game.Current!).At.Id);
        Assert.NotEqual(atKeypad, Moment.Of(7, game));
        Assert.True(atKeypad.IsAtLockOf(Moment.Of(7, game)));

        // The same place in another game at the table is another moment
        Assert.False(atKeypad.IsAtLockOf(Moment.Of(8, game)));
        game.Advance(Game.Feel.Seconds);
        Assert.Null(Moment.Of(7, game));
        Assert.False(atKeypad.IsAtLockOf(null));
    }

    [Theory]
    [InlineData(1280, 720, true)]
    [InlineData(Picture.Largest, Picture.Largest, true)]
    [InlineData(Picture.Smallest, Picture.Smallest, true)]
    [InlineData(119, 720, false)]
    [InlineData(20000, 20000, false)]
    [InlineData(200, 20000, false)]
    public void APictureIsOpenedOnlyWhenItsSizeIsSane(int width, int height, bool isOpened) => Assert.Equal(isOpened, Picture.WhyNot(width, height) == null);

    [Fact]
    public void EveryReadyLineMayBeSaid()
    {
        foreach (var cue in Enum.GetValues<Cue>())
        {
            for (var seed = 0; seed < 12; seed++)
            {
                Assert.True(Intercom.MayBeSaid(Intercom.Say(cue, new Random(seed)), []));
            }
        }
    }

    [Fact]
    public void TheSecretsAreTheThingsStillToScan()
    {
        var game = Stands.Game(Sample.Things, 5);
        var fuse = (FindLock)game.Current!;
        Assert.Equal([Kinds.Name(fuse.Target.Kind)], Intercom.Secrets(game));
        Stands.Open(game);
        Stands.Open(game);
        var wiring = (OrderLock)game.Current!;
        game.Scan(wiring.Order[0].Id);
        Assert.Equal(wiring.Order.Skip(1).Where(t => t.Kind != Kind.Clock).Select(t => Kinds.Name(t.Kind)), Intercom.Secrets(game));
    }

    [Fact]
    public void TheFactsForTheVoiceHoldTheCluesAndNotTheCode()
    {
        var game = Stands.Game(Sample.Things, 5);
        Stands.Open(game);
        var code = (CodeLock)game.Current!;
        var facts = Intercom.Facts(game, code.Texts);
        Assert.All(code.Texts, t => Assert.Contains(t, facts, StringComparison.Ordinal));
        Assert.DoesNotContain(string.Concat(code.Code), facts, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAnswerWithoutAnyScoreIsNoCheck()
    {
        Assert.False(Friendly.MayShow([]));
        Assert.True(Friendly.MayShow([("violence", 0.01), ("hate", 0.2)]));
        Assert.False(Friendly.MayShow([("violence", 0.01), ("hate", 0.5)]));
        Assert.False(Friendly.MayShow([("violence", double.NaN)]));
    }

    [Theory]
    [InlineData(Costly.Room)]
    [InlineData(Costly.Look)]
    [InlineData(Costly.Talk)]
    [InlineData(Costly.Thought)]
    [InlineData(Costly.Line)]
    public void TheLastOneOfTheDayIsStillGiven(Costly what)
    {
        Assert.Null(DailyLimit.WhyNot(what, DailyLimit.Most(what)));
        Assert.NotNull(DailyLimit.WhyNot(what, DailyLimit.Most(what) + 1));
        Assert.NotEqual(DailyLimit.WhyNot(what, DailyLimit.Most(what) + 1), DailyLimit.WhyNotCounted(what));
    }

    [Fact]
    public void EachKindOfLimitHasItsOwnWords()
    {
        // The person reads these, so each has to say which kind is used up or not ready
        var kinds = Enum.GetValues<Costly>();
        Assert.Equal(kinds.Length, kinds.Select(k => DailyLimit.WhyNot(k, DailyLimit.Most(k) + 1)).Distinct().Count());
        Assert.Equal(kinds.Length, kinds.Select(DailyLimit.WhyNotCounted).Distinct().Count());
    }

    [Fact]
    public void WhoeverComesWhileAGameIsOnIsInIt()
    {
        var crew = new Crew();
        Assert.False(crew.Arrive("early", isPlaying: false));
        Assert.Empty(crew.Users);

        crew.Begin(["a", "b"]);
        Assert.False(crew.Arrive("a", isPlaying: true));
        Assert.True(crew.Arrive("late", isPlaying: true));
        Assert.False(crew.Arrive("late", isPlaying: true));
        Assert.False(crew.Arrive("after", isPlaying: false));
        Assert.Equal(["a", "b", "late"], crew.Users.Order(StringComparer.Ordinal));

        crew.Begin(["b"]);
        Assert.Equal(["b"], crew.Users);
    }

    [Fact]
    public void AGameEndsOnceAndForThoseWhoAreStillThere()
    {
        var crew = new Crew();
        crew.Begin(["a", "b", "left"]);
        crew.Arrive("late", isPlaying: true);

        // "left" closed their page during the game, and "watcher" opened theirs only after it
        Assert.Equal(["a", "b", "late"], crew.End(["late", "b", "a", "a", "watcher"]));
        Assert.Null(crew.End(["a", "b", "late"]));

        crew.Begin(["a"]);
        Assert.Equal(["a"], crew.End(["a"]));
    }

    [Fact]
    public void APressIsCutAtItsLongest()
    {
        var press = new Press(rate: 100, channels: 1, TimeSpan.FromSeconds(2));
        press.Add(new float[20]);
        Assert.False(press.IsWorthHearing);
        press.Add(new float[500]);
        Assert.Equal(200, press.Sound().Length);
        Assert.True(press.IsWorthHearing);
    }

    [Fact]
    public async Task NothingFromBeforeADeletionIsWrittenAfterIt()
    {
        var keeping = new Keeping();
        var began = new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);
        Assert.Equal("kept", await keeping.KeepAsync("u", began, () => Task.FromResult<string?>("kept")));
        await keeping.ForgetAsync("u", began.AddMinutes(5), () => Task.CompletedTask);
        Assert.Null(await keeping.KeepAsync("u", began, () => Task.FromResult<string?>("kept")));
        Assert.Null(await keeping.KeepAsync("u", began.AddMinutes(5), () => Task.FromResult<string?>("kept")));
        Assert.Equal("kept", await keeping.KeepAsync("u", began.AddMinutes(6), () => Task.FromResult<string?>("kept")));
        Assert.Equal("kept", await keeping.KeepAsync("other", began, () => Task.FromResult<string?>("kept")));
    }

    [Theory]
    [InlineData("abc234", true)]
    [InlineData("abc", false)]
    [InlineData("ABC234", false)]
    [InlineData("abc 234", false)]
    [InlineData(null, false)]
    public void ARoomNameIsShortAndPlain(string? room, bool mayBe) => Assert.Equal(mayBe, Stored.MayBeRoom(room));

    [Fact]
    public void TheAllowanceComesBackWithTime()
    {
        var allowance = new Allowance(most: 2, TimeSpan.FromSeconds(10));
        var now = new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);
        Assert.True(allowance.Take("u", now));
        Assert.True(allowance.Take("u", now));
        Assert.False(allowance.Take("u", now.AddSeconds(9)));
        Assert.True(allowance.Take("other", now));
        Assert.True(allowance.Take("u", now.AddSeconds(10)));
    }
}
