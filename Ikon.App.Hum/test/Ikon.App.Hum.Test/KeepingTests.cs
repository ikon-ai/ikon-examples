/// <summary>"Delete my data" while a song is being kept, here or on another page of the same person.</summary>
public class KeepingTests
{
    private static readonly DateTimeOffset Noon = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_song_that_is_being_kept_is_deleted_with_the_rest()
    {
        var keeping = new Keeping();
        var rows = new List<string> { "old song" };
        var database = new TaskCompletionSource();
        var saving = keeping.SaveAsync("mia", Noon, async () =>
        {
            await database.Task;
            rows.Add("song");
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

        Assert.False(await keeping.SaveAsync("mia", Noon.AddSeconds(-30), async () => rows.Add("song from before")));
        Assert.True(await keeping.SaveAsync("leo", Noon.AddSeconds(-30), async () => rows.Add("leo's song")));
        Assert.True(await keeping.SaveAsync("mia", Noon.AddSeconds(5), async () => rows.Add("new song")));
        Assert.Equal(["leo's song", "new song"], rows);
    }

    [Fact]
    public async Task A_failed_deletion_still_keeps_old_things_out()
    {
        var keeping = new Keeping();
        await Assert.ThrowsAsync<IOException>(() => keeping.ForgetAsync("mia", Noon, () => throw new IOException()));

        Assert.False(await keeping.SaveAsync("mia", Noon, () => throw new InvalidOperationException("It must not be written")));
    }
}
