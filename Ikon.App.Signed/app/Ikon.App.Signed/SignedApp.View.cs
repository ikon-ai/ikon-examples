public partial class SignedApp
{
    private const string Panel = "gap-5 bg-card text-card-foreground max-md:rounded-t-3xl max-md:px-5 max-md:pb-7 max-md:pt-5 md:rounded-3xl md:p-6";
    private const string Big = "h-12 w-full rounded-full text-base";
    private const string Quiet = "h-12 w-full rounded-full bg-muted text-base text-card-foreground hover:bg-border";
    private const string Small = "text-sm text-muted-foreground";
    private const string Title = "font-heading text-2xl font-semibold leading-tight";

    private readonly ClientReactive<bool> _isAbout = new(false);
    private readonly ClientReactive<bool> _isShelfOpen = new(false);

    private void Render(UIView view) =>
        view.Box(["relative h-dvh w-full overflow-clip"], content: view =>
        {
            switch (_place.Value)
            {
                case Place.Unknown:
                    return;

                case Place.Front:
                    view.ExampleCard(FirstPanel);
                    break;

                case Place.Nowhere:
                    view.Card(CardNodes.Mode.Look, "", "", false, false, false, onTell: TellAsync, content: NowherePanel, key: "gone");
                    break;

                default:
                    CardPage(view);
                    break;
            }

            if (_problem.Value is { } problem)
            {
                view.Box(["absolute inset-x-3 top-3 z-20 mx-auto max-w-md"], key: "problem", content: view => view.Alert(["default", "rounded-2xl bg-card shadow-lg"], problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null));
            }

            AboutDialog(view);
            ForgetDialog(view);
            ShelfDialog(view);
        });

    private void CardPage(UIView view)
    {
        var (card, phase, place) = (_shown.Value, _phase.Value, _place.Value);
        var isSigning = place != Place.Whom && phase == Phase.Signing && _me.Value.Length > 0 && _isAtDesk.Value;
        var mode = isSigning ? CardNodes.Mode.Sign : place == Place.Whom && phase == Phase.Signing || phase == Phase.Given ? CardNodes.Mode.Wrapped : CardNodes.Mode.Look;

        // The name is the only thing on the envelope, and those who only sign don't get it before they have said their own
        var whom = place != Place.Signer || phase != Phase.Signing || _me.Value.Length > 0 ? card?.Front?.Name ?? "" : "";
        view.Card(mode, isSigning ? _me.Value : "", whom, phase == Phase.Opened, isSigning && _isWriting.Value, isSigning && _isChecking.Value, onTell: TellAsync, content: view =>
        {
            if (isSigning)
            {
                WordsPanel(view, whom);
                return;
            }

            view.Column([Panel, "max-md:max-h-[52dvh] max-md:overflow-y-auto"], content: view =>
            {
                switch (place, phase)
                {
                    case (Place.Maker, Phase.Signing) when card?.Front == null:
                        AskPanel(view);
                        break;

                    case (Place.Maker, Phase.Signing):
                        MakerPanel(view, card.Front);
                        break;

                    case (Place.Signer, Phase.Signing):
                        SignerPanel(view, whom);
                        break;

                    case (Place.Whom, Phase.Signing):
                        NotYetPanel(view, whom, card?.GiveAt);
                        break;

                    case (_, Phase.Given):
                        GivenPanel(view, whom, place);
                        break;

                    default:
                        OpenedPanel(view, whom, card!, place);
                        break;
                }
            });
        });

        if (place == Place.Maker)
        {
            DeleteDialog(view);

            if (card?.Front is { } front && phase == Phase.Signing)
            {
                MakerDialogs(view, front);
            }
        }

        TakeOffDialog(view);
    }

    /// <summary>Hears what somebody pressed on the card itself.</summary>
    private async Task TellAsync(string what)
    {
        switch (what)
        {
            case "words":
                _wordsDraft.Value = MineOf(ReactiveScope.ClientId)?.Words ?? "";
                _isWriting.Value = !_isWriting.Value;
                break;

            case "done":
                await FinishAsync();
                break;

            case "draw":
                _isWriting.Value = false;
                break;
        }
    }

    private void FirstPanel(UIView view) =>
        view.Column(["gap-5 max-md:rounded-t-3xl max-md:bg-card max-md:px-6 max-md:pb-6 max-md:pt-5"], content: view =>
        {
            view.Heading(["font-heading text-4xl font-bold leading-[1.02] md:text-6xl"], text: "A card you all sign. Then it sings.", level: 1);
            view.Row(["items-center gap-2"], content: view =>
            {
                view.Button([Button.PrimaryMd, "h-14 rounded-full px-8 text-lg max-md:flex-1"], "Make one", key: "make", onClick: CreateAsync);

                if (_shelf.Value.Count > 0)
                {
                    view.Button([Button.GhostMd, "h-14 rounded-full px-5 text-base hover:bg-card/40"], "Your cards", key: "shelf", onClick: async () => _isShelfOpen.Value = true);
                }

                view.Button([Button.GhostMd, "size-12 rounded-full p-0 hover:bg-card/40"], icon: "info", ariaLabel: "About Signed", key: "about", onClick: async () => _isAbout.Value = true);
            });
        });

    private void NowherePanel(UIView view) =>
        view.Column([Panel], content: view =>
        {
            view.Heading([Title], text: "This card isn't here", level: 1);
            view.Text(["block"], "The card was deleted, or a part of the link is missing.");
            view.Button([Button.PrimaryMd, Big], "Make a card", key: "home", onClick: () => ClientFunctions.NavigateToAsync(app.JoinUrl(new { card = (string?)null, key = (string?)null })));
        });

    private static string When(DateTimeOffset at, string? zone)
    {
        var local = TimeZoneInfo.TryFindSystemTimeZoneById(zone ?? "", out var found) ? TimeZoneInfo.ConvertTime(at, found) : at;
        return local.ToString("dddd d MMMM 'at' HH:mm", CultureInfo.InvariantCulture);
    }

    private string When(DateTimeOffset at) => When(at, app.CurrentClientContext?.Timezone);

    private static string Day(DateTimeOffset at) => at.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    private void ShelfDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-md rounded-3xl"], title: "Your cards", open: _isShelfOpen.Value, onOpenChange: async open => _isShelfOpen.Value = open, content: view =>
            view.ScrollArea(rootStyle: ["max-h-[60dvh]"], content: view => view.Column(["gap-1"], content: view =>
            {
                foreach (var kept in _shelf.Value)
                {
                    view.Button([Button.GhostMd, "h-12 w-full justify-start rounded-2xl px-3 text-base"], $"For {kept.Name}", icon: "mail", key: kept.Id, onClick: () => ClientFunctions.NavigateToAsync(app.JoinUrl(new { card = kept.Id, key = kept.Key })));
                }
            })));

    private void ForgetDialog(UIView view) =>
        view.OnlyHumansAct(view => view.AlertDialog(contentStyle: ["default", "max-w-md rounded-3xl"], title: "Delete everything of yours?", description: "The cards you made are deleted for everybody, and what you put on the cards of others comes off, for good. A song that sings your words is deleted too.", open: _isForgetting.Value, onOpenChange: async open => _isForgetting.Value = open,
            cancelLabel: "Keep it", actionLabel: "Delete it all", destructive: true, onAction: ForgetMeAsync));

    private void AboutDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-lg rounded-3xl"], title: "About Signed", open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, content: view =>
            view.ScrollArea(rootStyle: ["max-h-[64dvh]"], content: view => view.Column(["gap-3 pr-3 text-sm"], content: view =>
            {
                view.Text(["block"], "The song is written and sung by AI models, and so is the picture on the front. Every line of a verse comes from somebody's own words on the card. The voice belongs to nobody.");
                view.Text(["block"], "Everything that people write, draw or add is checked by AI models before the others see it. The companies that run them don't train on it. The words of a finished song go to a music service and to a speech recognizer that listens to the song. Both may learn from them. Photos stay as they are, and the place and time that a camera writes into them are taken out.");
                view.Text(["block"], $"Whoever has a link can use it, so send each link only to those it is for. A card that nobody gives is deleted {CardRules.KeepUngiven.TotalDays:0} days after its last change, and a given card after two years. The maker can delete everything at any time.");
                view.Text(["block"], $"A song has room for {LyricRules.MostCouplets} pairs of lines. On a card with more people, the AI chooses whose words are sung.");
                view.Button([Button.OutlineErrorSm, "h-11 self-start rounded-full px-5"], "Delete my data", key: "forget", onClick: async () => (_isAbout.Value, _isForgetting.Value) = (false, true));
                view.Text(["block text-muted-foreground"], "Nina and her friends on the first page are made up. Handwriting: Caveat by its project authors, Covered By Your Grace and Nothing You Could Do by Kimberly Geswein, Patrick Hand by Patrick Wagesreiter, Gochi Hand by Huerta Tipográfica, Kalam by Indian Type Foundry, Reenie Beanie by James Grieshaber. Titles: Shrikhand by Jonny Pinhorn, Gloock, Bagel Fat One and Pacifico by their project authors. Text: Gabarito and Onest. All under the SIL Open Font License. English rhymes: the CMU Pronouncing Dictionary, © Carnegie Mellon University, BSD license. 3D: three.js, MIT License.");
            })));
}
