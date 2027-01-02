// Validation tab with one card per reactive scope, so the validation script can check who shares each
// value: two tabs of one client session, a reload, and a second instance (?id=). The global values use
// fixed keys, so every validation run of the deployment reads and writes the same records.
public partial class Validation
{
    private const int TogetherAdds = 20;

    // Larger than the 64 KB a value could hold on IKON's backend, and smaller than the roughly 1 MB a
    // relay group carries. Every new instance of the build loads it, so the script empties it again,
    // or the memory phase measures it in every fresh instance
    private const int LargeValueLength = 300_000;
    private static readonly TimeSpan TogetherInterval = TimeSpan.FromMilliseconds(50);

    private readonly Reactive<int> _scopeInstance = new(0);
    private readonly ClientReactive<int> _scopeClient = new(0);
    private readonly UserReactive<int> _scopeUser = new(0);
    private readonly PersistentReactive<int> _scopePersistent = new(0, key: "validation-scope-persistent");
    private readonly PersistentUserReactive<int> _scopePersistentUser = new(0, key: "validation-scope-persistent-user");
    private readonly GlobalReactive<int> _scopeGlobal = new(0, key: "validation-scope-global");
    private readonly GlobalUserReactive<int> _scopeGlobalUser = new(0, key: "validation-scope-global-user");
    private readonly PersistentGlobalReactive<int> _scopePersistentGlobal = new(0, key: "validation-scope-persistent-global");
    private readonly PersistentGlobalUserReactive<int> _scopePersistentGlobalUser = new(0, key: "validation-scope-persistent-global-user");
    private readonly GlobalReactiveList<string> _scopeGlobalList = new(key: "validation-scope-global-list");
    private readonly PersistentGlobalReactiveList<string> _scopePersistentGlobalList = new(key: "validation-scope-persistent-global-list");
    private readonly GlobalUserReactiveList<string> _scopeGlobalUserList = new(key: "validation-scope-global-user-list");
    private readonly GlobalUserReactiveDictionary<string, int> _scopeDictionary = new(key: "validation-scope-global-user-dictionary");
    private readonly PersistentGlobalReactiveHashSet<string> _scopeSet = new(key: "validation-scope-persistent-global-set");
    private readonly GlobalReactive<int, ScopeShare> _scopeShare = new(0, key: "validation-scope-share");
    private readonly PersistentGlobalReactive<int, ScopeShare> _scopePersistentShare = new(0, key: "validation-scope-persistent-share");
    private readonly ClientReactive<string> _scopeShareTarget = new("");
    private readonly GlobalReactive<string> _scopeLarge = new("", key: "validation-scope-large");
    private readonly GlobalReactive<int> _scopeBurst = new(0, key: "validation-scope-burst");
    private readonly GlobalReactive<int> _scopeTogether = new(0, key: "validation-scope-together");
    private readonly PersistentGlobalReactive<int> _scopePersistentTogether = new(0, key: "validation-scope-persistent-together");

    private void RenderReactiveScopesSection(UIView view)
    {
        view.Column([Layout.Column.Lg], content: view =>
        {
            view.Text([Text.H2], "Reactive Scopes");
            view.Text([Text.Body], $"Instance id: {app.SessionIdentity.Id}", props: TestId("scope-instance-id"));

            view.Box([Card.Default, "p-6"], content: view =>
            {
                view.Text([Text.H3, "mb-4"], "Who shares each value");
                RenderScopeCounter(view, "instance", "Reactive (this instance)", _scopeInstance);
                RenderScopeCounter(view, "client", "ClientReactive (this tab)", _scopeClient);
                RenderScopeCounter(view, "user", "UserReactive (this user in this instance)", _scopeUser);
                RenderScopeCounter(view, "persistent", "PersistentReactive", _scopePersistent);
                RenderScopeCounter(view, "persistent-user", "PersistentUserReactive", _scopePersistentUser);
                RenderScopeCounter(view, "global", "GlobalReactive (every instance)", _scopeGlobal);
                RenderScopeCounter(view, "global-user", "GlobalUserReactive", _scopeGlobalUser);
                RenderScopeCounter(view, "persistent-global", "PersistentGlobalReactive", _scopePersistentGlobal);
                RenderScopeCounter(view, "persistent-global-user", "PersistentGlobalUserReactive", _scopePersistentGlobalUser);
            });

            view.Box([Card.Default, "p-6"], content: view =>
            {
                view.Text([Text.H3, "mb-4"], "Shared lists");
                RenderScopeList(view, "global-list", "GlobalReactiveList", _scopeGlobalList);
                RenderScopeList(view, "persistent-global-list", "PersistentGlobalReactiveList", _scopePersistentGlobalList);
                RenderScopeList(view, "global-user-list", "GlobalUserReactiveList", _scopeGlobalUserList);
            });

            view.Box([Card.Default, "p-6"], content: view =>
            {
                view.Text([Text.H3, "mb-4"], "Entries per instance");
                view.Text([Text.Body], "A GlobalUserReactiveDictionary counts this instance's adds, and a PersistentGlobalReactiveHashSet holds its id. Each shows the instances of this validation run.");
                var run = ScopeRun(app.SessionIdentity.Id);
                var entries = _scopeDictionary.Value.Where(entry => ScopeRun(entry.Key) == run).OrderBy(entry => entry.Key, StringComparer.Ordinal);
                view.Text([Text.Body, "font-mono"], string.Join(", ", entries.Select(entry => $"{entry.Key}={entry.Value}")) is { Length: > 0 } listed ? listed : "(empty)",
                    props: TestId("scope-dictionary-items"));
                var members = _scopeSet.Value.Where(id => ScopeRun(id) == run).OrderBy(id => id, StringComparer.Ordinal);
                view.Text([Text.Body, "font-mono"], string.Join(", ", members) is { Length: > 0 } named ? named : "(empty)", props: TestId("scope-set-items"));
                view.Row([Layout.Row.Md, "flex-wrap mt-3"], content: view =>
                {
                    view.Button([Button.PrimaryMd], text: "Add this instance", props: TestId("scope-entries-add"),
                        onClick: async () =>
                        {
                            var id = app.SessionIdentity.Id;
                            _scopeDictionary.Update(entries => { entries[id] = entries.GetValueOrDefault(id) + 1; });
                            _scopeSet.Add(id);
                        });
                    view.Button([Button.OutlineErrorMd], text: "Remove this instance", props: TestId("scope-entries-remove"),
                        onClick: async () =>
                        {
                            _scopeDictionary.Remove(app.SessionIdentity.Id);
                            _scopeSet.Remove(app.SessionIdentity.Id);
                        });
                    view.Button([Button.OutlineErrorMd], text: "Clear my GlobalUserReactive value", props: TestId("scope-global-user-clear"),
                        onClick: async () => _scopeGlobalUser.ClearFor(ReactiveScope.UserId));
                });
            });

            view.Box([Card.Default, "p-6"], content: view =>
            {
                view.Text([Text.H3, "mb-4"], "Values shared by instance id");
                view.Text([Text.Body], "Each instance's own share is the one its id names. Name another instance's id to add one to its share.");
                RenderShareCounter(view, "share", "GlobalReactive with a share type", _scopeShare.Value);
                RenderShareCounter(view, "persistent-share", "PersistentGlobalReactive with a share type", _scopePersistentShare.Value);
                view.Row([Layout.Row.Md, "items-center flex-wrap mt-3"], content: view =>
                {
                    view.TextField([Input.Default, "w-64"], ariaLabel: "Instance id", value: _scopeShareTarget.Value, props: TestId("scope-share-target"),
                        onValueChange: async value => _scopeShareTarget.Value = value);
                    view.Button([Button.PrimaryMd], text: "Add one to that instance's share", props: TestId("scope-share-inc"),
                        onClick: async () =>
                        {
                            var share = new ScopeShare(_scopeShareTarget.Value.Trim());
                            await _scopeShare.LoadForAsync(share);
                            await _scopePersistentShare.LoadForAsync(share);
                            _scopeShare.UpdateFor(share, value => value + 1);
                            _scopePersistentShare.UpdateFor(share, value => value + 1);
                        });
                });
            });

            view.Box([Card.Default, "p-6"], content: view =>
            {
                view.Text([Text.H3, "mb-4"], "A large value");
                view.Text([Text.Body], $"Writes {LargeValueLength:N0} characters. The other instances show the same length and digest.");
                var large = _scopeLarge.Value;
                var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(large)))[..12];
                view.Text([Text.Body, "font-mono"], $"{large.Length} {digest}", props: TestId("scope-large-value"));
                view.Row([Layout.Row.Md, "flex-wrap"], content: view =>
                {
                    view.Button([Button.PrimaryMd], text: "Write a new large value", props: TestId("scope-large-write"),
                        onClick: async () => _scopeLarge.Value = string.Concat(Enumerable.Range(0, LargeValueLength / 32).Select(_ => Guid.NewGuid().ToString("N"))));
                    view.Button([Button.OutlineErrorMd], text: "Empty the large value", props: TestId("scope-large-clear"),
                        onClick: async () => _scopeLarge.Value = "");
                });
            });

            view.Box([Card.Default, "p-6"], content: view =>
            {
                view.Text([Text.H3, "mb-4"], "Writes in quick succession");
                view.Text([Text.Body], "Writes the value 30 times in a row. The other instances end with the last write's value.");
                view.Text([Text.Body], _scopeBurst.Value.ToString(), props: TestId("scope-burst-value"));
                view.Button([Button.PrimaryMd], text: "Write 30 times", props: TestId("scope-burst-run"),
                    onClick: async () =>
                    {
                        for (var i = 0; i < 30; i++)
                        {
                            _scopeBurst.Value = _scopeBurst.Value + 1;
                        }
                    });
            });

            view.Box([Card.Default, "p-6"], content: view =>
            {
                view.Text([Text.H3, "mb-4"], "Adds from several instances at once");
                view.Text([Text.Body], $"Adds one {TogetherAdds} times, {TogetherInterval.TotalMilliseconds:0} ms apart. Run it in two instances at once: each ends with both instances' adds, since an update is never lost.");
                RenderScopeCounter(view, "together", "GlobalReactive", _scopeTogether);
                RenderScopeCounter(view, "persistent-together", "PersistentGlobalReactive", _scopePersistentTogether);
                view.Button([Button.PrimaryMd], text: $"Add one {TogetherAdds} times to both", props: TestId("scope-together-run"),
                    onClick: async () =>
                    {
                        for (var i = 0; i < TogetherAdds; i++)
                        {
                            _scopeTogether.Update(value => value + 1);
                            _scopePersistentTogether.Update(value => value + 1);
                            await Task.Delay(TogetherInterval);
                        }
                    });
            });

            RenderReactiveFormsCards(view);
        });
    }

    private void RenderScopeList(UIView view, string name, string label, ReactiveList<string> list)
    {
        view.Column([Layout.Column.Sm, "py-2"], content: view =>
        {
            view.Text([Text.Caption], label);
            var items = list.Value;
            view.Text([Text.Body], items.Count == 0 ? "(empty)" : string.Join(", ", items), props: TestId($"scope-{name}-items"));
            view.Row([Layout.Row.Md, "flex-wrap"], content: view =>
            {
                view.Button([Button.PrimaryMd], text: $"Add an item to {label}", props: TestId($"scope-{name}-add"),
                    onClick: async () => list.Add($"{app.SessionIdentity.Id}-{Guid.NewGuid().ToString("N")[..6]}"));
                view.Button([Button.OutlineErrorMd], text: $"Clear {label}", props: TestId($"scope-{name}-clear"),
                    onClick: async () => list.Value = []);
            });
        });
    }

    // The script's instances are named scopes-<letter>-<run>
    private static string ScopeRun(string instanceId) => instanceId[(instanceId.LastIndexOf('-') + 1)..];

    private static void RenderShareCounter(UIView view, string name, string label, int value)
    {
        view.Row([Layout.Row.Md, "items-center flex-wrap py-2"], content: view =>
        {
            view.Text([Text.Body, "min-w-40 flex-1"], label);
            view.Text([Text.Body, "font-mono"], value.ToString(), props: TestId($"scope-{name}-value"));
        });
    }

    private static void RenderScopeCounter(UIView view, string name, string label, Reactive<int> counter)
    {
        view.Row([Layout.Row.Md, "items-center flex-wrap py-2"], content: view =>
        {
            view.Text([Text.Body, "min-w-40 flex-1"], label);
            view.Text([Text.Body, "font-mono"], counter.Value.ToString(), props: TestId($"scope-{name}-value"));
            view.Button([Button.OutlineMd], text: $"Add one to {label}", props: TestId($"scope-{name}-inc"),
                onClick: async () => counter.Update(value => value + 1));
        });
    }
}

/// <summary>The share of the Reactive Scopes tab's share values: one per instance id.</summary>
public record ScopeShare(string Id);
