/// <summary>What the pointer does. The browser gets the name in small letters.</summary>
public enum Phase
{
    /// <summary>Nothing has been asked.</summary>
    Idle,

    /// <summary>A picture is being looked at.</summary>
    Looking,

    /// <summary>The pointer shows a place and waits until it is pressed.</summary>
    Pointing,

    /// <summary>The next press can't be taken back. The person decides before the place is shown.</summary>
    Careful,

    /// <summary>The place is not sure, so the person is asked instead.</summary>
    Unsure,
    Finished,

    /// <summary>The look failed. The person can try again.</summary>
    Trouble,
    Paused,
}

/// <summary>Why a picture was looked at.</summary>
public enum Why
{
    Ask,

    /// <summary>The person has said something more.</summary>
    Say,

    /// <summary>The person says that the step is done.</summary>
    Next,

    /// <summary>The person wants the same step looked for once more. They haven't said that it is done.</summary>
    Again,

    /// <summary>The person says that the place is wrong or not there.</summary>
    Lost,

    /// <summary>The browser noticed that the screen is another one.</summary>
    Changed,
}

/// <summary>One step as it was shown.</summary>
/// <param name="Control">What is pressed, in words that a model finds it by.</param>
public sealed record Step(string Say, string Control, Box Place);

/// <summary>What the page has to show now.</summary>
/// <param name="Place">Null in every phase but <see cref="Phase.Pointing"/>.</param>
public sealed record Move(Phase Phase, string Say, string Praise = "", Box? Place = null, bool IsRisky = false);

/// <summary>What a look at the screen found, checked.</summary>
/// <param name="What">point, wait, finished or ask.</param>
/// <param name="Doubt">What to say instead when the place turns out not to be sure.</param>
/// <param name="Warning">What can't be taken back, or empty.</param>
/// <param name="Place">Null unless two looks agree on it.</param>
public sealed record Finding(string What, string Say, string Control, string Doubt, string Praise, string Warning, Box? Place);

/// <summary>One question and the way to its answer, step by step. It holds words and places, and never a picture.</summary>
public sealed class Help(string question)
{
    /// <summary>After this many looks at one step the browser stops sending by itself, and waits for the person.</summary>
    public const int MostLooksByItself = 6;

    private const int MostSteps = 30;
    private const int MostWords = 6;

    // For the rare answer that leaves its question out
    private const string NoWords = "I'm not sure where that is. Do you see it?";

    private readonly List<string> _words = [question];
    private readonly List<Step> _done = [];
    private Step? _held;
    private string _warning = "";

    // The person has read the warning about the step that is shown
    private bool _isAccepted;
    private int _looks;

    public Step? Now { get; private set; }
    public Phase Phase { get; private set; } = Phase.Looking;
    public IReadOnlyList<Step> Done => _done;

    /// <summary>The number of the step that is shown, from 1.</summary>
    public int Number => _done.Count + 1;

    public bool IsOver => Phase is Phase.Finished or Phase.Idle;

    /// <summary>True when a change on the screen is worth another look.</summary>
    public bool MayLook(Why why) => why != Why.Changed || (Phase is Phase.Pointing or Phase.Unsure && _looks < MostLooksByItself);

    public void Say(string words)
    {
        _words.Add(words);

        // The first is what they want, and the last ones are where they are
        if (_words.Count > MostWords)
        {
            _words.RemoveAt(1);
        }
    }

    /// <summary>What the model gets to read beside the picture.</summary>
    public string Situation(Why why)
    {
        var text = new StringBuilder($"The person asks: «{_words[0]}»");

        foreach (var more in _words.Skip(1))
        {
            text.Append($"\nThen they say: «{more}»");
        }

        if (_done.Count > 0)
        {
            text.Append("\n\nSteps that are done:");

            foreach (var step in _done.TakeLast(8))
            {
                text.Append($"\n- {step.Say}");
            }
        }

        if (Now is { } now)
        {
            text.Append($"\n\nThe step you gave last: {now.Say} (the control: {now.Control})\n");
            text.Append(why switch
            {
                Why.Next => "The person says that they have done it. Look at what the screen shows now and go on from there.",
                Why.Again => "The person asks you to look once more. They haven't said that the step is done.",
                Why.Lost => "The person says that this is the wrong place, or that it isn't there. Find another way, or ask them.",
                Why.Say => "Take what the person said last into account. If it is about something else, help with that instead.",
                _ => "The screen has changed since then. See whether that step is done. When something else has happened, find the way from here.",
            });
        }

        return text.ToString();
    }

    /// <summary>Turns a finding into what the page shows. Null when everything stays as it is.</summary>
    public Move? Take(Finding found, Why why)
    {
        var isThere = Now is { } now && found.Place is { } place && now.Place.Has(place.Middle);
        var isSame = isThere && found.Control == Now!.Control;

        // By itself the model words the same control differently each time. Without praise or a warning, the same place is the same step
        if (why == Why.Changed && (found.What == "wait" || (isThere && found.Praise.Length == 0 && (found.Warning.Length == 0 || _isAccepted))))
        {
            _looks++;
            return null;
        }

        // Not done yet, so what was shown is shown again and nothing is counted
        if (found.What == "wait" && why != Why.Lost)
        {
            if (_held != null)
            {
                return Go(new Move(Phase.Careful, _warning));
            }

            if (Now is { } still)
            {
                return Go(new Move(Phase.Pointing, still.Say, "", still.Place, _isAccepted));
            }
        }

        _looks = 0;
        _held = null;

        // The step counts as done when the model saw that it was, or when the person says so and the way goes on
        var isDone = Now != null && (found.Praise.Length > 0 || (why == Why.Next && !isSame) || found.What == "finished") && why != Why.Lost;

        if (isDone)
        {
            _done.Add(Now!);
            (Now, _isAccepted) = (null, false);
        }

        var praise = isDone ? found.Praise : "";

        if (found.What == "finished")
        {
            return Go(new Move(Phase.Finished, found.Say, praise));
        }

        if (_done.Count >= MostSteps || found.What != "point" || found.Place is not { } sure)
        {
            var doubt = found.What == "point" ? found.Doubt : found.Say;
            return Go(new Move(Phase.Unsure, doubt.Length > 0 ? doubt : NoWords, praise));
        }

        var next = new Step(found.Say, found.Control, sure);

        if (found.Warning.Length > 0)
        {
            (_held, _warning, Now, _isAccepted) = (next, found.Warning, null, false);
            return Go(new Move(Phase.Careful, found.Warning, praise));
        }

        (Now, _isAccepted) = (next, false);
        return Go(new Move(Phase.Pointing, next.Say, praise, next.Place));
    }

    /// <summary>The person has read the warning and wants to see the place.</summary>
    public Move? ShowRisky()
    {
        if (_held is not { } held)
        {
            return null;
        }

        (Now, _held, _isAccepted) = (held, null, true);
        return Go(new Move(Phase.Pointing, held.Say, "", held.Place, IsRisky: true));
    }

    public Move Stop()
    {
        _held = null;
        return Go(new Move(Phase.Idle, ""));
    }

    private Move Go(Move move)
    {
        Phase = move.Phase;
        return move;
    }
}
