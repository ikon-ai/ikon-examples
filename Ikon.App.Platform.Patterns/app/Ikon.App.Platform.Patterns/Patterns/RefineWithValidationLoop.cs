namespace Ikon.App.Platform.Patterns.Patterns;

using Dapper;
using Microsoft.CodeAnalysis.Scripting;

// Pattern: refine-with-validation-loop — see docs/patterns/refine-with-validation-loop.md.
// The example region is the auto-correcting generate/compile/re-prompt loop; the stubs outside it
// stand in for the caller's structured-output shape, its prompt corpus and its Roslyn script host.
internal sealed class RefineWithValidationLoop(IAppBase app) : IPatternDemo
{
    public string Slug => "refine-with-validation-loop";
    public string Title => "Refine with validation loop";
    public string Category => "AI";

    public void RenderDemo(IView view)
    {
        PatternDemoNote.RenderCaption(view, "Emerge.Refine generates code, compiles it with Roslyn, and re-prompts on errors until it validates. The rounds below are samples of the variant that keeps and shows each round. See docs/patterns/refine-with-validation-loop.md.");

        view.Column(["gap-4 mt-4 max-w-xl"], content: view =>
        {
            RenderRound(view, new DraftRound(1, "It does not say which days.\nIt offers no other place.", "Dear members, the hall is closed from 3 to 7 March. Practice is in the school gym."));
            RenderRound(view, new DraftRound(0, "", "Dear members, the hall is closed. We are sorry."));
        });
    }

    private sealed record UICodeResponse
    {
        public string Code { get; init; } = "";
    }

    private string GetUIDocumentation() => throw new NotImplementedException();

    // App-local: the globals object handed to the script. Roslyn scripting itself (CSharpScript,
    // ScriptOptions, DiagnosticSeverity) is the real Microsoft.CodeAnalysis.CSharp.Scripting API.
    private sealed class UIScriptGlobals
    {
        public UIView View = null!;
    }

    private static ScriptOptions CreateScriptOptions() => throw new NotImplementedException();

    #region example:pattern-refine-with-validation-loop
    private const int MaxAutoRetries = 2;

    private async Task<(UICodeResponse Response, string? ValidationError)> GenerateUIWithRefinementAsync(
        string description,
        string? previousCode = null,
        string? initialError = null)
    {
        string? validationError = initialError;

        var response = await Emerge.Refine<UICodeResponse>(LLMModel.Claude55Sonnet, new LLMContext(), opt =>
        {
            opt.MaxRefinements = MaxAutoRetries;
            opt.SystemPrompt = $"""
                You are an expert UI code generator for IKON Parallax.
                ## UI Framework Documentation
                {GetUIDocumentation()}
                Generate ONLY the C# code body that goes inside a UI building function.
                """;

            opt.Initial(s =>
            {
                s.Command = !string.IsNullOrEmpty(initialError)
                    ? $"## User Request\n{description}\n\nIMPORTANT: previous code had this error:\n{initialError}\n\nPrevious code:\n```csharp\n{previousCode}\n```\nFix the error."
                    : !string.IsNullOrEmpty(previousCode)
                        ? $"## User Request\n{description}\n\nPrevious code (iterate):\n```csharp\n{previousCode}\n```"
                        : $"## User Request\n{description}\n\nGenerate the UI code.";
            });

            opt.ShouldContinue = async (result, _) =>
            {
                validationError = await ValidateSyntaxAsync(result.Code);
                // opt.Refinement(...) would run once at configuration and freeze initialError into the prompt;
                // the executor reads RefinementScope.Command afresh right after this returns.
                opt.RefinementScope.Command = $"""
                    ## User Request
                    {description}

                    IMPORTANT: Your previous code had a compilation error:
                    {validationError}

                    Please fix the error and generate corrected code.
                    """;
                return validationError != null;     // true == do another refinement
            };
        });

        // ShouldContinue never sees the last refinement's output, so check what is returned.
        validationError = await ValidateSyntaxAsync(response.Code);
        return (response, validationError);
    }

    private async Task<string?> ValidateSyntaxAsync(string code)
    {
        var script = Microsoft.CodeAnalysis.CSharp.Scripting.CSharpScript.Create(code, CreateScriptOptions(), typeof(UIScriptGlobals));
        var diagnostics = script.Compile();
        var errors = diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error).Select(d => d.ToString()).ToList();
        return errors.Count > 0 ? string.Join("\n", errors) : null;
    }
    #endregion

    #region example:pattern-refine-plain-text
    private async Task<string> TightenTextAsync(string draft, LLMContext context)
    {
        var text = draft;

        await foreach (var ev in Emerge.Refine<string>(LLMModel.Claude55Sonnet, context, opt =>
        {
            opt.MaxRefinements = 2;
            opt.Initial(s => s.Command = $"Rewrite this for clarity:\n{draft}");
            opt.ShouldContinue = (result, _) =>
            {
                // The next round's prompt is read after this returns, so it can carry the latest result.
                opt.RefinementScope.Command = $"Make this shorter and keep its meaning:\n{result}";
                return Task.FromResult(true);
            };
        }))
        {
            if (ev is Stage<string> stage)
            {
                // The first round is Refinement:0; the initial answer is the stage named Initial.
                Log.Instance.Debug($"Stage {stage.Name}");
            }
            else if (ev is Completed<string> { HasResult: true } done)
            {
                text = done.Result ?? text;
            }
        }

        return text;
    }
    #endregion

    #region example:pattern-refine-kept-rounds
    private const int ImprovementRounds = 3;

    private sealed record Letter
    {
        [Description("The whole letter, ready to send")]
        public string Text { get; init; } = "";
    }

    private sealed record Critique
    {
        [Description("The two or three worst weaknesses, each naming the words it is about")]
        public List<string> Weaknesses { get; init; } = [];
    }

    private sealed record DraftRound(int Number, string Critique, string Text);

    private readonly Reactive<DraftRound[]> _rounds = new([]);
    private readonly Reactive<string?> _progress = new(null);

    // Run once from app.OnStarting
    private async Task CreateRoundsTableAsync()
    {
        await using var db = await app.DatabaseAsync();
        await db.OpenAsync();
        await db.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS letter_rounds (
                letter_id text NOT NULL,
                number int NOT NULL,
                critique text NOT NULL,
                body text NOT NULL,
                PRIMARY KEY (letter_id, number))
            """);
    }

    // Every round is a row, so the screen shows them all, and a run that stopped half way goes on from
    // the last round it kept
    private async Task WriteInRoundsAsync(string letterId, string brief, CancellationToken ct)
    {
        try
        {
            await LoadRoundsAsync(letterId);

            if (_rounds.Value.Length == 0)
            {
                _progress.Value = "Writing the first draft";
                var draft = await Emerge.Run<Letter>(LLMModel.Claude55Sonnet,
                    pass => pass.Command = $"Write the letter.\n\n{brief}", ct);
                await KeepRoundAsync(letterId, new DraftRound(0, "", draft.Text));
            }

            for (var number = _rounds.Value[^1].Number + 1; number <= ImprovementRounds; number++)
            {
                var text = _rounds.Value[^1].Text;
                _progress.Value = $"Improving, round {number} of {ImprovementRounds}";

                var critique = await Emerge.Run<Critique>(LLMModel.Claude55Sonnet, pass =>
                {
                    pass.SystemPrompt = "You are a strict editor. Check the letter against the brief.";
                    pass.Command = $"Name the worst weaknesses.\n\nBrief:\n{brief}\n\nLetter:\n{text}";
                }, ct);
                var weaknesses = string.Join("\n", critique.Weaknesses);

                var better = await Emerge.Run<Letter>(LLMModel.Claude55Sonnet, pass =>
                    pass.Command = $"Rewrite the letter without these weaknesses:\n{weaknesses}\n\nBrief:\n{brief}\n\nLetter:\n{text}", ct);
                await KeepRoundAsync(letterId, new DraftRound(number, weaknesses, better.Text));
            }
        }
        finally
        {
            _progress.Value = null;
        }
    }

    private async Task KeepRoundAsync(string letterId, DraftRound round)
    {
        await using (var db = await app.DatabaseAsync())
        {
            await db.OpenAsync();
            await db.ExecuteAsync("""
                INSERT INTO letter_rounds (letter_id, number, critique, body)
                VALUES (@letterId, @Number, @Critique, @Text) ON CONFLICT DO NOTHING
                """, new { letterId, round.Number, round.Critique, round.Text });
        }

        await LoadRoundsAsync(letterId);
    }

    private async Task LoadRoundsAsync(string letterId)
    {
        await using var db = await app.DatabaseAsync();
        await db.OpenAsync();
        _rounds.Value = (await db.QueryAsync<DraftRound>("""
            SELECT number AS Number, critique AS Critique, body AS Text FROM letter_rounds
            WHERE letter_id = @letterId ORDER BY number
            """, new { letterId })).ToArray();
    }

    private void RenderRounds(IView view)
    {
        view.Column(["gap-4 max-w-xl"], content: view =>
        {
            if (_progress.Value is { } progress)
            {
                view.Text([Text.Caption], progress);
            }

            foreach (var round in _rounds.Value.OrderByDescending(round => round.Number))
            {
                RenderRound(view, round);
            }
        });
    }

    private static void RenderRound(UIView view, DraftRound round)
    {
        view.Column([Card.Default, "p-4 gap-2"], key: $"round-{round.Number}", content: view =>
        {
            view.Text([Text.H3], round.Number == 0 ? "First draft" : $"Round {round.Number}");

            if (round.Critique.Length > 0)
            {
                view.Text([Text.Caption, "whitespace-pre-line"], $"What was wrong before:\n{round.Critique}");
            }

            view.Text([Text.Body, "whitespace-pre-line"], round.Text);
        });
    }
    #endregion
}
