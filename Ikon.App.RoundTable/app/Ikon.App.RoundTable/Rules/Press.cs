/// <summary>The sound of one press of the button to talk. It takes no more than the longest press, however long the button is held.</summary>
/// <param name="longest">The longest press that is listened to.</param>
public sealed class Press(int rate, int channels, TimeSpan longest)
{
    /// <summary>A press shorter than this is a slip of the thumb, and no recognizer gets it.</summary>
    public static readonly TimeSpan Shortest = TimeSpan.FromSeconds(0.3);

    private readonly long _most = (long)(longest.TotalSeconds * rate * Math.Max(1, channels));
    private readonly List<float> _samples = [];

    public int Rate => rate;

    public int Channels => Math.Max(1, channels);

    public TimeSpan Length => TimeSpan.FromSeconds(_samples.Count / (double)(rate * Channels));

    public bool IsWorthHearing => Length >= Shortest;

    /// <summary>The button was held for longer than the longest press, so the end of what was said is missing.</summary>
    public bool IsCutOff { get; private set; }

    /// <summary>Adds what the microphone has sent. What comes after the longest press is dropped.</summary>
    public void Add(ReadOnlySpan<float> samples)
    {
        var room = (int)Math.Min(samples.Length, _most - _samples.Count);
        IsCutOff |= room < samples.Length;

        if (room > 0)
        {
            _samples.AddRange(samples[..room]);
        }
    }

    public float[] Sound() => [.. _samples];
}

/// <summary>
/// Who has the floor. While the person holds the button to talk, or what they said is being written down, the floor is theirs,
/// and no adviser starts a line. Whoever uses it from several threads holds a lock.
/// </summary>
public sealed class Floor
{
    private int _held;
    private TaskCompletionSource? _free;

    /// <summary>The person is talking or is being listened to, so no adviser may start to speak.</summary>
    public bool IsThePersons => _free != null;

    /// <summary>Ends when the floor is free again, or null when it is free now.</summary>
    public Task? Free => _free?.Task;

    /// <summary>A press of the button begins. Several pages of one person may each hold one.</summary>
    public void Take()
    {
        _free ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _held++;
    }

    /// <summary>One press has been dealt with. The floor is free when none is left.</summary>
    /// <returns>Whether the floor is free now.</returns>
    public bool Give()
    {
        _held = Math.Max(0, _held - 1);

        if (_held == 0)
        {
            GiveUp();
        }

        return _held == 0;
    }

    /// <summary>The floor is free, whatever was held: a press that never ended is not waited for any longer.</summary>
    public void GiveUp()
    {
        _held = 0;
        _free?.TrySetResult();
        _free = null;
    }
}

/// <summary>What was on the table when the person began to say something.</summary>
/// <param name="Table">The number of the table: it changes whenever the table is cleared.</param>
/// <param name="IsBusy">A decision was being read or argued, so what they say is meant for that debate.</param>
public readonly record struct Moment(int Table, bool IsBusy)
{
    /// <summary>
    /// Whether what was begun then still belongs to the table as it is now. Words that were meant for a debate are not a new decision once that debate is over:
    /// they would clear its memo and use up one of the day's decisions.
    /// </summary>
    public bool IsStill(Moment now) => Table == now.Table && (!IsBusy || now.IsBusy);
}
