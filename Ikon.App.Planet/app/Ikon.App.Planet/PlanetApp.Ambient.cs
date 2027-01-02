public partial class PlanetApp
{
    private static readonly TimeSpan Dwell = TimeSpan.FromSeconds(24);

    // After anyone speaks or touches something, the planet stays where they put it.
    private static readonly TimeSpan QuietAfterInteraction = TimeSpan.FromMinutes(2);

    // How long the whole planet stands before the first story, so the globe is seen as a globe.
    private static readonly TimeSpan Opening = TimeSpan.FromSeconds(6);

    // Held as ticks and read through Volatile because a DateTimeOffset is wider than a word: a torn
    // read could land far in the future and stop the rotation for good.
    private long _lastInteractionTicks;

    // Touched only by the rotation loop, which is a single task.
    private DateTimeOffset _lastRotationUtc;

    private DateTimeOffset LastInteractionUtc
    {
        get => new(Volatile.Read(ref _lastInteractionTicks), TimeSpan.Zero);
        set => Volatile.Write(ref _lastInteractionTicks, value.UtcTicks);
    }

    private void StartAmbient(CancellationToken cancellationToken)
    {
        _ = Task.Run(() => AmbientLoopAsync(cancellationToken), cancellationToken);
    }

    private async Task AmbientLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(Opening, cancellationToken);

            while (!cancellationToken.IsCancellationRequested)
            {
                if (ShouldRotate())
                {
                    _lastRotationUtc = DateTimeOffset.UtcNow;
                    ShowNextStory();
                }

                await CloseForgottenMicsAsync();
                _recentTurns.DropOld(DateTimeOffset.UtcNow);

                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // The app is stopping.
        }
    }

    private bool ShouldRotate()
    {
        var now = DateTimeOffset.UtcNow;

        return _ambient.Value
               && _briefings.Count > 0
               && _voiceState.Value is not ("listening" or "thinking" or "speaking")
               && now - _lastRotationUtc >= Dwell
               && now - LastInteractionUtc > QuietAfterInteraction;
    }

    // The app says nothing here. It speaks only to somebody who asked for something, because people mute
    // a screen that talks to an empty room every half minute.
    private void ShowNextStory()
    {
        var briefings = _briefings.ToArray();
        var current = Array.FindIndex(briefings, b => b.Id == _shown.Value?.Id);

        ClearWords();
        FocusBriefing(briefings[(current + 1) % briefings.Length], close: false, seconds: 5);
    }
}
