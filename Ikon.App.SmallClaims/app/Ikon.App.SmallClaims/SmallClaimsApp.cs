return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per courtroom that friends share (?room=). The page without a room is the front steps, where a trial between puppets plays for everybody who looks in; when one instance is full the next visitors get another (MaxShards).
public record SessionIdentity(string? Room);

/// <param name="Stage">Any value makes this page the big screen of its room: it shows the court and takes no seat.</param>
/// <param name="Verdict">A certificate to show, by its id.</param>
/// <param name="Ready">The number of one of the court's own cases, for a room that has none yet.</param>
public record ClientParameters(string? Stage = null, string? Verdict = null, string? Ready = null);

[App]
[PersonalData("smallclaims_docket", "user_id")]
[PersonalData("smallclaims_used", "user_id")]
[PersonalData("smallclaims_name", "user_id")]
public partial class SmallClaimsApp(IApp<SessionIdentity, ClientParameters> app)
{
    // No 0 or O and no 1 or I, so that a code is read right from across the room
    private const string CodeLetters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int CodeLength = 5;
    private const string IdLetters = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int IdLength = 10;

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#F7EDD8",
        ["foreground"] = "#2B211A",
        ["card"] = "#FFF8E8",
        ["card-foreground"] = "#2B211A",
        ["muted"] = "#EBDDBF",
        ["muted-foreground"] = "#6B5541",
        ["border"] = "#C9A36B",
        ["primary"] = "#C8423B",
        ["primary-foreground"] = "#FFF8E8",
        ["destructive"] = "#9B2F2A",
        ["font-sans"] = "Nunito",
        ["font-body"] = "Nunito",
        ["font-heading"] = "Permanent Marker",
        ["text-primary"] = "#2B211A",
        ["text-secondary"] = "#2B211A",
        ["text-tertiary"] = "#6B5541",
        ["text-quaternary"] = "#6B5541",
    });

    private Audio Audio { get; } = new(app);

    /// <summary>What the picture of the court shows besides the trial itself.</summary>
    /// <param name="Speaker">The key of who has the floor: a character of Cast, or "claim" or "defence" for a person.</param>
    /// <param name="Stamp">A word that is stamped across the court.</param>
    /// <param name="Beat">A new number plays the stamp and the gavel once.</param>
    private sealed record Scene(string Speaker = "", string Words = "", bool IsSpeaking = false, string Stamp = "", bool IsGood = false, int Beat = 0);

    /// <summary>A photo that somebody put in. It is kept here and nowhere else, and goes when the trial ends.</summary>
    private sealed record Exhibit(int Number, byte[] Jpeg)
    {
        /// <summary>The photo as the picture of the court takes it.</summary>
        public string Address { get; } = $"data:image/jpeg;base64,{Convert.ToBase64String(Jpeg)}";
    }

    private readonly Lock _gate = new();

    // Pages could otherwise ask for these by name. They hold the user ids of everybody in the room
    [ServerOnly]
    private readonly Reactive<Trial> _trial = new(new Trial());

    [ServerOnly]
    private readonly Reactive<Scene> _scene = new(new Scene());

    [ServerOnly]
    private readonly Reactive<Exhibit?> _exhibit = new(null);

    /// <summary>What the room is told under the case: why the lawyers of this trial only have the court's own lines, that the trial or some of the court's lines are in English, or that the trial stopped.</summary>
    [ServerOnly]
    private readonly Reactive<string?> _lawyersNote = new(null);

    /// <summary>The certificate of the trial that has just ended, once it is saved.</summary>
    [ServerOnly]
    private readonly Reactive<string?> _certificateId = new(null);

    /// <summary>How often two people have won against each other.</summary>
    private sealed record Tally(string First, string Second, int FirstWins, int SecondWins);

    [ServerOnly]
    private readonly Reactive<Tally?> _tally = new(null);

    /// <summary>The name that the court has checked for this person, as this room knows it. It is kept in the database, so that it follows them from room to room and is checked once.</summary>
    [ServerOnly]
    private readonly UserReactive<string> _name = new("");

    private readonly ClientReactive<string> _nameDraft = new("");
    private readonly ClientReactive<string> _codeDraft = new("");
    private readonly ClientReactive<string?> _problem = new(null);

    /// <summary>What the court kindly said to the last thing this page brought, when it did not hear it.</summary>
    private readonly ClientReactive<string?> _refusal = new(null);
    private readonly ClientReactive<bool> _isBusy = new(false);
    private readonly ClientReactive<bool> _isMe = new(false);
    private readonly ClientReactive<bool> _hasSound = new(true);
    private readonly ClientReactive<bool> _canTalk = new(true);
    private readonly ClientReactive<bool> _isAbout = new(false);
    private readonly ClientReactive<bool> _isDeleting = new(false);

    [ServerOnly]
    private readonly ClientReactive<Certificate?> _certificate = new(null);
    private readonly ClientReactive<bool> _isCertificateGone = new(false);

    /// <summary>The certificate could not be read just now, which is not the same as deleted.</summary>
    private readonly ClientReactive<bool> _isCertificateUnread = new(false);

    // The trial that runs now. Another case, or an end, cancels it
    private CancellationTokenSource _run = new();
    private bool _isDemoRunning;
    private bool _isDocketRead;

    private bool InRoom => app.SessionIdentity.Room is { Length: > 0 };

    private string Place => InRoom ? "a courtroom" : "the front steps";

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            _isBusy.Value = false;

            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed in {Place}: {args.Exception.GetType().Name}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(async () =>
        {
            try
            {
                await CreateTablesAsync();
            }
            catch (Exception e)
            {
                // The court opens anyway: the puppets' trial and the ready cases need no database, and the tables are there from an earlier start
                Log.Instance.Error($"The court's tables could not be checked at the start: {e.GetType().Name}");
            }

            // A signal that this room missed loses nothing that is kept: the mark in the database stops every save that began before the deletion. Only the person's seat here stays until the room ends
            SomebodyForgotten.Subscribe(HearForgotten, onMissed: () => { });
        });

        Listen();

        app.OnClientJoined(async (context, parameters) => await ArriveAsync(context, parameters));
        UI.Root([Page.Default], content: Render);
    }

    private async Task ArriveAsync(Context context, ClientParameters parameters)
    {
        var client = context.ClientSessionId;
        var arrived = DateTimeOffset.UtcNow;

        // The name that the court checked for them in another room. Without it they say it again, and it is checked again
        if (parameters.Verdict is not { Length: > 0 } && _name.ValueFor(context.UserId).Length == 0)
        {
            try
            {
                if (await ReadNameAsync(context.UserId).WaitAsync(LongestRead) is { Length: > 0 } known && !_keeping.IsForgottenSince(context.UserId, arrived))
                {
                    _name.SetFor(context.UserId, known);
                }
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"The name of user {context.UserId} could not be read in {Place}, so they are asked for it: {e.GetType().Name}");
            }
        }

        _nameDraft.SetFor(client, _name.ValueFor(context.UserId));

        // A page that opens after the day's presses of the microphone are used up offers none
        try
        {
            if (DailyLimit.IsUsedUp(Costly.Talk, await UsedAsync(context.UserId, Costly.Talk).WaitAsync(LongestCount)))
            {
                _canTalk.SetFor(client, false);
            }
        }
        catch (Exception e)
        {
            // The microphone stays, and its first press is counted and refused when the day is used up
            Log.Instance.Warning($"How much user {context.UserId} has used today could not be read in {Place}: {e.GetType().Name}");
        }

        if (parameters.Verdict is { Length: > 0 and <= 40 } id)
        {
            await ShowCertificateAsync(client, id);
            return;
        }

        if (!InRoom)
        {
            StartDemo();
            return;
        }

        // A big screen takes no seat, so it brings no case either
        if (!IsStage(parameters) && int.TryParse(parameters.Ready, NumberStyles.None, CultureInfo.InvariantCulture, out var ready) && ready < Ready.Cases.Count)
        {
            lock (_gate)
            {
                if (_trial.Value.Phase == Phase.Empty)
                {
                    BringIn(Ready.Cases[ready].Case, context.UserId);
                }
            }
        }
        else
        {
            await ReadDocketAsync();
        }

        if (IsStage(parameters))
        {
            KeepAwakeAsync(client).ObserveInBackground();
        }
    }

    /// <summary>Everything that changes the trial goes through here, because phones press at the same moment.</summary>
    private Trial Change(Func<Trial, Trial> change)
    {
        lock (_gate)
        {
            return _trial.Value = change(_trial.Value);
        }
    }

    /// <summary>A change by the trial that is running. A trial that was ended must not change the one after it.</summary>
    /// <exception cref="OperationCanceledException">This trial has been ended.</exception>
    private Trial Change(CancellationToken stop, Func<Trial, Trial> change)
    {
        lock (_gate)
        {
            stop.ThrowIfCancellationRequested();
            return _trial.Value = change(_trial.Value);
        }
    }

    private void Show(Func<Scene, Scene> change)
    {
        lock (_gate)
        {
            _scene.Value = change(_scene.Value);
        }
    }

    /// <summary>Brings the gavel down, with a word stamped across the court.</summary>
    private void Bang(string stamp, bool isGood) => Show(s => s with { Stamp = stamp, IsGood = isGood, Beat = s.Beat + 1 });

    private static string NewCode() => RandomNumberGenerator.GetString(CodeLetters, CodeLength);

    private static string NewId() => RandomNumberGenerator.GetString(IdLetters, IdLength);

    private static bool IsStage(ClientParameters parameters) => parameters.Stage is { Length: > 0 };

    private bool OnStage => app.Clients[ReactiveScope.ClientId] is { } client && IsStage(client.Parameters);

    private Task EnterRoomAsync()
    {
        var code = Words.Clean(_codeDraft.Value, 20).ToUpperInvariant();

        if (code.Length != CodeLength || code.Any(c => !CodeLetters.Contains(c)))
        {
            throw new UserException($"A code has {CodeLength} letters and numbers. It is on the court's screen.");
        }

        return ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = code }));
    }

    /// <summary>Takes a seat, or changes the name on it. A name is checked before anybody else sees it.</summary>
    private async Task SitAsync()
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        var name = Words.Clean(_nameDraft.Value, 40);
        var began = DateTimeOffset.UtcNow;

        if (Rules.WhyNotSit(_trial.Value, userId, name) is { } reason)
        {
            throw new UserException(reason);
        }

        if (!string.Equals(name, _name.Value, StringComparison.Ordinal))
        {
            _isBusy.Value = true;

            try
            {
                if (await WhyNotAsync(userId, Costly.Name) is { } limit)
                {
                    throw new UserException(limit);
                }

                if (!await Guard.IsForEverybodyAsync(name))
                {
                    throw new UserException("The court can't call you that. Choose another name.");
                }
            }
            finally
            {
                _isBusy.SetFor(client, false);
            }
        }

        // Somebody who closed the page while their name was checked gets no seat, or nobody else could ever take it
        if (!app.Clients.ConnectedIds.Contains(client))
        {
            return;
        }

        lock (_gate)
        {
            // Somebody else may have taken the name, or the last seat, while this one was checked
            if (Rules.WhyNotSit(_trial.Value, userId, name) is { } late)
            {
                throw new UserException(late);
            }

            // Their name was still being checked when they deleted their data, so it gets no seat after all
            if (_keeping.IsForgottenSince(userId, began))
            {
                return;
            }

            _trial.Value = Rules.Sit(_trial.Value, userId, name);
        }

        CountWins();

        // A name that was on its way while its person deleted their data is not kept
        try
        {
            await _keeping.KeepAsync(userId, began, async () =>
            {
                await Retry.Async(async () =>
                {
                    await SaveNameAsync(userId, name, began).WaitAsync(LongestRead);
                    return name;
                });
                _name.SetFor(userId, name);
                return name;
            });
        }
        catch (Exception e)
        {
            // They have their seat. Only the next room asks for the name again
            Log.Instance.Warning($"The name of user {userId} could not be kept: {e.GetType().Name}");
        }

        _problem.SetFor(client, null);
    }

    private void Swap()
    {
        lock (_gate)
        {
            if (Rules.WhyNotSwap(_trial.Value, ReactiveScope.UserId) is { } reason)
            {
                throw new UserException(reason);
            }

            _trial.Value = Rules.Swap(_trial.Value);
        }
    }

    /// <summary>Breaks off the trial that runs. The case stays, to be tried again.</summary>
    private void StopTrial()
    {
        lock (_gate)
        {
            if (Rules.WhyNotStop(_trial.Value, ReactiveScope.UserId) is { } reason)
            {
                throw new UserException(reason);
            }

            EndRun();
            Interrupt();
            _trial.Value = Rules.Stop(_trial.Value);
            _scene.Value = new Scene(Beat: _scene.Value.Beat);
            _exhibit.Value = null;
            _lawyersNote.Value = null;
        }

        Hush();
    }

    private async Task KeepAwakeAsync(int client)
    {
        try
        {
            await ClientFunctions.KeepScreenAwakeAsync(true, client);
        }
        catch (Exception e)
        {
            // The trial can be watched anyway
            Log.Instance.Debug($"The screen of client {client} may go to sleep: {e.GetType().Name}");
        }
    }
}
