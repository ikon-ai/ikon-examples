using System.Diagnostics;
using Ikon.App.Demake;
using Ikon.App.Demake.Protocol;
using Ikon.Common.Core.Protocol;

return await App.Run(args);

// One console per room. The page picks a room of its own on the first visit, and an
// invite link carries it, so whoever opens the link sits down at the same console.
public record SessionIdentity(string? Room);

public record ClientParameters(string Name = "");

[App]
[PersonalData("demake_score", "user_id")]
[PersonalData("demake_use", "user_id")]
public partial class DemakeApp(IApp<SessionIdentity, ClientParameters> app)
{
    private static readonly (string Id, string Title, string Blurb)[] Shelf = BuildShelf();

    private static readonly string[] PadColors = ["#1FA9B8", "#E8502F", "#F2B33D", "#E87BC0"];

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#0B0D14",
        ["foreground"] = "#FFF9EE",
        ["card"] = "#161925",
        ["popover"] = "#161925",
        ["muted-foreground"] = "#A3A9BC",
        ["border"] = "#2A3044",
        ["input"] = "#2A3044",
        ["primary"] = "#F2B33D",
        ["primary-foreground"] = "#0B0D14",
    });

    private readonly Reactive<string> _cartId = new(BootCartId);
    private readonly Reactive<bool[]> _padsClaimed = new(new bool[Demake64.MaxPads]);
    private readonly Reactive<string[]> _padLabels = new(["P1", "P2", "P3", "P4"]);
    private readonly ClientReactive<int> _myPad = new(-1);

    // Save memory: each player's own, by game, as base64 of 256 bytes. IKON deletes it with their account.
    private readonly PersistentUserReactive<IReadOnlyDictionary<string, string>> _saves = new(new Dictionary<string, string>(), key: "player-saves");
    private readonly SavesInPlay _savesInPlay = new();

    private readonly ClientReactive<bool> _linkCopied = new(false);
    private readonly ClientReactive<bool> _makerOpen = new(false);
    /// <summary>A game tick that runs longer than this is stuck: the console abandons it and restarts the game.</summary>
    private const int FrameBudgetMs = 250;

    /// <summary>Restarts in a row before a game is taken out of the slot.</summary>
    private const int MaxCartFailures = 3;

    private const string BootCartId = "kickstart";

    // Every question a game asks is wrapped in this, and a game's persona cannot override it.
    private const string AskFirmware = """
        You are the ASK coprocessor of a DEMAKE console. A cartridge has written a query to your registers.
        - Answer with plain printable ASCII only: no markdown, no emoji, no quotes around the answer.
        - At most 240 characters. UPPERCASE READS BEST ON THIS TUBE.
        - If a PERSONA is given, answer as that persona and never break it.
        - If the PERSONA is blank it is BLANK. Answer plainly, in no voice at all. You have no character of your own and never invent one.
        - Never mention being an AI, a model, or a program.
        - Sharp is fine. Never cruel or crude. Refuse plainly, without lecturing.
        """;

    private readonly Lock _padLock = new();
    private readonly int[] _padOwners = [-1, -1, -1, -1];
    private readonly uint[] _padButtons = new uint[Demake64.MaxPads];
    private readonly uint[] _padLatch = new uint[Demake64.MaxPads];
    private readonly uint[] _padSeqs = new uint[Demake64.MaxPads];
    private readonly Dictionary<int, string> _clientUsers = [];
    private (int X, int Y)? _tap;
    private readonly CancellationTokenSource _consoleStop = new();
    private Chip _chip = new();
    private Cart _cart = null!;
    private string? _pendingCartId;
    private int _loaderFrame = -1;
    private int _cartFailures;
    private List<CartSlot> _catalogue = [];
    private readonly int[] _resetHeld = new int[Demake64.MaxPads];

    /// <summary>Two seconds at 60 Hz, long enough that no game triggers it by accident.</summary>
    private const int ResetHoldTicks = 120;

    public async Task Main()
    {
        _catalogue = BuildCatalogue();
        ResetChip();
        _cart = CreateCart(_cartId.Value);
        _loaderFrame = 0;

        app.OnStarting(OpenAsync);

        app.OnClientJoined(async ctx =>
        {
            if (ctx.ClientSessionId != app.SessionId)
            {
                lock (_padLock)
                {
                    _clientUsers[ctx.ClientSessionId] = ctx.UserId ?? "";
                }

                await TouchRoomAsync();
            }
        });

        // A pad is claimed by pressing a button, not by connecting, so people who only watch and
        // the platform's own hidden clients never take a seat. Leaving frees it.
        app.OnMessage<DemakePad>((pad, senderId) =>
        {
            StorePadInput(senderId, pad.Buttons, pad.Seq);
            return ValueTask.CompletedTask;
        });

        app.OnMessage<DemakeTap>((tap, _) =>
        {
            if (tap.X < Demake64.Width && tap.Y < Demake64.Height)
            {
                lock (_padLock)
                {
                    _tap = ((int)tap.X, (int)tap.Y);
                }
            }

            return ValueTask.CompletedTask;
        });

        app.OnMessage<DemakeReady>(async (_, senderId) =>
        {
            await app.SendMessageAsync(CartGuard.Run(() => _cart.BuildCartMessage(_chip.MapRam.Length > 0 ? _chip.MapRam : null)), senderId);
        });

        app.OnClientLeft(ctx =>
        {
            lock (_padLock)
            {
                _clientUsers.Remove(ctx.ClientSessionId);
            }

            ReleasePad(ctx.ClientSessionId);
            return Task.CompletedTask;
        });

        app.OnStopping(() =>
        {
            _consoleStop.Cancel();
            return Task.CompletedTask;
        });

        _ = Task.Run(() => RunConsoleAsync(_consoleStop.Token));

        UI.Root([Page.Default], content: RenderPage);
    }

    private void RenderPage(UIView view)
    {
        view.Column(["fixed inset-0 h-[100dvh] w-full overflow-hidden bg-background"], content: view =>
        {
            RenderTopBar(view);
            RenderNotices(view);
            view.Box(["relative min-h-0 w-full flex-1"], content: view => view.DemakeConsole(style: ["h-full w-full"]));
        });

        RenderMaker(view);
        RenderAbout(view);
    }

    private void RenderTopBar(UIView view)
    {
        view.Row(["w-full shrink-0 flex-wrap items-center justify-between gap-x-3 gap-y-1 px-3 py-2"], content: view =>
        {
            view.Row(["items-center gap-1"], content: view =>
            {
                view.Button([Button.GhostSm], text: "Games", disabled: _cartId.Value == BootCartId, onClick: async () => RequestCart(BootCartId));
                view.Button([Button.GhostSm], text: "Make a game", onClick: async () => _makerOpen.Value = true);
            });

            view.Text([Text.Caption, "hidden lg:block"], "Arrows to move. Space is A, Z is B, Enter is Start.");

            view.Row(["items-center gap-3"], content: view =>
            {
                RenderPads(view);
                view.ActionButton([Button.OutlineSm],
                    action: ActionKind.CopyToClipboard,
                    options: new CopyToClipboardActionOptions { Text = InviteLink() },
                    onActionComplete: async e =>
                    {
                        _linkCopied.Value = e.Success;
                        await Task.Delay(TimeSpan.FromSeconds(2));
                        _linkCopied.Value = false;
                    },
                    content: view => view.Text(text: _linkCopied.Value ? "Link copied" : "Invite"));
                view.Button([Button.GhostSm], icon: "info", ariaLabel: "About Demake", onClick: async () => _isAbout.Value = true);
            });
        });
    }

    private string InviteLink() => string.IsNullOrEmpty(app.SessionIdentity.Room)
        ? app.PublicUrl
        : app.JoinUrl(new { room = app.SessionIdentity.Room });

    /// <summary>Who holds a pad. Names are left out on a phone, where the dots are enough.</summary>
    private void RenderPads(UIView view)
    {
        var claimed = _padsClaimed.Value;
        var labels = _padLabels.Value;

        view.Row(["items-center gap-2.5"], content: view =>
        {
            for (var pad = 0; pad < Demake64.MaxPads; pad++)
            {
                if (!claimed[pad])
                {
                    continue;
                }

                view.Row(["items-center gap-1.5"], key: $"pad-{pad}", content: view =>
                {
                    view.Box([$"size-2.5 rounded-full bg-[{PadColors[pad]}]"]);
                    view.Text([Text.Caption, "hidden sm:block"], pad == _myPad.Value ? "You" : labels[pad]);
                });
            }
        });
    }

    // A made game is a program, and nothing inside this server can keep a stranger's program from stopping it:
    // see CartGuard. Until made games run somewhere without the server's rights, nobody can make one.
    private void RenderMaker(UIView view)
    {
        view.Dialog([Dialog.Content, "sm:max-w-lg"], open: _makerOpen.Value, onOpenChange: async open => _makerOpen.Value = open,
            overlayStyle: [Dialog.Overlay], showClose: true,
            contentSlot: view =>
            {
                view.Box([Dialog.Header], content: view =>
                {
                    view.Text([Dialog.Title], "Make a game");
                    view.Text([Dialog.Description], "Making games is switched off for now. A made game is a program an AI writes from your words, and the console can't yet run one safely for everybody. The games on the shelf all play.");
                });

                view.Button([Button.PrimaryMd, "mt-4 self-start"], text: "See the games", onClick: async () =>
                {
                    RequestCart(BootCartId);
                    _makerOpen.Value = false;
                });
            });
    }

    private async Task RunConsoleAsync(CancellationToken cancellationToken)
    {
        var timer = Stopwatch.StartNew();
        var nextTick = 0.0;
        const double tickMs = 1000.0 / Demake64.TicksPerSecond;
        var frame = 0u;
        var loopId = Guid.NewGuid().ToString("N")[..6];

        Log.Instance.Debug($"Console loop {loopId} started");

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var targets = BrowserIds();

                if (targets.Count == 0)
                {
                    // Empty living room: the console idles instead of simulating for nobody.
                    nextTick = timer.Elapsed.TotalMilliseconds;
                    await Task.Delay(200, cancellationToken);
                    continue;
                }

                var now = timer.Elapsed.TotalMilliseconds;

                if (now < nextTick)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(nextTick - now), cancellationToken);
                }

                // Fixed 60 Hz with a three-tick catch-up cap so a hiccup doesn't
                // turn into a fast-forward burst.
                nextTick = Math.Max(nextTick + tickMs, timer.Elapsed.TotalMilliseconds - 3 * tickMs);

                // The ROM directory, refreshed before the cart runs so the
                // kickstart always draws what actually exists.
                _chip.LoadCatalogue(_catalogue, _catalogue.FindIndex(slot => slot.Id == _cartId.Value));

                // A cart writing the bank-select register is an insertion like
                // any other; so is holding START, which is the way back when a
                // cart traps you.
                if (_chip.TryTakeSlotRequest(out var requested) && requested < _catalogue.Count)
                {
                    _pendingCartId = _catalogue[requested].Id;
                }
                else if (HoldingReset() && _cart.Id != BootCartId)
                {
                    _pendingCartId = BootCartId;
                }

                var pending = Interlocked.Exchange(ref _pendingCartId, null);

                if (pending != null)
                {
                    try
                    {
                        var next = CreateCart(pending);
                        await app.SendMessageAsync(CartGuard.Run(() => next.BuildCartMessage()), targets);
                        var handoff = _chip.Handoff;
                        _cart = next;
                        _savesInPlay.Started();
                        _cartId.Value = pending;
                        _catalogue = BuildCatalogue();
                        ResetChip();
                        // The one thing that survives a bank switch.
                        _chip.CarryHandoff(handoff);
                        _chip.LoadCatalogue(_catalogue, _catalogue.FindIndex(slot => slot.Id == pending));
                        _loaderFrame = 0;
                        frame = 0;
                    }
                    catch (Exception ex)
                    {
                        // Swallowed on purpose: a cart that will not even build
                        // never reaches the slot, and the console keeps playing
                        // whatever is already in it.
                        Log.Instance.Error($"Cart {pending} could not be inserted: {Faults.Kind(ex)}");
                    }
                }

                SnapshotPads();
                _chip.Frame = (int)frame;
                _chip.Iris.Reset();

                if (_loaderFrame >= 0)
                {
                    RunLoaderTick();
                }
                else
                {
                    await RunCartTickAsync(cancellationToken);
                }

                _chip.EmitAudioBoard();
                _chip.EmitMapSync();

                var stream = _chip.Iris.ToArray();
                await app.SendMessageAsync(new DemakeFrame(frame, stream), targets);

                while (_chip.TryDequeueSpeech(out var utterance))
                {
                    var voice = utterance.Voice;
                    var phonemes = Reciter.ToPhonemes(utterance.Text, voice.Speed);

                    if (phonemes.Length > 0)
                    {
                        await app.SendMessageAsync(new DemakeSay(
                            (uint)voice.PitchHz,
                            phonemes,
                            (uint)Math.Round(voice.Throat * 1000),
                            (uint)Math.Round(voice.Mouth * 1000),
                            (uint)Math.Round(voice.Breath * 1000),
                            (uint)Math.Round(voice.Droop * 1000),
                            (uint)Math.Round(voice.Wobble * 1000),
                            voice.Interrupt ? 1u : 0u), targets);
                    }
                }

                frame++;
            }
        }
        catch (OperationCanceledException)
        {
            // App is stopping; the loop simply ends.
        }

        Log.Instance.Debug($"Console loop {loopId} ended");
    }

    /// <summary>
    /// One tick of the ROM loader. The cart's Init runs inside the ritual so a
    /// slow one is hidden by it, and anything Init drew is discarded — the
    /// loader owns the screen right up to the handover.
    /// </summary>
    private void RunLoaderTick()
    {
        if (_loaderFrame == 0)
        {
            // Insertion: the ROM's maps load into the fresh chip's tile RAM.
            CartGuard.Run(() => _chip.LoadMaps(_cart));
        }

        if (_loaderFrame == TurboLoader.InitAtFrame)
        {
            try
            {
                CartGuard.Run(() => _cart.Init(_chip));
            }
            catch (Exception ex)
            {
                FailCart($"failed to initialize: {Faults.Kind(ex)}");
            }

            _chip.Iris.Reset();
        }

        TurboLoader.Draw(_chip, _loaderFrame, _cart.Title);
        _loaderFrame++;

        if (_loaderFrame >= TurboLoader.Frames)
        {
            _loaderFrame = -1;
            _chip.Say(_cart.Title);
        }
    }

    /// <summary>
    /// One cart tick behind the frame watchdog. A tick that takes too long is
    /// abandoned, and the console takes a fresh Chip, so the old tick can only
    /// change the old one. <see cref="CartGuard"/> ends a tick that would never return.
    /// </summary>
    private async Task RunCartTickAsync(CancellationToken cancellationToken)
    {
        var cart = _cart;
        var chip = _chip;

        try
        {
            await Task.Run(() => CartGuard.Run(() =>
                {
                    cart.Update(chip);
                    cart.Draw(chip);
                }), CancellationToken.None)
                .WaitAsync(TimeSpan.FromMilliseconds(FrameBudgetMs), cancellationToken);
        }
        catch (TimeoutException)
        {
            ResetChip();
            FailCart($"overran the {FrameBudgetMs} ms frame budget and was dropped as a runaway");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            FailCart($"crashed and is restarting: {Faults.Kind(ex)}");
        }
    }

    /// <summary>
    /// Report a cart fault and queue its restart. A cart that keeps failing on
    /// its own is ejected back to the boot cart rather than wedging the console
    /// in a restart loop; inserting one by hand always grants a fresh chance.
    /// </summary>
    private void FailCart(string reason)
    {
        Log.Instance.Error($"Cart {_cart.Id} {reason}");
        _cartFailures++;

        if (_cartFailures >= MaxCartFailures && _cart.Id != BootCartId)
        {
            Log.Instance.Error($"Cart {_cart.Id} failed {_cartFailures} times in a row and was ejected");
            _cartFailures = 0;
            _pendingCartId = BootCartId;
            return;
        }

        _pendingCartId = _cart.Id;
    }

    /// <summary>Queue a cart for the slot at a player's request — the failure count starts over.</summary>
    private void RequestCart(string id)
    {
        _cartFailures = 0;
        _pendingCartId = id;
    }

    private void ResetChip()
    {
        _chip = new Chip
        {
            LoadHandler = LoadSave,
            SaveHandler = StoreSave,
            ScoreHandler = PostScore,
            AskHandler = RunQuery
        };
        _chip.Reseed(Random.Shared.Next());
    }

    private void SnapshotPads()
    {
        var buttons = new uint[Demake64.MaxPads];
        var connected = new bool[Demake64.MaxPads];

        lock (_padLock)
        {
            _chip.SetTap(_tap);
            _tap = null;

            for (var pad = 0; pad < Demake64.MaxPads; pad++)
            {
                // The latch holds any press seen since the last tick, so a tap
                // shorter than one 60 Hz frame still lands for exactly one tick
                // — the same edge-latching real pad hardware did.
                buttons[pad] = _padButtons[pad] | _padLatch[pad];
                _padLatch[pad] = 0;
                connected[pad] = _padOwners[pad] != -1;
            }
        }

        _chip.SetPads(buttons, connected);
    }

    private void StorePadInput(int clientSessionId, uint buttons, uint seq)
    {
        lock (_padLock)
        {
            for (var pad = 0; pad < Demake64.MaxPads; pad++)
            {
                if (_padOwners[pad] == clientSessionId)
                {
                    // The pad channel is unordered: a reordered stale packet
                    // must not overwrite newer HELD state — but the press it
                    // carries still happened, so its bits latch. State is the
                    // newest packet; edges are the union of all packets.
                    if ((int)(seq - _padSeqs[pad]) <= 0)
                    {
                        _padLatch[pad] |= buttons;
                        return;
                    }

                    _padButtons[pad] = buttons;
                    _padLatch[pad] |= buttons;
                    _padSeqs[pad] = seq;
                    return;
                }
            }
        }

        // No seat yet: the first actual button press claims the next free pad.
        // Heartbeats with nothing held never claim, so idle spectators stay
        // spectators.
        if (buttons != 0)
        {
            ClaimPad(clientSessionId, buttons, seq);
        }
    }

    private void ClaimPad(int clientSessionId, uint buttons, uint seq)
    {
        var slot = -1;

        lock (_padLock)
        {
            for (var pad = 0; pad < Demake64.MaxPads; pad++)
            {
                if (_padOwners[pad] == -1)
                {
                    _padOwners[pad] = clientSessionId;
                    _padButtons[pad] = buttons;
                    _padLatch[pad] = buttons;
                    _padSeqs[pad] = seq;
                    _padNames[pad] = null;
                    slot = pad;
                    break;
                }
            }
        }

        if (slot < 0)
        {
            return;
        }

        _myPad.SetFor(clientSessionId, slot);
        PublishPadBay();
        CheckNameAsync(clientSessionId, slot, PlayerKey(slot)).ObserveInBackground();
    }

    private void ReleasePad(int clientSessionId)
    {
        lock (_padLock)
        {
            for (var pad = 0; pad < Demake64.MaxPads; pad++)
            {
                if (_padOwners[pad] == clientSessionId)
                {
                    _padOwners[pad] = -1;
                    _padNames[pad] = null;
                    _padButtons[pad] = 0;
                    _padLatch[pad] = 0;
                    _padSeqs[pad] = 0;
                }
            }
        }

        PublishPadBay();
    }

    private void PublishPadBay()
    {
        var claimed = new bool[Demake64.MaxPads];
        var labels = new string[Demake64.MaxPads];

        lock (_padLock)
        {
            for (var pad = 0; pad < Demake64.MaxPads; pad++)
            {
                claimed[pad] = _padOwners[pad] != -1;
                labels[pad] = _padNames[pad] ?? PlayerNames.Seat(pad);
            }
        }

        _padsClaimed.Value = claimed;
        _padLabels.Value = labels;
    }

    private List<int> BrowserIds()
    {
        var selfId = app.SessionId;
        return app.Clients.Ids.Where(id => id != selfId).ToList();
    }

    private string PlayerKey(int pad)
    {
        lock (_padLock)
        {
            var owner = _padOwners[pad];
            return _clientUsers.GetValueOrDefault(owner, "");
        }
    }

    /// <summary>The user id of the first seat that somebody holds, who is the one a game's questions are counted for.</summary>
    private string FirstPlayer()
    {
        lock (_padLock)
        {
            return _padOwners.Where(owner => owner != -1).Select(owner => _clientUsers.GetValueOrDefault(owner, "")).FirstOrDefault(id => id.Length > 0) ?? "";
        }
    }

    private string PlayerName(int pad)
    {
        lock (_padLock)
        {
            return _padNames[pad] ?? PlayerNames.Seat(pad);
        }
    }

    private byte[] LoadSave(int pad)
    {
        var bytes = new byte[Demake64.SaveBytes];
        var key = PlayerKey(pad);

        if (key.Length > 0)
        {
            _savesInPlay.Read(key);
        }

        if (key.Length > 0 && _saves.ValueFor(key).TryGetValue(_cartId.Value, out var stored))
        {
            var decoded = Convert.FromBase64String(stored);
            decoded.AsSpan(0, Math.Min(decoded.Length, Demake64.SaveBytes)).CopyTo(bytes);
        }

        return bytes;
    }

    private void StoreSave(int pad, byte[] bytes)
    {
        var key = PlayerKey(pad);

        // Not for somebody who deleted their data while this game ran: the game would write back what it read before
        if (key.Length > 0 && _savesInPlay.Write(key))
        {
            _saves.SetFor(key, new Dictionary<string, string>(_saves.ValueFor(key)) { [_cartId.Value] = Convert.ToBase64String(bytes) });
        }
    }

    /// <summary>What the shelf shows: the games that come with the console, each with the room's best score.</summary>
    private List<CartSlot> BuildCatalogue() =>
    [
        .. Shelf.Select(game =>
        {
            var best = ScoreBoard.Best(Board(game.Id));
            return new CartSlot(game.Id, game.Title, game.Blurb, best?.Points ?? 0, best?.Name ?? "");
        })
    ];

    /// <summary>
    /// START held for two seconds on any pad. A cart that ping-pongs the
    /// bank-select register would otherwise trap the console with no chrome to
    /// escape to — this is the same answer the hardware had.
    /// </summary>
    private bool HoldingReset()
    {
        lock (_padLock)
        {
            for (var pad = 0; pad < Demake64.MaxPads; pad++)
            {
                if ((_padButtons[pad] & (uint)Pad.Start) != 0)
                {
                    if (++_resetHeld[pad] >= ResetHoldTicks)
                    {
                        Array.Clear(_resetHeld);
                        return true;
                    }
                }
                else
                {
                    _resetHeld[pad] = 0;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// The live end of ASK: one query, one Emerge run on the cheap fast model.
    /// Every failure — stop, stall, timeout, a day's answers used up, an answer
    /// that could not be checked — comes back as a failed result, which the chip
    /// shows as Failed; a query that does not come back is a state the hardware
    /// already has, and every cart must handle it.
    /// </summary>
    private async Task<AskResult> RunQuery(AskCall call)
    {
        var failed = new AskResult("", -1, true);

        try
        {
            var player = FirstPlayer();

            // Nobody is playing, so nobody is asking
            if (player.Length == 0)
            {
                return failed;
            }

            if (!await CountAskAsync(player))
            {
                _answersUsedUpOn.Value = DateOnly.FromDateTime(DateTime.UtcNow);
                return failed;
            }

            // A prompt reply is the premise: past ten seconds the reply bus
            // can no longer hide the wait, so the query fails instead.
            using var lineGuard = new CancellationTokenSource(TimeSpan.FromSeconds(10));

            if (call.Options is { } options)
            {
                var numbered = string.Join("\n", options.Select((option, index) => $"{index}: {option}"));

                var pick = await Emerge.Run<AskPick>(LLMModel.Claude55Haiku, pass =>
                {
                    pass.Command = $"{AskFirmware}\n\nPERSONA:\n{call.Persona}\n\nQUESTION:\n{call.Question}\n\nOPTIONS:\n{numbered}\n\nAnswer with the Index the persona would pick.";
                    pass.MaxOutputTokens = 200;
                }, lineGuard.Token);

                // The answer is one of the game's own lines, so there is nothing of the model's to check
                var index = Math.Clamp(pick.Index, 0, options.Length - 1);
                return new AskResult(options[index], index, false);
            }

            var reply = await Emerge.Run<AskReply>(LLMModel.Claude55Haiku, pass =>
            {
                pass.Command = $"{AskFirmware}\n\nPERSONA:\n{call.Persona}\n\nQUESTION:\n{call.Question}";
                pass.MaxOutputTokens = 500;
            }, lineGuard.Token);

            var text = SanitizeReply(reply.Text);

            // Everybody in the room reads it, so a model's words are checked like a person's
            return text.Length == 0 || !await Checker.IsForAllAgesAsync(text) ? failed : new AskResult(text, -1, false);
        }
        catch (Exception ex)
        {
            // Swallowed into a failed result on purpose: the cart renders the
            // Failed state and plays on — the console must never notice.
            Log.Instance.Warning($"An ASK query failed: {Faults.Kind(ex)}");
            return failed;
        }
    }

    /// <summary>
    /// The character ROM has the 95 printable ASCII glyphs and reply RAM one
    /// 256-byte page — anything else the model sent does not exist.
    /// </summary>
    private static string SanitizeReply(string text)
    {
        var builder = new StringBuilder(text.Length);
        var lastWasSpace = true;

        foreach (var raw in text)
        {
            var c = char.IsWhiteSpace(raw) ? ' ' : raw;

            if (c is < ' ' or > '~' || (c == ' ' && lastWasSpace))
            {
                continue;
            }

            builder.Append(c);
            lastWasSpace = c == ' ';
        }

        var clean = builder.ToString().TrimEnd();
        return clean.Length > 256 ? clean[..256] : clean;
    }

    private static Cart CreateCart(string id) => CreateBuiltIn(id);

    private static (string Id, string Title, string Blurb)[] BuildShelf() =>
        BuiltIn.Ids
            .Select(id =>
            {
                var cart = CreateBuiltIn(id);
                return (cart.Id, cart.Title, cart.Blurb);
            })
            .ToArray();

    private static Cart CreateBuiltIn(string id) => BuiltIn.Create(id) ?? new KickstartCart();
}
