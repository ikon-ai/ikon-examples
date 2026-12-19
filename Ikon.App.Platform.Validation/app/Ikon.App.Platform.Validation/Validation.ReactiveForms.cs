// The Global* forms the other Reactive Scopes cards do not use, so that every form runs on a deployed
// app: each shape (value, list, dictionary, set), plain or persistent, app-wide or per user, with and
// without a share type. Every row shows a count and has the same two buttons, so the validation script
// checks each row the same way. The share-typed rows all use one fixed share, entered with Share.Use,
// so two instances with different ids read and write the same share.
public partial class Validation
{
    // A user id no person has, which the scheduled job clears, so that ClearFor runs in an instance
    // that does not hold the user
    private const string ScheduledScopeUserId = "validation-scheduled-user";

    private static readonly ScopeShare FormsShare = new("validation-forms");
    private static readonly ScopeShare ScheduledShare = new("validation-scheduled");

    private readonly GlobalUserReactive<int, ScopeShare> _formUserShare = new(0, key: "validation-form-user-share");
    private readonly PersistentGlobalUserReactive<int, ScopeShare> _formPersistentUserShare = new(0, key: "validation-form-persistent-user-share");

    private readonly PersistentGlobalUserReactiveList<string> _formPersistentUserList = new(key: "validation-form-persistent-user-list");
    private readonly GlobalReactiveList<string, ScopeShare> _formListShare = new(key: "validation-form-list-share");
    private readonly PersistentGlobalReactiveList<string, ScopeShare> _formPersistentListShare = new(key: "validation-form-persistent-list-share");
    private readonly GlobalUserReactiveList<string, ScopeShare> _formUserListShare = new(key: "validation-form-user-list-share");
    private readonly PersistentGlobalUserReactiveList<string, ScopeShare> _formPersistentUserListShare = new(key: "validation-form-persistent-user-list-share");

    private readonly GlobalReactiveDictionary<string, int> _formDictionary = new(key: "validation-form-dictionary");
    private readonly PersistentGlobalReactiveDictionary<string, int> _formPersistentDictionary = new(key: "validation-form-persistent-dictionary");
    private readonly PersistentGlobalUserReactiveDictionary<string, int> _formPersistentUserDictionary = new(key: "validation-form-persistent-user-dictionary");
    private readonly GlobalReactiveDictionary<string, int, ScopeShare> _formDictionaryShare = new(key: "validation-form-dictionary-share");
    private readonly PersistentGlobalReactiveDictionary<string, int, ScopeShare> _formPersistentDictionaryShare = new(key: "validation-form-persistent-dictionary-share");
    private readonly GlobalUserReactiveDictionary<string, int, ScopeShare> _formUserDictionaryShare = new(key: "validation-form-user-dictionary-share");
    private readonly PersistentGlobalUserReactiveDictionary<string, int, ScopeShare> _formPersistentUserDictionaryShare = new(key: "validation-form-persistent-user-dictionary-share");

    private readonly GlobalReactiveHashSet<string> _formSet = new(key: "validation-form-set");
    private readonly GlobalUserReactiveHashSet<string> _formUserSet = new(key: "validation-form-user-set");
    private readonly PersistentGlobalUserReactiveHashSet<string> _formPersistentUserSet = new(key: "validation-form-persistent-user-set");
    private readonly GlobalReactiveHashSet<string, ScopeShare> _formSetShare = new(key: "validation-form-set-share");
    private readonly PersistentGlobalReactiveHashSet<string, ScopeShare> _formPersistentSetShare = new(key: "validation-form-persistent-set-share");
    private readonly GlobalUserReactiveHashSet<string, ScopeShare> _formUserSetShare = new(key: "validation-form-user-set-share");
    private readonly PersistentGlobalUserReactiveHashSet<string, ScopeShare> _formPersistentUserSetShare = new(key: "validation-form-persistent-user-set-share");

    private readonly Reactive<string> _scheduledScopeLoaded = new("loading");

    private IReadOnlyList<FormRow> FormRows =>
    [
        UserValueRow("user-share", "GlobalUserReactive<int, TShare>", _formUserShare),
        UserValueRow("persistent-user-share", "PersistentGlobalUserReactive<int, TShare>", _formPersistentUserShare),

        new("persistent-user-list", "PersistentGlobalUserReactiveList", false, () => _formPersistentUserList.Count,
            async () => _formPersistentUserList.Add(NewFormItem()), async () => _formPersistentUserList.ClearFor(ReactiveScope.UserId)),
        AppListRow("list-share", "GlobalReactiveList<T, TShare>", _formListShare, _formListShare.LoadForAsync),
        AppListRow("persistent-list-share", "PersistentGlobalReactiveList<T, TShare>", _formPersistentListShare, _formPersistentListShare.LoadForAsync),
        UserListRow("user-list-share", "GlobalUserReactiveList<T, TShare>", _formUserListShare),
        UserListRow("persistent-user-list-share", "PersistentGlobalUserReactiveList<T, TShare>", _formPersistentUserListShare),

        AppDictionaryRow("dictionary", "GlobalReactiveDictionary", _formDictionary, null),
        AppDictionaryRow("persistent-dictionary", "PersistentGlobalReactiveDictionary", _formPersistentDictionary, null),
        new("persistent-user-dictionary", "PersistentGlobalUserReactiveDictionary", false, () => _formPersistentUserDictionary.Count,
            async () => _formPersistentUserDictionary.Set(NewFormItem(), 1), async () => _formPersistentUserDictionary.ClearFor(ReactiveScope.UserId)),
        AppDictionaryRow("dictionary-share", "GlobalReactiveDictionary<K, V, TShare>", _formDictionaryShare, _formDictionaryShare.LoadForAsync),
        AppDictionaryRow("persistent-dictionary-share", "PersistentGlobalReactiveDictionary<K, V, TShare>", _formPersistentDictionaryShare, _formPersistentDictionaryShare.LoadForAsync),
        UserDictionaryRow("user-dictionary-share", "GlobalUserReactiveDictionary<K, V, TShare>", _formUserDictionaryShare),
        UserDictionaryRow("persistent-user-dictionary-share", "PersistentGlobalUserReactiveDictionary<K, V, TShare>", _formPersistentUserDictionaryShare),

        new("set", "GlobalReactiveHashSet", false, () => _formSet.Count, async () => _formSet.Add(NewFormItem()), async () => _formSet.Clear()),
        new("user-set", "GlobalUserReactiveHashSet", false, () => _formUserSet.Count,
            async () => _formUserSet.Add(NewFormItem()), async () => _formUserSet.ClearFor(ReactiveScope.UserId)),
        new("persistent-user-set", "PersistentGlobalUserReactiveHashSet", false, () => _formPersistentUserSet.Count,
            async () => _formPersistentUserSet.Add(NewFormItem()), async () => _formPersistentUserSet.ClearFor(ReactiveScope.UserId)),
        AppSetRow("set-share", "GlobalReactiveHashSet<T, TShare>", _formSetShare, _formSetShare.LoadForAsync),
        AppSetRow("persistent-set-share", "PersistentGlobalReactiveHashSet<T, TShare>", _formPersistentSetShare, _formPersistentSetShare.LoadForAsync),
        UserSetRow("user-set-share", "GlobalUserReactiveHashSet<T, TShare>", _formUserSetShare),
        UserSetRow("persistent-user-set-share", "PersistentGlobalUserReactiveHashSet<T, TShare>", _formPersistentUserSetShare),
    ];

    // Runs every six hours on the deployed app, and on demand with `ikon schedule run validation.scope-scheduled`.
    // It runs in an instance with an empty identity, which has no share of its own and holds no user
    [Scheduled(EveryHours = 6, Name = "validation.scope-scheduled")]
    internal async Task ScopeScheduledAsync(CancellationToken ct = default)
    {
        await _scopeShare.LoadForAsync(ScheduledShare);
        await _scopePersistentShare.LoadForAsync(ScheduledShare);
        _scopeShare.UpdateFor(ScheduledShare, value => value + 1);
        _scopePersistentShare.UpdateFor(ScheduledShare, value => value + 1);
        _scopeGlobalUser.ClearFor(ScheduledScopeUserId);
        _scopePersistentGlobalUser.ClearFor(ScheduledScopeUserId);
        Log.Instance.Info("Scheduled scope job wrote its share and cleared its user's values");
    }

    private void InitReactiveForms()
    {
        _ = LoadScheduledScopeValuesAsync();
    }

    private async Task LoadScheduledScopeValuesAsync()
    {
        try
        {
            await Task.WhenAll(
                _scopeShare.LoadForAsync(ScheduledShare),
                _scopePersistentShare.LoadForAsync(ScheduledShare),
                _scopeGlobalUser.LoadForAsync(ScheduledScopeUserId),
                _scopePersistentGlobalUser.LoadForAsync(ScheduledScopeUserId));
            _scheduledScopeLoaded.Value = "loaded";
        }
        catch (Exception ex)
        {
            // The card shows the failure, and the validation script fails on it
            _scheduledScopeLoaded.Value = $"failed: {ex.Message}";
            Log.Instance.Warning(ex, $"The scheduled job's values of share {ScheduledShare.Id} and user {ScheduledScopeUserId} could not be loaded");
        }
    }

    private void RenderReactiveFormsCards(UIView view)
    {
        view.Box([Card.Default, "p-6"], content: view =>
        {
            view.Text([Text.H3, "mb-4"], "Other Global* forms");
            view.Text([Text.Body], $"The forms the cards above do not use. The rows with a share type use the share {FormsShare.Id}, so every instance reads the same one.");

            foreach (var row in FormRows)
            {
                RenderFormRow(view, row);
            }
        });

        RenderScheduledScopeCard(view);
    }

    private void RenderScheduledScopeCard(UIView view)
    {
        view.Box([Card.Default, "p-6"], content: view =>
        {
            view.Text([Text.H3, "mb-4"], "Written by a scheduled job");
            view.Text([Text.Body], $"ScopeScheduledAsync adds one to the share {ScheduledShare.Id} and clears the values of the user {ScheduledScopeUserId}. Run it with `ikon schedule run validation.scope-scheduled`.");
            view.Text([Text.Caption], _scheduledScopeLoaded.Value, props: TestId("scope-scheduled-loaded"));
            RenderShareCounter(view, "scheduled-share", "GlobalReactive share", _scopeShare.ValueFor(ScheduledShare));
            RenderShareCounter(view, "scheduled-persistent-share", "PersistentGlobalReactive share", _scopePersistentShare.ValueFor(ScheduledShare));
            RenderShareCounter(view, "scheduled-user", "GlobalUserReactive of the job's user", _scopeGlobalUser.ValueFor(ScheduledScopeUserId));
            RenderShareCounter(view, "scheduled-persistent-user", "PersistentGlobalUserReactive of the job's user", _scopePersistentGlobalUser.ValueFor(ScheduledScopeUserId));
            view.Button([Button.PrimaryMd, "mt-3"], text: "Add one to the job's user values", props: TestId("scope-scheduled-user-inc"),
                onClick: async () =>
                {
                    _scopeGlobalUser.UpdateFor(ScheduledScopeUserId, value => value + 1);
                    _scopePersistentGlobalUser.UpdateFor(ScheduledScopeUserId, value => value + 1);
                });
        });
    }

    private static void RenderFormRow(UIView view, FormRow row)
    {
        int count;

        using (row.Shared ? Share.Use(FormsShare) : null)
        {
            count = row.Count();
        }

        view.Row([Layout.Row.Md, "items-center flex-wrap py-2"], content: view =>
        {
            view.Text([Text.Body, "min-w-40 flex-1"], row.Label);
            view.Text([Text.Body, "font-mono"], count.ToString(), props: TestId($"scope-form-{row.Name}-value"));
            view.Button([Button.OutlineMd], text: $"Add to {row.Label}", props: TestId($"scope-form-{row.Name}-add"),
                onClick: async () =>
                {
                    using (row.Shared ? Share.Use(FormsShare) : null)
                    {
                        await row.Add();
                    }
                });
            view.Button([Button.OutlineErrorMd], text: $"Clear {row.Label}", props: TestId($"scope-form-{row.Name}-clear"),
                onClick: async () =>
                {
                    using (row.Shared ? Share.Use(FormsShare) : null)
                    {
                        await row.Clear();
                    }
                });
        });
    }

    private string NewFormItem() => $"{app.SessionIdentity.Id}-{Guid.NewGuid().ToString("N")[..6]}";

    private static FormRow UserValueRow(string name, string label, GlobalUserReactive<int, ScopeShare> reactive) =>
        new(name, label, true, () => reactive.Value,
            async () =>
            {
                await reactive.LoadForAsync(ReactiveScope.UserId);
                reactive.Update(value => value + 1);
            },
            async () => reactive.ClearFor(ReactiveScope.UserId));

    private FormRow AppListRow(string name, string label, ReactiveList<string> list, Func<ScopeShare, Task> load) =>
        new(name, label, true, () => list.Count,
            async () =>
            {
                await load(FormsShare);
                list.Add(NewFormItem());
            },
            async () =>
            {
                await load(FormsShare);
                list.Clear();
            });

    private FormRow UserListRow(string name, string label, GlobalUserReactiveList<string, ScopeShare> list) =>
        new(name, label, true, () => list.Count,
            async () =>
            {
                await list.LoadForAsync(ReactiveScope.UserId);
                list.Add(NewFormItem());
            },
            async () => list.ClearFor(ReactiveScope.UserId));

    private FormRow AppDictionaryRow(string name, string label, ReactiveDictionary<string, int> dictionary, Func<ScopeShare, Task>? load) =>
        new(name, label, load is not null, () => dictionary.Count,
            async () =>
            {
                if (load is not null)
                {
                    await load(FormsShare);
                }

                dictionary.Set(NewFormItem(), 1);
            },
            async () =>
            {
                if (load is not null)
                {
                    await load(FormsShare);
                }

                dictionary.Clear();
            });

    private FormRow UserDictionaryRow(string name, string label, GlobalUserReactiveDictionary<string, int, ScopeShare> dictionary) =>
        new(name, label, true, () => dictionary.Count,
            async () =>
            {
                await dictionary.LoadForAsync(ReactiveScope.UserId);
                dictionary.Set(NewFormItem(), 1);
            },
            async () => dictionary.ClearFor(ReactiveScope.UserId));

    private FormRow AppSetRow(string name, string label, ReactiveHashSet<string> set, Func<ScopeShare, Task> load) =>
        new(name, label, true, () => set.Count,
            async () =>
            {
                await load(FormsShare);
                set.Add(NewFormItem());
            },
            async () =>
            {
                await load(FormsShare);
                set.Clear();
            });

    private FormRow UserSetRow(string name, string label, GlobalUserReactiveHashSet<string, ScopeShare> set) =>
        new(name, label, true, () => set.Count,
            async () =>
            {
                await set.LoadForAsync(ReactiveScope.UserId);
                set.Add(NewFormItem());
            },
            async () => set.ClearFor(ReactiveScope.UserId));

    private sealed record FormRow(string Name, string Label, bool Shared, Func<int> Count, Func<Task> Add, Func<Task> Clear);
}
