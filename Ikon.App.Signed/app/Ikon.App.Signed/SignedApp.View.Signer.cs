public partial class SignedApp
{
    private readonly ClientReactive<bool> _isNaming = new(false);
    private readonly ClientReactive<bool> _isTakingOff = new(false);
    private readonly ClientReactive<bool> _isThanking = new(false);

    /// <summary>Somebody goes on with their signature on this page. Another page of theirs only looks on from now.</summary>
    private async Task GoToDeskAsync()
    {
        var (client, me) = (ReactiveScope.ClientId, _me.Value);

        foreach (var other in _places.Keys.Where(c => c != client && _me.ValueFor(c) == me))
        {
            _isAtDesk.SetFor(other, false);
        }

        // Lines are counted from the first, so this page begins with exactly those that the server has
        if (MineOf(client) is { } mine)
        {
            await app.SendMessageAsync(new SignedInk { Id = mine.Id, From = 0, Data = mine.Ink }, client);
        }

        _wordsDraft.Value = MineOf(ReactiveScope.ClientId)?.Words ?? "";
        _isWriting.Value = false;
        _isAtDesk.Value = true;
        _presence.Ask(SendHereAsync);
    }

    private void SignerPanel(UIView view, string whom)
    {
        if (_me.Value.Length == 0)
        {
            view.Heading([Title], text: "A card is going round. Who are you?", level: 1);
            NameForm(view);
            OthersHere(view);
            return;
        }

        view.Heading([Title], text: $"{_signers.Value.FirstOrDefault(s => s.Id == _me.Value)?.Name}, you're on {whom}'s card", level: 1);
        view.Text(["block"], $"Keep this link. You can be here when {whom} opens it.");
        view.Row(["gap-2"], key: "again", content: view =>
        {
            view.Button([Button.PrimaryMd, "h-12 flex-1 rounded-full text-base"], "Go on writing", key: "go", onClick: GoToDeskAsync);
            view.Button([Button.GhostMd, "h-12 flex-1 rounded-full bg-muted text-base"], "Someone else", ariaLabel: "Someone else signs on this device", key: "next", onClick: async () =>
            {
                _nameDraft.Value = "";
                _me.Value = "";
            });
        });
        OthersHere(view);
        view.Row(["items-center justify-between"], key: "off", content: view =>
        {
            TakeOffButton(view);
            view.Button([Button.GhostMd, "size-11 rounded-full p-0"], icon: "info", ariaLabel: "About Signed", key: "about", onClick: async () => _isAbout.Value = true);
        });
    }

    /// <summary>Everybody who signed on this device can come back to their own signature.</summary>
    private void OthersHere(UIView view)
    {
        var (me, userId) = (_me.Value, ReactiveScope.UserId);
        var others = _signers.Value.Where(s => s.UserId == userId && s.Id != me).ToList();

        if (others.Count == 0)
        {
            return;
        }

        view.Column(["gap-2"], key: "others", content: view =>
        {
            view.Text([Small], "Also signed on this device");
            view.Row(["max-h-28 flex-wrap gap-2 overflow-y-auto"], content: view =>
            {
                foreach (var other in others)
                {
                    view.Button([Button.GhostMd, "h-11 max-w-full rounded-full bg-muted px-4 text-base"], other.Name, ariaLabel: $"Go on as {other.Name}", key: other.Id, onClick: () => ChangeSignerAsync(other.Id));
                }
            });
        });
    }

    private void NameForm(UIView view)
    {
        view.TextField(["default", "bg-muted"], bind: _nameDraft, placeholder: "Your name", ariaLabel: "Your name", maxLength: CardRules.LongestName, key: "name", onSubmit: async _ => await BeginAsync(_nameDraft.Value, isAnother: false));

        if (_isSameName.Value)
        {
            view.Text(["block"], "This card isn't yours to sign. Ask whoever sent you the link.", key: "same");
            view.Button([Button.GhostMd, Quiet], $"I'm another {CardRules.Clean(_nameDraft.Value, CardRules.LongestName)}", key: "another", onClick: () => BeginAsync(_nameDraft.Value, isAnother: true));
            return;
        }

        view.Button([Button.PrimaryMd, Big], "Sign it", key: "begin", onClick: () => BeginAsync(_nameDraft.Value, isAnother: false));
    }

    private void TakeOffButton(UIView view)
    {
        if (_me.Value.Length > 0)
        {
            view.Button([Button.GhostMd, "h-11 w-fit rounded-full px-3 text-sm"], "Take my signature off", key: "take", onClick: async () => _isTakingOff.Value = true);
        }
    }

    private void TakeOffDialog(UIView view) =>
        view.AlertDialog(contentStyle: ["default", "max-w-md rounded-3xl"], title: "Take your signature off?", description: "Your words, drawings and photo are deleted for good. If the song sings your words, it is deleted too.", open: _isTakingOff.Value, onOpenChange: async open => _isTakingOff.Value = open,
            cancelLabel: "Keep it", actionLabel: "Take it off", destructive: true, onAction: () => RemoveAsync(_me.Value));

    private void NameDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-md rounded-3xl"], title: "Your name on the card", open: _isNaming.Value && _me.Value.Length == 0, onOpenChange: async open => _isNaming.Value = open, content: view => view.Column(["gap-3"], content: view =>
        {
            NameForm(view);
            Refusal(view);
        }));

    /// <summary>The first thing on the desk: to say or type a memory. The pens are on the card itself.</summary>
    private void WordsPanel(UIView view, string whom)
    {
        if (!_isWriting.Value)
        {
            return;
        }

        view.Column(["gap-3 rounded-3xl bg-card p-4 text-card-foreground"], key: "words", content: view =>
        {
            view.Heading(["font-heading text-xl font-semibold leading-tight"], text: $"What do you remember about {whom}?", level: 2);
            view.Composer(["default", "rounded-3xl"], key: "say", value: _wordsDraft.Value, onValueChange: async text => _wordsDraft.Value = text, placeholder: "The day you", ariaLabel: "Say it or type it", sendLabel: "Put it on the card", maxRows: 4, autoFocus: true,
                spaceToTalk: false, onSubmit: WriteWordsAsync, onTalk: WriteWordsAsync);
        });
    }

    private void NotYetPanel(UIView view, string whom, DateTimeOffset? at)
    {
        view.Heading([Title], text: whom.Length > 0 ? $"Not yet, {whom}" : "Not yet", level: 1);
        view.Text(["block text-base"], at is { } time ? $"You can open it on {When(time)}." : "The card isn't ready to be opened. Keep the link.");
    }

    private void GivenPanel(UIView view, string whom, Place place)
    {
        var here = _here.Value;

        if (place == Place.Whom)
        {
            view.Heading([Title], text: $"This is for you, {whom}", level: 1);

            if (here > 0)
            {
                view.Text(["block text-base"], here == 1 ? "One person is here to see you open it." : $"{here} people are here to see you open it.", key: "here");
            }

            view.Button([Button.PrimaryMd, Big], "Open it", key: "open", onClick: UnwrapAsync);
            return;
        }

        view.Heading([Title], text: $"{whom} can open it now", level: 1);
        view.Text(["block text-base"], here <= 1 ? "Stay to see the card being opened." : $"{here} people are here. Stay to see the card being opened.");
        SongTaken(view, place);

        if (place == Place.Maker)
        {
            view.CopyField(LinkFor(_keys.Gift), label: $"Only for {whom}", style: ["default", "w-full"], key: "gift");
            view.Button([Button.GhostMd, Quiet], "Take the card back", key: "back", onClick: TakeBackAsync);
        }

        OthersHere(view);
        TakeOffButton(view);
    }

    /// <summary>Says where the song went, on a card that was given with one. The maker can make another from the words that are left.</summary>
    private void SongTaken(UIView view, Place place)
    {
        if (_shown.Value is not { IsSongTaken: true })
        {
            return;
        }

        view.Text(["block text-base"], "The song was taken away, because somebody took their words back.", key: "taken");

        if (place != Place.Maker)
        {
            return;
        }

        if (_songStep.Value.Length > 0)
        {
            Step(view, _songStep.Value);
        }
        else if (_card is { Front: { } front } card && CardRules.WhyNotSing(card, DateTimeOffset.UtcNow) == null)
        {
            view.Button([Button.GhostMd, Quiet], "Make a new song", icon: "music", key: "resing", onClick: () => MakeSongAsync(front.Style));
        }
    }

    private void OpenedPanel(UIView view, string whom, Card card, Place place)
    {
        var until = CardRules.KeptUntil(card, DateTimeOffset.UtcNow);

        if (card.Thanks.Length > 0)
        {
            view.Text([Small], $"{whom} to everybody", key: "who");
            view.Text(["block font-heading text-2xl leading-snug"], card.Thanks, key: "thanks");
        }

        if (place == Place.Whom && (card.Thanks.Length == 0 || _isThanking.Value))
        {
            view.Heading([Title], text: "Say something back", level: 1);
            view.Composer(["default", "rounded-3xl"], key: "thank", value: _thanksDraft.Value, onValueChange: async text => _thanksDraft.Value = text, placeholder: "Thank you all", ariaLabel: "Say it or type it", sendLabel: "Send to everybody", maxRows: 4, spaceToTalk: false, onSubmit: ThankAsync, onTalk: ThankAsync);
        }
        else if (place == Place.Whom)
        {
            view.Row(["gap-2"], key: "thanked", content: view =>
            {
                view.Button([Button.GhostMd, Quiet, "flex-1"], "Write another", key: "rethank", onClick: async () =>
                {
                    _thanksDraft.Value = card.Thanks;
                    _isThanking.Value = true;
                });
                view.Button([Button.OutlineErrorMd, "h-12 flex-1 rounded-full text-base"], "Delete it", ariaLabel: "Delete it for everybody", key: "unthank", onClick: DeleteThanksAsync);
            });
        }
        else if (card.Thanks.Length == 0)
        {
            view.Heading([Title], text: $"{whom} has opened it", level: 1);
            view.Text(["block"], $"If {whom} writes back, you see it here.");
        }

        SongTaken(view, place);

        if (place != Place.Whom)
        {
            OthersHere(view);
        }

        view.Row(["items-center justify-between gap-2"], key: "kept", content: view =>
        {
            view.Text([Small, "min-w-0 flex-1"], $"This page stays until {Day(until)}.");
            TakeOffButton(view);

            if (place == Place.Maker)
            {
                view.Button([Button.GhostMd, "size-11 rounded-full p-0"], icon: "trash-2", ariaLabel: "Delete the card", key: "delete", onClick: async () => _isDeleting.Value = true);
            }
        });
    }
}
