/// <summary>What C# draws: the node that is the whole screen, and the two dialogs over it. The screen itself is frontend-node/src/lib/papertrail.</summary>
public partial class PaperTrailApp
{
    private readonly ClientReactive<bool> _isMenu = new(false);

    /// <summary>The id of the link whose dialog is open.</summary>
    private readonly ClientReactive<string?> _link = new(null);

    /// <summary>The page's person has not signed in, so their reports belong to this browser.</summary>
    private readonly ClientReactive<bool> _isGuest = new(false);

    private void Render(UIView view) =>
        view.Box(["relative h-dvh w-full overflow-hidden bg-background text-foreground"], content: view =>
        {
            if (_review.Value is { } review)
            {
                var sent = review.State != "shown" ? "" : JsonSerializer.Serialize(new { review.Report, review.Decision, review.Note, review.Seen, IsMine = review.OwnerId == ReactiveScope.UserId }, ViewFormat);
                view.PaperTrail("", "", sent, review.State, _problem.Value, _isMenu.Value, review.State == "shown" ? "An expense report that somebody sent for approval." : "No report here.", ActAsync);
                MenuDialog(view);
                return;
            }

            if (_view.Value is not { Length: > 0 } state)
            {
                return;
            }

            view.PaperTrail(state, _picture.Value, "", "", _problem.Value, _isMenu.Value || _link.Value != null, Words(), ActAsync);
            MenuDialog(view);
            LinkDialog(view);
        });

    private string LinkTo(string id) => app.JoinUrl(new { review = id });

    private void LinkDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-md"], title: "Send for approval", description: "", open: _link.Value != null, onOpenChange: async open => _link.Value = open ? _link.Value : null, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                if (_link.Value is not { } id)
                {
                    return;
                }

                view.CopyField(LinkTo(id), label: "Whoever opens this link sees the report's figures and marks as they were when you sent it, with every figure you corrected and what was read for it, and can approve it or send it back with one line. Your pictures are not in it.", style: ["default", "w-full"]);
                view.Box(["self-center rounded-md bg-white p-3"], content: view => view.QR(["size-44"], value: LinkTo(id), size: 176, alt: "Link to this report"));
                view.Text(["text-sm text-muted-foreground"], FormattableString.Invariant($"If you change the report afterwards, you have to send it again, because an approval is for the figures that were sent. A report has one link. It works until you stop it, delete the report or your data, or have not opened the app for {KeptDays} days."));
                view.AlertDialog(title: "Stop this link?", description: "What was sent is deleted, with the approver's decision.", cancelLabel: "Cancel", actionLabel: "Stop", destructive: true,
                    onAction: () => UnshareAsync(id), key: "stop", trigger: view => view.Button([Button.OutlineErrorSm, "self-start"], "Stop the link"));
            }));

    private void MenuDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-md max-h-[88dvh] overflow-y-auto"], title: "Paper Trail", description: "", open: _isMenu.Value, onOpenChange: async open => _isMenu.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                view.Column(["gap-2 text-sm text-muted-foreground"], content: view =>
                {
                    view.Text(["block"], "An AI copies each receipt. Every sum, every VAT amount, every limit and every conversion on these pages is then worked out by the app's own code, and where the receipt and the code disagree you see both numbers. The AI can misread a digit: look at what is marked, and tap a figure to correct it.");
                    view.Text(["block"], FormattableString.Invariant($"A picture or PDF you add goes to an AI from Anthropic that runs at Amazon in the EU or the United States. The AI keeps nothing of the file and trains on nothing. The app makes a picture at most {Picture.Kept} pixels on its longer side, drops what the camera wrote into the file, and paints a bar over a card number where the AI finds one. Then it saves the picture in this app's database, for your own pages only, until you delete the receipt, its report or your data, or have not opened the app for {KeptDays} days. When the AI saw or copied a card number and the app can't tell where it is, the picture is not saved, only its figures. A PDF is read and not saved. A file that could not be read is not saved. In text, the app replaces a card number with dots and its last four digits."));
                    view.Text(["block"], FormattableString.Invariant($"A report holds {Picture.MostInReport} receipts, and you can keep {Picture.MostReports} reports. A PDF can be {Picture.LargestPdf / (1024 * 1024)} MB and have {Picture.MostPdfPages} pages. The AI reads {DailyLimit.Most(Costly.Read)} receipts a day for you. How much you used each day is kept for two days, also when you delete your data."));
                    view.Text(["block"], "A link for an approver carries the report's figures and marks and the figures you corrected, never a picture. Before a link is made, and before you see an approver's line, OpenAI checks the words. It keeps nothing of them and trains on nothing.");
                    view.Text(["block"], FormattableString.Invariant($"Amounts are converted to euros with a table of rates in the app, dated {Dates.Plain(Rates.Day)}: example rates, not a bank's. Rounding is half up to the cent."));
                    view.Text(["block"], "Fonts: Hanken Grotesk by Alfredo Marco Pradil and JetBrains Mono by JetBrains, SIL Open Font License.");
                });
                if (_isGuest.Value)
                {
                    view.Column(["gap-2"], content: view =>
                    {
                        view.Text(["block text-sm text-muted-foreground"], "You have not signed in, so your reports belong to this browser. If its data is cleared, nobody can open them again. Reports you made as a guest stay with this browser when you sign in.");
                        view.Button([Button.OutlineSm, "self-start"], "Sign in", key: "sign-in", onClick: async () => await ClientFunctions.LoginShowAsync("Sign in to keep new reports with your account."));
                    });
                }

                view.AlertDialog(title: "Delete your data?", description: "The app deletes your reports, every receipt and picture in them, every link you made and every decision you gave as an approver. This can't be undone.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true,
                    onAction: DeleteMineAsync, key: "erase", trigger: view => view.Button([Button.OutlineErrorSm, "self-start"], "Delete my data"));
            }));
}
