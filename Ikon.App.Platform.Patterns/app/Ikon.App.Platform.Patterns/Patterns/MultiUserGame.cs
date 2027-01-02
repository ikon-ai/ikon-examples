namespace Ikon.App.Platform.Patterns.Patterns;

// Pattern: multi-user-game — see docs/patterns/multi-user-game.md.
// The real app hosts LiveQuizApp under `[App]` and boots it with `App.Run(args)`; here it is a nested
// example class so the pattern's shared/per-client state and host-driven flow compile self-contained.
internal sealed class MultiUserGame : IPatternDemo
{
    public string Slug => "multi-user-game";
    public string Title => "Multi-user game";
    public string Category => "Realtime";
    public void RenderDemo(IView view) => PatternDemoNote.RenderInfo(view, Title,
        "Multi-user pattern with no standalone demo surface: shared vs per-client reactive state driven by a host client that advances the stage for everyone. See the source and docs/patterns/multi-user-game.md.");

    #region example:pattern-multi-user-game
    // The host's link carries a generated host code; the first client to join with one claims the host
    // role on the server, so a player cannot become host by adding a query parameter.
    public record SessionIdentity(string Id);
    public record ClientParams(string Id = "", string HostCode = "");

    public partial class LiveQuizApp(IApp<SessionIdentity, ClientParams> app)
    {
        private UI UI { get; } = new(app, new IkonTheme());

        // ── Shared state (all clients see the same values) ──────────────────────
        private readonly Reactive<GameStage> _stage = new(GameStage.Lobby);
        private readonly Reactive<int> _questionIndex = new(0);
        private readonly ReactiveList<Question> _questions = new();
        private readonly ReactiveList<Player> _players = new();
        private readonly Reactive<string?> _hostCode = new(null);

        // ── Per-client state (each player has their own copy) ───────────────────
        // Per client, not per user, because each tab is a player. In a local run every tab is signed
        // in as you, so a UserReactive name would show in every tab.
        private readonly ClientReactive<string> _playerName = new("");
        private readonly ClientReactive<bool> _hasJoined = new(false);
        private readonly ClientReactive<int?> _selectedAnswer = new((int?)null);

        // ── Server-side bookkeeping (not reactive — used in handlers only) ──────
        private readonly ConcurrentDictionary<int, int> _playerAnswers = new();  // ClientSessionId → choice

        public async Task Main()
        {
            app.OnClientJoined((ctx, parameters) => OnClientJoinedAsync(ctx, parameters));   // friendly extension
            app.OnClientLeft(OnClientLeftAsync);       // never raw `app.ClientJoinedAsync += ...`

            UI.Root([Page.Default], content: RenderUI);
        }

        // One screen per stage. Everyone renders from the same `_stage` reactive, so the host advancing
        // it moves every client at once.
        private void RenderUI(UIView view) =>
            view.Text([Text.H1], text: $"Stage: {_stage.Value}");

        private async Task OnClientJoinedAsync(Ikon.Common.Core.Protocol.Context ctx, ClientParams parameters)
        {
            // The deploy's boot snapshot clients (ctx.IsSnapshot, one per captured route, user ids "snapshot-0",
            // "snapshot-1" and so on) join too and are no players
            if (ctx.IsSnapshot)
            {
                return;
            }

            if (_hostCode.Value is null && parameters.HostCode.Length > 0)
            {
                _hostCode.Value = parameters.HostCode;
            }

            // The platform raises this handler inside the joining client's UserScope and ClientScope,
            // so ClientReactive<T>.Value already reads/writes for THIS client — no ReactiveScope.Use needed.
            // ctx.ClientSessionId is the int identity for this client.
        }

        private async Task OnClientLeftAsync(Ikon.Common.Core.Protocol.Context ctx)
        {
            _players.RemoveAll(p => p.ClientId == ctx.ClientSessionId);   // one notification
            _playerAnswers.TryRemove(ctx.ClientSessionId, out _);
        }

        // Host detection — compare the CURRENT client's code with the one the server stored.
        // ReactiveScope.ClientId is int (not string).
        private bool IsHost()
        {
            var code = app.Clients[ReactiveScope.ClientId]?.Parameters.HostCode;
            return !string.IsNullOrEmpty(code) && code == _hostCode.Value;
        }

        private Player? CurrentPlayer() =>
            _players.FirstOrDefault(p => p.ClientId == ReactiveScope.ClientId);

        private async Task JoinAsync(string name)
        {
            var clientId = ReactiveScope.ClientId;

            if (!_players.Any(p => p.ClientId == clientId))
            {
                _players.Add(new Player(clientId, name, Score: 0));   // one notification; Add copies the list
            }
            _hasJoined.Value = true;        // per-client reactive — only THIS client's UI flips
            _playerName.Value = name;
        }

        private async Task SelectAnswerAsync(int choice)
        {
            if (_selectedAnswer.Value != null) return;     // per-client guard — already answered
            _selectedAnswer.Value = choice;
            _playerAnswers[ReactiveScope.ClientId] = choice;
        }

        private async Task HostStartNextQuestionAsync()
        {
            // Reset per-client state for everyone by walking the player list.
            // (Don't iterate `app.Clients` — there is no .All / .Current; use the
            // shared `_players` list instead and write to each client by id.)
            foreach (var player in _players)
            {
                _selectedAnswer.SetFor(player.ClientId, null);
            }
            _playerAnswers.Clear();
            _questionIndex.Value++;
            _stage.Value = GameStage.Question;
        }
    }

    public enum GameStage { Lobby, Question, Reveal, Leaderboard, GameOver }
    public record Player(int ClientId, string Name, int Score);
    public record Question(string Prompt, string[] Choices, int CorrectIndex);
    #endregion

    // Outside the example: the question bank is part of the pattern's shared state, but the trimmed
    // example advances the stage without rendering questions. Reference it so the warnings-as-errors
    // build does not flag the field no method above reads.
    partial class LiveQuizApp
    {
        private void KeepPatternFieldsReferenced() => _ = _questions.Count;
    }
}
