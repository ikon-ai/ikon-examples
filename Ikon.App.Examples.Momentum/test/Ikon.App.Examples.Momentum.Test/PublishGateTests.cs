namespace Ikon.App.Examples.Momentum.Test;

/// <summary>
/// A finished outing's row is in the database before the rider publishes it, and the next join puts
/// any such row back at the publish gate. If starting a new outing dropped the waiting one from memory
/// only, it would vanish from the screen and come back later. So the waiting outing leaves only by
/// being published, or by being discarded once the caller has deleted its row.
/// </summary>
public class PublishGateTests
{
    private static readonly PlannedStart Ride = new(ActivityKind.Bike, Simulated: false, RouteId: "toolonlahti", Preset: "");

    [Fact]
    public void AStartWhileAnOutingWaits_KeepsTheOutingAndAsksTheRider()
    {
        var gate = new PublishGate();
        var waiting = Outing("a");
        gate.Hold(waiting);

        Assert.False(gate.RequestStart(Ride));
        Assert.Same(waiting, gate.Pending);
        Assert.True(gate.Asking);
    }

    [Fact]
    public void DiscardingIt_LetsItGo_ThenTheStartGoesAhead()
    {
        var gate = new PublishGate();
        gate.Hold(Outing("a"));
        gate.RequestStart(Ride);

        var (discarded, then) = gate.Discard();

        Assert.Equal("a", discarded?.Activity.Id);
        Assert.Equal(Ride, then);
        Assert.Null(gate.Pending);
        Assert.True(gate.RequestStart(Ride));
    }

    [Fact]
    public void PublishingIt_ThenStartsTheHeldOuting()
    {
        var gate = new PublishGate();
        gate.Hold(Outing("a"));
        gate.RequestStart(Ride);

        Assert.Equal(Ride, gate.Published("a"));
        Assert.Null(gate.Pending);
    }

    // Closing the dialog keeps the outing at the publish gate, and publishing it later does not start
    // the outing the rider asked for before closing the dialog
    [Fact]
    public void TurningTheQuestionDown_KeepsTheOutingAndStartsNothing()
    {
        var gate = new PublishGate();
        var waiting = Outing("a");
        gate.Hold(waiting);
        gate.RequestStart(Ride);

        gate.CancelStart();

        Assert.Same(waiting, gate.Pending);
        Assert.False(gate.Asking);
        Assert.Null(gate.Published("a"));
    }

    // The AI's write-up arrives seconds after the outing finished, and must not bring back an outing
    // the rider has discarded since
    [Fact]
    public void AWriteUpForAnOutingNoLongerWaiting_IsNotKept()
    {
        var gate = new PublishGate();
        gate.Hold(Outing("a"));
        gate.Discard();

        Assert.False(gate.Revise(Outing("a")));
        Assert.Null(gate.Pending);
    }

    [Fact]
    public void AWriteUpForTheWaitingOuting_IsKept_AndOneForAnotherIsNot()
    {
        var gate = new PublishGate();
        var waiting = Outing("a");
        gate.Hold(waiting);
        var revised = Outing("a");

        Assert.False(gate.Revise(Outing("b")));
        Assert.Same(waiting, gate.Pending);
        Assert.True(gate.Revise(revised));
        Assert.Same(revised, gate.Pending);
    }

    // A save that finishes for some other outing must not let go of the one waiting, nor start the
    // outing held for it
    [Fact]
    public void PublishingAnotherOuting_KeepsTheWaitingOneAndItsHeldStart()
    {
        var gate = new PublishGate();
        gate.Hold(Outing("a"));
        gate.RequestStart(Ride);

        Assert.Null(gate.Published("b"));
        Assert.Equal("a", gate.Pending?.Activity.Id);
        Assert.True(gate.Asking);
    }

    private static PendingPublication Outing(string id) => new(
        new Activity(id, "rider", ActivityKind.Bike, "Morning ride", "", new DateTime(2026, 11, 28, 7, 0, 0, DateTimeKind.Utc),
            12_000, 2_400, 2_600, 80, 80, 5, 11, 40, Published: false),
        [],
        [],
        []);
}
