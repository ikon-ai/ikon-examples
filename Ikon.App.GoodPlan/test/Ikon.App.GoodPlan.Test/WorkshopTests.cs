namespace Ikon.App.GoodPlan.Test;

public sealed class WorkshopTests
{
    [Fact]
    public void A_comic_that_is_removed_stops_being_made_and_the_others_go_on()
    {
        var workshop = new Workshop();
        using var game = new CancellationTokenSource();
        using var removed = workshop.Begin("one", game.Token);
        using var other = workshop.Begin("two", game.Token);

        workshop.Stop("one");

        Assert.True(removed.Stop.IsCancellationRequested);
        Assert.False(other.Stop.IsCancellationRequested);
    }

    [Fact]
    public void The_end_of_the_game_stops_every_comic()
    {
        var workshop = new Workshop();
        using var game = new CancellationTokenSource();
        using var job = workshop.Begin("one", game.Token);

        game.Cancel();

        Assert.True(job.Stop.IsCancellationRequested);
    }

    [Fact]
    public void Removing_a_comic_that_is_finished_does_nothing()
    {
        var workshop = new Workshop();
        workshop.Begin("one", CancellationToken.None).Dispose();

        workshop.Stop("one");
        workshop.Stop("never");
    }
}
