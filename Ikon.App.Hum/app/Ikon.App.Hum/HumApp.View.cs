public partial class HumApp
{
    private void Render(UIView view)
    {
        view.Box(["relative h-dvh w-full overflow-clip bg-[#0F4F4C] text-card"], content: view =>
        {
            if (_view.Value is not { } band)
            {
                return;
            }

            var isMenuOpen = _isInviting.Value || _isKeeping.Value || _isShelfOpen.Value || _isAbout.Value;
            view.Stage(band, ReactiveScope.ClientId, isMenuOpen, _sendVoiceFor.Value, TellAsync);
            Top(view, band);

            view.Box(["absolute inset-x-0 bottom-0 mx-auto w-full max-w-xl px-3 pb-3 md:pb-5"], key: "wish", content: view =>
                view.Composer(["default", "rounded-3xl border-0 bg-card text-card-foreground shadow-lg"], key: "say", value: _wish.Value, onValueChange: async text => _wish.Value = text, placeholder: band.IsThinking ? "The band is thinking" : "Sadder, bossa nova, drums out", ariaLabel: "Tell the band", sendLabel: "Tell",
                    busy: band.IsThinking, maxRows: 2, spaceToTalk: false, onSubmit: DirectAsync, onTalk: DirectAsync,
                    micStyle: ["default", Quiet], sendButtonStyle: ["default", Quiet]));

            if (_problem.Value is { } problem)
            {
                view.Box(["absolute inset-x-3 top-20 mx-auto max-w-md"], key: "problem", content: view => view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null));
            }

            KeepDialog(view, band);
            ShelfDialog(view, band);
            InviteDialog(view);
            AboutDialog(view);
        });
    }

    private const string Quiet = "rounded-full bg-muted text-card-foreground hover:bg-border disabled:bg-muted disabled:text-card-foreground";
    private const string OnStage = "h-11 rounded-full bg-card/15 px-4 font-medium text-card hover:bg-card/25";

    private void Top(UIView view, BandView band) =>
        view.Row(["absolute inset-x-0 top-0 items-center justify-between gap-2 px-4 pt-3 md:px-6 md:pt-5 pointer-events-none"], key: "top", content: view =>
        {
            view.Row(["min-w-0 items-center gap-1 pointer-events-auto"], content: view =>
            {
                view.Heading(["text-3xl md:text-4xl font-semibold leading-none"], text: "Hum", level: 1);
                view.Button([Button.GhostMd, "size-10 rounded-full p-0 text-card hover:bg-card/15"], icon: "info", ariaLabel: "About Hum", onClick: async () => _isAbout.Value = true);
            });

            view.Row(["items-center gap-2 pointer-events-auto"], content: view =>
            {
                view.Button([OnStage, "max-md:size-11 max-md:px-0"], ariaLabel: "Your tunes", key: "shelf", onClick: async () => _isShelfOpen.Value = true, content: view =>
                    view.Row(["w-full items-center justify-center gap-2"], content: view =>
                    {
                        view.Icon(["size-5"], name: "library");
                        view.Text(["max-md:hidden"], "Tunes");
                    }));
                view.Button([OnStage, "max-md:size-11 max-md:px-0"], ariaLabel: "Play with friends", key: "invite", onClick: InviteAsync, content: view =>
                    view.Row(["w-full items-center justify-center gap-2"], content: view =>
                    {
                        view.Icon(["size-5"], name: "users");
                        view.Text(["max-md:hidden"], band.People.Count > 1 ? $"{band.People.Count} here" : "Friends");
                    }));
            });
        });

    private void KeepDialog(UIView view, BandView band) =>
        view.Dialog(contentStyle: ["default", "max-w-md rounded-3xl"], title: band.KeptId == null ? "Keep this tune" : band.Song.Name, open: _isKeeping.Value, onOpenChange: async open => _isKeeping.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                if (band.KeptId is { } id)
                {
                    view.CopyField(app.JoinUrl(new { song = id, room = (string?)null }), label: "Anybody with this link can play it", style: ["default", "w-full"], key: "link");
                    return;
                }

                view.TextField(["default"], bind: _nameDraft, label: "Name", placeholder: "My tune", maxLength: SongName.Longest, key: "name", onSubmit: async _ => await KeepFromDialogAsync());

                if (HasVoice(band))
                {
                    view.Checkbox(value: _withVoice.Value, label: "Begin with my own humming", onValueChange: async on => _withVoice.Value = on, key: "voice");
                    view.Text(["text-sm text-muted-foreground"], "Your voice stays on this device unless you tick this box.", key: "voice-hint");
                }

                view.Button([Button.PrimaryMd, "h-12 rounded-full text-base"], "Keep and get the link", key: "keep", onClick: KeepFromDialogAsync);
            }));

    private void ShelfDialog(UIView view, BandView band) =>
        view.Dialog(contentStyle: ["default", "max-w-md rounded-3xl"], title: "Tunes", open: _isShelfOpen.Value, onOpenChange: async open => _isShelfOpen.Value = open, content: view =>
            view.ScrollArea(rootStyle: ["max-h-[60dvh]"], content: view => view.Column(["gap-1"], content: view =>
            {
                foreach (var kept in _shelf.Value)
                {
                    view.Row(["items-center gap-1"], key: kept.Id, content: view =>
                    {
                        TuneButton(view, kept.Name, kept.Id, isNow: band.KeptId == kept.Id);
                        view.Button([Button.GhostMd, "size-11 rounded-full p-0"], icon: "trash-2", ariaLabel: $"Delete {kept.Name}", key: "delete", onClick: () => DeleteAsync(kept.Id));
                    });
                }

                foreach (var song in ReadyTunes.All)
                {
                    view.Row(["items-center"], key: song.Name, content: view => TuneButton(view, song.Name, song.Name, isNow: band.KeptId == null && band.Song.Name == song.Name));
                }
            })));

    private void TuneButton(UIView view, string name, string id, bool isNow) =>
        view.Button([Button.GhostMd, "h-12 min-w-0 flex-1 justify-start rounded-2xl px-3 text-base", isNow ? "bg-muted" : ""], name, icon: isNow ? "volume-2" : "play", key: "play", onClick: () => PlayKeptAsync(id));

    private void InviteDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-md rounded-3xl"], title: "Play with friends", description: "Whoever opens this link stands on the same stage. Hum a part, or press a player and play it.", open: _isInviting.Value, onOpenChange: async open => _isInviting.Value = open, content: view =>
        {
            var link = app.JoinUrl(new { room = app.SessionIdentity.Room });
            view.Column(["items-center gap-4"], content: view =>
            {
                view.Box(["rounded-2xl bg-white p-3"], content: view => view.QR(["size-48"], value: link, size: 192, alt: "Join with a phone"));
                view.CopyField(link, label: "Link to this stage", style: ["default", "w-full"]);
            });
        });

    private void AboutDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-md rounded-3xl"], title: "About Hum", open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, content: view =>
            view.Column(["gap-3 text-sm"], content: view =>
            {
                view.Text(["block"], "Your humming is turned into notes on your own device. Your voice stays there, unless you choose to keep it with a song. Words that you speak to the band are sent to a service that turns them into text.");
                view.Text(["block"], "Hum tunes of your own. The band does not copy artists or songs.");
                view.Text(["block"], "With friends, everybody hears the band at the same moment. What you play on the pads reaches the others one bar later, so that it is in time.");
                view.AlertDialog(title: "Delete your data?", description: "Every tune you kept goes for good, with its link and your humming.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true, onAction: DeleteMineAsync,
                    trigger: view => view.Button([Button.OutlineErrorSm, "self-start rounded-full"], "Delete my data"));
                view.Text(["block text-muted-foreground"], "Recorded instruments: VSCO 2 Community Edition and the Versilian Community Sample Library by Versilian Studios, given to everybody (CC0 1.0). The sounds of the guitar and the bass guitar are computer-generated. Stage: three.js, MIT License. Lettering: Fredoka by Milena Brandão and Hafontia, SIL Open Font License.");
            }));
}
