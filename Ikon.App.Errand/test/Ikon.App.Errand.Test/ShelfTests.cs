public class ShelfTests
{
    private static readonly DateTimeOffset Sent = new(2026, 1, 5, 12, 0, 0, TimeSpan.Zero);

    private readonly SmallFiles _files = new();
    private readonly StillClock _clock = new();
    private readonly Shelf _shelf;

    public ShelfTests() => _shelf = new Shelf(_files, _clock, _ => { });

    private static Errand Of(string owner, string wish = "a cottage") => new($"errand-of-{owner}", owner, wish, Sent);

    private async Task<Errand> PutAsync(string owner, string room, Errand? before = null, string shareId = "")
    {
        var errand = Of(owner) with { ShareId = shareId };
        await _shelf.ListAsync(errand, room, before);
        await _shelf.WriteAsync(errand, room);
        await _shelf.WritePageAsync(room, 1, new PageText("https://a.example/", "", "Words", [], ""));
        return errand;
    }

    [Fact]
    public async Task Deleting_everything_of_one_person_leaves_what_another_person_sent_from_the_same_room()
    {
        var refused = await PutAsync("anna", "shared");
        await PutAsync("anna", "own");
        await PutAsync("ben", "shared", before: refused);

        await _shelf.DeleteAllOfAsync("anna");

        Assert.Equal("ben", (await _shelf.ReadAsync("shared"))?.Owner);
        Assert.NotNull(await _shelf.ReadPageAsync("shared", 1));
        Assert.Equal("shared", Assert.Single(await _shelf.MineAsync("ben")).Room);
        Assert.Null(await _shelf.ReadAsync("own"));
        Assert.Empty(await _shelf.MineAsync("anna"));
    }

    [Fact]
    public async Task A_mark_on_a_room_that_somebody_else_has_now_deletes_only_itself()
    {
        // As after a room changed hands while the old mark couldn't be removed
        await _shelf.ListAsync(Of("anna"), "shared");
        await PutAsync("ben", "shared");

        await _shelf.DeleteAllOfAsync("anna");

        Assert.Equal("ben", (await _shelf.ReadAsync("shared"))?.Owner);
        Assert.NotNull(await _shelf.ReadPageAsync("shared", 1));
        Assert.DoesNotContain(_files.All.Keys, p => p.StartsWith("people/anna/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_room_that_changes_hands_leaves_the_list_of_who_had_it()
    {
        var refused = await PutAsync("anna", "shared");
        await PutAsync("ben", "shared", before: refused);
        Assert.Empty(await _shelf.MineAsync("anna"));
    }

    [Fact]
    public async Task A_deletion_that_fails_half_way_is_finished_by_the_next_try()
    {
        var errand = await PutAsync("anna", "own", shareId: "0123456789abcdef01234567");
        await _shelf.WriteReplayAsync(errand);
        _files.FolderDeletionsThatFail = 1;

        await Assert.ThrowsAsync<IOException>(() => _shelf.DeleteAllOfAsync("anna"));
        Assert.Equal("own", Assert.Single(await _shelf.MineAsync("anna")).Room);

        await _shelf.DeleteAllOfAsync("anna");
        Assert.Empty(_files.All);
    }

    [Fact]
    public async Task An_errand_that_is_being_deleted_elsewhere_isnt_written_again()
    {
        var errand = await PutAsync("anna", "own");
        _files.FolderDeletionsThatFail = 1;
        await Assert.ThrowsAsync<IOException>(() => _shelf.DeleteAsync(errand, "own"));

        Assert.False(await _shelf.KeepAsync(errand, "own"));
        Assert.Empty(_files.All);
    }

    [Fact]
    public async Task An_errand_whose_mark_is_gone_isnt_written_again()
    {
        var errand = await PutAsync("anna", "own");
        await _shelf.DeleteAllOfAsync("anna");
        Assert.False(await _shelf.KeepAsync(errand, "own"));
        Assert.Empty(_files.All);
    }

    [Fact]
    public async Task A_persons_list_is_kept_no_longer_than_their_errands()
    {
        await PutAsync("anna", "own");
        var (mark, errand) = (_files.All[Shelf.MarkOf("anna", "own")], _files.All[Shelf.FileOf("own")]);
        Assert.Equal((Sent.AddDays(Limits.DaysKept), Sent.AddDays(Limits.DaysKept)), (mark.Expires, errand.Expires));

        // The clock of the tests starts in 1970, long before the errand was sent
        Assert.Single(await _shelf.MineAsync("anna"));
        _clock.Go((int)(Sent.AddDays(Limits.DaysKept + 1) - DateTimeOffset.UnixEpoch).TotalSeconds);
        Assert.Empty(await _shelf.MineAsync("anna"));
    }
}
