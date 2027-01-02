using System.Text.RegularExpressions;
using Planet.Feeds;
using Planet.Gibs;

namespace Planet.Voice;

// Everything the interpreter is allowed to know about the room's current situation. Passing it in
// rather than reaching for app state keeps interpretation testable, and makes it obvious that a
// relative instruction is only meaningful against a stated frame.
public sealed record VoiceContext
{
    public required Viewport Viewport { get; init; }

    public required GibsLayer Layer { get; init; }

    public required string ImageryWhen { get; init; }

    public required IReadOnlyList<string> Watchlist { get; init; }

    public string? CurrentBriefing { get; init; }

    // The place the camera is over, named. Half of what makes a spoken question answerable is
    // knowing what "here" means; the other half is repairing a name the recogniser only half caught,
    // which can only be done against a subject already known to be on screen.
    public string? LookingAt { get; init; }

    // The last few exchanges, oldest first: "show me Iceland", "and closer", "what about last week". Each
    // after the first means nothing alone.
    public IReadOnlyList<string> Recent { get; init; } = [];
}

// Turns what was said into what to do. The phrases people use most ("closer", "north a bit") are
// matched in code, so the camera moves in the same breath. Everything else, and every language but
// English, goes to a model.
public static partial class CommandInterpreter
{
    public static async Task<VoiceCommand> InterpretAsync(string utterance, VoiceContext context, CancellationToken cancellationToken, ModelStream? model = null)
    {
        var fast = FastPath(utterance);

        if (fast != null)
        {
            return fast;
        }

        if (string.IsNullOrWhiteSpace(utterance) || utterance.Trim().Length < 3)
        {
            return VoiceCommand.Nothing;
        }

        try
        {
            var command = $"""
                    The wall is showing {context.Layer.Title}, imagery {context.ImageryWhen}, centred at
                    {context.Viewport.Latitude:F2},{context.Viewport.Longitude:F2} at zoom {context.Viewport.Zoom:F1}
                    (this layer stops at zoom {context.Layer.MaxZoom}).

                    The camera is over: {(string.IsNullOrWhiteSpace(context.LookingAt) ? "open water or somewhere unnamed" : context.LookingAt)}

                    On the watchlist right now:
                    {(context.Watchlist.Count == 0 ? "- nothing yet" : string.Join("\n", context.Watchlist.Select(w => $"- {w}")))}

                    {(context.CurrentBriefing == null ? "" : $"The briefing on screen is: {context.CurrentBriefing}")}

                    {(context.Recent.Count == 0 ? "" : "Just said in this room, oldest first:\n" + string.Join("\n", context.Recent.Select(r => $"- {r}")))}

                    Someone in the room said: "{utterance}"
                    """;

            var draft = model == null
                ? await Emerge.Run<VoiceCommandDraft>(LLMModel.Claude45Haiku, pass => Configure(pass, command), cancellationToken)
                : await Emerge.Run<VoiceCommandDraft>(LLMModel.Claude45Haiku, pass => Configure(pass, command), model, cancellationToken);

            return Validate(draft);
        }
        catch (EmergenceStoppedException ex)
        {
            // What was said is not logged.
            Log.Instance.Warning($"A request of {utterance.Length} characters could not be read: {ex.GetType().Name}");
            return VoiceCommand.Nothing;
        }
    }

    // English phrases that need no model. Deliberately narrow: a pattern that fires on something it
    // should not have costs the room a wrong camera move, which is worse than the round trip it
    // saved. Any other language falls through to the model by construction.
    public static VoiceCommand? FastPath(string utterance)
    {
        if (string.IsNullOrWhiteSpace(utterance))
        {
            return null;
        }

        var said = utterance.Trim().ToLowerInvariant().TrimEnd('.', '!', '?');
        var magnitude = ReadMagnitude(said);

        if (ZoomOutPattern().IsMatch(said))
        {
            return new VoiceCommand { Intent = VoiceIntent.ZoomOut, Magnitude = magnitude };
        }

        if (ZoomInPattern().IsMatch(said))
        {
            return new VoiceCommand { Intent = VoiceIntent.ZoomIn, Magnitude = magnitude };
        }

        var pan = PanPattern().Match(said);

        if (pan.Success)
        {
            return new VoiceCommand
            {
                Intent = VoiceIntent.Pan,
                Direction = pan.Groups[1].Value switch
                {
                    "north" or "up" => PanDirection.North,
                    "south" or "down" => PanDirection.South,
                    "east" or "right" => PanDirection.East,
                    _ => PanDirection.West,
                },
                Magnitude = magnitude,
            };
        }

        if (NextPattern().IsMatch(said))
        {
            return new VoiceCommand { Intent = VoiceIntent.NextBriefing };
        }

        if (PreviousPattern().IsMatch(said))
        {
            return new VoiceCommand { Intent = VoiceIntent.PreviousBriefing };
        }

        if (HoldPattern().IsMatch(said))
        {
            return new VoiceCommand { Intent = VoiceIntent.HoldAmbient };
        }

        if (ResumePattern().IsMatch(said))
        {
            return new VoiceCommand { Intent = VoiceIntent.ResumeAmbient };
        }

        if (QuietPattern().IsMatch(said))
        {
            return new VoiceCommand { Intent = VoiceIntent.Quiet };
        }

        if (WatchlistPattern().IsMatch(said))
        {
            return new VoiceCommand { Intent = VoiceIntent.ListWatchlist };
        }

        return null;
    }

    // Turns the draft into something the app will act on, or into None. The gazetteer wins over the
    // model's coordinates wherever it has the place, because a model asked for the middle of the
    // Baltic answers with somewhere off Gotland and a framing of forty kilometres.
    public static VoiceCommand Validate(VoiceCommandDraft draft)
    {
        var intent = ParseIntent(draft.Intent);

        if (intent == VoiceIntent.None)
        {
            return VoiceCommand.Nothing;
        }

        // Spoken, so a half-heard name still lands.
        var known = Gazetteer.FindSpoken(string.IsNullOrWhiteSpace(draft.Place) ? null : draft.Place);

        double? latitude = null;
        double? longitude = null;
        double? span = null;

        // A kind of imagery can come with a place to see it over, and works without one.
        if (intent == VoiceIntent.GoToPlace || (intent == VoiceIntent.SetLayer && !string.IsNullOrWhiteSpace(draft.Place)))
        {
            if (known is { } place)
            {
                latitude = place.Latitude;
                longitude = place.Longitude;
                span = place.SpanKilometres;
            }
            else if (draft.Latitude is >= -90 and <= 90 && draft.Longitude is >= -180 and <= 180 &&
                     (Math.Abs(draft.Latitude) > 0.01 || Math.Abs(draft.Longitude) > 0.01))
            {
                latitude = draft.Latitude;
                longitude = draft.Longitude;
                span = draft.SpanKilometres is > 5 and < 20000 ? draft.SpanKilometres : 600;
            }
            else if (intent == VoiceIntent.GoToPlace)
            {
                // The place could not be resolved at all. Saying so is the useful outcome; moving the
                // camera to 0,0 in the Gulf of Guinea is not.
                return new VoiceCommand
                {
                    Intent = VoiceIntent.Answer,
                    Reply = string.IsNullOrWhiteSpace(draft.Place)
                        ? "I did not catch where you wanted to go"
                        : $"I could not place {draft.Place}",
                };
            }
        }

        return new VoiceCommand
        {
            Intent = intent,
            Magnitude = ParseMagnitude(draft.Magnitude),
            Direction = ParseDirection(draft.Direction),
            Place = known is { } match
                ? match.Name
                : string.IsNullOrWhiteSpace(draft.Place) ? null : draft.Place.Trim(),
            Latitude = latitude,
            Longitude = longitude,
            SpanKilometres = span,
            LayerQuery = string.IsNullOrWhiteSpace(draft.Layer) ? null : draft.Layer.Trim(),
            Off = draft.Off,
            Focus = WatchFocusRules.Parse(draft.Focus),
            Topic = string.IsNullOrWhiteSpace(draft.Topic) ? null : draft.Topic.Trim(),
            DaysBack = intent == VoiceIntent.SetTime ? Math.Clamp(draft.DaysBack, 0, 5000) : null,
            BriefingQuery = string.IsNullOrWhiteSpace(draft.Briefing) ? null : draft.Briefing.Trim(),
            Reply = string.IsNullOrWhiteSpace(draft.Reply) ? null : draft.Reply.Trim(),
        };
    }

    // The gazetteer's names ride along so the model answers with the wall's own name for a place,
    // in whatever language the room spoke — "Itämeri" comes back as "The Baltic" and matches
    // exactly, with no article-stripping or translation in code.
    private static readonly string SystemPrompt = $"""
        You turn a spoken instruction at a live globe on a screen into one command.
        The room may speak any language; the command fields are always in English.

        Intent is exactly one of: none, zoomin, zoomout, pan, gotoplace, focusbriefing, nextbriefing,
        previousbriefing, setlayer, settime, setfocus, answer, listwatchlist,
        holdambient, resumeambient, quiet, research.

        - A question naming a place — "what's happening in Asia", "anything going on in the Baltic",
          "how about Japan" — is "gotoplace". Take the wall there. It is a display: showing the place
          IS the answer, and the briefing for anything on the watchlist there is read out on arrival.
        - Use "answer" ONLY for a question about what is already on screen or on the watchlist —
          which layer this is, how old the imagery is, what the current briefing said, what else is
          being watched. Put the spoken answer in Reply. Two sentences at most, no lists.
        - Use "research" for ANY other question of fact about the world: what happened somewhere,
          who did what, whether something is true. You do not know the answer: your knowledge of
          current events is months out of date and this globe runs on live sources.

          Put a SEARCHABLE version of the question in Reply, not the raw words: resolve "here" and
          "there" to what the wall is looking at, apply the repair rules below, and keep their
          meaning exactly: a question stays a question, never a statement.
        - Use "gotoplace" when they name a place. A question about a person, a mission, a match or
          a company names none, even when you know where it happens: that is "research". Fill Place with the name exactly as it
          appears in the list of known places below when it is there, and with the plain English
          name otherwise. Fill Latitude, Longitude and SpanKilometres with your best estimate —
          SpanKilometres is how wide the shot should be, so a city is tens of kilometres and a sea is
          over a thousand.
        - Use "focusbriefing" when they mean one of the watchlist items, and put enough of its
          wording in Briefing to identify it.
        - Use "setlayer" when they ask to see a different kind of imagery; put their own words in
          Layer. When they also name a place for it ("night lights over Europe"), fill in the place too.
          Off is true only when they want it gone: "hide the rain", "no labels".
        - Use "settime" for a different date, with DaysBack as whole days before today. "Now" or
          "today" is 0, "yesterday" is 1, "last week" is 7.
        - Use "setfocus" when they say what the wall should be watching rather than where to look.
          Focus is "nature", "news" or "everything". When they name a subject to follow — "keep an
          eye on Iceland", "watch the space station" — put it in Topic as well. "Show me
          everything again" clears both.
        - Magnitude is slight, normal, large or full, from words like "a bit", "a lot", "all the way".
        - Direction is north, south, east or west, only for pan.
        - Use "none" only for speech that is plainly not addressed to the wall: a fragment with no
          verb, someone reading the screen back, or a sentence about something the wall has nothing
          to do with. A question about the world, however casually phrased — "so what's happening in
          Asia?" — IS addressed to the wall. Answering it is what the wall is for.

        The room is having a conversation, not issuing isolated orders. Read what was just said as
        the context for what is being said now: "and closer" means closer on whatever the last
        instruction moved to, "what about there" refers to the last place named, "who was he" is
        about whoever the last answer was about. Resolve it against those exchanges before deciding
        that a sentence names nothing.

        WHAT THEY SAID IS A TRANSCRIPT, AND TRANSCRIPTS ARE WRONG. This is a microphone across a
        room, and the names this wall deals in are the ones a recogniser handles worst — foreign
        place names and surnames. Assume the words are approximately right and the
        proper nouns are approximately wrong.

        - A proper noun that is not a real thing is a mis-hearing of one that is. Say it aloud and
          find the real name it sounds like: "ray kjavik" is Reykjavik, "the strait of hormuse"
          is the Strait of Hormuz. Prefer a name from
          the known places below, and prefer one near where the camera already is, because that
          is what the room is looking at.
        - A place can be described rather than named. "The capital of Peru" is Lima, "the biggest
          city in Japan" is Tokyo, "that volcano" is whatever the briefing on screen names.
          Resolve the description to the place and put the PLACE in Place.
        - A sentence can arrive in halves, because a pause in the middle of speaking ends a turn.
          If what was just said was not taken as an instruction and this continues it, read the two
          together as one sentence — "zoom in on" then "Lisbon" is one request.
        - When nothing plausible fits, say so rather than guessing at a place: a wrong camera move is
          worse than none. But try first. Refusing a name because the transcript spelled it oddly is
          the most common way this wall fails a room.

        Never invent a place that was never referred to at all. Never answer a question you have not
        been given the facts for — that is what "research" is for, and reaching for it is always
        better than answering from memory.

        Known places:
        {Gazetteer.NamesForPrompt}
        """;

    private static void Configure(EmergePass<VoiceCommandDraft> pass, string command)
    {
        pass.SystemPrompt = SystemPrompt;
        pass.Temperature = 0.1;
        pass.Command = command;
    }

    private static VoiceMagnitude ReadMagnitude(string said)
    {
        if (FullPattern().IsMatch(said))
        {
            return VoiceMagnitude.Full;
        }

        if (LargePattern().IsMatch(said))
        {
            return VoiceMagnitude.Large;
        }

        if (SlightPattern().IsMatch(said))
        {
            return VoiceMagnitude.Slight;
        }

        return VoiceMagnitude.Normal;
    }

    private static VoiceIntent ParseIntent(string? value)
    {
        return (value ?? "").Trim().ToLowerInvariant().Replace(" ", "").Replace("_", "") switch
        {
            "zoomin" => VoiceIntent.ZoomIn,
            "zoomout" => VoiceIntent.ZoomOut,
            "pan" => VoiceIntent.Pan,
            "gotoplace" or "goto" => VoiceIntent.GoToPlace,
            "focusbriefing" or "focus" => VoiceIntent.FocusBriefing,
            "nextbriefing" or "next" => VoiceIntent.NextBriefing,
            "previousbriefing" or "previous" => VoiceIntent.PreviousBriefing,
            "setlayer" => VoiceIntent.SetLayer,
            "settime" => VoiceIntent.SetTime,
            "setfocus" or "focus" => VoiceIntent.SetFocus,
            "answer" => VoiceIntent.Answer,
            "research" => VoiceIntent.Research,
            "listwatchlist" or "watchlist" => VoiceIntent.ListWatchlist,
            "holdambient" or "hold" => VoiceIntent.HoldAmbient,
            "resumeambient" or "resume" => VoiceIntent.ResumeAmbient,
            "quiet" or "mute" => VoiceIntent.Quiet,
            _ => VoiceIntent.None,
        };
    }

    private static VoiceMagnitude ParseMagnitude(string? value)
    {
        return (value ?? "").Trim().ToLowerInvariant() switch
        {
            "slight" => VoiceMagnitude.Slight,
            "large" => VoiceMagnitude.Large,
            "full" => VoiceMagnitude.Full,
            _ => VoiceMagnitude.Normal,
        };
    }

    private static PanDirection ParseDirection(string? value)
    {
        return (value ?? "").Trim().ToLowerInvariant() switch
        {
            "north" or "up" => PanDirection.North,
            "south" or "down" => PanDirection.South,
            "east" or "right" => PanDirection.East,
            "west" or "left" => PanDirection.West,
            _ => PanDirection.None,
        };
    }

    [GeneratedRegex(@"\b(zoom (in|closer)|closer|move in|go in|tighter|closer in)\b(?! (on|to|into|over|at)\b)")]
    private static partial Regex ZoomInPattern();

    [GeneratedRegex(@"\b(zoom out|back out|wider|pull back|further out|larger view|bigger picture|wide shot|zoom back)\b")]
    private static partial Regex ZoomOutPattern();

    [GeneratedRegex(@"\b(?:move |pan |go |shift )(?:to the )?(north|south|east|west|up|down|left|right)\b")]
    private static partial Regex PanPattern();

    [GeneratedRegex(@"^(ok |okay |and )?(next|next one|next story|the next one|move on|what else)( please)?$")]
    private static partial Regex NextPattern();

    [GeneratedRegex(@"^(ok |okay |and )?(previous|previous one|previous story|the previous one|go back|last one|back to that)( please)?$")]
    private static partial Regex PreviousPattern();

    [GeneratedRegex(@"\b(hold (it|there|here)|stay (here|there|on this)|stop (moving|rotating|cycling)|wait here)\b")]
    private static partial Regex HoldPattern();

    [GeneratedRegex(@"^(ok |okay |and )?(carry on|keep going|resume|continue|start again)( please)?$")]
    private static partial Regex ResumePattern();

    [GeneratedRegex(@"^(ok |okay |please )?(quiet|be quiet|stop talking|mute|silence)( please)?$")]
    private static partial Regex QuietPattern();

    [GeneratedRegex(@"\b(what are you watching|what's on the list|watchlist|what are we watching|anything else happening)\b")]
    private static partial Regex WatchlistPattern();

    [GeneratedRegex(@"\b(a bit|a little|slightly|a touch|a tad|a hair)\b")]
    private static partial Regex SlightPattern();

    // "right" is deliberately absent: "move right" is a direction, and reading it as a magnitude
    // would turn every rightward pan into a large one.
    [GeneratedRegex(@"\b(a lot|much|way|far)\b")]
    private static partial Regex LargePattern();

    [GeneratedRegex(@"\b(all the way|completely|whole (world|planet|earth)|as far as)\b")]
    private static partial Regex FullPattern();
}
