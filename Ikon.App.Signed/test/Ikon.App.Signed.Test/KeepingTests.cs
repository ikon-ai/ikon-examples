public class KeepingTests
{
    [Fact]
    public async Task What_fails_is_tried_again()
    {
        var tries = 0;
        Assert.Null(await Again.TryAsync(() => ++tries < 3 ? Task.FromException(new IOException()) : Task.CompletedTask, new TimeSpan[5]));
        Assert.Equal(3, tries);
        Assert.IsType<IOException>(await Again.TryAsync(() => Task.FromException(new IOException()), new TimeSpan[2]));
    }

    [Fact]
    public async Task Every_use_is_paid_for_in_the_count_of_the_person()
    {
        var counts = new Dictionary<string, int>();
        var allowance = new Allowance(10);

        for (var i = 0; i < 25; i++)
        {
            await allowance.UseAsync("a", Reserve);
        }

        await allowance.UseAsync("b", Reserve);
        Assert.Equal((30, 10), (counts["a"], counts["b"]));

        // The last block has five left, and then it is enough
        for (var i = 0; i < 5; i++)
        {
            await allowance.UseAsync("a", Reserve);
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => allowance.UseAsync("a", Reserve));
        await Assert.ThrowsAsync<InvalidOperationException>(() => allowance.UseAsync("a", Reserve));

        Task Reserve(string user)
        {
            var count = counts.GetValueOrDefault(user) + 10;

            if (count > 30)
            {
                throw new InvalidOperationException();
            }

            counts[user] = count;
            return Task.CompletedTask;
        }
    }
}
