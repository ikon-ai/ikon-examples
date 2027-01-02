/// <summary>The show's loop: it moves the station on, and has the host say what the station asks for.</summary>
public partial class NightLineApp
{
    private const int MostLines = 6;

    // A caller's words stay on the paper for this long at most
    private static readonly TimeSpan StaysOnPaper = TimeSpan.FromMinutes(10);

    /// <param name="UserId">Whose words they are, so they can be taken off. Null for the host.</param>
    private sealed record Printed(long Id, int Line, string Words, string? UserId, DateTimeOffset At);

    /// <summary>A link that the host's AI wrote ahead, with its voice.</summary>
    /// <param name="Number">The link of the night it was written for. It is said for no other.</param>
    private sealed record Written(int Number, LinkKind Kind, string Words, AudioClip? Clip, DateTimeOffset At);

    private readonly List<Printed> _paper = [];
    private long _printed;
    private long _trackBegan = NowMs;
    private int _said;
    private Written? _written;
    private int _writing;

    private async Task RunShowAsync()
    {
        var last = Stopwatch.GetTimestamp();

        while (!app.StoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(250, app.StoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            var now = Stopwatch.GetTimestamp();
            var passed = Stopwatch.GetElapsedTime(last, now).TotalSeconds;
            last = now;

            try
            {
                Tick(passed);
            }
            catch (Exception e)
            {
                // The next tick tries again: a show that stops for one bad moment is worse than one that stumbles
                Log.Instance.Error($"The show stumbled: {e.GetType().Name}");
            }
        }
    }

    /// <summary>What the station did in one go, with the numbers it had at that moment.</summary>
    private readonly record struct Done(IReadOnlyList<Happening> Happened, int Due, int Number);

    /// <summary>Every change that makes the station ask for something goes through here, one at a time. The others (a new caller, a press, an answer) are made under the same lock where they happen.</summary>
    private Done Change(Func<Station, IReadOnlyList<Happening>> act)
    {
        lock (_gate)
        {
            var happened = act(_station);
            return new Done(happened, _station.Due, _station.LinkNumber);
        }
    }

    private void Tick(double passed)
    {
        Done? done = null;
        var hasPaused = false;
        var isAnybodyHere = !_pages.IsEmpty;

        lock (_gate)
        {
            if (!isAnybodyHere)
            {
                if (!_station.IsPaused)
                {
                    // Nobody has the page open: no show, no host and no AI, until somebody comes
                    _station.Pause();
                    _paper.Clear();
                    _talk.Clear();
                    _written = null;
                    Log.Instance.Info("The station is off the air: nobody is here");
                    hasPaused = true;
                }
            }
            else
            {
                if (_station.IsPaused)
                {
                    Log.Instance.Info("The station is on the air");
                }

                // A machine that slept for a minute does not make the show jump a minute
                done = Change(station => station.IsPaused ? station.Resume() : station.Advance(Math.Min(passed, 1)));
                _paper.RemoveAll(t => t.UserId != null && DateTimeOffset.UtcNow - t.At > StaysOnPaper);
            }
        }

        if (hasPaused)
        {
            // What every page gets still holds the callers' words, and anybody who connects could read them: it is written again, empty
            Show();
        }

        if (done is { } did)
        {
            Handle(did);
        }
    }

    /// <summary>Does what the station asked for, and shows the pages what changed.</summary>
    private void Handle(Done done)
    {
        var (happened, due, number) = done;

        foreach (var happening in happened)
        {
            switch (happening)
            {
                case BedBegan:
                    _trackBegan = NowMs;
                    WriteAheadAsync().ObserveInBackground();
                    break;

                case LinkDue link:
                    SayLinkAsync(link.Kind, number, due).ObserveInBackground();
                    break;

                case GreetingDue greeting:
                    SayReadyAsync(Lines.Greeting(greeting.Line, Interlocked.Increment(ref _said)), due).ObserveInBackground();
                    break;

                case FarewellDue farewell:
                    SayReadyAsync(Lines.Farewell(farewell.Why, Interlocked.Increment(ref _said)), due).ObserveInBackground();
                    break;

                case CallOver over:
                    lock (_gate)
                    {
                        _talk.Clear();
                    }

                    if (over.Why is CallEnd.Quiet or CallEnd.Lost or CallEnd.TimeUp && app.Clients[over.Client] != null)
                    {
                        _problem.SetFor(over.Client, over.Why switch
                        {
                            CallEnd.Quiet => "Your line went quiet, so the show moved on. You can call again.",
                            CallEnd.TimeUp => "Your time on the air was up. You can call again.",
                            _ => "The call couldn't go on. You can call again later.",
                        });
                    }

                    break;
            }
        }

        Show();
    }

    /// <summary>The host says the link that is due: the one her AI wrote ahead when it is ready and still fits, or else a ready line.</summary>
    private async Task SayLinkAsync(LinkKind kind, int number, int due)
    {
        var written = Interlocked.Exchange(ref _written, null);

        if (written != null && written.Number == number && written.Kind == kind && DateTimeOffset.UtcNow - written.At < WrittenLasts)
        {
            // What a model wrote is said with the voice it got when it was written, or only typed. It is never kept as a file
            Say(written.Words, written.Clip, due);
        }
        else
        {
            await SayReadyAsync(Lines.Ready(kind, number), due);
        }
    }

    /// <summary>The host says one of her ready lines, whose voice is made once and kept.</summary>
    private async Task SayReadyAsync(string words, int due) =>
        // With nobody tuned in, the words only go on the paper, and no voice is fetched
        Say(words, Ears().Length > 0 ? await ReadyClipAsync(words) : null, due);

    /// <summary>The host says something the station asked for, and the station is told how long it takes.</summary>
    /// <param name="due">What the station asked for. When it has moved on by the time the voice is there, nothing is said.</param>
    private void Say(string words, AudioClip? clip, int due)
    {
        lock (_gate)
        {
            if (!_station.Speak(due, clip == null ? Lines.ReadingSeconds(words) : Seconds(clip)))
            {
                return;
            }

            Print(0, words, null);
        }

        Play(clip);
        Show();
    }

    private void Play(AudioClip? clip)
    {
        var ears = Ears();

        if (clip != null && ears.Length > 0)
        {
            Audio.Play(MediaTargets.To(ears), clip, new PlayOptions { Slot = HostSlot, Mode = AudioMixMode.Replace, Volume = 1 });
        }
    }

    /// <summary>Writes a line on the paper that every page shows. Only call it with words that passed the check, or with the station's own, and only while holding the lock.</summary>
    private void Print(int line, string words, string? userId)
    {
        _paper.Add(new Printed(++_printed, line, words, userId, DateTimeOffset.UtcNow));

        while (_paper.Count > MostLines)
        {
            _paper.RemoveAt(0);
        }
    }
}
