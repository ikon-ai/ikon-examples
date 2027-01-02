/// <summary>The workshop as the server keeps it: who may shape, what a page hears about its messages, and which lump a colouring is for.</summary>
public class StudioTests
{
    private static readonly DateTimeOffset Noon = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

    // A pose of no hands, and no tools
    private static readonly byte[] Still = new byte[Studio.PoseBytes];

    private static int HeardBy(Studio studio, int client, DateTimeOffset now)
    {
        // Every second beat tells the pages
        var told = studio.Beat(now, isBusy: true).Concat(studio.Beat(now, isBusy: true)).Last(t => t.Client == client);
        return told.Heard;
    }

    [Fact]
    public void A_page_whose_messages_were_refused_is_not_behind_for_good()
    {
        var studio = new Studio();
        studio.Join(1, "mia", Noon);
        var refused = 0;

        // After a stall of the network, two seconds of messages arrive in the same moment
        for (var number = 1; number <= 60; number++)
        {
            refused += studio.Shape(1, number, [], Still, Noon) ? 0 : 1;
        }

        Assert.Equal(60 - Inbox.MessagesASecond, refused);
        Assert.Equal(60, HeardBy(studio, 1, Noon));
    }

    [Fact]
    public void While_a_message_waits_for_the_glass_the_page_hears_an_older_number()
    {
        var inbox = new Inbox(Noon);

        Assert.True(inbox.Take(1, mayShape: true, Noon));
        Assert.True(inbox.Take(2, mayShape: true, Noon));
        Assert.Equal(0, inbox.Heard);

        inbox.Used(1);
        Assert.Equal(1, inbox.Heard);

        inbox.Used(2);
        Assert.Equal(2, inbox.Heard);
    }

    [Fact]
    public void No_more_wait_than_three_seconds_of_shaping()
    {
        var inbox = new Inbox(Noon);
        var taken = Enumerable.Range(1, 400).Count(number => inbox.Take(number, mayShape: true, Noon.AddSeconds(number / 30.0)));

        Assert.Equal(Inbox.MostWaiting, taken);
    }

    [Fact]
    public void The_ninth_person_watches_and_their_page_is_never_behind()
    {
        var studio = new Studio();

        for (var client = 1; client <= Studio.Seats + 1; client++)
        {
            studio.Join(client, $"user {client}", Noon);
        }

        var before = studio.ShapeOf(Studio.Bench)!.Numbers;
        // A cut through the middle of the lump, as packTools writes it
        byte[] cut = [5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 100, 0, 0, 0, 0, 0];

        Assert.Equal(-1, studio.Find(9)!.Seat);
        Assert.False(studio.Shape(9, 1, cut, Still, Noon));
        Assert.Equal(1, HeardBy(studio, 9, Noon));
        Assert.Equal(1, studio.ShapeOf(Studio.Bench)!.Pieces);

        // The same from somebody with a seat does cut
        Assert.True(studio.Shape(1, 1, cut, Still, Noon));
        Assert.Equal(1, HeardBy(studio, 1, Noon));
        Assert.Equal(2, studio.ShapeOf(Studio.Bench)!.Pieces);
        Assert.NotEqual(before, studio.ShapeOf(Studio.Bench)!.Numbers);
    }

    [Fact]
    public void A_colouring_that_comes_late_is_not_given_to_the_next_lump()
    {
        var studio = new Studio();
        var asked = studio.BenchNo;
        var teapot = Finish.Raw with { Name = "Teapot", Color = "#2A5BD7" };

        studio.StartAgain();

        Assert.False(studio.Glaze(teapot, asked));
        Assert.Null(studio.BenchAs(asked));
        Assert.Equal(Finish.Raw, studio.Finish);

        Assert.True(studio.Glaze(teapot, studio.BenchNo));
        Assert.Equal(teapot, studio.BenchAs(studio.BenchNo)!.Value.Finish);
    }

    [Fact]
    public void A_piece_put_on_the_bench_is_another_lump_than_the_one_before()
    {
        var studio = new Studio();
        var asked = studio.BenchNo;

        studio.Put(studio.ShapeOf(Studio.Bench)!, Finish.Raw with { Name = "Old piece" });

        Assert.False(studio.Glaze(Finish.Raw with { Name = "Teapot" }, asked));
        Assert.Equal("Old piece", studio.Finish.Name);
    }

    [Fact]
    public void A_challenge_needs_somebody_who_can_shape_and_only_one_runs_at_a_time()
    {
        var studio = new Studio();

        Assert.Null(studio.StartRound(0, Noon));

        studio.Join(1, "mia", Noon);

        Assert.NotNull(studio.StartRound(0, Noon));
        Assert.Null(studio.StartRound(0, Noon));
        Assert.Equal(1, studio.LumpOf(studio.Find(1)!));
    }
}
