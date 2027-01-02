/// <summary>Where a fact comes from, what a house has inside, and the small dialogs.</summary>
public partial class ErrandApp
{
    private const string Panel = "max-w-lg rounded-3xl";

    private string When(DateTimeOffset at)
    {
        var local = TimeZoneInfo.TryFindSystemTimeZoneById(app.CurrentClientContext?.Timezone ?? "", out var zone) ? TimeZoneInfo.ConvertTime(at, zone) : at;
        return local.ToString("d MMMM yyyy, HH:mm", CultureInfo.InvariantCulture);
    }

    /// <summary>The sentence on the page that a fact was read from.</summary>
    private void FactDialog(UIView view, Errand? errand)
    {
        var opened = _opened.Value;
        var option = errand?.Options.Find(o => o.Id == opened?.Option);
        var fact = option?.Facts.Find(f => f.Id == opened!.Fact);
        var page = fact == null ? null : errand!.PageOf(fact.Page);

        view.Dialog(contentStyle: ["default", Panel], key: "fact", title: fact?.Value ?? "", description: option?.Name ?? "", open: page != null, onOpenChange: async open => _opened.Value = open ? _opened.Value : null, content: view =>
        {
            if (page == null || fact == null)
            {
                return;
            }

            var condition = errand!.Brief!.Conditions.Find(c => c.Id == (opened!.Condition ?? fact.About));
            var working = condition == null ? "" : Judge.Look(condition, option!) is { Fact: { } f } verdict && f.Id == fact.Id ? verdict.Working : "";

            view.Column(["gap-4"], content: view =>
            {
                view.Column(["gap-3 rounded-2xl bg-muted p-4"], key: "page", content: view =>
                {
                    if (Links.CanOpen(page))
                    {
                        view.Column(["gap-0"], key: "where", content: view =>
                        {
                            view.Text(["block truncate text-sm font-bold"], page.Title.Length > 0 ? page.Title : Links.NameOf(page));
                            view.Text(["block text-sm break-all text-muted-foreground"], page.Url);
                        });
                    }

                    view.Text(["block text-lg leading-relaxed"], key: "quote", content: view =>
                    {
                        view.Text(["text-muted-foreground"], fact.Before);
                        view.Text(["rounded bg-[#FFD977] px-1 py-0.5 font-bold text-foreground box-decoration-clone"], fact.Quote);
                        view.Text(["text-muted-foreground"], fact.After);
                    });
                });

                if (working.Length > 0)
                {
                    view.Text(["block text-base font-semibold"], key: "working", text: $"Worked out from these words: {working}");
                }

                view.Row(["items-start gap-2 text-base leading-snug"], key: "trust", content: view =>
                {
                    var isSure = fact.Trust != Trust.Guess;
                    view.Icon(["mt-0.5 size-5 shrink-0", isSure ? "text-[#13795B]" : "text-muted-foreground"], name: isSure ? "circle-check" : "circle-help");
                    view.Text(["min-w-0"], $"{(isSure ? "These words were on the page" : "A guess. These words were on the page, but they may mean something else")}. Read {When(page.ReadAt)}.");
                });

                if (Links.CanOpen(page))
                {
                    view.Link([Button.PrimaryMd, "w-full rounded-full"], key: "open", text: $"See it on {Links.NameOf(page)}", href: Address.At(page.Url, fact.Quote), target: "_blank", rel: "noopener noreferrer nofollow", icon: "arrow-up-right", iconPosition: Align.End);
                }
            });
        });
    }

    private async Task OpenPageAsync(int id)
    {
        if (Shown.PageOf(id) != null)
        {
            _page.Value = id;
        }
    }

    /// <summary>What was found and what was thrown away in one house of the town.</summary>
    private void PageDialog(UIView view, Errand? errand)
    {
        var page = _page.Value > 0 ? errand?.PageOf(_page.Value) : null;

        view.Dialog(contentStyle: ["default", Panel], key: "house", title: page == null ? "" : HouseName(page), description: page?.Title ?? "", open: page != null && _opened.Value == null, onOpenChange: async open => _page.Value = open ? _page.Value : 0, content: view =>
        {
            if (page == null)
            {
                return;
            }

            view.Column(["gap-4"], content: view =>
            {
                if (page.Reason.Length > 0)
                {
                    view.Text(["block text-lg leading-snug font-semibold"], key: "why", text: page.Reason);
                }

                foreach (var option in errand!.Options.Where(o => o.Facts.Any(f => f.Page == page.Id)).Take(6))
                {
                    view.Column(["gap-2"], key: $"{option.Id}", content: view =>
                    {
                        view.Text(["block text-base font-bold"], option.Name);
                        view.Row(["flex-wrap gap-2"], key: "facts", content: view =>
                        {
                            foreach (var fact in option.Facts.Where(f => f.Page == page.Id))
                            {
                                FactButton(view, option, fact);
                            }
                        });
                    });
                }

                foreach (var step in errand.Steps.Where(s => s.Kind == StepKind.Toss && s.Page == page.Id && s.Text != page.Reason).DistinctBy(s => s.Text).Take(5))
                {
                    view.Row(["items-start gap-2 text-base leading-snug text-muted-foreground"], key: $"toss-{step.At}-{step.Text}", content: view =>
                    {
                        view.Icon(["mt-0.5 size-4 shrink-0"], name: "trash-2");
                        view.Text(["min-w-0"], step.Text);
                    });
                }

                // Only where a hare has read, and never where the page was unfit or gave orders
                if (Links.CanOpen(page))
                {
                    view.Link([Button.SecondaryMd, "w-full rounded-full"], key: "open", text: $"Open {Links.NameOf(page)}", href: page.Url, target: "_blank", rel: "noopener noreferrer nofollow", icon: "arrow-up-right", iconPosition: Align.End);
                }
            });
        });
    }

    /// <summary>What a house is called: its site, once that name has been checked.</summary>
    private static string HouseName(Page page) => Links.NameOf(page) is { Length: > 0 } name ? name : page.State == PageState.Visiting ? "A hare is reading here" : "A page that isn't shown";

    private void Dialogs(UIView view)
    {
        Dialog(view, Menu.Friends, "Run the errand together", "Whoever opens the link sees the same town and can call out changes.", view =>
        {
            var link = app.JoinUrl(new { room = Room });
            view.Column(["gap-4"], content: view =>
            {
                view.Box(["self-center rounded-2xl bg-white p-2"], content: view => view.QR(["size-44"], value: link, size: 176, alt: "Friends join with this code"));
                view.CopyField(link, clamp: true, label: "Link");
            });
        });
        Dialog(view, Menu.Share, "Share the replay", "The link shows how the errand was run, what was found and the sentences that say so. Nobody can change it.", view =>
        {
            if (_link.Value is { } link)
            {
                view.CopyField(link, clamp: true, label: "Link");
            }
        });
        Dialog(view, Menu.Delete, "Delete this errand?", "What was found, the pages that were read and the shared replay go away for good.", view =>
            view.Row(["justify-end gap-2"], content: view =>
            {
                view.Button([Button.SecondaryMd, "rounded-full"], "Keep it", onClick: async () => _menu.Value = Menu.None);
                view.Button([Button.DestructiveMd, "rounded-full"], "Delete", onClick: async () =>
                {
                    await DeleteAsync();
                    _menu.Value = Menu.None;
                });
            }));
        Dialog(view, Menu.DeleteAll, "Delete all your data?", "Every errand you sent, the pages that were read and the shared replays go away for good.", view =>
            view.Row(["justify-end gap-2"], content: view =>
            {
                view.Button([Button.SecondaryMd, "rounded-full"], "Keep them", onClick: async () => _menu.Value = Menu.Mine);
                view.Button([Button.DestructiveMd, "rounded-full"], "Delete everything", onClick: async () =>
                {
                    await DeleteAllAsync();
                    _menu.Value = Menu.None;
                });
            }));
        Dialog(view, Menu.Mine, "Your errands", $"Only you see this list. An errand is deleted {Limits.DaysKept} days after it was sent.", view =>
            view.Column(["gap-1"], content: view =>
            {
                foreach (var mine in Kept)
                {
                    view.Button([Button.GhostMd, "h-auto w-full justify-start rounded-xl px-3 py-2.5 text-left"], key: mine.Room, onClick: () => ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = mine.Room })), content: view => view.Column(["min-w-0 items-start gap-0"], content: view =>
                    {
                        view.Text(["text-base leading-snug font-semibold whitespace-normal"], mine.Title);
                        view.Text(["text-sm text-muted-foreground"], When(DateTimeOffset.FromUnixTimeMilliseconds(mine.SentAt)));
                    }));
                }

                view.Button([Button.OutlineErrorSm, "mt-2 self-start rounded-full"], "Delete my data", key: "all", icon: "trash-2", onClick: async () => _menu.Value = Menu.DeleteAll);
            }));
    }

    private void Dialog(UIView view, Menu menu, string title, string description, Action<UIView> content) =>
        view.Dialog(contentStyle: ["default", "max-w-md rounded-3xl"], key: $"menu-{menu}", title: title, description: description, open: _menu.Value == menu, onOpenChange: async open => _menu.Value = open ? menu : Menu.None, content: view =>
        {
            if (_menu.Value == menu)
            {
                content(view);
            }
        });
}
