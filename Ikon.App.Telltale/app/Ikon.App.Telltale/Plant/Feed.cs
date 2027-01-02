/// <summary>
/// Where readings come from. This is the one interface a real plant implements: give the app a class that reads your historian, OPC UA server or message queue,
/// and return it from <c>Feeds.Open</c> below in place of the simulation. Everything else (detection, the shift lead, the wall) only ever sees an <see cref="IFeed"/>.
/// </summary>
public interface IFeed
{
    /// <summary>
    /// The next moment, a quarter of a second after the one before (<see cref="Plants.TicksPerSecond"/>).
    /// </summary>
    /// <param name="into">
    /// Gets one reading for each sensor of each line, at <see cref="Plants.Index"/>, and NaN for a sensor that has no new reading in this moment. The wall holds the last reading for a short while by itself.
    /// A sensor that has died and repeats its value gives that value again, which is how the detectors tell it from a sensor that was only not read.
    /// </param>
    /// <param name="notes">Gets what the plant itself reports in this moment, if anything: a line tripped, a part was changed. A feed that knows nothing of that adds nothing.</param>
    /// <returns>False when the feed has no more readings (a recording that is over).</returns>
    bool Step(Span<float> into, List<FeedNote> notes);

    /// <summary>What a person on the wall asked for. A feed that can't act on the plant ignores it, and the app refuses to slow or stop a line of such a feed.</summary>
    void Order(Order order);

    /// <summary>Whether <see cref="Order"/> does anything.</summary>
    bool TakesOrders { get; }

    /// <summary>
    /// How many whole seconds lie between two readings of a sensor, when that is more than one (a historian that saves a value every ten seconds). The detectors then judge one reading
    /// at a time, and learn what is normal from as many readings as they otherwise take seconds.
    /// </summary>
    int Pace => 1;

    /// <summary>
    /// Whether the feed can be played again from the beginning of a shift. The simulation and a recording can, so a plant is opened by playing its shift to where it stood.
    /// A feed that reads a live plant has only its newest readings: the wall then starts empty, says LEARNING, and what was pressed before is not played again.
    /// </summary>
    bool HasPast => true;

    /// <summary>The word in the page's header that says what the readings are: "Simulation", "Recording", "Live".</summary>
    string Kind => "Live";
}

/// <summary>The only things anybody can do to a line from the app. The shift lead may suggest one of them, and never anything else.</summary>
public enum Deed
{
    /// <summary>Run the line at 70 percent.</summary>
    Slow,

    /// <summary>Back to full speed.</summary>
    FullSpeed,

    /// <summary>Send somebody to look at the part.</summary>
    Look,

    /// <summary>Stop the line. The page asks a person to confirm it.</summary>
    Stop,
}

public readonly record struct Order(int Line, Deed What);

/// <summary>What a plant reports about itself. The words for each are in <c>Words.cs</c>.</summary>
public enum Told
{
    Slowed,
    FullSpeed,
    Stopped,
    Tripped,
    Restarted,
    LookingNow,
    FoundNothing,
    BearingWorn,
    BearingReplaced,
    FilterChanged,
    FittingTightened,
    ProbeReplaced,
    SensorReplaced,

    /// <summary>The readings show that the line does not run, and the feed did not say why.</summary>
    Halted,
}

/// <param name="Sensor">The sensor it is about, when it is about one.</param>
public readonly record struct FeedNote(int Line, Told What, Gauge? Sensor = null);

public static class Feeds
{
    /// <summary>The feed of a plant's shift. Swap the simulation for your own feed here.</summary>
    /// <param name="recording">A recording that its owner uploaded, which is played in place of the simulation.</param>
    public static IFeed Open(ulong seed, int shift, Recording? recording) => recording != null ? new ReplayFeed(recording) : new SimFeed(seed, Schedule.Of(seed, shift));
}
