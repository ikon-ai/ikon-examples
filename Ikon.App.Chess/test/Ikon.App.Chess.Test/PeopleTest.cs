namespace Chess.Test;

public class ForgetTest
{
    [Fact]
    public async Task APlayerWhoDeletesTheirDataLeavesTheRunningDuelAndTheOtherWins()
    {
        var duel = await StartAsync();
        await duel.MoveAsync("white", "e2e4");

        await duel.ForgetAsync("white");

        var s = duel.State.Value;
        Assert.Equal((null, "", "black", "Bo"), (s.White, s.WhiteName, s.Black, s.BlackName));
        Assert.Equal(("over", "Resigned", "black", false), (s.Status, s.Result, s.Winner, s.Victor()));
        Assert.DoesNotContain("white", System.Text.Json.JsonSerializer.Serialize(s), StringComparison.Ordinal);
        Assert.NotNull(await duel.MoveAsync("black", "e7e5"));
    }

    [Fact]
    public async Task ADuelSomebodyLeftChangesNoRatings()
    {
        var duel = await StartAsync();
        await duel.ResignAsync("black");
        Assert.True(duel.State.Value.CountsForRatings());

        await duel.ForgetAsync("black");

        Assert.False(duel.State.Value.CountsForRatings());
    }

    [Fact]
    public async Task AFinishedDuelKeepsWhichColourWonWhenTheWinnerDeletesTheirData()
    {
        var duel = await StartAsync();
        await duel.ResignAsync("black");

        await duel.ForgetAsync("white");

        var s = duel.State.Value;
        Assert.Equal((null, null, true, "Resigned"), (s.White, s.Winner, s.Victor(), s.Result));
    }

    [Fact]
    public void ADuelSavedBeforeColoursWereKeptStillTellsWhoWonAfterTheWinnerLeaves()
    {
        var old = DuelState.Empty with { White = "white", Black = "black", Status = "over", Result = "Checkmate", Winner = "black" };

        Assert.Equal(false, old.Without("black").Victor());
    }

    [Fact]
    public async Task AWaitingDuelIsCancelledAndSomebodyElsesDuelIsLeftAlone()
    {
        var waiting = new DuelCell(null!);
        await waiting.JoinAsync("d", "white", "Wren");
        await waiting.ForgetAsync("white");
        Assert.Equal(("over", "Cancelled", null), (waiting.State.Value.Status, waiting.State.Value.Result, waiting.State.Value.White));

        var other = await StartAsync();
        var before = other.State.Value;
        await other.ForgetAsync("stranger");
        Assert.Same(before, other.State.Value);
    }

    [Fact]
    public async Task ALateSaveCannotReplaceADuelThatIsOver()
    {
        var duel = await StartAsync();
        var stale = duel.State.Value;
        await duel.ForgetAsync("white");
        var saved = duel.State.Value;
        await duel.RestoreAsync(stale);

        Assert.False(stale.MayReplace(saved));
        Assert.True(saved.MayReplace(stale));
        Assert.Null(duel.State.Value.White);
    }

    private static async Task<DuelCell> StartAsync()
    {
        var duel = new DuelCell(null!);
        await duel.JoinAsync("d", "white", "Wren");
        await duel.JoinAsync("d", "black", "Bo");
        return duel;
    }
}

public class LobbyTest
{
    [Fact]
    public async Task OnlySomebodyWhoIsListedCanBeInvited()
    {
        var lobby = new LobbyCell(null!);
        await lobby.HereAsync("kim", "Quiet Rook 12");

        await lobby.InviteAsync(new DuelInvite("d1", "sam", "kim", "Quiet Rook 12", DateTime.UtcNow));
        await lobby.InviteAsync(new DuelInvite("d2", "kim", "sam", "Bold Pawn 40", DateTime.UtcNow));

        Assert.Equal("d2", Assert.Single(lobby.Invites.Value).DuelId);

        await lobby.GoneAsync("kim");
        Assert.Empty(lobby.Invites.Value);
        Assert.Empty(lobby.Online.Value);
    }

    [Fact]
    public async Task SomebodyWhoDeletesTheirDataIsGoneFromEveryList()
    {
        var lobby = new LobbyCell(null!);
        await lobby.HereAsync("kim", "Kim");
        await lobby.HereAsync("sam", "Sam");
        await lobby.AddAsync(new OpenDuel("d0", "kim", "Kim", DateTime.UtcNow));
        await lobby.InviteAsync(new DuelInvite("d1", "sam", "kim", "Kim", DateTime.UtcNow));
        await lobby.InviteAsync(new DuelInvite("d2", "kim", "sam", "Sam", DateTime.UtcNow));

        await lobby.ForgetAsync("kim");

        Assert.Equal("sam", Assert.Single(lobby.Online.Value).UserId);
        Assert.Empty(lobby.Invites.Value);
        Assert.Empty(lobby.Open.Value);
    }
}

public class NamesTest
{
    [Fact]
    public void ANicknameIsTheSameEachTimeAndGivesNothingOfTheIdAway()
    {
        var id = "6b1c3f1ac3b2039881911d50";

        Assert.Equal(Names.Nickname(id), Names.Nickname(id));
        Assert.NotEqual(Names.Nickname(id), Names.Nickname("another"));
        Assert.Matches(@"^[A-Z][a-z]+ [A-Z][a-z]+ \d\d$", Names.Nickname(id));
        Assert.Equal(Names.Nickname(id), Names.Shown(id, ""));
        Assert.Equal(Names.Nickname(id), Names.Shown(id, null));
        Assert.Equal("Wren", Names.Shown(id, "Wren"));
        Assert.DoesNotContain(id[..6], Names.Tag(id), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("  Wren   the  2nd ", "Wren the 2nd")]
    [InlineData("<b>Bo</b>", "bBob")]
    [InlineData("A name that goes on and on", "A name that goes")]
    [InlineData("12345", null)]
    [InlineData("  ", null)]
    [InlineData("😀", null)]
    [InlineData("Mary-Ann  O'Neil!", "Mary-Ann O'Neil")]
    public void ATypedNameKeepsLettersDigitsSpacesHyphensAndApostrophes(string typed, string? clean)
    {
        Assert.Equal(clean, Names.Clean(typed));
    }

    [Fact]
    public void ANameIsRefusedWhenAnyKindOfHarmIsLikely()
    {
        Assert.True(Names.IsForEverybody([("hate", 0.01), ("sexual", 0.2)]));
        Assert.False(Names.IsForEverybody([("hate", 0.01), ("harassment", 0.25)]));
    }

    [Fact]
    public void AnAnswerWithoutScoresIsNotACheck()
    {
        Assert.Null(Names.IsForEverybody([]));
        Assert.Null(Names.IsForEverybody([("hate", 0.01), ("harassment", double.NaN)]));
    }

    [Fact]
    public void TheDaysLastNameCheckIsAllowedAndTheNextIsNot()
    {
        Assert.Null(Allowance.WhyNot(Allowance.NamesADay));
        Assert.NotNull(Allowance.WhyNot(Allowance.NamesADay + 1));
    }
}

public class KeepingTest
{
    private static readonly DateTimeOffset Since = new(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTime Old = new(2026, 2, 28, 23, 59, 0, DateTimeKind.Utc);
    private static readonly DateTime New = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void APersonsFilesGoTogetherAndOnlyWhenTheNewestIsOld()
    {
        var unused = Keeping.Unused(
        [
            ("reactive-storage/a/left/profile", Old), ("reactive-storage/a/left/saved-game", Old),
            ("reactive-storage/a/comes/profile", New), ("reactive-storage/a/comes/saved-game", Old),
            ("reactive-storage/a/unknown/profile", null), ("reactive-storage/a/unknown/saved-game", Old),
        ], Since);

        Assert.Equal(["reactive-storage/a/left/profile", "reactive-storage/a/left/saved-game"], unused);
    }

    [Fact]
    public void AVisitWritesTheDayIntoTheProfileOnceADay()
    {
        var profile = new Profile { Theme = "paper" };

        var seen = Keeping.Seen(profile, new DateOnly(2026, 3, 1));

        Assert.Equal(("2026-03-01", "paper"), (seen.SeenOn, seen.Theme));
        Assert.Same(seen, Keeping.Seen(seen, new DateOnly(2026, 3, 1)));
        Assert.Equal("2026-03-02", Keeping.Seen(seen, new DateOnly(2026, 3, 2)).SeenOn);
    }

    [Fact]
    public void TheMarkOfADeletionDoesNotHoldTheUserId()
    {
        Assert.Equal(Keeping.Who("6b1c3f1ac3b2039881911d50"), Keeping.Who("6b1c3f1ac3b2039881911d50"));
        Assert.NotEqual(Keeping.Who("6b1c3f1ac3b2039881911d50"), Keeping.Who("6b1c3f1ac3b2039881911d51"));
        Assert.DoesNotContain("6b1c3f1a", Keeping.Who("6b1c3f1ac3b2039881911d50"), StringComparison.Ordinal);
    }
}
