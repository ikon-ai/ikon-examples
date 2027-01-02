using Ikon.Teleport;
using Microsoft.EntityFrameworkCore;

namespace Ikon.App.Platform.Patterns.Examples;

// The mutation catalogue needs its own `_items` — an item type with a `Done` flag — where the
// sortable-list example needs a list of ids. Two topics, two shapes, both verbatim.
internal sealed class ValueMutationExamples
{
    private sealed record Item(bool Done);
    private sealed record Config(string Theme);

    private sealed class Profile
    {
        public string Theme { get; set; } = "light";
    }

    private readonly Reactive<int> _count = new(0);
    private readonly ReactiveList<Item> _items = new();
    private readonly Reactive<Config> _config = new(new Config("light"));
    private readonly Reactive<int> _lastOrderNumber = new(0);
    private readonly Reactive<Profile> _profile = new(new Profile());

    // Reactive writes during a render are discarded, so the example runs from a button and reports
    // the values it left behind — proof it executed, not only that it compiled.
    public static string Run()
    {
        var example = new ValueMutationExamples();
        example.Mutate(new Item(false), [new Item(false), new Item(true)]);

        return example._count.Value == 42 && example._items.Count == 2 && example._config.Value.Theme == "dark"
            ? $"PASS value mutation: count={example._count.Value}, items={example._items.Count}, theme={example._config.Value.Theme}"
            : $"FAIL value mutation: count={example._count.Value}, items={example._items.Count}, theme={example._config.Value.Theme}";
    }

    private void Mutate(Item newItem, List<Item> imported)
    {
        #region example:value-mutation
        // Simple assignment
        _count.Value = 42;

        // List mutation — call the method on the ReactiveList itself; each call notifies once
        _items.Add(newItem);
        _items.RemoveAll(i => i.Done);
        _items.ReplaceWhere(i => !i.Done, i => i with { Done = true });  // swap the matching items, one notification
        _items.Update(list => list.Select(i => i with { Done = true }));  // whole-list transform, one notification
        _items.Value = imported;  // assignment replaces the whole content (same as ReplaceAll)

        // Record mutation
        _config.Value = _config.Value with { Theme = "dark" };

        // Read-modify-write in one step: the lambda runs under the reactive's lock. Update returns
        // nothing, so keep the new value from inside the lambda
        int orderNumber = 0;
        _lastOrderNumber.Update(n => orderNumber = n + 1);

        // A mutable object (a generated .tp class has no with): assigning the same instance back
        // is skipped as unchanged, so change it inside Update, which always notifies
        _profile.Update(p => { p.Theme = "dark"; return p; });
        #endregion
    }
}

// `UI` is an instance member of the app class, so an example that builds a whole screen needs an app
// to hang it off. The holder is that app — the example inside is what a reader writes.
file sealed class ChatExamples(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme());

    #region example:shared-messages-example
    // Shared state — all clients see the same messages
    private readonly ReactiveList<string> _messages = new();

    // Per-client state — each client has their own input
    private readonly ClientReactive<string> _input = new("");

    public async Task Main()
    {
        UI.Root([Page.Default], content: view =>
        {
            view.Column(["h-screen"], content: view =>
            {
                // All clients see the same messages
                view.ScrollArea(autoScroll: true, autoScrollKey: _messages,
                    rootStyle: ["flex-1 min-h-0 px-4"], content: view =>
                {
                    foreach (var msg in _messages)
                    {
                        view.Text([Text.Body, "py-1"], msg);
                    }
                });

                // Each client has their own input
                view.Row(["p-4 gap-2 flex-shrink-0"], content: view =>
                {
                    view.TextField(bind: _input, style: ["default", "flex-1"], placeholder: "Message",
                        onSubmit: async submitted =>
                        {
                            _messages.Add(submitted); // Mutation methods notify on their own
                        },
                        clearOnSubmit: true);
                });
            });
        });
    }
    #endregion
}

// The scope contrast is the same method written two ways, so each way needs a class of its own.
// The wrong way is the one IKON050 exists to flag
#pragma warning disable IKON050
file sealed class ScopeWrongExamples
{
    private readonly UserReactive<bool> _hasJoined = new(false);

    private static void RenderTavern() { }

    #region example:scope-requirements-wrong
    // WRONG — fails the build (IKON050): no user scope is active at startup
    public async Task Main()
    {
        if (_hasJoined.Value) { /* ... */ }  // UserReactive — throws InvalidOperationException
        RenderTavern();
    }
    #endregion
}
#pragma warning restore IKON050

file sealed class ScopeRightExamples(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme());

    private readonly UserReactive<bool> _hasJoined = new(false);

    private static void RenderTavern(UIView view) => view.Text(text: "The tavern: the joined player's table and chat");

    private static void RenderEntry(UIView view) => view.Text(text: "The entry screen: pick a name and join the tavern");

    #region example:scope-requirements-right
    // CORRECT — branch inside UI.Root() where scopes are active
    public async Task Main()
    {
        UI.Root([Page.Default], content: view =>
        {
            if (_hasJoined.Value) { RenderTavern(view); }  // OK — inside UI.Root()
            else { RenderEntry(view); }
        });
    }
    #endregion
}

file sealed class ScreenLoadExamples(IApp<SessionIdentity, ClientParameters> app)
{
    private sealed record Quiz(string Id, string Title);

    private static Task<IReadOnlyList<Quiz>> LoadQuizzesAsync(string userId) =>
        Task.FromResult<IReadOnlyList<Quiz>>([new Quiz("q1", $"Fractions for {userId}")]);

    #region example:load-screen-data
    private readonly ClientReactive<string> _screen = new("home");
    private readonly ClientReactiveList<Quiz> _quizzes = new();
    private readonly ClientReactive<bool> _loadingQuizzes = new(false);

    public void WireUp()
    {
        // The screen a client lands on loads when it joins: the handler runs in that client's scope.
        app.OnClientJoined(async ctx => await OpenQuizzesAsync());
    }

    // Every other screen loads in the handler that opens it.
    private async Task OpenQuizzesAsync()
    {
        _screen.Value = "quizzes";
        using var loading = _loadingQuizzes.AsToken();
        _quizzes.ReplaceAll(await LoadQuizzesAsync(ReactiveScope.UserId));
    }

    // The render only reads what the handler loaded.
    private void RenderQuizzes(UIView view)
    {
        view.Button([Button.GhostMd], text: "Reload", onClick: async () => await OpenQuizzesAsync());

        if (_loadingQuizzes.Value)
        {
            view.Box([Skeleton.Card]);
            return;
        }

        foreach (var quiz in _quizzes)
        {
            view.Text([Text.Body], quiz.Title);
        }
    }
    #endregion
}

internal sealed partial class SignalExamples
{
    private IDisposable? _notesSignal;
    private IDisposable? _teamSignal;

    private void ReloadNotes() => Log.Instance.Debug("Notes read again");

    private void ReloadNote(string noteId) => Log.Instance.Debug($"Note {noteId} read again");

    #region example:signals-reload
    // One signal for every instance of the app, with no message
    private static readonly GlobalSignal NotesChanged = new();

    // One signal per team, whose message says which note changed: only the instances that subscribe to the same team hear it
    private sealed record Team(string TeamId);

    [Teleport]
    private sealed partial record NoteChanged(string NoteId);

    private static readonly GlobalSignal<NoteChanged, Team> TeamNoteChanged = new();

    public async Task WireUpAsync(string teamId, string noteId)
    {
        // In OnStarting: reload when another instance says the notes changed, or messages may have been lost
        _notesSignal = NotesChanged.Subscribe(ReloadNotes, ReloadNotes);
        _teamSignal = TeamNoteChanged.Subscribe(new Team(teamId), changed => ReloadNote(changed.NoteId), ReloadNotes);

        // After a write to the notes table
        await NotesChanged.PublishAsync();
        await TeamNoteChanged.PublishAsync(new Team(teamId), new NoteChanged(noteId));
    }
    #endregion

    public void Stop()
    {
        _notesSignal?.Dispose();
        _teamSignal?.Dispose();
    }
}

file sealed class ClockExamples(IApp<SessionIdentity, ClientParameters> app)
{
    private sealed record Instrument(string Name, DateTime LastSeenUtc);

    private readonly ReactiveList<Instrument> _instruments = new([new("Rain gauge", DateTime.UtcNow), new("Wind vane", DateTime.UtcNow.AddMinutes(-7))]);

    #region example:time-driven-render
    // One clock for the app. Every render that reads it runs again on each tick.
    private readonly Reactive<DateTime> _now = new(DateTime.UtcNow);

    // Call it once from Main.
    public void StartClock() => TickAsync().ObserveInBackground();

    private async Task TickAsync()
    {
        // Tick only as often as the screen needs: each tick re-renders every client that reads _now.
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));

        try
        {
            while (await timer.WaitForNextTickAsync(app.StoppingToken))
            {
                _now.Value = DateTime.UtcNow;
            }
        }
        catch (OperationCanceledException)
        {
            // The app instance is stopping, which is how the clock is meant to end
        }
    }

    private void RenderInstruments(UIView view)
    {
        var now = _now.Value;

        foreach (var instrument in _instruments)
        {
            var silent = now - instrument.LastSeenUtc;
            view.Text([Text.Body], silent > TimeSpan.FromMinutes(1) ? $"{instrument.Name}: silent for {silent.TotalMinutes:0} min" : $"{instrument.Name}: live");
        }
    }
    #endregion
}

internal sealed partial class AgentGuideExamples
{

    #region example:persistent-reactive-scopes
    // Everyone in this instance, kept across restarts and deploys: the default for app state
    private readonly PersistentReactive<MyState> _state = new(new MyState());

    // One user in this instance, across all of their client sessions
    private readonly PersistentUserReactive<Prefs> _prefs = new(new Prefs());

    // Collections come in the same scopes. As with ReactiveList<T>, a change to one reruns the renders that read it
    private readonly PersistentReactiveList<TodoItem> _todos = new();
    private readonly PersistentUserReactiveList<Bookmark> _bookmarks = new();
    #endregion

    // Never instantiated: as a field of a class the gallery builds, the Postgres example would register
    // a live reactive against a database named "main" that the Patterns app's space does not have.
    private sealed class PersistentBackendsExamples
    {
        #region example:persistent-reactive-backends
        // Default — the app's state database (StateDatabase, else the one the platform recorded);
        // binary payloads, and apps whose state is recorded in asset storage, land on private asset storage
        private readonly PersistentReactive<Prefs> _defaultBackend = new(new Prefs());

        // Public asset URL needed (never sensitive data) — the URL serves the stored JSON wrapper,
        // not the raw bytes, so it is no image src; serve media through app.Files.Public
        private readonly PersistentReactive<byte[]> _logo
            = new([], backend: PersistenceBackend.Public);

        // Asset storage even when the app has a database — a structured value kept out of it
        private readonly PersistentReactive<Prefs> _privatePrefs
            = new(new Prefs(), backend: PersistenceBackend.Private);

        // Small, frequently-mutated value (counters, status flags). Requires a postgres DB declared
        // created with 'ikon db create --name main'. Omit postgresDatabase if there is only one.
        private readonly PersistentReactive<long> _counter
            = new(0, backend: PersistenceBackend.Postgres, postgresDatabase: "main");
        #endregion

        public string? LogoPublicUrl() => _logo.PublicUrl;

        public long Total() => _counter.Value + (_defaultBackend.Value.DarkMode ? 1 : 0);
    }

    // Field-declaration examples live in their own holder, because two guide topics legitimately
    // use the same field name for different things — `_todos` is a PersistentReactiveList in the
    // persistence example and a ClientReactiveList in the reactive-types one. One class per topic
    // keeps both verbatim.
    private sealed class DocReactiveTypes
    {
        #region example:basic-reactive-types
        // Shared by every client of this instance
        private readonly Reactive<int> _count = new(0);

        // Per-client state (each connected client sees their own value)
        private readonly ClientReactive<string> _theme = new("light");

        // Per-user state (shared across a user's multiple client sessions)
        // If a user connects from phone and desktop, both clients share the same UserReactive values
        private readonly UserReactive<string> _userPref = new("");

        // List state — ReactiveList<T> (shared) / ClientReactiveList<T> / UserReactiveList<T>.
        // Never Reactive<List<T>> in new code; ReactiveList<T> is the list type.
        private readonly ReactiveList<string> _messages = new();
        private readonly ClientReactiveList<TodoItem> _todos = new();
        #endregion

        public int Total => _count.Value + _theme.Value.Length + _userPref.Value.Length
            + _messages.Count + _todos.Count;
    }

    private void DocReactiveScope()
    {
        #region example:reactive-scope
        var clientId = ReactiveScope.ClientId;

        // From background code (or to reach another client): name the target, no scope needed
        _clientTheme.SetFor(clientId, "dark");
        var theme = _clientTheme.ValueFor(clientId);

        // Scope a whole region instead when several reads/writes belong to the same client.
        // UseNested restores the exact previous scopes on dispose and stays out of the log scope
        using var scope = ReactiveScope.UseNested(new ClientScope(clientId));
        _clientTheme.Value = "dark"; // Now targets the specified client
        #endregion

        Log.Instance.Debug($"theme {theme}");
    }
}
