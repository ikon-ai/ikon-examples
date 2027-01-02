/// <summary>The cards with every assumption, and the dialogs.</summary>
public partial class WhatIfApp
{
    private void Cards(UIView view)
    {
        var business = Board.Business;
        var outlook = _outlook.Value;
        view.Column(["z-10 h-full min-h-0 shrink-0 gap-5 overflow-y-auto bg-card px-5 py-4 max-md:absolute max-md:inset-x-0 max-md:bottom-0 max-md:h-[62dvh] max-md:rounded-t-3xl max-md:shadow-[0_-14px_40px_rgba(42,30,27,0.2)] md:mb-5 md:mr-5 md:mt-2 md:h-auto md:w-[23rem] md:rounded-2xl"], key: "cards", content: panel =>
        {
            panel.Row(["items-center justify-between"], key: "top", content: top =>
            {
                top.Heading(["font-heading text-xl font-semibold"], text: "What the result is based on", level: 2);
                top.Button([Button.GhostMd, IconOnly, "-mr-2"], icon: "x", ariaLabel: "Close", onClick: async () => _isLooking.Value = false);
            });

            if (outlook != null)
            {
                panel.Column(["gap-1"], key: "range", content: range =>
                {
                    range.Text(["leading-snug"], $"{business.Money.Round(outlook.Now.Low)} to {business.Money.Round(outlook.Now.High)} in eight of ten {business.Period}s, each with other weather and other guesses");
                    range.Range(business, outlook, ["w-full"], key: "dots");

                    if (_season.Value is { } season && Facts.PerOwnerHour(season.NowResult) is { } hour)
                    {
                        range.Text(["pt-1 text-sm leading-snug text-muted-foreground"], $"In the {business.Period} shown, an hour of an owner’s own work brings {business.Money.Exact(hour)} before tax.");
                    }
                });
            }

            var heavy = Heaviest;
            var rest = Dials.On(business).Where(d => !heavy.Contains(d)).ToList();
            Group(panel, "These two matter most", heavy, business);
            Group(panel, "Yours to decide", rest.Where(d => Dials.Of(d, business.Mode).IsYours), business);
            panel.Column(["gap-3"], key: "when", content: when =>
            {
                Plain(when, "Open", $"{Words.Date(business.From)} to {Words.Date(business.To)}", business.Season);
                Plain(when, business.Mode == Mode.Stays ? "Hours at work" : "Hours", $"{Words.Clock(business.Opens)} to {Words.Clock(business.Closes)}, {Words.Days(business.OpenOn)}", business.Hours);
                Plain(when, "Weather", $"{Words.Number(Math.Round(RainyShare(business) * 100))}% of days have {(business.Climate.IsSnowy(business.From, business.To) ? "snow" : "rain")}", new Assumption(0, 0, 0, business.Climate.Basis, business.Climate.Note, business.Climate.Link));

                foreach (var twist in business.Twists)
                {
                    when.Row(["items-center justify-between gap-3"], key: twist.ToString(), content: row =>
                    {
                        row.Column(["min-w-0 gap-0.5"], content: text =>
                        {
                            text.Text(["break-words"], new Change.OfDays(twist, Basis.Chosen).Say(business));
                            SourceLine(text, new Assumption(0, 0, 0, twist.IsGuess ? Basis.Guess : Basis.Chosen), "");
                        });
                        row.Button([Button.SecondarySm, Round, "h-10 shrink-0 px-4"], "Remove", onClick: () => TakeAwayAsync(twist));
                    });
                }
            });
            Group(panel, "Outside your control", rest.Where(d => !Dials.Of(d, business.Mode).IsYours), business);
            panel.Text(["text-sm text-muted-foreground"], key: "fine", text: "A thinking tool, not financial advice. What you say and write goes to AI services that keep nothing of it and don’t train on it. Web searches for public numbers name only the trade and the country, and the search service keeps them for 31 days. Weather: NASA POWER. Fonts: Fredoka and Rethink Sans, SIL Open Font License.");
        });
    }

    private static double RainyShare(Business business) => Enumerable.Range(0, business.DaysLong).Average(i => business.Climate.Rain[business.From.AddDays(i).Month - 1]);

    private void Group(UIView view, string title, IEnumerable<Dial> dials, Business business)
    {
        var all = dials.ToList();

        if (all.Count == 0)
        {
            return;
        }

        view.Column(["gap-4"], key: title, content: group =>
        {
            group.Heading(["font-heading text-base font-semibold"], text: title, level: 3);

            foreach (var dial in all)
            {
                var known = business.Dials[dial];
                var (least, most, step) = _held.Value is { } held && held.Dial == dial ? held.Reach : Ideas.Reach(dial, business);
                group.Column(["gap-0"], key: dial.ToString(), content: card =>
                {
                    Slide(card, dial, Words.Name(dial, business), Words.Of(dial, business), Math.Min(known.Value, most), least, most, step, async v => Correct(business, dial, v));
                    SourceLine(card, known, known.Low < known.High ? $", {Words.Of(dial, business, known.Low)} to {Words.Of(dial, business, known.High)}" : "");
                });
            }
        });
    }

    private static void Plain(UIView view, string name, string value, Assumption known) => view.Column(["gap-0.5"], key: name, content: card =>
    {
        card.Row(["items-baseline justify-between gap-3"], content: row =>
        {
            row.Text([], name);
            row.Text(["text-right font-semibold"], value);
        });
        SourceLine(card, known, "");
    });

    /// <summary>Where a number comes from. A guess is never shown as anything else.</summary>
    private static void SourceLine(UIView view, Assumption known, string range)
    {
        const string quiet = "min-w-0 break-words text-sm leading-snug text-muted-foreground";

        switch (known.Basis)
        {
            case Basis.Said:
                view.Text([quiet], known.Note.Length > 0 ? $"You said “{known.Note}”" : "You said it");
                break;
            case Basis.Chosen:
                view.Text([quiet], "You set it");
                break;
            case Basis.Public:
                view.Link([quiet, "underline underline-offset-2 hover:text-foreground"], $"Public source: {known.Note}", href: known.Link, target: "_blank", rel: "noopener noreferrer");
                break;
            default:
                view.Text([quiet, "font-semibold"], $"Guess{range}");
                break;
        }
    }

    private void InviteDialog(UIView view)
    {
        var link = app.JoinUrl(new { room = Room });
        view.Dialog(["default"], open: _isInviting.Value, onOpenChange: async open =>
        {
            _isInviting.Value = open;
            _copyLink.Value = null;
        }, title: "Share", contentStyle: ["default", "max-w-sm"], contentSlot: dialog => dialog.Column(["gap-6"], content: body =>
        {
            body.Column(["items-center gap-3"], key: "together", content: together =>
            {
                together.Text(["self-start"], "Run this business together. Whoever has this link can change it too.");
                together.Box(["rounded-2xl bg-white p-2"], content: b => b.QR(["size-40"], value: link, size: 160, alt: "Open the business on a phone"));
                together.CopyField(link, clamp: true, style: ["default", "w-full min-w-0"]);
            });
            body.Column(["gap-3 border-t border-border pt-5"], key: "copy", content: copy =>
            {
                copy.Text([], "Or send a copy to play with. Yours stays as it is.");

                if (_copyLink.Value is { } made)
                {
                    copy.CopyField(made, clamp: true, style: ["default", "w-full min-w-0"]);
                }
                else
                {
                    copy.Button([Button.SecondaryMd, Round, "self-start"], "Make a copy", onClick: SendCopyAsync);
                }
            });
        }));
    }

    private void CompareDialog(UIView view)
    {
        var versions = Board.Versions;

        if (versions.Count == 0)
        {
            return;
        }

        view.Dialog(["default"], open: _isComparing.Value, onOpenChange: async open => _isComparing.Value = open, title: "Saved versions", contentStyle: ["default", "max-w-xl"], contentSlot: dialog => dialog.Column(["gap-4"], content: body =>
        {
            var least = Math.Min(0, versions.Min(v => v.Low));
            var most = Math.Max(1, versions.Max(v => v.High));
            int At(long value) => (int)Math.Round((double)(value - least) / (most - least) * 100);

            foreach (var version in versions.OrderByDescending(v => v.Middle))
            {
                var money = version.Business.Money;
                body.Column(["gap-2 rounded-xl bg-muted p-4"], key: version.Id, content: card =>
                {
                    card.Row(["items-baseline justify-between gap-3"], content: row =>
                    {
                        row.Text(["min-w-0 break-words font-semibold"], version.Name);
                        row.Text(["shrink-0 font-heading text-xl font-semibold tabular-nums"], money.Round(version.Middle));
                    });
                    card.Box(["relative h-3 w-full rounded-full bg-card"], content: bar =>
                    {
                        bar.Box([$"absolute inset-y-0 rounded-full bg-foreground left-[{At(version.Low)}%] w-[{Math.Max(1, At(version.High) - At(version.Low))}%]"]);

                        if (least < 0)
                        {
                            bar.Box([$"absolute -inset-y-1 w-0.5 bg-foreground left-[{At(0)}%]"]);
                        }
                    });
                    card.Text(["text-sm text-muted-foreground"], $"{money.Round(version.Low)} to {money.Round(version.High)}. {version.Losing} of {version.Seasons} {version.Business.Period}s lose money.");
                    card.Row(["gap-2"], content: row =>
                    {
                        row.Button([Button.SecondarySm, Round, "h-10 border-0 bg-card px-4"], "Open", ariaLabel: $"Open {version.Name}", onClick: () => OpenVersionAsync(version));
                        row.Button([Button.OutlineErrorSm, Round, "h-10 px-4"], "Delete", ariaLabel: $"Delete {version.Name}", onClick: () => ForgetVersionAsync(version));
                    });
                });
            }
        }));
    }

    private void DeleteDialogs(UIView view)
    {
        view.AlertDialog(key: "delete", open: _isDeleting.Value, onOpenChange: async open => _isDeleting.Value = open, title: "Delete this business?", description: "This deletes the business and its saved versions for everybody who has the link. Copies you sent stay.", cancelLabel: "Keep it", actionLabel: "Delete", destructive: true, onAction: async () =>
        {
            _isDeleting.Value = false;
            await DeleteAsync();
        });
        view.AlertDialog(key: "erase", open: _isErasing.Value, onOpenChange: async open => _isErasing.Value = open, title: "Delete all your data?", description: "This deletes every business you described, its saved versions and the copies you sent. This can’t be undone.", cancelLabel: "Keep it", actionLabel: "Delete everything", destructive: true, onAction: async () =>
        {
            _isErasing.Value = false;
            await DeleteMineAsync();
        });
    }
}
