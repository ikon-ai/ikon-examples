public class SmallTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task NothingFromBeforeADeletionIsWrittenAfterIt()
    {
        var keeping = new Keeping();
        Assert.Equal("kept", await keeping.KeepAsync("sam", Noon, () => Task.FromResult<string?>("kept")));

        var deleted = 0;
        await keeping.ForgetAsync("sam", Noon.AddMinutes(5), async () => deleted++);
        Assert.Equal(1, deleted);

        // A rehearsal that began before the deletion writes nothing, one that began after it does, and nobody else is touched
        var wrote = false;
        Assert.Null(await keeping.KeepAsync("sam", Noon.AddMinutes(4), async () => { wrote = true; return "late"; }));
        Assert.Null(await keeping.KeepAsync("sam", Noon.AddMinutes(5), async () => { wrote = true; return "late"; }));
        Assert.False(wrote);
        Assert.Equal("new", await keeping.KeepAsync("sam", Noon.AddMinutes(6), () => Task.FromResult<string?>("new")));
        Assert.Equal("kim", await keeping.KeepAsync("kim", Noon, () => Task.FromResult<string?>("kim")));

        // An earlier deletion that is reported late does not move the mark back
        await keeping.ForgetAsync("sam", Noon.AddMinutes(1), () => Task.CompletedTask);
        Assert.Null(await keeping.KeepAsync("sam", Noon.AddMinutes(4), () => Task.FromResult<string?>("late")));
    }

    [Fact]
    public void AnAllowanceRefusesTheOneTooManyAndForgetsWithTime()
    {
        var allowance = new Allowance(most: 2, TimeSpan.FromSeconds(60));
        Assert.True(allowance.Take("sam", Noon));
        Assert.True(allowance.Take("sam", Noon.AddSeconds(10)));
        Assert.False(allowance.Take("sam", Noon.AddSeconds(20)));
        Assert.True(allowance.Take("kim", Noon.AddSeconds(20)));

        // The first one is a minute old
        Assert.True(allowance.Take("sam", Noon.AddSeconds(60)));
        Assert.False(allowance.Take("sam", Noon.AddSeconds(61)));
    }

    [Theory]
    [InlineData("abc123def456", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("abc-123", false)]
    [InlineData("abc 123", false)]
    [InlineData("a'; DROP TABLE dryrun_rehearsal; --", false)]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", false)]
    public void OnlyWhatCanBeAnIdIsLookedUp(string? id, bool expected) => Assert.Equal(expected, Stored.MayBeId(id));

    [Fact]
    public void AModelsFormIsReadAsAMoveOrAsNone()
    {
        Assert.Equal(new Move(MoveKind.Hold), Script.MoveOf(new TurnForm { Move = " Hold " }));
        Assert.Equal(new Move(MoveKind.Concede, 41.5m), Script.MoveOf(new TurnForm { Move = "concede", Amount = 41.5 }));
        Assert.Equal(new Move(MoveKind.Reveal, null, "late"), Script.MoveOf(new TurnForm { Move = "reveal", Secret = " Late " }));
        Assert.Equal(new Move(MoveKind.Agree), Script.MoveOf(new TurnForm { Move = "AGREE" }));

        // A form with nothing in it, a number that is none, and a move that only code makes
        Assert.Null(Script.MoveOf(new TurnForm { Move = null!, Secret = null! }));
        Assert.Equal(new Move(MoveKind.Reveal, null, ""), Script.MoveOf(new TurnForm { Move = "reveal", Secret = null! }));
        Assert.Null(Script.MoveOf(new TurnForm { Move = "concede", Amount = double.NaN }));
        Assert.Null(Script.MoveOf(new TurnForm { Move = "confirm" }));
        Assert.Null(Script.MoveOf(new TurnForm { Move = "walk away" }));
    }

    [Fact]
    public void TheModelReadsAboutThePersonAsThey()
    {
        // The model is "you" in its own prompt, so every "you" and "your" of the scene's text is the person
        Assert.Equal("They sell Tallybook, software that plans shifts, and this is their first call with a possible customer.", Script.Them(Scenes.Of("sales")!.You));
        Assert.All(Scenes.All, scene => Assert.DoesNotMatch(@"\b[Yy]ou(r)?\b", Script.Them(scene.You)));
    }
}
