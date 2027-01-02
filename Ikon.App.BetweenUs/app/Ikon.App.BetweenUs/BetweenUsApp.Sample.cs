/// <summary>A conversation at a reception desk that was written for the app, shown until somebody talks. No microphone and no translator is needed for it.</summary>
public partial class BetweenUsApp
{
    private readonly ClientReactive<bool> _samplePlaying = new(false);

    // How many lines of the sample a page shows. While it plays, each line appears as it is spoken
    private readonly ClientReactive<int> _sampleShown = new(int.MaxValue);
    private CancellationTokenSource _samplePlay = new();

    /// <summary>The half that says each line of the sample: the desk and the visitor take turns.</summary>
    private static Side SampleSide(int index) => index % 2 == 0 ? Side.Near : Side.Far;

    private string[] SampleIn(string language) => _sample.GetValueOrDefault(Languages.Of(language).Code) ?? _sample[Languages.Fallback];

    /// <summary>The sample as one half reads it: every line in that half's own language. Its numbers are below zero, so none is taken for a line that was said.</summary>
    private IReadOnlyList<Shown> SampleFor(Side reader, string language) =>
        [.. SampleIn(language).Take(_sampleShown.Value).Select((text, i) => new Shown(-1 - i, SampleSide(i) == reader, text, language, LineState.Delivered, null))];

    /// <summary>Speaks the sample to the page that asked, each line in the language of the half that listens to it. A second press stops it.</summary>
    private void PlaySample()
    {
        var (userId, page) = (ReactiveScope.UserId, ReactiveScope.ClientId);

        if (_samplePlaying.Value)
        {
            StopSample();
            return;
        }

        CancellationToken stop;

        lock (_gate)
        {
            _samplePlay.Cancel();
            _samplePlay = new CancellationTokenSource();
            stop = _samplePlay.Token;
        }

        _samplePlaying.Value = true;

        // The press returns at once, so that the next press, which stops it, is not kept waiting
        PlaySampleAsync(userId, page, stop).ObserveInBackground(Unobserved);
    }

    private async Task PlaySampleAsync(string userId, int page, CancellationToken stop)
    {
        try
        {
            for (var i = 0; i < SampleIn(Languages.Fallback).Length && !stop.IsCancellationRequested; i++)
            {
                var room = _room.Value;

                if (!room.IsSample || !room.IsHere(userId))
                {
                    break;
                }

                var language = room.Languages[Rules.Other(SampleSide(i))];
                var text = SampleIn(language)[i];

                if (await WhyNotTakeAsync(userId, Costly.Characters, text.Length) is { } why)
                {
                    Notify(page, why);
                    break;
                }

                var spoken = Cast.For(SampleSide(i), language);
                _sampleShown.SetFor(page, i + 1);
                _voiced.Value = -1 - i;
                var heard = Audio.Speak(MediaTargets.To([page]), text, new SpeechOptions { Model = spoken.IsSecond ? SecondVoices : Voices, Voice = spoken.Name, Language = spoken.Locale }, new PlayOptions { Slot = "speech", Mode = AudioMixMode.Replace });
                await Task.WhenAny(heard.Completion, Task.Delay(LongestVoice, stop));

                if (heard.Error is { } error)
                {
                    Log.Instance.Warning($"The voice of the sample failed in {language}: {error.GetType().Name}");
                    Notify(page, "failed");
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Stopped by a press of a talk button or of the same button
        }
        finally
        {
            _samplePlaying.SetFor(page, false);
            _sampleShown.SetFor(page, int.MaxValue);

            if (_voiced.Value < 0)
            {
                _voiced.Value = null;
            }
        }
    }

    private void StopSample()
    {
        lock (_gate)
        {
            _samplePlay.Cancel();
        }

        if (_voiced.Value < 0)
        {
            Audio.Stop(MediaTargets.Everyone, "speech");
        }
    }
}
