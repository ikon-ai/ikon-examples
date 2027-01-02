/// <summary>The table with its two sides, and the timeline of a debrief, drawn in the browser by frontend-node/src/lib/dryrun. They show what they are given and decide nothing.</summary>
public static class TableNodes
{
    /// <summary>The table seen from above: the other side at the top, the person at the bottom, and between them the line on which the two numbers approach each other.</summary>
    /// <param name="room">The room as every page of the person gets it.</param>
    /// <param name="isHeard">This page plays the voices, so the picture can move with them.</param>
    /// <param name="goal">What the person wants, for the note on their side of the table.</param>
    public static void DryRunTable(this UIView view, RoomView room, Scene scene, bool isHeard, string goal, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0)
    {
        var last = room.Lines.Count > 0 ? room.Lines[^1] : null;
        var theirs = room.Lines.LastOrDefault(l => !l.IsYou);
        var yours = room.Lines.LastOrDefault(l => l.IsYou);
        var shown = room.Terms ?? room.Position;

        var props = new Dictionary<string, object?>
            {
                ["stage"] = room.Stage.ToString().ToLowerInvariant(),
                ["number"] = room.Number,
                ["them"] = $"{scene.Name}|{scene.Role}|{scene.Company}",
                ["you"] = room.Stage == Stage.Sample ? Sample.You : "You",
                ["goal"] = goal,
                ["term"] = scene.Term,
                ["speaker"] = room.IsSpeaking && last != null ? (last.IsYou ? "you" : "them") : "",
                ["listening"] = room.IsListening,
                ["thinking"] = room.IsThinking,
                ["theirLine"] = theirs?.Text ?? "",
                ["yourLine"] = yours?.Text ?? "",
                ["lastIsYours"] = last?.IsYou ?? false,
                ["theirs"] = scene.Say(shown),
                ["yours"] = room.Offer is { } offer ? scene.Say(offer) : "",
                ["theirPlace"] = scene.Place(shown),
                ["yourPlace"] = room.Offer is { } place ? scene.Place(place) : -1,
                ["opening"] = scene.Say(scene.Opening),
                ["wish"] = scene.Say(scene.Anchor),
                ["cards"] = string.Join('\n', scene.Secrets.Select(s => room.Revealed.Contains(s.Key) ? s.Title : "")),
                ["outcome"] = room.Outcome.ToString().ToLowerInvariant(),
                ["share"] = room.TalkShare,
                ["pace"] = room.Pace,
                ["questions"] = room.Questions,
                ["clockMs"] = room.ClockMs,
                ["clockAt"] = room.ClockAt,
                ["capMs"] = (int)DailyLimit.LongestRehearsal.TotalMilliseconds,
                ["heard"] = isHeard,
                ["beat"] = room.Beat,
                ["content"] = Describe(room, scene),
            };

        // The table of a rehearsal shows what the person and the other side say, so it stays out of feedback pictures and away from agents. The sample is the app's own
        if (room.Stage != Stage.Sample)
        {
            props[UIViewNode.PrivateProp] = "1";
        }

        view.AddNode("dryrun-table", props, file: file, line: lineNumber);
    }

    /// <summary>The picture in words, for whoever cannot see it.</summary>
    private static string Describe(RoomView room, Scene scene)
    {
        var isSample = room.Stage == Stage.Sample;
        var who = room.IsSpeaking && room.Lines.Count > 0 ? (room.Lines[^1].IsYou ? "The seller speaks. " : $"{scene.Name} speaks. ") : room.IsListening ? "The microphone hears you. " : room.IsThinking ? $"{scene.Name} thinks. " : "";
        var numbers = room.Outcome == Outcome.Deal && room.Terms is { } terms
            ? $"Deal at {scene.Say(terms)}"
            : $"{scene.Name} stands at {scene.Say(room.Position)}{(room.Offer is { } offer ? $", {(isSample ? "the seller" : "you")} at {scene.Say(offer)}" : "")}";
        return $"{(isSample ? "Recorded sample. " : "")}{who}{numbers}. {room.Revealed.Count} of {scene.Secrets.Length} hidden facts told. {(isSample ? "The seller has" : "You have")} said {room.TalkShare} percent of the words.";
    }

    /// <summary>A rehearsal along its time: who spoke when, where somebody was cut short, where each comment points, and the other side's patience and trust underneath.</summary>
    /// <param name="me">What the person who rehearsed is called on this page.</param>
    public static void DryRunTimeline(this UIView view, DebriefView debrief, Scene scene, string me, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0)
    {
        var facts = debrief.Facts;
        var end = Math.Max(1, debrief.Lines.Count == 0 ? 1 : debrief.Lines.Max(l => l.EndMs));

        view.AddNode(
            "dryrun-timeline",
            new Dictionary<string, object?>
            {
                ["endMs"] = end,
                ["lines"] = string.Join('\n', debrief.Lines.Select(l => string.Create(CultureInfo.InvariantCulture, $"{(l.IsYou ? "y" : "t")}|{l.StartMs}|{l.EndMs}|{(l.IsCutShort ? 1 : 0)}|{l.Index}"))),
                ["course"] = string.Join('\n', facts.Course.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Ms}|{p.Patience}|{p.Trust}|{scene.Place(p.Position):0.###}"))),
                ["pins"] = string.Join(' ', debrief.Comments.Select(c => c.Line)),
                ["most"] = Counterpart.Most,
                ["name"] = scene.Name.Split(' ')[0],
                ["me"] = me,
                ["content"] = string.Create(CultureInfo.InvariantCulture, $"Timeline of {facts.Seconds:0} seconds: {debrief.Lines.Count(l => l.IsYou)} lines by {(debrief.IsSample ? me : me == "You" ? "you" : "them")}, {debrief.Lines.Count(l => !l.IsYou)} by {scene.Name}. Patience ended at {facts.Course[^1].Patience} of {Counterpart.Most}, trust at {facts.Course[^1].Trust}."),
            },
            file: file,
            line: lineNumber);
    }
}
