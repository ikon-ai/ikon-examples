using Ikon.Agentic.Live;
using Ikon.Agentic.Skills;
using Ikon.Agentic.Storage.Postgres;
using Ikon.Connect.App;

namespace Ikon.App.Platform.Patterns.Examples;

// The agent-threads guide sections.

public static class AgentThreadExamples
{
    #region example:agent-durable-storage
    // Threads, plans and artifacts kept in the app's built-in database, so they survive a restart,
    // a deploy and a hot reload. Build it once, in OnStarting, then call ResumeAsync.
    public static async Task<Orchestrator> CreateDurableOrchestratorAsync(IAppBase app)
    {
        var storage = new PostgresStorage(() => app.DatabaseAsync());
        await storage.EnsureSchemaAsync();
        return new Orchestrator(storage);
    }
    #endregion

    #region example:agent-brain
    // Claude Code on this computer answers the thread, through the persona's own tools; on a deployed
    // app, pick a computer a person connected from app.Computers.For(userId) instead
    public static async Task AnswerWithClaudeCodeAsync(IAppBase app, AgentThread thread)
    {
        if (app.Computers.Local is { } computer && computer.CanRun("claude-code"))
        {
            await thread.UseBrainAsync(Brain.ClaudeCode(computer));
        }

        await thread.DriveAsync(DriveMode.UntilQuiescent);
    }

    // A coder: Claude Code with all of its own tools, working in a checkout on that computer
    public static Brain CoderOn(Computer computer, string checkout) =>
        Brain.ClaudeCode(computer) with { WorkingDirectory = checkout, OwnTools = OwnTools.All };

    // An operator: acts through the app's own MCP server, reads files freely, asks a person before
    // anything else, and the page shows each step and each message as the agent writes it. Build it
    // once per thread: a new object with new delegates restarts the agent's process.
    public static ComputerBrain OperatorOn(Computer computer, string appMcpUrl, Func<ToolPermission, CancellationToken, Task<bool>> askPerson, Action<string> showStep) =>
        Brain.ClaudeCode(computer) with
        {
            OwnTools = OwnTools.All,
            McpServers = [new SessionMcpServer("app", appMcpUrl)],
            Approve = async (permission, ct) => permission.Tool is "Read" or "Grep" or "Glob" || await askPerson(permission, ct)
                ? ToolAnswer.Allowed
                : ToolAnswer.Refused("The person declined this; ask them in your reply what to do instead."),
            Watch = update =>
            {
                if (update is SessionToolUse use)
                {
                    showStep($"Using {use.Tool}");
                }
            },
            PostEveryMessage = true,
        };
    #endregion

    #region example:agent-crew
    // What one agent can do is any object of the app's: each public method is a tool, and the object
    // knows whose hands it is, so no tool takes a "who" argument
    public sealed class Desk(List<string> board, string who)
    {
        [Description("Adds a note to the shared board")]
        public string Note(string text)
        {
            lock (board)
            {
                board.Add($"{who}: {text}");
            }

            return "Noted";
        }

        [Description("Reads every note on the board")]
        public string Read()
        {
            lock (board)
            {
                return string.Join("\n", board);
            }
        }
    }

    public sealed record BoardReview(bool Ready, string Reason);

    // Three agents on one board the app owns. Open the crew once, when the app starts, and keep it in a
    // field: it keeps each conversation in the app's database, and a second crew of the same scope would
    // answer the same conversations
    public static async Task<Crew> OpenBoardCrewAsync(IAppBase app, List<string> board)
    {
        var crew = Crew.For(app, "board");
        await crew.AddAsync("Aino", "You write the plan as short notes on the board.", Tool.From(new Desk(board, "Aino")));
        await crew.AddAsync("Helmi", "You read the board and judge the plan. You add nothing.", Tool.From(new Desk(board, "Helmi")));

        // An agent nobody in the app thinks for: a person's own agent adds guest.McpUrl as an MCP server
        // and calls its next tool. Show the address on the page
        var visitor = await crew.AddAsync("Visitor", "You help where the plan needs it.", Tool.From(new Desk(board, "Visitor")));
        var guest = Brain.Guest(app, visitor.Tools, "Visitor");
        await visitor.UseBrainAsync(guest);
        return crew;
    }

    // What a button does with the crew: tell one agent, wait until all are quiet, ask another
    public static async Task<BoardReview> PlanAsync(Crew crew)
    {
        await crew.Find("Aino")!.TellAsync("Plan the launch in three notes.");
        await crew.SettledAsync();
        return await crew.Find("Helmi")!.AskAsync<BoardReview>("Is the plan ready?");
    }
    #endregion

    #region example:agent-crew-lines
    // A crew that is not a chat: show each agent's latest replies under its name. Reading Lines.Value
    // in the render draws them again when the agent says something new
    public static void RenderReplies(UIView view, Agent agent)
    {
        view.Text([Text.H3], agent.Name);

        foreach (var line in agent.Lines.Value.Where(line => line.Kind == LiveLineKind.Agent).TakeLast(3))
        {
            view.Text([Text.Body], line.Text, key: line.Id);
        }
    }
    #endregion

    #region example:agent-crew-test
    // The same agent in a test: kept in memory, code in place of the model, the real tool
    public static async Task<List<string>> PlayWriterAsync()
    {
        var board = new List<string>();
        await using var crew = Crew.InMemory();
        var writer = await crew.AddAsync("Aino", "You write the plan.", Tool.From(new Desk(board, "Aino")));
        await writer.UseBrainAsync(Brain.Scripted(async (context, ct) =>
        {
            await context.CallAsync("note", new { text = "Book the hall" }, ct);
            await context.ReplyAsync("Done", ct);
        }));

        await writer.TellAsync("Plan the launch.");
        await crew.SettledAsync();
        return board; // "Aino: Book the hall"
    }
    #endregion

    #region example:agent-case-steps
    // The page lists these rows, one per step. Credits is null until the platform has priced the step
    public sealed record CaseStep(string Id, string CaseId, string Asked, string Said, string? Error, double? Credits);

    // Runs the next step of a case, also days later or after a restart. The case's id names the stored
    // conversation, so the agent has every earlier message and reply before it, and a short list of its latest
    // tool calls with the start of each result. Tell it to write the figures a later step needs into its reply
    public static async Task RunCaseStepAsync(IAppBase app, PostgresStorage storage, string caseId, string message, IReadOnlyList<Tool> tools, Func<CaseStep, Task> save)
    {
        await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(10), $"case {caseId}");
        using var budget = app.Costs.Budget("case-step", maxCredits: 5);
        await using var session = await AgentSession.StartAsync(new AgentSessionSpec(Brain.Ikon)
        {
            Id = caseId,
            SystemPrompt = "You work on one repair. Take one step per message, then say what you found and what comes next.",
            Tools = tools,
        }, storage);

        // A step that fails, at the credit cap too, returns with Error set, and the next message goes on from it
        var turn = await session.RunTurnAsync(message);
        var step = new CaseStep(Guid.NewGuid().ToString("N"), caseId, message, turn.Text, turn.Error, Credits: null);
        await save(step);
        await save(step with { Credits = await budget.SettledCreditsAsync() });
    }
    #endregion

    #region example:agent-computer-session
    // Claude Code works on a task in a folder on the computer, and the app shows what it does. The task's
    // id names the session, so after a restart Open follows the same one again.
    public static async Task<string?> StartCodingTaskAsync(IAppBase app, Computer computer, string taskId, string folder, string brief, Action<string> show)
    {
        ComputerSession? session = null;
        session = app.Computers.Open(computer.Id, taskId, update =>
        {
            switch (update)
            {
                case SessionText text:
                    show(text.Text);
                    break;

                case SessionToolUse use:
                    show($"Using {use.Tool}");
                    break;

                case SessionRequested { Request: ToolPermission permission }:
                    // Reading is fine; anything else waits for a person in a real app
                    _ = session!.AnswerAsync(permission, allow: permission.Tool is "Read" or "Grep" or "Glob");
                    break;

                case SessionTurnEnded ended:
                    show($"Done (${ended.CostUsd ?? 0:0.00}): {ended.Reply}");
                    break;
            }
        });

        var brain = Brain.ClaudeCode(computer) with { WorkingDirectory = folder, OwnTools = OwnTools.All };
        return await session.StartAsync(brain, new SessionStartInfo(brief) { Conversation = taskId });
    }
    #endregion

    #region example:agent-subagent-call
    public static Task<string> SummariseAsync(AgentThread parent, string document, CancellationToken ct)
    {
        return AgentCall.RunSubAgentAsync<string>(
            parent,
            instructions: "Summarise the document in three sentences.",
            skills: [],
            inputs: new Content.Text(document),
            extract: thread =>
            {
                // With no skills the sub-agent has no tools, so its answer is its last message.
                var reply = thread.Messages.Value.LastOrDefault(message => message.Author.Kind == AuthorKind.Agent);
                return Task.FromResult(reply?.GetText());
            },
            maxPasses: 6,
            // maxPasses already bounds the passes; a Stop budget also ends a child that runs too long.
            budget: new Budget(BudgetAction.Stop, MaxTurns: 6, MaxWallTime: TimeSpan.FromMinutes(2)),
            ct: ct);
    }
    #endregion

    #region example:agent-subagent-json
    public sealed record Finding(string Label, double X, double Y);

    public static Task<List<Finding>> FindDamageAsync(AgentThread parent, Content.Image photo, CancellationToken ct)
    {
        return AgentCall.RunSubAgentAsync<List<Finding>>(
            parent,
            instructions: "List the damage you see. Answer with only a JSON array: " +
                "[{\"label\": \"short name\", \"x\": 0.5, \"y\": 0.5}], x and y from 0 to 1 from the top-left corner.",
            skills: [],
            inputs: photo,
            maxPasses: 3,
            budget: new Budget(BudgetAction.Stop, MaxTurns: 3, MaxWallTime: TimeSpan.FromMinutes(2)),
            ct: ct);
    }
    #endregion

    #region example:agent-subagent-fan-out
    // A coordinator's tool hands each course to its own helper agent at once, and a reactive the UI
    // renders shows each helper's state while the tool runs.
    public sealed class ChefsSkill(Reactive<IReadOnlyDictionary<string, string>> progress) : Skill
    {
        private readonly Lock _progressLock = new();

        public override string Name => "chefs";

        public override IEnumerable<Tool> Tools() =>
        [
            Tool.OfContext<string[], string>("ask_chefs",
                "Gives each course to its own chef and returns their dishes. Call it once with every course.",
                async (ctx, courses) =>
                {
                    progress.Value = courses.ToDictionary(course => course, _ => "working");

                    var dishes = await Task.WhenAll(courses.Select(async course =>
                    {
                        try
                        {
                            var dish = await AgentCall.RunSubAgentAsync<string>(
                                ctx.Thread,
                                instructions: $"You are the {course} chef. Suggest one dish in two sentences.",
                                skills: [],
                                inputs: new Content.Text(course),
                                extract: chef => Task.FromResult(chef.FinalAnswer.Value),
                                name: "chef",
                                maxPasses: 3,
                                ct: ctx.Cancellation);
                            SetState(course, "done");
                            return $"{course}: {dish}";
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException)
                        {
                            // The other chefs' dishes still reach the coordinator, which says this course is missing.
                            Log.Instance.Warning($"The {course} chef failed: {ex.Message}");
                            SetState(course, "failed");
                            return $"{course}: the chef could not answer";
                        }
                    }));

                    return string.Join("\n", dishes);
                }),
        ];

        // The helpers finish on different threads, so the copy-and-replace is done under a lock.
        private void SetState(string course, string state)
        {
            lock (_progressLock)
            {
                progress.Value = new Dictionary<string, string>(progress.Value) { [course] = state };
            }
        }
    }
    #endregion

    #region example:agent-stage-drive-to-done
    // A pass that answers in text and calls no MoveTo tool ends the drive as Settled before the last
    // stage, so post a short user turn and drive again, a few times at most.
    public static async Task<DriveOutcome> DriveToDoneAsync(AgentThread thread, CancellationToken ct)
    {
        for (var nudges = 0; ; nudges++)
        {
            var outcome = await thread.DriveAsync(DriveMode.UntilStable, ct: ct);

            // Done, a wait for the person's input, a failure or the safety limit: not a stall to nudge
            var stalled = outcome == DriveOutcome.Settled
                && thread.Stage.Value != "Done"
                && thread.Status.Value is ThreadStatus.Active or ThreadStatus.Idle;

            if (!stalled || nudges == 3)
            {
                return outcome;
            }

            await thread.PostAsync(new Message(Author.User, [new Content.Text("Continue with the next step.")]), ct);
        }
    }
    #endregion

    #region example:agent-pass-budget
    // MaxTurns counts passes, so with UntilStable it stops a pipeline that keeps calling tools: the
    // thread fails with "budget exceeded: MaxTurns" and DriveAsync returns DriveOutcome.Failed.
    public static async Task<DriveOutcome> RunPipelineAsync(Orchestrator orchestrator, AgentThread thread, CancellationToken ct)
    {
        orchestrator.AddPersona(new Persona("pipeline", "Work through the steps, then call done.", [Built.Termination],
            new Reasoning(), Budget: new Budget(BudgetAction.Stop, MaxTurns: 8)));

        return await thread.DriveAsync(DriveMode.UntilStable, ct: ct);
    }
    #endregion

    #region example:agent-thread-options
    public static Task<AgentPlan> StartReviewAsync(AgentApp app, CancellationToken ct)
    {
        // StageMachineName must already be registered on the orchestrator, and InitialStage may not
        // be supplied without it — either mistake throws InvalidOperationException at creation.
        var options = new ThreadOptions(StageMachineName: "review", InitialStage: "Drafting");

        return app.CreatePlanAsync("Quarterly review", "reviewer", new Content.Text("Review Q3"), options, ct);
    }
    #endregion

    public enum DispatchStage { Intake, Routing, Confirmation }

    #region example:agent-stage-machine-attach
    public static Task<AgentThread> StartDispatchAsync(Orchestrator orchestrator, IStageMachine<DispatchStage> stages, CancellationToken ct)
    {
        orchestrator.RegisterStageMachine(stages);

        return orchestrator.CreateThreadAsync(
            "dispatcher", new Content.Text("Take the next parcel."), appName: "Desk", planName: "depot",
            options: new ThreadOptions(StageMachineName: stages.Name, InitialStage: nameof(DispatchStage.Intake)),
            ct: ct);
    }
    #endregion

    #region example:agent-stage-transition
    // The body of IStageMachine.TryTransitionAsync. It runs after each completed pass and decides from
    // the app's own state (here two flags a tool set), because the event is always AgentCompleted.
    public static Task<StageTransitionResult<DispatchStage>?> DecideDispatchStageAsync(DispatchStage current, bool intakeDone, bool routeApproved)
    {
        StageTransitionResult<DispatchStage>? result = current switch
        {
            DispatchStage.Intake when intakeDone => new(DispatchStage.Routing),
            DispatchStage.Routing when routeApproved => new(DispatchStage.Confirmation, ThreadTransition.WaitForInput, Notes: "Route approved"),
            _ => null,
        };

        return Task.FromResult(result);
    }
    #endregion

    #region example:agent-stage-chat-tools
    public enum ConciergeStage { Understanding, Booking }

    public sealed class ConciergeStages(Skill lookups, Skill bookings) : IStageMachine<ConciergeStage>
    {
        public string Name => "concierge";

        public ConciergeStage InitialState => ConciergeStage.Understanding;

        public SkillSet SkillsFor(AgentThread thread, ConciergeStage state) => state switch
        {
            ConciergeStage.Understanding => new SkillSet("understanding", [lookups, new StageTools(
                Tool.MoveTo(ConciergeStage.Booking, "begin_booking", "Call when the guest picks a room and wants it booked."))]),
            _ => new SkillSet("booking", [bookings, new StageTools(
                Tool.MoveTo(ConciergeStage.Understanding, "finish_booking", "Call after the booking tool returned an id.", continueInNewStage: false))]),
        };

        public Task<StageTransitionResult<ConciergeStage>?> TryTransitionAsync(AgentThread thread, ConciergeStage current, ThreadEvent evt, CancellationToken ct) =>
            Task.FromResult<StageTransitionResult<ConciergeStage>?>(null);

        private sealed class StageTools(params Tool[] tools) : Skill
        {
            public override string Name => "stage";

            public override IEnumerable<Tool> Tools() => tools;
        }
    }
    #endregion

    #region example:agent-thread-rollback
    // Rolls the assistant back to just before message `keep` (0-based): the returned thread has the
    // history up to there, and the current one is archived. Use the returned thread from now on.
    public static async Task<AgentThread> RollBackAsync(Orchestrator orchestrator, AgentThread current, int keep, CancellationToken ct)
    {
        var now = await current.CheckpointAsync($"rollback-{keep}", ct);
        var earlier = now with { Messages = [.. now.Messages.Take(keep)] };

        var restored = await orchestrator.RestoreCheckpointAsync(earlier, ct);
        await current.TransitionAsync(ThreadTransition.Archive);
        return restored;
    }
    #endregion

    #region example:agent-user-decision
    // Call in a handler (a render cannot await) and keep the result in a reactive the render reads.
    public static async Task<UserDecisionPrompt?> PendingPromptAsync(AgentThread thread)
    {
        // Answering leaves the prompt stored, so only a waiting thread has a question pending
        if (thread.Status.Value != ThreadStatus.WaitingForInput)
        {
            return null;
        }

        return await UserDecisionProtocol.TryReadPromptAsync(thread);
    }

    public static void RenderPrompt(UIView view, AgentThread thread, UserDecisionPrompt prompt, ClientReactive<string> typedAnswer)
    {
        view.Text([Text.Body], text: prompt.Question);

        // A clarification has no options: without a text field the thread waits for ever
        if (prompt.Kind == "clarification")
        {
            view.TextField(label: "Your answer", bind: typedAnswer);
            view.Button([Button.PrimaryMd], text: "Send",
                onClick: async () => await AnswerAsync(thread, typedAnswer.Value));
            return;
        }

        for (var i = 0; i < prompt.Options.Count; i++)
        {
            var choice = prompt.Options[i];
            view.Button([Button.SecondaryMd], text: prompt.LabelAt(i),
                onClick: async () => await AnswerAsync(thread, choice));
        }
    }

    private static async Task AnswerAsync(AgentThread thread, string answer)
    {
        await thread.PostAsync(UserDecisionProtocol.BuildResponse(answer));
        await thread.DriveAsync(DriveMode.UntilStable);
    }
    #endregion

    #region example:agent-budget-grant
    private const long AllowanceOutputTokens = 20_000;

    // Name the persona after the run: a larger budget reaches every thread of the persona
    public static Persona Researcher(string runName, long maxOutputTokens) => new(runName,
        "Research the question step by step. Call done when it is answered.",
        [Built.WebSearch, Built.Termination],
        new Reasoning(),
        Budget: new Budget(BudgetAction.AskUser, MaxOutputTokens: maxOutputTokens));

    // The runtime writes no question for a budget, so the page asks when the thread waits with nothing left
    public static void RenderGrant(UIView view, Orchestrator orchestrator, AgentThread thread)
    {
        if (thread.Status.Value != ThreadStatus.WaitingForInput || thread.RemainingBudget.Value.OutputTokensRemaining is not <= 0)
        {
            return;
        }

        view.Text([Text.Body], text: "The research has used its allowance. Give it the same amount again?");
        view.Button([Button.PrimaryMd], text: "Go on", onClick: async () => await GrantMoreAsync(orchestrator, thread));
    }

    public static async Task<DriveOutcome> GrantMoreAsync(Orchestrator orchestrator, AgentThread thread)
    {
        // The cap counts the thread's whole life, so the new one starts from what the thread has used
        orchestrator.AddPersona(Researcher(thread.AgentName, thread.Usage.Value.OutputTokens + AllowanceOutputTokens));
        await thread.PostAsync(new Message(Author.User, [new Content.Text("Go on from where you stopped.")]));
        return await thread.DriveAsync(DriveMode.UntilStable);
    }
    #endregion

    #region example:agent-plan-section-tool
    // The agent writes its plan's named sections through these tools, and the UI renders
    // thread.Plan.Sections, a reactive, as they change.
    public sealed class PlanSectionsSkill : Skill
    {
        public override string Name => "plan-sections";

        public override IEnumerable<Tool> Tools() =>
        [
            Tool.OfContext<string, string, string>("write_section",
                "Writes one named section of the plan, replacing its text.",
                async (ctx, name, content) =>
                {
                    await ctx.Thread.Plan.UpdateContentAsync(name, content);
                    return $"Saved the {name} section";
                }),
            Tool.OfContext<string, string>("read_section",
                "Returns the text of one named section of the plan, or an empty string.",
                (ctx, name) => Task.FromResult(ctx.Thread.Plan.ReadSection(name)?.Content ?? "")),
        ];
    }
    #endregion

    #region example:agent-artifact-tool
    // Tool.OfContext passes the tool's ToolContext as the first parameter, ctx, ahead of the model's arguments
    public static Tool SaveShortlistTool() =>
        Tool.OfContext<string, string[], string>("save_shortlist",
            "Saves the shortlist for one topic, replacing an earlier one.",
            async (ctx, topic, items) =>
            {
                await ctx.WriteArtifactAsync($"shortlist-{topic}", items);
                return $"Saved {items.Length} items for {topic}";
            });
    #endregion
}
