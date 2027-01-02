/// <summary>The page of a verdict, which anybody with the link can open.</summary>
public partial class SmallClaimsApp
{
    private void CertificatePage(UIView view, Certificate certificate) =>
        view.Column(["h-dvh w-full items-center overflow-y-auto bg-background p-4 text-foreground md:p-10"], content: view =>
            view.Column(["relative my-auto w-full max-w-2xl gap-5 rounded-3xl border-4 border-dashed border-border bg-card p-6 text-center shadow-xl md:p-12"], key: "certificate", content: view =>
            {
                view.Text(["text-xs font-bold uppercase tracking-[0.3em] text-muted-foreground"], "Small Claims · Certificate of verdict");

                if (certificate.IsSealed)
                {
                    view.Heading(["font-heading text-4xl leading-tight"], text: "Sealed", level: 1);
                    view.Text(["text-muted-foreground"], "One of the two sides has taken their name off this case, so the court says no more about it.");
                }
                else
                {
                    Verdict(view, certificate);
                }

                view.Text(["text-sm text-muted-foreground"], certificate.At.ToString("d MMMM yyyy", CultureInfo.InvariantCulture));
                view.Button([Button.PrimaryLg, Stitched, "self-center font-heading text-xl"], "Bring your own quarrel", onClick: () => ClientFunctions.NavigateToAsync(app.JoinUrl(new { })));
            }));

    private static void Verdict(UIView view, Certificate certificate)
    {
        var winner = (Side)Math.Clamp(certificate.Winner, 0, 1);
        var (winnerName, votes) = winner == Side.Claim ? (certificate.ClaimantName, (certificate.ForClaim, certificate.ForDefence)) : (certificate.DefendantName, (certificate.ForDefence, certificate.ForClaim));
        view.Heading(["font-heading text-4xl leading-tight md:text-5xl"], text: certificate.Title, level: 1);
        view.Row(["flex-wrap items-center justify-center gap-2 text-lg"], key: "sides", content: view =>
        {
            view.Text([$"rounded-full px-3 py-0.5 font-bold text-[{InkOn(Side.Claim)}] bg-[{ColorOf(Side.Claim)}]"], certificate.ClaimantName);
            view.Text(["font-heading"], "v.");
            view.Text([$"rounded-full px-3 py-0.5 font-bold text-[{InkOn(Side.Defence)}] bg-[{ColorOf(Side.Defence)}]"], certificate.DefendantName);
        });
        view.Text(["leading-snug text-muted-foreground"], $"“{certificate.Claim}” against “{certificate.Defence}”");

        // The stamp, a little crooked, as stamps are
        view.Column(["mx-auto -rotate-6 items-center gap-0.5 rounded-xl border-4 border-brand px-6 py-3 text-brand-secondary outline outline-2 outline-offset-4 outline-brand"], key: "stamp", content: view =>
        {
            view.Text(["font-heading text-3xl uppercase leading-none md:text-4xl"], $"{winnerName} wins");
            view.Text(["text-sm font-bold uppercase tracking-widest"], certificate.ByJudge ? $"{votes.Item1} – {votes.Item2} · the judge decided" : $"by {votes.Item1} votes to {votes.Item2}");
        });

        view.Column(["gap-1 pt-2"], key: "sentence", content: view =>
        {
            view.Text(["text-xs font-bold uppercase tracking-[0.3em] text-muted-foreground"], "The sentence");
            view.Text(["text-xl font-bold leading-snug md:text-2xl"], $"{certificate.Sentence}.");
        });

        if (certificate.BestLine.Length > 0)
        {
            view.Column(["gap-1"], key: "best", content: view =>
            {
                view.Text(["text-xs font-bold uppercase tracking-[0.3em] text-muted-foreground"], "Best line of the trial");
                view.Text(["text-lg italic leading-snug"], $"“{certificate.BestLine}”");
                view.Text(["text-sm text-muted-foreground"], certificate.BestBy);
            });
        }

        if (certificate.ClaimantWins + certificate.DefendantWins > 1)
        {
            view.Column(["gap-1"], key: "record", content: view =>
            {
                view.Text(["text-xs font-bold uppercase tracking-[0.3em] text-muted-foreground"], "Between these two");
                view.Text(["font-heading text-2xl"], $"{certificate.ClaimantName} {certificate.ClaimantWins} – {certificate.DefendantWins} {certificate.DefendantName}");
            });
        }
    }
}
