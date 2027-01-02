return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per conversation (?room=). Without a room, the page goes to a new conversation.
public record SessionIdentity(string? Room);
public record ClientParameters();

[App]
[PersonalData("betweenus_used", "user_id")]
[PersonalData("betweenus_choice", "user_id")]
[PersonalData("betweenus_holders", "user_id")]
[PersonalData("betweenus_lines", "user_id")]
public partial class BetweenUsApp(IApp<SessionIdentity, ClientParameters> app)
{
    // Read aloud across a counter and typed on a phone, so it leaves out I, L, O, 0 and 1, which are easily mistaken for each other
    private const string Letters = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private const int RoomLength = 6;

    // A phone that locks or a page that reloads comes back to the same conversation
    private static readonly TimeSpan PhoneIsKept = TimeSpan.FromSeconds(45);

    // An ending that nobody answers keeps nothing
    private static readonly TimeSpan LongestEnding = TimeSpan.FromMinutes(3);

    // Two sheets of card that meet at a seam: one pale, one dark. The third colour marks an open microphone, a voice that speaks, a line not passed on yet, warnings and keyboard focus
    private const string Paper = "#F3EEE3";
    private const string Ink = "#12241F";
    private const string Signal = "#FF5A36";

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = Paper,
        ["foreground"] = Ink,
        ["card"] = "#FBF8F1",
        ["card-foreground"] = Ink,
        ["popover"] = "#FBF8F1",
        ["popover-foreground"] = Ink,
        ["muted"] = "#E6DFD1",
        ["muted-foreground"] = "#5C6660",
        ["border"] = "#CFC6B4",
        ["primary"] = Ink,
        ["primary-foreground"] = Paper,
        ["destructive"] = "#B3261E",
        ["radius"] = "rounded-2xl",
        ["font-sans"] = "Onest",
        ["font-body"] = "Onest",
        ["font-heading"] = "Onest",
        ["text-primary"] = Ink,
        ["text-secondary"] = "#2C3F39",
        ["text-tertiary"] = "#5C6660",
        ["text-quaternary"] = "#5C6660",
    });

    private Audio Audio { get; } = new(app);

    private readonly Lock _gate = new();

    // The whole conversation. Each page is drawn only what its reader may see, so no page may read this itself
    [ServerOnly]
    private readonly Reactive<Room> _room = new(global::Room.Empty);

    // What each half is saying right now. Nothing has judged or checked these words, so they are drawn only in the speaker's own half
    [ServerOnly]
    private readonly Reactive<ImmutableDictionary<Side, string>> _live = new(ImmutableDictionary<Side, string>.Empty);

    // The number of the line that is being spoken, and of the sample line
    private readonly Reactive<int?> _voiced = new(null);

    // What each half of this page was last told, as the key of the words
    private readonly ClientReactive<ImmutableDictionary<Side, string>> _notices = new(ImmutableDictionary<Side, string>.Empty);

    // The half whose list of languages is open on this page
    private readonly ClientReactive<Side?> _choosing = new(null);
    private readonly ClientReactive<ImmutableHashSet<Side>> _typing = new(ImmutableHashSet<Side>.Empty);
    private readonly ClientReactive<string> _nearDraft = new("");
    private readonly ClientReactive<string> _farDraft = new("");

    // Which of the menu's panels is open on this page: "", "phone", "more", "kept", "where" or "forget"
    private readonly ClientReactive<string> _panel = new("");
    private readonly ClientReactive<string> _codeDraft = new("");
    private readonly ClientReactive<bool> _isCopied = new(false);
    private readonly ClientReactive<IReadOnlyList<KeptTitle>?> _titles = new(null);
    private readonly ClientReactive<Kept?> _reading = new(null);

    // The browser's language, for somebody who holds no half yet
    private readonly ClientReactive<string> _locale = new(Languages.Fallback);

    // The key of the words that say what went wrong on a page that shows no conversation
    private readonly ClientReactive<string?> _problem = new(null);

    // The latest time each person's page closed
    private readonly ConcurrentDictionary<string, object> _departures = new();

    private Dictionary<string, Dictionary<string, string>> _words = [];
    private Dictionary<string, string[]> _sample = [];

    private string RoomCode => app.SessionIdentity.Room ?? "";

    // Anybody who knows the code can ask to join, and a hash of six characters is soon tried through, so the log gets a random name
    // that lasts as long as this instance
    private string Tag { get; } = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            Log.Instance.Error($"A UI action failed in conversation {Tag}: {args.Exception.GetType().Name}");
            Notify(ReactiveScope.ClientId, "failed");
        };

        _words = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(await app.Files.Private.ReadTextAsync("words.json"))!;
        _sample = JsonSerializer.Deserialize<Dictionary<string, string[]>>(await app.Files.Private.ReadTextAsync("sample.json"))!;

        app.OnStarting(new Store(app).CreateTablesAsync);

        app.OnClientJoined(async context =>
        {
            var locale = Languages.ForLocale(context.Locale).Code;
            _locale.SetFor(context.ClientSessionId, locale);

            if (RoomCode.Length == 0)
            {
                // Each new conversation is an instance of its own, so a person may open only so many a day
                if (await WhyNotTakeAsync(context.UserId, Costly.Rooms) is { } why)
                {
                    _problem.SetFor(context.ClientSessionId, why);
                }
                else
                {
                    GoToNewRoomAsync(context.ClientSessionId).ObserveInBackground(Unobserved);
                }

                return;
            }

            _departures.TryRemove(context.UserId, out _);

            // Opening the check connects to its service, which the first line should not wait for
            ClassifierAsync().ObserveInBackground(e => Log.Instance.Warning($"The check could not be opened ahead of the first line of conversation {Tag}: {e.GetType().Name}"));

            Settle(context.UserId, locale);
        });

        app.OnClientLeft(async context =>
        {
            // A page that closes with a talk button held sends no end of the press, and the other half must not wait for one
            CloseMicrophones(take => take.Page == context.ClientSessionId);
            _pressed.TryRemove(context.ClientSessionId, out _);
            FreeAsync(context.UserId).ObserveInBackground(Unobserved);
        });

        if (RoomCode.Length > 0)
        {
            // A conversation that was cut off for a moment may not have heard of a deletion, so it reads the marks of the deletions then
            SomebodyForgotten.Subscribe(somebody => Forget(somebody.UserId), onMissed: () => ForgetMissedAsync().ObserveInBackground(e => Log.Instance.Warning($"Conversation {Tag} could not read who deleted their data meanwhile: {e.GetType().Name}")));
            ListenToMicrophones();
        }

        UI.Root([Page.Default], content: Render);
    }

    /// <summary>Sends a page that came without a code to a new conversation. A page that has only just connected may not follow, so it is sent once more to the same one.</summary>
    private async Task GoToNewRoomAsync(int page)
    {
        var url = app.JoinUrl(new { room = RandomNumberGenerator.GetString(Letters, RoomLength) });

        for (var tries = 0; tries < 2 && app.Clients.Any(c => c.SessionId == page); tries++)
        {
            await ClientFunctions.NavigateToAsync(url, page);
            await Task.Delay(TimeSpan.FromSeconds(1.5), app.StoppingToken);
        }
    }

    /// <summary>Microphones, translations, timers and people change the conversation at the same time, so every change goes through here.</summary>
    private T Change<T>(Func<Room, (Room, T)> change)
    {
        lock (_gate)
        {
            var (room, result) = change(_room.Value);
            _room.Value = room;
            return result;
        }
    }

    private Room Change(Func<Room, Room> change) => Change(room =>
    {
        var next = change(room);
        return (next, next);
    });

    /// <summary>What went wrong in work that nobody waits for. The log gets the type of the error only, because its message can quote what somebody said.</summary>
    private void Unobserved(Exception e) => Log.Instance.Error($"Work in the background of conversation {Tag} failed: {e.GetType().Name}");

    /// <summary>One of the page's words, in a language. A language whose words are missing gets the English ones.</summary>
    private string Say(string key, string language) =>
        _words.GetValueOrDefault(Languages.Of(language).Code)?.GetValueOrDefault(key) ?? _words[Languages.Fallback].GetValueOrDefault(key) ?? key;

    private int[] PagesOf(string? userId) => userId == null ? [] : [.. app.Clients.Where(c => c.UserId == userId).Select(c => c.SessionId)];

    /// <summary>Tells one half something, on every page of the phone that holds it.</summary>
    private void Tell(Side side, string? key)
    {
        foreach (var page in PagesOf(_room.Value.Holders.GetValueOrDefault(side)))
        {
            var notices = _notices.ValueFor(page);
            _notices.SetFor(page, key == null ? notices.Remove(side) : notices.SetItem(side, key));
        }
    }

    /// <summary>Tells one page something that belongs to neither half, in the place of the half its owner sits at.</summary>
    private void Notify(int page, string key)
    {
        var userId = app.Clients.FirstOrDefault(c => c.SessionId == page)?.UserId;
        var side = userId != null && !_room.Value.Holds(userId, Side.Near) && _room.Value.Holds(userId, Side.Far) ? Side.Far : Side.Near;
        _notices.SetFor(page, _notices.ValueFor(page).SetItem(side, key));
    }

    /// <summary>The first phone of a conversation gets the two languages it had last time.</summary>
    private async Task RecallLanguagesAsync(string userId)
    {
        Choice? choice;

        try
        {
            choice = await _keeper.ChoiceAsync(userId);
        }
        catch (Exception e)
        {
            // The languages of the browser stay, and the person can choose again
            Log.Instance.Warning($"The languages user {userId} chose last time could not be read: {e.GetType().Name}");
            return;
        }

        if (choice != null)
        {
            // Not when the person has chosen or talked meanwhile, or somebody else has the far half by now
            Change(room => room is { IsSample: true, IsOnTwoPhones: false } && room.Holds(userId, Side.Near) && !_chosen.ContainsKey(userId)
                ? Rules.Speak(Rules.Speak(room, userId, Side.Near, choice.Near), userId, Side.Far, choice.Far)
                : room);
        }
    }

    // The people who chose a language in this conversation, so that what they chose last time doesn't replace it
    private readonly ConcurrentDictionary<string, bool> _chosen = new();

    private void ChooseLanguage(Side side, string language)
    {
        var userId = ReactiveScope.UserId;
        _chosen[userId] = true;
        _choosing.Value = null;
        var room = Change(r => Rules.Speak(r, userId, side, language));

        if (!room.Holds(userId, side))
        {
            return;
        }

        // A phone with one half keeps its own language as the near one for the next time
        var choice = room.IsOnTwoPhones ? new Choice(room.Languages[side], room.Languages[Rules.Other(side)]) : new Choice(room.Languages[Side.Near], room.Languages[Side.Far]);

        // Not tried again: the next choice writes both languages anew, and until then the browser's language is the default
        _keeper.ChooseAsync(userId, choice, _keeper.Now).ObserveInBackground(e => Log.Instance.Warning($"The languages of user {userId} were not kept: {e.GetType().Name}"));
    }

    private void AskToJoin()
    {
        var userId = ReactiveScope.UserId;
        Change(room => Rules.Ask(room, userId));

        // The door itself says why a phone can't ask
        _problem.Value = null;
    }

    private void AnswerAsking(string asking, bool isLetIn)
    {
        var userId = ReactiveScope.UserId;
        var room = Change(r => Rules.Answer(r, userId, asking, isLetIn));

        if (isLetIn && room.Holds(asking, Side.Far))
        {
            _since.TryAdd(asking, _keeper.Now);
            _panel.Value = "";
            RecallLanguageAsync(asking).ObserveInBackground(Unobserved);
        }
    }

    /// <summary>A second phone gets the language its owner chose last time for their own half. Without one, the half keeps the language it had on the first phone.</summary>
    private async Task RecallLanguageAsync(string userId)
    {
        try
        {
            if (await _keeper.ChoiceAsync(userId) is { } choice && !_chosen.ContainsKey(userId))
            {
                Change(room => room.IsOnTwoPhones ? Rules.Speak(room, userId, Side.Far, choice.Near) : room);
            }
        }
        catch (Exception e)
        {
            // The half keeps the language it had, and the person can choose
            Log.Instance.Warning($"The language user {userId} chose last time could not be read: {e.GetType().Name}");
        }
    }

    private async Task FreeAsync(string userId)
    {
        var departure = new object();
        _departures[userId] = departure;
        await Task.Delay(PhoneIsKept, app.StoppingToken);

        // A person who came back and left again has the whole time from the later departure
        if (_departures.TryRemove(KeyValuePair.Create(userId, departure)) && app.Clients.All(c => c.UserId != userId))
        {
            Leave(userId);
        }
    }

    private void Leave(string userId)
    {
        CloseMicrophones(take => take.UserId == userId);
        var (before, after) = Change(room =>
        {
            var next = Rules.Leave(room, userId);
            return (next, (room, next));
        });

        if (before.IsHere(userId))
        {
            _chosen.TryRemove(userId, out _);
        }

        Left(before, after, userId);

        if (after.Holders.Count == 0)
        {
            HushVoice();

            // Nothing of the people before is left, so nobody's deletion has anything to take here
            _since.Clear();
            Resettle();
        }
    }

    /// <summary>What a phone that left must not leave behind: the words it was saying, and a press on the other phone that was begun for a half which has moved.</summary>
    private void Left(Room before, Room after, string userId)
    {
        if (!before.IsHere(userId))
        {
            return;
        }

        if (after.Talk != before.Talk)
        {
            HushVoice();
        }

        lock (_gate)
        {
            if (!before.IsOnTwoPhones || before.Holds(userId, Side.Near) || after.Talk != before.Talk)
            {
                // The halves changed places or the conversation is over: a press that is still being heard was begun for a half
                // that is another one now, so it is dropped and its speaker told
                _turns++;
                _live.Value = ImmutableDictionary<Side, string>.Empty;
            }
            else
            {
                _live.Value = _live.Value.Remove(Side.Far);
            }
        }

        if (after.Holders.Count > 0)
        {
            CloseMicrophones(take => take.Turn != _turns);
        }
    }

    // Counts how often the halves changed places. A press keeps the count of its beginning
    private int _turns;

    /// <summary>Gives an empty room to the person who opens it: both halves, the language of their browser, and then the two languages they had last time.</summary>
    private void Settle(string userId, string locale)
    {
        if (!Change(room => (Rules.Arrive(room, userId), room.Holders.Count == 0)))
        {
            return;
        }

        _since[userId] = _keeper.Now;
        Change(room => Rules.Speak(Rules.Speak(room, userId, Side.Near, locale), userId, Side.Far, locale == "en" ? "es" : "en"));
        RecallLanguagesAsync(userId).ObserveInBackground(Unobserved);
    }

    /// <summary>A room that everybody has left starts again for a page that is still open on it, such as one that was waiting at the door.</summary>
    private void Resettle()
    {
        if (app.Clients.FirstOrDefault() is { } page)
        {
            Settle(page.UserId, _locale.ValueFor(page.SessionId));
        }
    }

    private void End()
    {
        var userId = ReactiveScope.UserId;
        _panel.Value = "";
        HushVoice();
        var room = Change(r => Rules.End(r, userId));

        if (room.Ending is { } ending)
        {
            GiveUpLaterAsync(room.Talk, ending.Number).ObserveInBackground(Unobserved);
        }
    }

    private async Task GiveUpLaterAsync(int talk, int ending)
    {
        await Task.Delay(LongestEnding, app.StoppingToken);
        Change(room => Rules.GiveUp(room, talk, ending));
    }

    private async Task VoteAsync(Side side, bool isKept)
    {
        var userId = ReactiveScope.UserId;
        var room = Change(r => Rules.Vote(r, userId, side, isKept));

        if (room.Ending is { IsAgreed: true })
        {
            await SaveAsync(room.Talk);
        }
    }
}
