public class KeepingTests
{
    private static readonly DateTimeOffset Noon = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_piece_that_is_being_written_is_deleted_with_the_rest()
    {
        var keeping = new Keeping();
        var rows = new List<string> { "old piece" };
        var database = new TaskCompletionSource();
        var saving = keeping.SaveAsync("mia", Noon, async () =>
        {
            await database.Task;
            rows.Add("piece");
        });
        var forgetting = keeping.ForgetAsync("mia", Noon.AddSeconds(1), async () => rows.Clear());
        database.SetResult();
        await Task.WhenAll(saving, forgetting);

        Assert.Empty(rows);
    }

    [Fact]
    public async Task What_began_before_a_deletion_is_not_written_after_it_but_new_things_are()
    {
        var keeping = new Keeping();
        var rows = new List<string>();
        await keeping.ForgetAsync("mia", Noon, async () => rows.Clear());

        Assert.False(await keeping.SaveAsync("mia", Noon.AddSeconds(-30), async () => rows.Add("piece from before")));
        Assert.True(await keeping.SaveAsync("leo", Noon.AddSeconds(-30), async () => rows.Add("leo's piece")));
        Assert.True(await keeping.SaveAsync("mia", Noon.AddSeconds(5), async () => rows.Add("new piece")));
        Assert.Equal(["leo's piece", "new piece"], rows);
    }

    [Fact]
    public async Task A_failed_deletion_still_keeps_old_things_out()
    {
        var keeping = new Keeping();
        await Assert.ThrowsAsync<IOException>(() => keeping.ForgetAsync("mia", Noon, () => throw new IOException()));

        Assert.False(await keeping.SaveAsync("mia", Noon, () => throw new InvalidOperationException("It must not be written")));
    }
}
