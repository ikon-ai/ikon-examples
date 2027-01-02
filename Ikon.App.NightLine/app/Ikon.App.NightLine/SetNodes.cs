/// <summary>The radio set, drawn in the browser by frontend-node/src/lib/nightline. It also plays the music, which it builds from the track's numbers.</summary>
public static class SetNodes
{
    /// <param name="phase">0 music, 1 the host over music, 2 a call.</param>
    /// <param name="trackBegan">When the music began, in milliseconds of the server's clock.</param>
    /// <param name="lamps">For each phone line, with spaces between: 0 free, 1 somebody waits, 2 on the air.</param>
    /// <param name="paper">The lines on the paper as JSON: id, line (0 for the host) and words.</param>
    /// <param name="myLine">This page's phone line, or 0.</param>
    /// <param name="clock">The server's clock, in milliseconds, when this page last asked or the show last changed, whichever is later.</param>
    /// <param name="isTyping">The field to type in is open under the set, so the set leaves room for it.</param>
    /// <param name="summary">The set in words, for whoever can't see it.</param>
    /// <param name="onOpen">Called once, when the page has drawn the set. The server then counts the page as open, which keeps the show running, and sends its clock.</param>
    /// <param name="onTune">The person turns the set on or off.</param>
    /// <param name="onCallIn">The person presses a free phone line.</param>
    public static void Set(this UIView view, int phase, bool isSpeaking, string track, int seed, int bpm, int musicKey, int mood, long trackBegan, string lamps, int callStep, bool isHeld, int listeners, string paper, int minute, int myLine,
        bool isTuned, bool isTyping, long clock, string summary, Func<Task> onOpen, Func<bool, Task> onTune, Func<Task> onCallIn, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "nightline-set",
            new Dictionary<string, object?>
            {
                ["phase"] = phase,
                ["isSpeaking"] = isSpeaking,
                ["track"] = track,
                ["seed"] = seed,
                ["bpm"] = bpm,
                ["musicKey"] = musicKey,
                ["mood"] = mood,
                ["trackBegan"] = trackBegan.ToString(CultureInfo.InvariantCulture),
                ["lamps"] = lamps,
                ["callStep"] = callStep,
                ["isHeld"] = isHeld,
                ["listeners"] = listeners,
                ["paper"] = paper,
                ["minute"] = minute,
                ["myLine"] = myLine,
                ["isTuned"] = isTuned,
                ["isTyping"] = isTyping,
                ["clock"] = clock.ToString(CultureInfo.InvariantCulture),
                ["content"] = summary,
                ["openId"] = view.CreateAction<string>(_ => onOpen(), unattended: true),
                ["tuneId"] = view.CreateAction<string>(on => onTune(on.Value == "on")),
                ["callInId"] = view.CreateAction<string>(_ => onCallIn()),
            },
            file: file,
            line: lineNumber);
}
