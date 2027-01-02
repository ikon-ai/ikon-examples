/// <summary>The voice of the AI. It speaks only when somebody spoke to it.</summary>
public partial class MinutesApp
{
    // Its provider keeps nothing of the words and trains on nothing: 'ikon model show' tells
    private const SpeechGeneratorModel Voices = SpeechGeneratorModel.AzureSpeechService;

    // One of the voices that speak every language in Languages.cs and recognise the language from the words
    private const string Voice = "en-US-AvaMultilingualNeural";
    private const int LongestAnswer = 240;
    private static readonly TimeSpan AnswerShows = TimeSpan.FromSeconds(8);


    // People have gone on to something else by then, so a later answer is only shown
    private static readonly TimeSpan LatestToSpeak = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(6);

    private int _answers;

    private async Task AnswerAsync(string words, Line asked)
    {
        var call = _call.Value;
        words = Rules.OneLine(Amounts.WithNamedSigns(words.Replace('[', ' ').Replace(']', ' '), call.Currencies), LongestAnswer);

        // It says nothing that nobody said, in the same way as it writes nothing of the kind
        if (Gaps.Pattern().IsMatch(Grounding.Check(words, Table.GroundOf(call), [], Table.HasNames(call.Language))))
        {
            Log.Instance.Info($"Kept an answer to line {asked.Number} of call {CallTag} back, because it had something in it that nobody said");
            return;
        }

        try
        {
            if (!await IsFineAsync(words).WaitAsync(LongestWait))
            {
                LeaveOut("");
                return;
            }
        }
        catch (TimeoutException)
        {
            // People have gone on talking, and an answer this late would only disturb them
            return;
        }

        // The words may have been deleted, or everybody may have left, while it was thinking
        var isSaid = false;
        Change(c =>
        {
            isSaid = _present.Count > 0 && c.LineOf(asked.Number) != null;
            return isSaid ? Rules.SayAloud(c, words, Now) : c;
        });

        if (!isSaid)
        {
            return;
        }

        _answer.Value = words;
        var number = Interlocked.Increment(ref _answers);

        if (Now - asked.To > LatestToSpeak.TotalSeconds)
        {
            ClearAnswerAsync(number, null).ObserveInBackground();
            return;
        }

        var heard = Audio.Speak(MediaTargets.To([.. _present.Keys]), words, new SpeechOptions { Model = Voices, Voice = Voice }, new PlayOptions { Slot = "speech", Mode = AudioMixMode.Replace });
        ClearAnswerAsync(number, heard).ObserveInBackground();
        await Task.WhenAny(heard.Started, Task.Delay(TimeSpan.FromSeconds(4)));
        Log.Instance.Info($"Call {CallTag}: answered aloud {Now - asked.To:0.00} s after line {asked.Number} ended");
    }

    private async Task ClearAnswerAsync(int number, AudioPlayback? heard)
    {
        if (heard != null)
        {
            await Task.WhenAny(heard.Completion, Task.Delay(TimeSpan.FromSeconds(40)));
        }

        if (heard?.Error is { } error)
        {
            // The words are on the screen all the same
            Log.Instance.Warning($"An answer in call {CallTag} was not heard: {error}");
        }

        await Task.Delay(AnswerShows);

        if (number == _answers)
        {
            _answer.Value = null;
        }
    }
}
