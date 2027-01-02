/// <summary>What people do with a creature that is there: touch it, talk to it, give it another name.</summary>
public partial class DoodlebeastApp
{
    private const LLMModel Talker = LLMModel.Gemini35FlashLite;
    private const LLMModel SecondTalker = LLMModel.Gpt61Terra;
    private const int LongestSaid = 140;

    /// <summary>Turns what is said to a creature into text, one press of the button at a time. It keeps nothing of what it hears and trains on nothing.</summary>
    /// <remarks>A press is recognised as a whole when it ends, so this must be a model that takes a finished recording. Google's Chirp 3 only listens along, and heard nothing here.</remarks>
    private const SpeechRecognizerModel Hearing = SpeechRecognizerModel.WhisperLarge3Turbo;

    private static readonly TimeSpan LongestReply = TimeSpan.FromSeconds(8);

    /// <summary>The longest that the microphone is held for one press. A sentence to a creature takes a few seconds.</summary>
    private static readonly TimeSpan LongestPress = TimeSpan.FromSeconds(30);

    /// <summary>A creature that is touched jumps and says something, unless it is busy with another one. Whoever touched it gets its card.</summary>
    private void Touch(string id)
    {
        _chosen.Value = _beasts.Value.Any(b => b.Id == id) ? id : null;
        _isRenaming.Value = false;

        lock (_gate)
        {
            if (_meadow.Touch(id, Now))
            {
                Say(id, Moment.Touched, Now + 0.15);
                Show(Now);
            }
        }
    }

    /// <summary>Says something to a creature, which answers in its own voice. Everybody in the meadow sees the answer, and nobody the words it answers.</summary>
    private async Task TalkAsync(string id, string words)
    {
        var said = Nature.Clean(words.Length > LongestSaid ? words[..LongestSaid] : words, LongestSaid);

        if (said == null || _beasts.Value.FirstOrDefault(b => b.Id == id) is not { } beast)
        {
            return;
        }

        await UseAsync(ReactiveScope.UserId, ReactiveScope.ClientId, Costly.Talks);
        _isBusy.Value = true;
        var clock = Stopwatch.StartNew();

        try
        {
            var isKind = IsFriendlyAsync(new ClassificationInput { Text = said });
            var answering = AskAsync<Script.Reply>([Talker, SecondTalker], LongestReply, Script.Talker(beast.Nature), $"Somebody says to you: {JsonSerializer.Serialize(said)}", r => Nature.Clean(r.Line, Nature.LongestLine) == null ? "One line of at most ten words." : null);

            // To unkind words a creature says what it says when it hides, and no model's answer to them is shown
            var line = await isKind && Nature.Clean((await answering).Line, Nature.LongestLine) is { } answer && await IsFineAsync(answer) ? answer : beast.Nature.Lines[Moment.Hide];

            lock (_gate)
            {
                // It may have been sent home or renamed while it thought
                if (_beasts.Value.Any(b => b.Id == id))
                {
                    Say(id, line, Now + 0.1);
                    Show(Now);
                }
            }

            Log.Instance.Debug(FormattableString.Invariant($"Creature {Mark(id)} answered after {clock.Elapsed.TotalSeconds:0.0} s"));
        }
        catch (Exception e) when (e is UserException or InvalidOperationException)
        {
            throw new UserException($"{beast.Nature.Name} didn't catch that. Try again in a moment.");
        }
        finally
        {
            _isBusy.Value = false;
        }
    }

    /// <summary>Counts a press of the microphone when it starts, heard or not, so that nobody holds it all day at the app's cost.</summary>
    private async Task PressAsync()
    {
        var client = ReactiveScope.ClientId;

        try
        {
            // A press leads to a talk, so none is counted when no talk is left
            if (UsedToday.WhyNotTalk() is { } reason)
            {
                throw new UserException(reason);
            }

            await UseAsync(ReactiveScope.UserId, client, Costly.Presses);
            _isHeld.Value = true;
            var press = _presses.Value + 1;
            _presses.Value = press;
            Task.Run(() => CutLateAsync(client, press)).ObserveInBackground();
        }
        catch (UserException)
        {
            // The message says why, and the microphone goes
            (_isHeld.Value, _isOwed.Value) = (false, false);
            throw;
        }
    }

    /// <summary>Takes the microphone from a press that is held longer than a sentence takes, because a press counts once however long it is and every second of it is paid for.</summary>
    private async Task CutLateAsync(int client, int press)
    {
        try
        {
            await Task.Delay(LongestPress, app.StoppingToken);

            if (!_isHeld.ValueFor(client) || _presses.ValueFor(client) != press)
            {
                return;
            }

            _isCut.SetFor(client, true);
            _isHeld.SetFor(client, false);
            _isOwed.SetFor(client, false);
            _problem.SetFor(client, $"That was long for one sentence. Say it in under {LongestPress.TotalSeconds:0} seconds.");
            await Task.Delay(TimeSpan.FromSeconds(2), app.StoppingToken);
            _isCut.SetFor(client, false);
        }
        catch (OperationCanceledException)
        {
            // The instance is stopping, and the press with it
        }
    }

    private void Release()
    {
        // After the day's last press the microphone stays until its words have come, or they would have nowhere to go
        _isOwed.Value = !_isCut.Value && UsedToday.WhyNotPress() != null;
        _isHeld.Value = false;
    }

    private async Task HeardAsync(string id, string said)
    {
        try
        {
            await TalkAsync(id, said);
        }
        finally
        {
            // Only the wait for these words is over. A finger that holds the button for the next ones keeps it
            _isOwed.Value = false;
        }
    }

    private string? WhyNotRename(string id) => IsExample(id) || _beasts.Value.FirstOrDefault(b => b.Id == id)?.Owner != Me ? "Only the person who drew a creature can name it." : null;

    /// <summary>Gives the person's own creature another name, once the name is checked.</summary>
    private async Task RenameAsync(string id, string name)
    {
        if (WhyNotRename(id) is { } reason)
        {
            throw new UserException(reason);
        }

        if (Nature.CleanName(name) is not { } clean)
        {
            throw new UserException("A name needs at least two letters.");
        }

        await UseAsync(ReactiveScope.UserId, ReactiveScope.ClientId, Costly.Names);
        _isBusy.Value = true;

        try
        {
            // Others see the name, so it is checked first, and a name that nobody could check is not used
            if (!await IsFineAsync(clean))
            {
                throw new UserException("That name can't be used here. Try another one.");
            }

            if (Here is not { } here || await _shelf.RenameAsync(id, Me, clean, here) is not { } renamed)
            {
                throw new UserException(Gone);
            }

            lock (_gate)
            {
                _beasts.Value = [.. _beasts.Value.Select(b => b.Id == id ? b with { Nature = renamed.Nature, Born = renamed.Born, NamedIn = renamed.NamedIn } : b)];
                Show(Now);
            }

            _album.Value = [.. _album.Value.Select(m => m.Id == id ? m with { Name = clean } : m)];
            _isRenaming.Value = false;
        }
        finally
        {
            _isBusy.Value = false;
        }
    }
}
