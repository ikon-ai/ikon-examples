/// <summary>What C# draws: the node that is the whole screen, and the two dialogs over it. The screen itself is frontend-node/src/lib/loosescrew.</summary>
public partial class LooseScrewApp
{
    private readonly ClientReactive<bool> _isSettings = new(false);

    /// <summary>The id of the link that was just made, while its dialog is open.</summary>
    private readonly ClientReactive<string?> _link = new(null);

    private void Render(UIView view) =>
        view.Box(["relative h-dvh w-full overflow-hidden bg-background text-foreground"], content: view =>
        {
            if (_cardPage.Value is { } page)
            {
                view.LooseScrew("", page.Card, page.State, "", null, false, true, page.State == "shown" ? "A job card that somebody sent." : "No job card here.", ActAsync);
                return;
            }

            if (_view.Value is not { Length: > 0 } state)
            {
                return;
            }

            view.LooseScrew(state, "", "", _heard.Value, _problem.Value, _isSettings.Value || _link.Value != null, _isMuted.Value, Summary(), ActAsync);
            SettingsDialog(view);
            LinkDialog(view);
        });

    private string LinkTo(string id) => app.JoinUrl(new { card = id });

    private void LinkDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-md"], title: "Send this job card", description: "", open: _link.Value != null, onOpenChange: async open => _link.Value = open ? _link.Value : null, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                if (_link.Value is not { } id)
                {
                    return;
                }

                view.CopyField(LinkTo(id), label: "Whoever opens this link sees the fault, what is needed and the steps. Your photo, your note and your answers are not in it.", style: ["default", "w-full"]);
                view.Box(["self-center rounded-md bg-white p-3"], content: view => view.QR(["size-44"], value: LinkTo(id), size: 176, alt: "Link to this job card"));
                view.Text(["text-sm text-muted-foreground"], "The link works for 90 days, or until you stop it in the menu.");
            }));

    private void SettingsDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-md max-h-[88dvh] overflow-y-auto"], title: "Loose Screw", description: "", open: _isSettings.Value, onOpenChange: async open => _isSettings.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                view.Switch(value: !_isMuted.Value, label: "Read the steps aloud", key: "voice", onValueChange: async on => await MuteAsync(!on));

                if (_links.Value is { Count: > 0 } links)
                {
                    view.Column(["gap-2"], key: "links", content: view =>
                    {
                        view.Text(["text-sm font-semibold"], "Links you made");

                        foreach (var link in links)
                        {
                            view.Row(["items-end gap-2"], key: link.Id, content: view =>
                            {
                                view.CopyField(LinkTo(link.Id), label: link.Fault, style: ["default", "min-w-0 flex-1"]);
                                view.Button([Button.OutlineErrorSm], "Stop", key: "stop", onClick: () => UnshareAsync(link.Id));
                            });
                        }
                    });
                }

                view.Column(["gap-2 text-sm text-muted-foreground"], content: view =>
                {
                    view.Text(["block"], "This app helps with ordinary repairs. It does not walk anybody through mains electricity, gas, boilers, a motor vehicle's brakes or structure, what holds a building up, work from a ladder or on a roof, or asbestos. An AI can be wrong: if a step looks unsafe, stop.");
                    view.Text(["block"], "A photo you take goes to an AI from Anthropic that runs at Amazon in the EU or the United States. The AI service does not keep the photo or train on it. The photo a job begins with is held in this app's memory, for your own pages only, until its job card is written, or the job is ended or refused. A photo taken to check a step is dropped as soon as the AI has answered. No photo is ever saved, and a link to a job card carries none. Take photos without people in them if you can.");
                    view.Text(["block"], "What you type or answer goes to the same AI as text. With hands-free on, your page listens and sends each few seconds of sound between two silences to Deepgram, which turns it into words and keeps neither. Turn hands-free off and the microphone is closed. The voice is an AI voice from Microsoft, which keeps none of what it reads.");
                    view.Text(["block"], "The app saves your open job (what the AI saw, your note and answers, the card, what you ticked and the step you are on), so that a reload brings it back, until you end it, delete your data or have not been here for 90 days. A card you gave a link is kept for 90 days or until you stop the link. Before it gets a link, OpenAI checks its words and keeps nothing. How much you used each day is kept for two days, even if you delete your data. When you delete your data, the app keeps the time and a scrambled form of your user id for 91 days, so that nothing from before can be saved again.");
                    view.Text(["block"], "Fonts: Big Shoulders Display by Patric King and Barlow by Jeremy Tribby, SIL Open Font License.");
                });
                view.AlertDialog(title: "Delete your data?", description: "The app deletes your open job and every link you made. This can't be undone.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true,
                    onAction: DeleteMineAsync, key: "erase", trigger: view => view.Button([Button.OutlineErrorSm, "self-start"], "Delete my data"));
            }));
}
