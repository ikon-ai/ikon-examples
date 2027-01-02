public partial class SignedApp
{
    private readonly ClientReactive<bool> _isMenuOpen = new(false);
    private readonly ClientReactive<bool> _isChangingFront = new(false);
    private readonly ClientReactive<bool> _isShowingCode = new(false);
    private readonly ClientReactive<bool> _isListing = new(false);
    private readonly ClientReactive<bool> _isGiving = new(false);
    private readonly ClientReactive<bool> _isChoosingStyle = new(false);
    private readonly ClientReactive<bool> _isDeleting = new(false);
    private readonly ClientReactive<string> _removing = new("");
    private readonly ClientReactive<string> _giveDay = new("");
    private readonly ClientReactive<string> _giveTime = new("");

    private string LinkFor(string key) => app.JoinUrl(new { card = CardId, key });

    private void AskPanel(UIView view)
    {
        view.Heading([Title], text: "Who is it for, and why?", level: 1);
        WishComposer(view, "Liisa retires after 30 years in the hospital kitchen");
        Step(view, _frontStep.Value);
    }

    private void WishComposer(UIView view, string placeholder) =>
        view.Composer(["default", "rounded-3xl"], key: "wish", value: _wishDraft.Value, onValueChange: async text => _wishDraft.Value = text, placeholder: placeholder, ariaLabel: "Say it or type it", sendLabel: "Send",
            busy: _frontStep.Value.Length > 0, maxRows: 4, spaceToTalk: false, onSubmit: DesignAsync, onTalk: DesignAsync);

    /// <summary>Why something was refused, inside a dialog, because the message at the top is behind it.</summary>
    private void Refusal(UIView view)
    {
        if (_problem.Value is { } problem)
        {
            view.Text(["block text-base text-destructive"], problem, key: "refused");
        }
    }

    /// <summary>What the card is waiting for.</summary>
    private static void Step(UIView view, string step)
    {
        if (step.Length > 0)
        {
            view.Row(["items-center gap-3"], key: "step", content: view =>
            {
                view.Spinner(size: SpinnerSize.Sm);
                view.Text(["text-base"], step);
            });
        }
    }

    private void MakerPanel(UIView view, Front front)
    {
        var (card, signers) = (_shown.Value!, _signers.Value);
        var signed = signers.Count(s => !s.IsBare);
        view.Row(["items-center justify-between"], content: view =>
        {
            view.Heading([Title, "min-w-0 truncate"], text: $"For {front.Name}", level: 1);
            MakerMenu(view);
        });
        Step(view, _frontStep.Value);

        view.Row(["items-end gap-2"], key: "invite", content: view =>
        {
            view.CopyField(LinkFor(_keys.Sign), label: "Everybody signs with this link", style: ["default", "min-w-0 flex-1"], key: "link");
            view.Button([Button.GhostMd, "size-11 rounded-full bg-muted p-0"], icon: "qr-code", ariaLabel: "Show the link as a QR code", key: "code", onClick: async () => _isShowingCode.Value = true);
        });

        view.Row(["items-center gap-2"], key: "people", content: view =>
        {
            view.Button([Button.GhostMd, "h-11 flex-1 rounded-full bg-muted text-base"], signed == 0 ? "No one yet" : $"{signed} signed", key: "list", disabled: signers.Count == 0, onClick: async () => _isListing.Value = true);
            view.Button([signed == 0 ? Button.PrimaryMd : Button.GhostMd, "h-11 flex-1 rounded-full text-base", signed == 0 ? "" : "bg-muted"], _me.Value.Length > 0 ? "Go on writing" : "Sign it", key: "sign", onClick: SignAsMakerAsync);
        });

        if (signed > 0)
        {
            SongBlock(view, card);

            if (card.GiveAt is { } at)
            {
                view.Text(["block text-base"], $"{front.Name} can open it on {When(at)}. People can sign until then.", key: "when");
                view.CopyField(LinkFor(_keys.Gift), label: $"Only for {front.Name}", style: ["default", "w-full"], key: "gift");
                view.Button([Button.GhostMd, Quiet], "Change the time", key: "give", onClick: async () => OpenGiving());
            }
            else
            {
                view.Button([card.Song == null ? Button.GhostMd : Button.PrimaryMd, card.Song == null ? Quiet : Big], "Give it", key: "give", onClick: async () => OpenGiving());
            }
        }
    }

    private void SongBlock(UIView view, Card card)
    {
        if (_songStep.Value.Length > 0)
        {
            Step(view, _songStep.Value);
            return;
        }

        if (card.Song == null)
        {
            view.Button([Button.PrimaryMd, Big], "Make the song", icon: "music", key: "song", onClick: () => MakeSongAsync(card.Front!.Style));
            return;
        }

        var missing = _card is { } whole ? CardRules.NotSung(whole) : 0;
        view.Column(["gap-2"], key: "song", content: view =>
        {
            if (missing > 0)
            {
                view.Text([Small], missing == 1 ? "One signature came after the song." : $"{missing} signatures came after the song.", key: "missing");
            }

            view.Button([Button.GhostMd, Quiet], missing > 0 ? "Sing it again with them" : "Another song", icon: "music", key: "another", onClick: async () => _isChoosingStyle.Value = true);
        });
    }

    /// <summary>The maker is one of the signers too, under a name of their own.</summary>
    private async Task SignAsMakerAsync()
    {
        _problem.Value = null;
        if (_me.Value.Length > 0)
        {
            await GoToDeskAsync();
            return;
        }

        _isNaming.Value = true;
    }

    private void OpenGiving()
    {
        _problem.Value = null;
        var local = TimeZoneInfo.TryFindSystemTimeZoneById(app.CurrentClientContext?.Timezone ?? "", out var zone) ? TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone) : DateTimeOffset.UtcNow;
        _giveDay.Value = local.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        _giveTime.Value = "12:00";
        _isGiving.Value = true;
    }

    private async Task GiveAtChosenTimeAsync()
    {
        _problem.Value = null;
        if (!DateTime.TryParseExact($"{_giveDay.Value} {_giveTime.Value}", ["yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
        {
            throw new UserException("Choose a day and a time.");
        }

        var offset = TimeZoneInfo.TryFindSystemTimeZoneById(app.CurrentClientContext?.Timezone ?? "", out var zone) ? zone.GetUtcOffset(local) : TimeSpan.Zero;
        await GiveAsync(new DateTimeOffset(local, offset).ToUniversalTime());
    }

    private void MakerMenu(UIView view) =>
        view.DropdownMenu(open: _isMenuOpen.Value, onOpenChange: async open => _isMenuOpen.Value = open, align: Align.End, contentStyle: [Menu.Content],
            trigger: view => view.Button([Button.GhostMd, "size-11 rounded-full p-0"], icon: "ellipsis", ariaLabel: "More"),
            content: view =>
            {
                Item(view, "Change the front", "palette", async () => (_problem.Value, _isChangingFront.Value) = (null, true));
                Item(view, "About Signed", "info", async () => _isAbout.Value = true);
                Item(view, "Delete the card", "trash-2", async () => _isDeleting.Value = true);
            });

    private void Item(UIView view, string text, string icon, Func<Task> onClick) =>
        view.Button([Menu.Item], text, icon: icon, key: icon, onClick: async () =>
        {
            _isMenuOpen.Value = false;
            await onClick();
        });

    private void MakerDialogs(UIView view, Front front)
    {
        NameDialog(view);

        view.Dialog(contentStyle: ["default", "max-w-md rounded-3xl"], title: "What should change?", open: _isChangingFront.Value, onOpenChange: async open => _isChangingFront.Value = open, content: view =>
            view.Column(["gap-3"], content: view =>
            {
                WishComposer(view, "Another color, and a cat");
                Step(view, _frontStep.Value);
                Refusal(view);
            }));

        view.Dialog(contentStyle: ["default", "max-w-sm rounded-3xl"], title: "Sign with a phone", open: _isShowingCode.Value, onOpenChange: async open => _isShowingCode.Value = open, content: view =>
            view.Box(["flex justify-center rounded-2xl bg-white p-3"], content: view => view.QR(["size-60"], value: LinkFor(_keys.Sign), size: 240, alt: "Code with the link for signing")));

        view.Dialog(contentStyle: ["default", "max-w-md rounded-3xl"], title: "Signatures", open: _isListing.Value, onOpenChange: async open => _isListing.Value = open, content: view =>
            view.ScrollArea(rootStyle: ["max-h-[60dvh]"], content: view => view.Column(["gap-1"], content: view =>
            {
                foreach (var signer in _signers.Value)
                {
                    view.Row(["min-h-12 items-center justify-between gap-2 pl-2"], key: signer.Id, content: view =>
                    {
                        view.Text(["min-w-0 truncate text-base"], signer.Name);
                        view.Button([_removing.Value == signer.Id ? Button.DestructiveMd : Button.GhostMd, "h-11 rounded-full"], _removing.Value == signer.Id ? "Take it off for good" : "Take off", key: "remove", ariaLabel: $"Take off {signer.Name}", onClick: async () =>
                        {
                            if (_removing.Value != signer.Id)
                            {
                                _removing.Value = signer.Id;
                                return;
                            }

                            _removing.Value = "";
                            await RemoveAsync(signer.Id);
                        });
                    });
                }
            })));

        view.Dialog(contentStyle: ["default", "max-w-md rounded-3xl"], title: "How should it sound?", open: _isChoosingStyle.Value, onOpenChange: async open => _isChoosingStyle.Value = open, content: view =>
            view.Column(["gap-2"], content: view =>
            {
                foreach (var style in Styles.All)
                {
                    view.Button([Button.GhostMd, "h-12 w-full justify-start rounded-2xl px-4 text-base", style.Id == front.Style ? "bg-muted" : ""], style.Name, icon: "music", key: style.Id, onClick: async () =>
                    {
                        _isChoosingStyle.Value = false;
                        await MakeSongAsync(style.Id);
                    });
                }
            }));

        view.Dialog(contentStyle: ["default", "max-w-md rounded-3xl"], title: $"When can {front.Name} open it?", description: $"Everybody with a link can be here when {front.Name} opens it.", open: _isGiving.Value, onOpenChange: async open => _isGiving.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                view.Button([Button.PrimaryMd, Big], "Now", key: "now", onClick: () => GiveAsync(DateTimeOffset.UtcNow));
                view.Row(["gap-2"], content: view =>
                {
                    view.DatePicker(value: _giveDay.Value, onValueChange: async day => _giveDay.Value = day, minDate: DateTime.UtcNow.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), rootStyle: ["min-w-0 flex-1"], ariaLabel: "Day");
                    view.TimePicker(value: _giveTime.Value, onValueChange: async time => _giveTime.Value = time, minuteStep: 5, rootStyle: ["min-w-0 flex-1"]);
                });
                view.Button([Button.GhostMd, Quiet], "At this time", key: "later", onClick: GiveAtChosenTimeAsync);
                Refusal(view);
            }));
    }

    private void DeleteDialog(UIView view) =>
        view.OnlyHumansAct(view => view.AlertDialog(contentStyle: ["default", "max-w-md rounded-3xl"], title: "Delete the card?", description: "The card, all signatures, photos and the song are deleted for everybody, for good.", open: _isDeleting.Value, onOpenChange: async open => _isDeleting.Value = open,
            cancelLabel: "Keep it", actionLabel: "Delete", destructive: true, onAction: DeleteCardAsync));
}
