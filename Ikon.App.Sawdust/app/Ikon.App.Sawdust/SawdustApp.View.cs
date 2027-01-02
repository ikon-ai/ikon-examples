public partial class SawdustApp
{
    // As in frontend-node/src/lib/sawdust/pieces.ts
    private static readonly string[] Paints = ["#D9412B", "#EBB43A", "#2F5FA8", "#3F7D58", "#2B2826"];
    private static readonly string[] Ideas = ["Sixty green stools for Café Linden by Friday", "The paint booth is down for three hours", "What will be late?"];

    private readonly ClientReactive<bool> _menuOpen = new(false);

    // The dialog that a line of the menu opened: "about", "over" or "delete"
    private readonly ClientReactive<string> _dialog = new("");

    private void Render(UIView view)
    {
        if (Room.Length == 0)
        {
            return;
        }

        var factory = _factory.Value;

        if (OnWall)
        {
            Wall(view, factory);
            return;
        }

        view.Box(["flex h-dvh w-full flex-col overflow-hidden bg-background text-foreground lg:flex-row landscape:max-lg:flex-row"], content: view =>
        {
            view.Box(["relative h-[36dvh] shrink-0 lg:h-auto lg:min-w-0 lg:flex-1 landscape:max-lg:h-auto landscape:max-lg:min-w-0 landscape:max-lg:flex-1"], key: "floor", content: view =>
            {
                view.Floor(factory, _speed.Value);
                view.Row(["absolute inset-x-0 top-0 items-start justify-between p-3 md:p-6"], key: "top", content: view =>
                {
                    Time(view, factory, "text-2xl md:text-4xl");
                    Pace(view);
                });
            });
            view.Column(["min-h-0 flex-1 bg-card lg:w-[420px] lg:flex-none landscape:max-lg:w-[46%] landscape:max-lg:flex-none"], key: "side", content: view =>
            {
                view.Column(["min-h-0 flex-1 gap-5 overflow-y-auto p-4 md:p-6"], key: "books", content: view =>
                {
                    Offer(view, _purchase, "purchase");
                    Offer(view, _proposal, "plan");
                    Planning(view);
                    OrderList(view, factory);
                    Shelf(view, factory);
                    Diary(view, factory);
                });
                Desk(view);
            });
            Dialogs(view);
        });
    }

    private void Dialogs(UIView view)
    {
        Func<bool, Task> onOpenChange = async open => _dialog.Value = open ? _dialog.Value : "";

        view.Dialog(key: "about", open: _dialog.Value == "about", onOpenChange: onOpenChange, title: "About Sawdust", content: view => view.Column(["gap-3 text-sm"], content: view =>
        {
            view.Text(["block"], "A pretend workshop that you run by talking. Nothing here is bought or made.");
            view.Text(["block"], "What you say or type goes to Google's Gemini, which answers. When you speak, Groq's Whisper writes it down, and Microsoft's Azure speech reads the answer aloud. A customer's name and the planner's sentence are checked by OpenAI's moderation before the others in the workshop see them, and Gemini reads the name once more. None of them train on it. Groq, Microsoft and OpenAI keep nothing, and Google keeps what its safety systems flag for up to 90 days.");
            view.Text(["block"], $"Everybody who has this page's link sees the workshop and can change it. It is kept until the person who started it deletes it, or {Limits.DaysKept} days after it was last open. What you said to the desk is not kept.");
            view.Text(["block text-muted-foreground"], $"Each day the desk takes {Limits.Most(Costly.Desk)} requests from you, and the planner plans {Limits.Most(Costly.Plan)} times for you.");
            view.OnlyHumansAct(view => view.AlertDialog(title: "Delete your data?", description: "Every workshop that you started is deleted for good, for everybody in it.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true, onAction: DeleteMineAsync, key: "erase",
                trigger: view => view.Button([Button.OutlineErrorSm], "Delete my data")));
        }));

        view.AlertDialog(key: "over", open: _dialog.Value == "over", onOpenChange: onOpenChange, title: "Start over?", description: "The orders and the stock of everybody in this workshop go back to the beginning. You can undo it until somebody changes something.",
            cancelLabel: "Cancel", actionLabel: "Start over", onAction: async () => StartOver());

        view.OnlyHumansAct(view => view.AlertDialog(key: "delete", open: _dialog.Value == "delete", onOpenChange: onOpenChange, title: "Delete this workshop?", description: "It is deleted for good, for everybody in it.",
            cancelLabel: "Cancel", actionLabel: "Delete", destructive: true, onAction: DeleteWorkshopAsync));
    }

    private static void Time(UIView view, Factory factory, string size) =>
        view.Column(["gap-0"], key: "time", content: view =>
        {
            view.Heading(["text-sm font-semibold text-muted-foreground"], text: "Sawdust", level: 1);
            view.Text([$"block font-semibold tabular-nums tracking-tight {size}"], Clock.Text(factory.Now));
        });

    private void Pace(UIView view) =>
        view.Row(["items-center gap-1"], key: "pace", content: view =>
        {
            var isStill = _speed.Value == 0;
            view.Button([Button.GhostSm], key: "play", ariaLabel: isStill ? "Start the workshop" : "Stop the workshop", onClick: async () => _speed.Value = isStill ? 1 : 0, content: view => view.Icon(["size-4"], name: isStill ? "play" : "pause"));
            view.Button([Button.GhostSm, _speed.Value > 1 ? "bg-foreground text-background hover:bg-foreground hover:text-background" : ""], key: "fast", ariaLabel: "Ten times faster", props: new Dictionary<string, object> { ["aria-pressed"] = _speed.Value > 1 },
                onClick: async () => _speed.Value = _speed.Value > 1 ? 1 : 10, content: view => view.Icon(["size-4"], name: "fast-forward"));
            view.DropdownMenu(key: "more", open: _menuOpen.Value, onOpenChange: async open => _menuOpen.Value = open, align: Align.End, contentStyle: [Menu.Content], trigger: view => view.Button([Button.GhostSm], key: "open", ariaLabel: "More", content: view => view.Icon(["size-4"], name: "ellipsis")), content: view =>
            {
                MenuItem(view, "Open a wall screen", async () => await ClientFunctions.OpenExternalUrlAsync(app.JoinUrl(new { room = Room, wall = 1 })));
                MenuItem(view, "Start over", async () => _dialog.Value = "over");

                if (_owner.Value is { } owner && owner == ReactiveScope.UserId)
                {
                    MenuItem(view, "Delete this workshop", async () => _dialog.Value = "delete");
                }

                MenuItem(view, "About Sawdust", async () => _dialog.Value = "about");
            });
        });

    private void MenuItem(IView menu, string text, Func<Task> onClick) =>
        menu.Button([Menu.Item], text: text, key: text, onClick: async () =>
        {
            _menuOpen.Value = false;
            await onClick();
        });

    private void Planning(UIView view)
    {
        if (_planning.Value && _proposal.Value == null)
        {
            view.Row(["items-center gap-2 text-sm text-muted-foreground"], key: "planning", content: view =>
            {
                view.Icon(["size-4 animate-spin"], name: "loader-circle");
                view.Text([], "The planner is looking for a better plan");
            });
        }
    }

    private void Offer(UIView view, Reactive<Proposal?> place, string key)
    {
        if (place.Value is not { } proposal)
        {
            return;
        }

        view.Column(["gap-3 rounded-2xl bg-muted p-5"], key: key, content: view =>
        {
            view.Text(["block text-base font-medium"], proposal.Why);

            if (proposal.After.Minutes < proposal.Before.Minutes)
            {
                view.Text(["block text-sm text-muted-foreground"], $"Late orders now: {proposal.Before.Orders}. With this plan: {(proposal.After.Orders == 0 ? "none" : proposal.After.Orders)}");
            }

            if (proposal.Purchases.Count > 0 && key == "plan")
            {
                view.Text(["block text-sm text-muted-foreground"], $"Buys {string.Join(", ", proposal.Purchases.Select(p => Names.Of(p.Material, p.Amount)))}");
            }

            view.Row(["gap-2"], content: view =>
            {
                view.Button([Button.PrimaryMd], key == "purchase" ? "Buy" : "Use plan", key: "yes", onClick: async () => Approve(place));
                view.Button([Button.GhostMd], "No", key: "no", onClick: async () => place.Value = null);
            });
        });
    }

    private void OrderList(UIView view, Factory factory) =>
        view.Column(["gap-1"], key: "orders", content: view =>
        {
            foreach (var order in factory.Orders.OrderBy(o => !o.IsOpen))
            {
                OrderRow(view, order, isLarge: false);
            }
        });

    private void OrderRow(UIView view, Order order, bool isLarge)
    {
        var late = order.IsOpen ? Rules.LateBy(order, _ready.Value.GetValueOrDefault(order.Number)) : 0;
        var share = order.Quantity == 0 ? 0 : 100.0 * order.Packed / order.Quantity;

        view.Column(["gap-1.5", isLarge ? "py-3" : "py-2", order.IsOpen ? "" : "opacity-60"], key: $"order-{order.Number}", content: view =>
        {
            view.Row(["items-baseline justify-between gap-3"], content: view =>
            {
                view.Text(["min-w-0 truncate font-semibold", isLarge ? "text-2xl" : "text-base"], order.Customer);
                view.Text(["shrink-0 tabular-nums", isLarge ? "text-xl" : "text-sm", late == 0 ? "text-muted-foreground" : "font-semibold text-destructive"],
                    !order.IsOpen ? "Packed" : late switch
                    {
                        null => "Lacks material",
                        0 => Clock.Text(_ready.Value[order.Number]!.Value),
                        { } minutes => $"{Clock.Length(minutes)} late",
                    });
            });
            view.Box(["h-1.5 w-full overflow-hidden rounded-full bg-muted"], content: view =>
                view.Box([$"h-full rounded-full bg-[{Paints[(int)order.Paint]}] w-[{share.ToString("0.#", CultureInfo.InvariantCulture)}%] transition-[width] duration-700"]));
            view.Text(["block text-muted-foreground", isLarge ? "text-lg" : "text-sm"], $"{Names.Of(order)}, {order.Packed} packed");
        });
    }

    private static void Shelf(UIView view, Factory factory)
    {
        var missing = Simulation.Short(factory);

        view.Row(["flex-wrap gap-x-5 gap-y-1 border-t border-border pt-4"], key: "shelf", content: view =>
        {
            foreach (var material in Enum.GetValues<Material>())
            {
                view.Text(["text-sm tabular-nums", missing.ContainsKey(material) ? "font-semibold text-destructive" : "text-muted-foreground"], Names.Of(material, factory.Stock[material]), key: $"{material}");
            }
        });
    }

    private void Diary(UIView view, Factory factory) =>
        view.Column(["gap-1 border-t border-border pt-4"], key: "diary", content: view =>
        {
            foreach (var entry in factory.Diary.Reverse().Take(8))
            {
                view.Text(["block text-sm text-muted-foreground"], $"{Clock.Text(entry.At)}  {entry.Text}");
            }
        });

    private void Desk(UIView view) =>
        view.Column(["shrink-0 gap-3 border-t border-border p-3 md:p-4"], key: "desk", content: view =>
        {
            if (_problem.Value is { } problem)
            {
                view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null, key: "problem");
            }

            if (_exchange.Value is { } exchange)
            {
                view.Column(["gap-1"], key: "exchange", props: new Dictionary<string, object> { ["aria-live"] = "polite" }, content: view =>
                {
                    view.Text(["block text-sm text-muted-foreground"], exchange.Asked);

                    if (exchange.Answer is { } answer)
                    {
                        view.Row(["items-start justify-between gap-2"], content: view =>
                        {
                            view.Text(["block text-lg font-medium leading-snug"], answer);

                            if (_latest.Value?.Request == exchange.Request)
                            {
                                view.Button([Button.GhostSm, "shrink-0"], "Undo", key: "undo", onClick: async () => Undo(exchange.Request));
                            }
                        });
                    }
                    else
                    {
                        view.Icon(["size-4 animate-spin text-muted-foreground"], name: "loader-circle");
                    }
                });
            }
            else
            {
                view.Row(["gap-2 overflow-x-auto [scrollbar-width:none]"], key: "ideas", props: new Dictionary<string, object> { ["data-scroll-fade"] = "clear" }, content: view =>
                {
                    foreach (var idea in Ideas)
                    {
                        view.Button([Button.OutlineSm, "shrink-0"], idea, key: idea, onClick: async () => await AskAsync(idea));
                    }
                });
            }

            // A press that was counted keeps its bar until the words have come
            if (_enoughOn.Value == Today && !_heard.Value && _exchange.Value is not { Answer: null })
            {
                view.Text(["block text-sm text-muted-foreground"], Limits.WhyNot(Costly.Desk, Limits.Most(Costly.Desk) + 1)!, key: "enough");
                return;
            }

            view.Composer(["default", "rounded-3xl"], key: "talk", placeholder: "Tell the desk", ariaLabel: "Tell the desk", maxRows: 3, busy: _exchange.Value is { Answer: null },
                onCaptureStart: async _ =>
                {
                    Audio.Stop(MediaTargets.To([ReactiveScope.ClientId]), "speech");
                    await HearAsync();
                },
                onSubmit: async words => await AskAsync(words), onTalk: AskSpokenAsync);
        });

    private void Wall(UIView view, Factory factory) =>
        view.Box(["flex h-dvh w-full flex-col overflow-hidden bg-background text-foreground"], content: view =>
        {
            view.Box(["relative min-h-0 flex-1"], key: "floor", content: view =>
            {
                view.Floor(factory, _speed.Value);
                view.Row(["absolute inset-x-0 top-0 items-start justify-between gap-6 p-8"], key: "top", content: view =>
                {
                    Time(view, factory, "text-6xl");

                    if (_proposal.Value is { } proposal)
                    {
                        view.Text(["block max-w-xl text-right text-2xl font-medium"], proposal.Why);
                    }
                    else if (!factory.Diary.IsEmpty)
                    {
                        view.Text(["block max-w-xl text-right text-2xl text-muted-foreground"], factory.Diary[^1].Text);
                    }
                });
            });
            view.Box(["grid shrink-0 grid-cols-2 gap-x-10 bg-card px-8 py-4 xl:grid-cols-3"], key: "orders", content: view =>
            {
                foreach (var order in factory.Orders.OrderBy(o => !o.IsOpen).Take(6))
                {
                    OrderRow(view, order, isLarge: true);
                }
            });
        });
}
