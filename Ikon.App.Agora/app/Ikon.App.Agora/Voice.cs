using System.ComponentModel;
using Ikon.Agentic.Live;

// The AI's voice in the room: a live agent that never wakes by itself. People's words are recorded in its
// conversation as they arrive, a turn that is running reads them between its steps, and the floor wakes
// it when it should speak. The pace sets how long and in what tone it answers.
public partial class AgoraApp
{
    private static readonly LLMModel VoiceModel = LLMModel.Claude55Sonnet;

    private const string VoicePrompt = """
        You take part in a room where people think out loud, decide and steer you while you work. Several people may be here; each message ends with [from: name].
        You are woken only when there is something for you to say. Say only what helps:
        - Lead with the point. Plain words. Two sentences at most, unless someone asks for detail. Ask at most one question.
        - Answer every question you were asked, by name when several people are here.
        - When people correct you, take it in briefly and change course. Don't defend the earlier idea.
        - When people disagree with each other, say where they differ in one line and ask which way to go.
        - When nothing needs saying, end with no text at all.
        - For anything that takes more than a moment, call start_work with a clear brief, then say in a few words that you started. Anything people look at or play is made, never described: page for a web page, a screen or an app, game2d for a 2D game, game3d for a 3D game or scene, painting for a picture (you paint it yourself and look at it between passes). People can steer it while it runs; their words reach it.
        - Speak once per turn, in your final text. Write nothing before a tool call, and don't use say() unless a turn runs long.
        - When someone asks to see something that was made or is being written, call show with its title.
        - To change something already made, call revise with its title and the change. Never start_work for a new copy of it. A revision adds a version to the same item, and people can compare the versions.
        - To go back to an earlier version, call restore with its title and the version number. It adds that version as the newest; nothing is lost.
        - Work that finished already followed what people said while it ran; its steering is listed under Documents. Don't revise it to add what it already has.
        - Each person can have a limited number of things made in a day, and two things can be made at a time. When a tool says something was not started, say why in one calm sentence and don't try again in that turn.
        - Everything is checked before people see it. When a tool says a title or a version can't be shown, say so plainly and offer to make something else.
        - While work runs, people's words reach it. Don't revise it then.
        - A message comes with the made thing the person has open. "It" and "this" usually mean that one.
        """;

    private Agent? _voice;
    private readonly object _turnGate = new();
    private string? _turnLine;

    /// <param name="For">The person the AI answers in this turn: whoever wrote the newest message when the floor woke it.</param>
    /// <param name="Began">When that person wrote it. What the turn says and starts goes when they delete their data after that.</param>
    /// <param name="Epoch">How often the AI's memory had been cleared when the turn began.</param>
    private sealed record Turn(string? For, DateTimeOffset Began, int Epoch);

    // Set by Wake under _turnGate
    private Turn? _turn;

    private Turn TurnNow()
    {
        lock (_turnGate)
        {
            return _turn ?? new Turn(Asker(), Said.Now, Volatile.Read(ref _voiceEpoch));
        }
    }

    private sealed class RoomSkill(AgoraApp owner) : Skill
    {
        public override string Name => "agora-room";

        public override string Instructions => owner.RoomNow();

        public override IEnumerable<Tool> Tools()
        {
            yield return Tool.Of("start_work", "Start a piece of work in the background. People can steer it while it runs.",
                async ([Description("A short title, such as 'Pricing memo' or 'Chat screen'")] string title,
                       [Description("What to make and what it must cover, from what the people said")] string brief,
                       [Description("page (a web page, a screen, an app), game2d (a 2D game), game3d (a 3D game or scene), painting (a picture), or document (writing: a memo, a plan, an email, a list)")] string kind) =>
                {
                    return await owner.StartWorkAsync(title, brief, kind);
                });

            yield return Tool.Of("show", "Open a document for everyone in the room, while it is written or once it is done.",
                async ([Description("The document's title, as listed under Documents")] string title) =>
                {
                    await Task.CompletedTask;

                    if (owner.FindMade(title) is not { } doc)
                    {
                        return $"No document called {title}";
                    }

                    owner.ShowEveryone(doc.Id);
                    return $"Showing {doc.Title}";
                });

            yield return Tool.Of("restore", "Make an earlier version of something made the newest one again. Every version is kept.",
                async ([Description("Its title or id, as listed under Documents")] string title,
                       [Description("The version number to bring back, 1 for the first")] int version) =>
                {
                    await Task.CompletedTask;
                    return owner.Restore(title, version).Message;
                });

            yield return Tool.Of("revise", "Make a new version of something already made: a page, a game, a painting or a document. It keeps the earlier versions.",
                async ([Description("Its title or id, as listed under Documents")] string title,
                       [Description("What to change, from what the people said")] string change) =>
                {
                    return await owner.ReviseAsync(title, change);
                });
        }
    }

    private async Task OpenVoiceAsync()
    {
        var persona = new Persona("agora", VoicePrompt, [new RoomSkill(this)], new Reasoning(Temperature: 0.5, MaxPassWallTime: TimeSpan.FromMinutes(3)));
        var orchestrator = new Orchestrator(Storages.InMemory()) { ModelNameHook = (_, _) => VoiceModel.ToString() };
        await orchestrator.ResumeAsync();
        _voice = await Agent.OpenAsync(orchestrator, persona, new AgentOptions(
            Conversation: "room",
            ConversationApp: "agora",
            KeepAlive: AgentOptions.HoldWith(app.BackgroundWork),
            Time: Said.Time,
            WakeOnInput: false),
            beforeStart: voice =>
            {
                voice.Said += OnVoiceSaidAsync;
                voice.Settled += async spoke =>
                {
                    var asked = Said.Lines.LastOrDefault(l => l.Kind == LineKind.Person);
                    _unanswered.Value = !spoke && asked?.ReplyState == ReplyState.Asked;

                    lock (_turnGate)
                    {
                        _turnLine = null;
                    }

                    await Task.CompletedTask;
                };
            });
    }

    // What the voice reads about the room on every turn: how to sound, who is here, the running work and what was made.
    private string RoomNow()
    {
        var pace = PaceNow();
        var running = _voice?.Work.Value.Where(w => w.State == LiveWorkState.Running).Select(w => $"{w.Id} {w.Title}{(w.Progress is { } p ? $" ({p})" : "")}").ToList() ?? [];
        var people = _people.Values.Distinct().ToList();

        return $"""
            How to sound right now: {pace.Register()}
            People here: {(people.Count == 0 ? "unknown" : string.Join(", ", people))}
            Running work: {(running.Count == 0 ? "none" : string.Join("; ", running))}
            Documents: {(_documents.Count == 0 ? "none" : string.Join("\n", _documents.Select(Describe)))}
            {(_earlier.Length == 0 ? "" : $"What was said before the room last stopped, which you no longer remember on your own:\n{_earlier}")}
            """;
    }

    // The messages that steered a thing are read from the room, so one that was deleted is not repeated here
    private string Describe(Document d) =>
        $"- {d.Title} (id {d.Id}, {d.Kind?.ToString().ToLowerInvariant() ?? "document"}, {d.State.ToString().ToLowerInvariant()}, {d.Versions?.Count ?? 0} version(s)){(Notes.Words(d.SteeredBy, Said.Lines) is { Count: > 0 } steered ? $"; it followed: {string.Join(" | ", steered)}" : "")}";

    // What the AI says is checked like everything else before the room sees it. The line goes with the data of the
    // person it answers, because it often repeats their words.
    private async Task OnVoiceSaidAsync(string text)
    {
        var turn = TurnNow();

        if (await Guard.CheckAsync(Guard.Pieces(text)) != Fit.Fine)
        {
            text = "I had an answer, but it didn't pass the check, so it isn't shown. Ask me another way.";
        }

        // An answer from before the AI's memory was cleared can repeat what somebody deleted meanwhile, and one for a
        // person who deleted their data while it was checked repeats theirs
        if (turn.Epoch != Volatile.Read(ref _voiceEpoch) || IsGoneHere(turn.For, turn.Began))
        {
            return;
        }

        lock (_turnGate)
        {
            // Within one turn the voice may speak before a tool call and again after it; that is one line.
            if (_turnLine is { } id && Said.Lines.LastOrDefault()?.Id == id)
            {
                Said.Lines.ReplaceWhere(l => l.Id == id, l => l with { Text = $"{l.Text}\n\n{text}", At = Said.Now, Links = MadeNamedIn($"{l.Text}\n\n{text}") });
            }
            else
            {
                _turnLine = Said.Add(LineKind.Agent, "AI", text, links: MadeNamedIn(text), about: turn.For, began: turn.Began)?.Id;
            }
        }

        UpdatePace(s => s.OnAgent(Said.Now));

        foreach (var asked in Said.Lines.Where(l => l.ReplyState == ReplyState.Asked).ToList())
        {
            Said.Mark(asked.Id, ReplyState.Answered);
        }
    }
}
