public partial class ShortlistApp
{
    private const string Quiet = "h-9 rounded-md px-3 text-[13px] font-medium text-muted-foreground hover:bg-muted hover:text-foreground";
    private const string Solid = "h-9 min-h-0 shrink-0 gap-2 rounded-md px-3.5 text-[13px] font-semibold";
    private const string Small = "text-[12.5px] leading-relaxed text-muted-foreground";

    /// <summary>One line of the dialog in which a person says what they need. Everything is text until it is confirmed.</summary>
    private sealed record Row(string Text, Kind Kind, int Weight, bool IsMust, string Unit, string Limit);

    private readonly ClientReactive<bool> _isAbout = new(false);
    private readonly ClientReactive<bool> _isPasting = new(false);
    private readonly ClientReactive<string> _pasteName = new("");
    private readonly ClientReactive<string> _pasteText = new("");
    private readonly ClientReactive<bool> _isQuestions = new(false);
    private readonly ClientReactive<bool> _isMicBlocked = new(false);
    private readonly ClientReactive<bool> _isHearing = new(false);
    private readonly ClientReactive<bool> _isDrafting = new(false);

    // The dialog "What you need": its lines, the terms, and the request that a draft is made from
    private readonly ClientReactive<bool> _isNeeds = new(false);
    private readonly ClientReactive<IReadOnlyList<Row>> _needs = new([]);
    private readonly ClientReactive<bool> _isDrafted = new(false);
    private readonly ClientReactive<string> _request = new("");
    private readonly ClientReactive<string> _quantity = new("1");
    private readonly ClientReactive<string> _months = new("36");
    private readonly ClientReactive<string> _currency = new("EUR");
    private readonly ClientReactive<string> _vat = new("");

    // The currency that the price limits of the dialog are written in. When the person picks another, the limits are converted and shown before anything is saved
    private readonly ClientReactive<string> _limitCurrency = new("EUR");

    // The person has not signed in, so their offers belong to this browser
    private readonly ClientReactive<bool> _isGuest = new(false);

    // Whether the link shows the offers' names. They are left out when they did not pass their check
    private readonly Reactive<bool> _isNamed = new(true);

    // What a feedback screenshot paints over and an agent that reads the page does not get: the person's requirements, a pasted offer and the questions (the board marks its own parts in board.tsx)
    private static readonly Dictionary<string, object> Private = new() { [UIViewNode.PrivateProp] = "1" };

    /// <summary>The table that this page shows, under its own weights where it has any.</summary>
    private Drawn? Shown()
    {
        var drawn = _view.Value switch
        {
            "mine" => _mine.Value,
            "link" => _linked.Value?.Drawn,
            _ => _samples.IsCompletedSuccessfully ? _samples.Result.Drawn : null,
        };

        return drawn != null && _view.Value != "mine" && _weights.Value is { } weights ? drawn with { Table = drawn.Table.Weighed(weights) } : drawn;
    }

    private static string Summary(Table table)
    {
        var name = table.Offers.ToDictionary(o => o.Id, o => o.Name, StringComparer.Ordinal);
        var standings = table.Ranking.Standings.Select(s => s.Out == OutWhy.Unread ? $"{name[s.Offer]}: not compared yet" : s.Out == OutWhy.TwoReadings ? $"{name[s.Offer]}: choose a reading to rank this offer" : s.IsOut ? $"{name[s.Offer]}: out" : $"{name[s.Offer]}: {Scoring.Shown(s.Total)} points, rank {s.Rank}");
        return string.Join("\n", standings.Prepend(table.Ranking.Verdict.Winner.Length > 0 ? $"{name[table.Ranking.Verdict.Winner]} wins by {Scoring.Shown(table.Ranking.Verdict.Margin)} points" : "No winner"));
    }

    private void Render(UIView view)
    {
        var (shown, open, kind) = (Shown(), _open.Value, _view.Value);
        var isLink = kind == "link";
        var state = isLink ? _missing.Value is { } missing ? missing.IsFailed ? "failed" : "gone" : shown == null ? "opening" : ""
            : kind == "mine" ? _mineState.Value is "failed" ? "unread" : _mineState.Value
            : "";

        view.ShortlistBoard(
            new BoardProps(
                Table: shown?.Json ?? "",
                Ranking: shown == null ? "" : JsonSerializer.Serialize(shown.Table.Ranking, Stored.Json),
                Weights: shown == null ? [] : [.. shown.Table.Requirements.Select(r => r.Weight)],
                View: kind,
                HasMine: _offers.Value.Count > 0 || (_mine.Value?.Table.Requirements.Count ?? 0) > 0 || _mineState.Value == "failed",
                DocId: isLink ? "" : open?.Id ?? "",
                DocName: isLink ? "" : open?.Name ?? "",
                DocPages: isLink ? 0 : open?.Pages ?? 0,
                Doc: isLink ? "" : open?.Json ?? "",
                Reading: kind == "mine" ? _reading.Value : [],
                Adding: _adding.Value ?? "",
                State: state,
                Summary: shown == null ? "" : Summary(shown.Table)),
            onWeight: SetWeightAsync,
            onOffer: OpenOfferAsync,
            onView: SetViewAsync,
            onPick: PickAsync,
            content: view =>
            {
                Header(view, kind);
                OfferTools(view, kind, open);
                Under(view, kind, shown);
                Start(view, kind);
                Problem(view);
            });

        NeedsDialog(view);
        PasteDialog(view);
        QuestionsDialog(view);
        AboutDialog(view);
    }

    /// <summary>What went wrong, over the top of the page.</summary>
    private void Problem(UIView view) => view.Box([_problem.Value == null ? "hidden" : "w-full overflow-hidden rounded-lg bg-card shadow-lg"], key: "problem", content: view =>
    {
        if (_problem.Value is { } problem)
        {
            view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null, key: "alert");
        }
    });

    /// <summary>The right end of the top bar.</summary>
    private void Header(UIView view, string kind) => view.Row(["flex-wrap items-center justify-end gap-1"], key: "header", content: view =>
    {
        if (kind == "link")
        {
            if (_missing.Value is { IsFailed: true, Id.Length: > 0 } failed)
            {
                view.Button([Button.GhostSm, Quiet], "Try again", key: "again", onClick: async () => await OpenLinkAsync(ReactiveScope.ClientId, ReactiveScope.UserId, failed.Id, failed.Proposed));
            }

            if (_linked.Value is { IsMine: true, IsProposal: true })
            {
                view.Button([Button.OutlineSm, Solid], "Use these weights", key: "use", onClick: UseProposalAsync);
            }

            view.Button([Button.PrimarySm, Solid], _linked.Value is { IsMine: true } ? "Back to your comparison" : "Compare your own offers", key: "home", onClick: async () => await ClientFunctions.NavigateToAsync(app.JoinUrl(new { })));
            return;
        }

        view.Button([Button.GhostSm, Quiet, "max-sm:px-2"], key: "about", ariaLabel: "About", onClick: async () => _isAbout.Value = true, content: view =>
        {
            view.Icon(["size-4 sm:hidden"], name: "info");
            view.Text(["max-sm:hidden"], text: "About");
        });

        if (kind != "mine")
        {
            view.Button([Button.PrimarySm, Solid], "Compare your own", key: "own", onClick: () => SetViewAsync("mine"));
            return;
        }

        var whyNotNeeds = _mineState.Value == "failed" ? "Your comparison can't be read right now. Press \u201CTry again\u201D first." : _mineState.Value.Length > 0 ? "Your comparison is still being read." : null;
        view.Button([Button.GhostSm, Quiet, "max-sm:px-2"], key: "needs", ariaLabel: "What you need", disabled: whyNotNeeds != null, disabledReason: whyNotNeeds, onClick: async () => OpenNeeds(), content: view =>
        {
            view.Icon(["size-4"], name: "list-checks");
            view.Text(["max-sm:hidden"], text: "What you need");
        });

        var whyNot = WhyNotAdd();
        view.Button([Button.GhostSm, Quiet, "max-sm:px-2"], key: "paste", ariaLabel: "Paste an offer", disabled: whyNot != null, disabledReason: whyNot, onClick: async () => _isPasting.Value = true, content: view =>
        {
            view.Icon(["size-4"], name: "clipboard");
            view.Text(["max-sm:hidden"], text: "Paste");
        });
        AddButton(view, [Button.OutlineSm, Solid, "max-sm:w-9 max-sm:px-0"], "add");

        var whyNotCompare = WhyNotCompare();
        view.Button([Button.PrimarySm, Solid], key: "compare", disabled: whyNotCompare != null, disabledReason: whyNotCompare, onClick: CompareAsync, content: view =>
        {
            view.Icon(["size-4"], name: "scan-search");
            view.Text(text: "Compare");
        });
    });

    private void AddButton(UIView view, string[] style, string key) =>
        view.FileUpload(style, accept: Kinds, maxFileSize: LargestFile, key: key, ariaLabel: "Add an offer",
            onValidationError: async _ => _problem.Value = $"Choose a PDF, a Word file (.docx) or a text file of at most {LargestFile / 1024 / 1024} MB.",
            onUploadStart: UploadStartAsync, onUploadComplete: UploadCompleteAsync, onUploadError: async _ => UploadFailed("The file didn't arrive. Try again."),
            content: view =>
            {
                view.Icon(["size-4"], name: "plus");
                view.Text([key == "add" ? "max-sm:sr-only" : ""], text: "Add an offer");
            });

    /// <summary>Beside the name of the open offer.</summary>
    private void OfferTools(UIView view, string kind, Open? open) => view.Row(["items-center justify-end gap-2"], key: "offer-tools", content: view =>
    {
        if (kind == "mine" && open != null && _offers.Value.Any(o => o.Id == open.Id))
        {
            view.AlertDialog(title: $"Delete “{open.Name}”?", description: "This deletes the offer, what was found in it, and your link if you shared the table. You can't undo it.", cancelLabel: "Cancel", actionLabel: "Delete",
                destructive: true, onAction: () => DeleteOfferAsync(open.Id), key: $"delete-{open.Id}",
                trigger: view => view.Button([Button.GhostSm, Quiet, "h-8 px-2"], ariaLabel: "Delete this offer", content: view => view.Icon(["size-4"], name: "trash-2")));
        }
    });

    /// <summary>Under the table: what can be done with it, and what it is not.</summary>
    private void Under(UIView view, string kind, Drawn? shown) => view.Column(["gap-3"], key: "under", content: view =>
    {
        if (shown == null)
        {
            return;
        }

        if (kind == "link")
        {
            if (_linked.Value is { } linked)
            {
                view.Text([Small], linked.IsMine
                    ? "This is what people with your link see: the table, the scores and the quoted words. They can move the weights on their own page and send you a link with theirs."
                    : "Somebody shared this comparison with you. You see the quoted words, but not the offers they come from. Move the weights to see how the ranking changes for you. Nothing you do here changes theirs.");

                if (linked.IsStale)
                {
                    view.Text([Small], "The weights in this link were set for an earlier version of the table, so they are not shown: the requirements have changed since.", key: "stale");
                }

                if (_weights.Value is { } weights)
                {
                    view.CopyField(app.JoinUrl(new { board = linked.Id, w = Proposal.Write(weights, linked.Drawn.Table.Requirements.Select(r => r.Id)) }), style: ["default", "w-full"]);
                    view.Text([Small], "A link to this table with your weights. Send it back to propose them.", key: "propose");
                }
            }

            return;
        }

        if (kind == "sample")
        {
            view.Text([Small], "Three offers from invented companies, compared for a request for 40 laptops with three years of support. Move a weight. Press a cell to see the words it is based on. Not procurement or legal advice.");
            return;
        }

        if (_isUnsaved.Value)
        {
            view.Row(["items-center gap-2"], key: "unsaved", content: view =>
            {
                view.Text([Small], "Your last changes couldn't be saved.");
                view.Button([Button.GhostSm, Quiet, "h-8"], "Try again", key: "save-again", onClick: async () => SaveAgain());
            });
        }

        var hasGaps = shown.Table.Cells.SelectMany(c => c).Any(c => c.State == State.NotStated);
        var whyNotShare = WhyNotShare();
        var isEmpty = shown.Table.Requirements.Count == 0 || shown.Table.Offers.Count == 0;

        // An empty table has nothing to ask about or to share. A link that is still shared can be stopped from here all the same
        if (isEmpty && _link.Value == null)
        {
            return;
        }

        view.Row(["flex-wrap items-center gap-1"], key: "tools", content: view =>
        {
            if (isEmpty)
            {
                view.Button([Button.GhostSm, Quiet, "gap-2 pl-2"], key: "unshare", onClick: UnshareAsync, content: view =>
                {
                    view.Icon(["size-4"], name: "link-2-off");
                    view.Text(text: "Stop sharing");
                });
                return;
            }

            view.Button([Button.GhostSm, Quiet, "gap-2 pl-2"], key: "questions", disabled: !hasGaps || _isAsking.Value, disabledReason: hasGaps ? "The questions are being written" : "No cell says \u201CNot stated\u201D",
                onClick: async () =>
                {
                    if (_asked.Value != null)
                    {
                        _isQuestions.Value = true;
                    }
                    else
                    {
                        await AskAsync();
                    }
                }, content: view =>
                {
                    view.Icon(["size-4"], name: "mail-question");
                    view.Text(text: _isAsking.Value ? "Writing questions" : "Questions for suppliers");
                });
            view.Button([Button.GhostSm, Quiet, "gap-2 pl-2"], key: "share", disabled: whyNotShare != null, disabledReason: whyNotShare, onClick: ShareAsync, content: view =>
            {
                view.Icon(["size-4"], name: "link-2");
                view.Text(text: _link.Value == null ? "Share by link" : "Update the link");
            });

            if (_link.Value != null)
            {
                view.Button([Button.GhostSm, Quiet, "gap-2 pl-2"], key: "unshare", onClick: UnshareAsync, content: view =>
                {
                    view.Icon(["size-4"], name: "link-2-off");
                    view.Text(text: "Stop sharing");
                });
            }
        });

        if (_link.Value is { } link)
        {
            var when = link.MadeAt.ToString("d MMM yyyy HH:mm", CultureInfo.InvariantCulture);
            view.CopyField(app.JoinUrl(new { board = link.Id }), style: ["default", "w-full"]);
            view.Text([Small], _isNamed.Value
                ? $"Anybody with this link sees the table as it was on {when} UTC: requirements, scores and the quoted words. Nobody gets the offers. Press \u201CUpdate the link\u201D after a change."
                : $"Anybody with this link sees the table as it was on {when} UTC: requirements, scores and the quoted words. The offers are called A, B, C, because their names could not be checked. Nobody gets the offers.", key: "link-note");
        }

        view.Text([Small], "The AI only finds the words. Code proves each quote, reads each number and does the sums. Code can't tell whether a quote really means what the cell says, so press a cell and read the quote. Not procurement or legal advice.", key: "note");
    });

    /// <summary>What an empty comparison of one's own offers to begin with.</summary>
    private void Start(UIView view, string kind) => view.Row(["flex-wrap items-center justify-center gap-2"], key: "start", content: view =>
    {
        if (kind != "mine")
        {
            return;
        }

        if (_mineState.Value == "failed")
        {
            view.Button([Button.OutlineSm, Solid], "Try again", key: "load-again", onClick: async () => await LoadMineAsync(ReactiveScope.UserId));
            return;
        }

        view.Button([Button.OutlineSm, Solid], key: "start-needs", onClick: async () => OpenNeeds(), content: view =>
        {
            view.Icon(["size-4"], name: "list-checks");
            view.Text(text: "Say what you need");
        });
        AddButton(view, [Button.OutlineSm, Solid], "start-add");
    });

    // What the dialog was opened on. When another page has changed the requirements meanwhile, saving would undo that change, so it is refused
    private readonly ClientReactive<Board?> _needsFrom = new(null);

    private void OpenNeeds()
    {
        // The empty board that is in memory before the person's own has been read is not theirs, and saving it would write over theirs
        if (_mineState.Value.Length > 0)
        {
            throw new UserException("Your comparison has not been read yet. Try again in a moment.");
        }

        var board = BoardNow();
        _needsFrom.Value = board;
        _needs.Value = [.. board.Requirements.Select(r => new Row(r.Text, r.Kind, r.Weight, r.IsMust, r.Unit, r.Limit?.ToString("0.##", CultureInfo.InvariantCulture) ?? ""))];
        _quantity.Value = board.Terms.Quantity.ToString(CultureInfo.InvariantCulture);
        _months.Value = board.Terms.Months.ToString(CultureInfo.InvariantCulture);
        _currency.Value = board.Terms.Currency;
        _limitCurrency.Value = board.Terms.Currency;
        _vat.Value = board.Terms.VatPercent?.ToString("0.##", CultureInfo.InvariantCulture) ?? "";
        _isDrafted.Value = false;
        _isNeeds.Value = true;
    }

    private void SetRow(int index, Func<Row, Row> change) => _needs.Value = [.. _needs.Value.Select((row, i) => i == index ? change(row) : row)];

    private static decimal? Number(string written) => Numbers.Readings(written.Trim()) is [var only] ? only : null;

    private void SaveNeeds()
    {
        var (rows, now) = (_needs.Value, BoardNow());

        if (_needsFrom.Value is not { } from || !from.Requirements.SequenceEqual(now.Requirements) || from.Terms != now.Terms)
        {
            OpenNeeds();
            throw new UserException("Your requirements were changed on another page while this was open. They are shown as they are now: make your change again.");
        }

        // What is wrong is said on the page and not thrown: the message of a refused press goes to the platform's log, and the log holds no word that a person typed
        if (rows.Any(r => r.Text.Trim().Length > 0 && r.IsMust && r.Kind is Kind.Lower or Kind.Higher or Kind.Price && r.Limit.Trim().Length > 0 && Number(r.Limit) == null))
        {
            _problem.Value = "A limit is not a number that can be read one way. Write it without a mark for thousands: 1200, or 1200.50.";
            return;
        }

        if (Numbers.Whole(_quantity.Value, Terms.MostQuantity) is not { } quantity)
        {
            _problem.Value = $"Write the units as one whole number from 1 to {Terms.MostQuantity}, without a mark for thousands: 1200.";
            return;
        }

        if (Numbers.Whole(_months.Value, Terms.MostMonths) is not { } months)
        {
            _problem.Value = $"Write the months as one whole number from 1 to {Terms.MostMonths}: 36 for three years.";
            return;
        }

        var typedVat = _vat.Value.Trim().TrimEnd('%').Trim();
        decimal? vat = typedVat.Length == 0 ? null : Number(typedVat);

        if (typedVat.Length > 0 && vat is not (>= 0m and <= 50m))
        {
            _problem.Value = "Write your VAT rate as a number from 0 to 50, such as 24 or 25.5, or leave it empty.";
            return;
        }

        // A limit on the price is an amount in the comparison's currency. In another currency it is another amount, so it is converted and shown before it is saved
        if (_currency.Value != _limitCurrency.Value && rows.Any(r => r.Kind == Kind.Price && r.IsMust && Number(r.Limit) != null))
        {
            var (before, after) = (_limitCurrency.Value, _currency.Value);
            _needs.Value = [.. rows.Select(r => r.Kind == Kind.Price && r.IsMust && Number(r.Limit) is { } limit && Rates.Convert(limit, before, after) is { } converted
                ? r with { Limit = converted.ToString("0.##", CultureInfo.InvariantCulture) }
                : r)];
            _limitCurrency.Value = after;
            _problem.Value = $"The limit on the price was in {before}. It is now shown in {after}, converted at the {Rates.Named}. Check it, then save.";
            return;
        }

        _limitCurrency.Value = _currency.Value;
        SetNeeds([.. rows.Select(r => Requirements.Tidy(r.Text, r.Kind, r.Weight, r.IsMust, r.Unit, Number(r.Limit))).Where(r => r != null).Select(r => r!)], new Terms(quantity, months, _currency.Value, vat));
        _isNeeds.Value = false;
    }

    private async Task DraftNeedsAsync()
    {
        var (client, userId, since) = (ReactiveScope.ClientId, ReactiveScope.UserId, DateTimeOffset.UtcNow);

        if (_isDrafting.Value)
        {
            return;
        }

        _isDrafting.Value = true;

        try
        {
            var drafted = await DraftAsync(userId, _request.Value);

            // A draft that was asked for before the person deleted their data, or for a dialog that has closed, is dropped
            if (app.Clients[client] == null || _keeping.IsForgottenSince(userId, since) || !_isNeeds.ValueFor(client))
            {
                return;
            }

            // A limit that the model wrote in a way that reads two ways ("50,000") is shown as it wrote it. Saving asks the person to write it plainly, so it is never dropped without a word
            _needs.SetFor(client, [.. drafted.Requirements.Select(r => new Row(r.Text, r.Kind, r.Weight, r.IsMust, r.Unit, r.Limit?.ToString("0.##", CultureInfo.InvariantCulture) ?? drafted.Unclear.GetValueOrDefault(r.Id, "")))]);

            // What the person typed stays as they typed it when the draft names no number
            if (drafted.Quantity is { } units)
            {
                _quantity.SetFor(client, units.ToString(CultureInfo.InvariantCulture));
            }

            if (drafted.Months is { } term)
            {
                _months.SetFor(client, term.ToString(CultureInfo.InvariantCulture));
            }

            _isDrafted.SetFor(client, true);
        }
        finally
        {
            if (app.Clients[client] != null)
            {
                _isDrafting.SetFor(client, false);
            }
        }
    }

    private static readonly IReadOnlyList<SelectOption> KindOptions =
    [
        new(nameof(Kind.Price), "Price, lowest is best"), new(nameof(Kind.Lower), "Number, less is better"), new(nameof(Kind.Higher), "Number, more is better"), new(nameof(Kind.YesNo), "Yes or no"),
        new(nameof(Kind.Date), "Date, earlier is better"),
    ];

    private static readonly IReadOnlyList<SelectOption> WeightOptions = [.. Enumerable.Range(0, Requirements.MostWeight + 1).Select(w => new SelectOption(w.ToString(CultureInfo.InvariantCulture), w == 0 ? "0, not scored" : w.ToString(CultureInfo.InvariantCulture)))];

    private static readonly IReadOnlyList<SelectOption> CurrencyOptions = [.. Rates.PerEuro.Keys.Select(c => new SelectOption(c, c))];

    private void NeedsDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-h-[92dvh] sm:max-w-3xl overflow-y-auto"], title: "What you need", description: "Each line becomes a row of the table. The weight says how much the line counts. An offer that misses a must-have is out.",
            open: _isNeeds.Value, onOpenChange: async open => _isNeeds.Value = open, content: view =>
                view.Column(props: Private, style: ["gap-4"], content: view =>
                {
                    var rows = _needs.Value;

                    if (_isDrafted.Value)
                    {
                        view.Text(["rounded-md bg-muted px-3 py-2 text-[13px]"], "An AI drafted these lines from your words. Read each one, change what is wrong, then save.", key: "drafted");
                    }

                    view.Column(["gap-2"], key: "rows", content: view =>
                    {
                        for (var i = 0; i < rows.Count; i++)
                        {
                            var (index, row) = (i, rows[i]);
                            var isCounted = row.Kind is Kind.Lower or Kind.Higher;
                            view.Column(["gap-2 rounded-lg border border-border bg-card p-3"], key: $"row-{index}", content: view =>
                            {
                                view.Row(["items-end gap-2"], content: view =>
                                {
                                    view.TextField(["default", "min-w-0 flex-1"], value: row.Text, ariaLabel: $"Requirement {index + 1}", placeholder: "Warranty", maxLength: Requirements.LongestText, key: "text",
                                        onValueChange: async v => SetRow(index, r => r with { Text = v }));
                                    view.Button([Button.GhostSm, Quiet, "px-2"], ariaLabel: $"Remove requirement {index + 1}", key: "remove", onClick: async () => _needs.Value = [.. _needs.Value.Where((_, n) => n != index)],
                                        content: view => view.Icon(["size-4"], name: "x"));
                                });
                                view.Row(["flex-wrap items-end gap-2"], content: view =>
                                {
                                    view.Select(["default", "w-52"], options: KindOptions, value: row.Kind.ToString(), ariaLabel: "How it is scored", key: "kind",
                                        onValueChange: async v => SetRow(index, r => r with { Kind = Enum.TryParse<Kind>(v, out var kind) ? kind : r.Kind }));
                                    view.Select(["default", "w-36"], options: WeightOptions, value: row.Weight.ToString(CultureInfo.InvariantCulture), ariaLabel: "Weight", key: "weight",
                                        onValueChange: async v => SetRow(index, r => r with { Weight = int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var weight) ? weight : r.Weight }));

                                    if (isCounted)
                                    {
                                        view.TextField(["default", "w-28"], value: row.Unit, ariaLabel: "Unit", placeholder: "months", maxLength: Requirements.LongestUnit, key: "unit", onValueChange: async v => SetRow(index, r => r with { Unit = v }));
                                    }

                                    view.Switch(["default"], value: row.IsMust, label: "Must-have", key: "must", onValueChange: async v => SetRow(index, r => r with { IsMust = v }));

                                    if (row.IsMust && row.Kind is Kind.Lower or Kind.Higher or Kind.Price)
                                    {
                                        view.TextField(["default", "w-32"], value: row.Limit, ariaLabel: row.Kind == Kind.Higher ? "At least" : "At most", placeholder: row.Kind == Kind.Higher ? "at least" : "at most", maxLength: 14, key: "limit",
                                            onValueChange: async v => SetRow(index, r => r with { Limit = v }));
                                    }
                                });
                            });
                        }

                        if (rows.Count == 0)
                        {
                            view.EmptyState(title: "No lines yet", description: "Add them one by one, or have them drafted from your request below.", icon: "list-checks", key: "none");
                        }
                    });

                    view.Button([Button.OutlineSm, "self-start"], "Add a line", key: "add-row", disabled: rows.Count >= Requirements.Most, disabledReason: $"A table takes {Requirements.Most} requirements",
                        onClick: async () => _needs.Value = [.. _needs.Value, new Row("", rows.Any(r => r.Kind == Kind.Price) ? Kind.YesNo : Kind.Price, 3, false, "", "")]);

                    view.Column(["gap-2 border-t border-border pt-4"], key: "terms", content: view =>
                    {
                        view.Text(["text-[13px] font-semibold"], "How prices are counted");
                        view.Row(["flex-wrap items-end gap-2"], content: view =>
                        {
                            view.TextField(["default", "w-28"], bind: _quantity, label: "Units", maxLength: 7, key: "quantity");
                            view.TextField(["default", "w-28"], bind: _months, label: "Months", maxLength: 3, key: "months");
                            view.Select(["default", "w-28"], options: CurrencyOptions, bind: _currency, label: "Currency", key: "currency");
                            view.TextField(["default", "w-32"], bind: _vat, label: "Your VAT, %", placeholder: "not set", maxLength: 5, key: "vat");
                        });
                        view.Text([Small], $"A price per unit is multiplied by the units, and a yearly price by the number of years. Prices are compared without VAT, in your currency. Other currencies are converted at {Rates.Named}, which are sample figures and not a bank's: for a real decision, use the rate you would pay. Your VAT rate is used only where an offer quotes with VAT and names no rate.");
                    });

                    view.Column(["gap-2 border-t border-border pt-4"], key: "draft", content: view =>
                    {
                        view.Text(["text-[13px] font-semibold"], "Or have the lines drafted");
                        view.TextArea(["default", "min-h-28 text-[14px]"], bind: _request, ariaLabel: "Your request", placeholder: "Paste the request you sent to suppliers, or hold the microphone and say what you need", rows: 5, maxLength: Drafting.LongestRequest, key: "request");
                        view.Row(["flex-wrap items-center gap-2"], content: view =>
                        {
                            // The colours of a press come from the page itself, so they show in the frame of the press
                            view.PushToTalkButton([
                                    "relative flex size-9 shrink-0 cursor-pointer touch-none select-none items-center justify-center rounded-md border border-border text-muted-foreground outline-none transition-all duration-150 hover:bg-muted hover:text-foreground",
                                    "focus-visible:ring-2 focus-visible:ring-foreground disabled:cursor-default disabled:opacity-40",
                                    "data-[ikon-capture-state=pressed]:scale-95 data-[ikon-capture-state=pressed]:bg-foreground data-[ikon-capture-state=pressed]:text-background",
                                    "data-[ikon-capture-state=live]:scale-105 data-[ikon-capture-state=live]:bg-foreground data-[ikon-capture-state=live]:text-background",
                                    "data-[ikon-capture-state=denied]:text-error-primary data-[ikon-capture-state=unavailable]:text-error-primary",
                                ],
                                key: "talk", holdReleaseDelayMs: 250, ariaLabel: "Hold to say what you need", tooltip: "Hold to say what you need", permissionText: "", permissionDeniedText: "",
                                audioOptions: new ClientAudioCaptureOptions { SpeechOnly = true },
                                onPermissionChanged: async e => _isMicBlocked.Value = e.State is MediaPermissionState.Denied or MediaPermissionState.Unavailable,
                                content: view => view.Icon(["size-[18px]"], name: "mic"));
                            view.Button([Button.OutlineSm], _isDrafting.Value ? "Drafting" : "Draft the lines", key: "draft-go", disabled: _isDrafting.Value, disabledReason: "The draft is being written", onClick: DraftNeedsAsync);
                            view.Text([Small, "flex-1 basis-56"], _isMicBlocked.Value ? "The microphone is blocked. Allow it in the browser's site settings, or type."
                                : _isHearing.Value ? "Hearing you"
                                : "Your words go to an AI that keeps nothing. The draft replaces the lines above, and nothing is saved until you save.");
                        });
                    });

                    view.Row(["justify-end gap-2"], key: "buttons", content: view =>
                    {
                        view.Button([Button.GhostMd], "Cancel", key: "needs-cancel", onClick: async () => _isNeeds.Value = false);
                        view.Button([Button.PrimaryMd], "Save", key: "needs-save", onClick: async () => SaveNeeds());
                    });
                }));

    private void PasteDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-xl overflow-y-auto"], title: "Paste an offer", description: $"The text of an email or a quotation, up to {LongestPaste / 1000},000 characters. It is kept as one of your offers.", open: _isPasting.Value,
            onOpenChange: async open => _isPasting.Value = open, content: view =>
                view.Column(props: Private, style: ["gap-3"], content: view =>
                {
                    view.TextField(["default"], bind: _pasteName, label: "Supplier", placeholder: "Kestrel Systems", maxLength: 60, key: "paste-name");
                    view.TextArea(["default", "min-h-48 text-[14px]"], bind: _pasteText, label: "Text", rows: 9, maxLength: LongestPaste, key: "paste-text");
                    view.Row(["justify-end gap-2"], content: view =>
                    {
                        view.Button([Button.GhostMd], "Cancel", key: "paste-cancel", onClick: async () => _isPasting.Value = false);
                        view.Button([Button.PrimaryMd], "Add", key: "paste-add", onClick: async () =>
                        {
                            await PasteAsync(_pasteName.Value, _pasteText.Value);
                            (_pasteName.Value, _pasteText.Value) = ("", "");
                        });
                    });
                }));

    private void QuestionsDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-xl overflow-y-auto"], title: "Questions for suppliers", description: "There is one question for each thing that an offer does not state. Copy the questions into your own email.",
            open: _isQuestions.Value && _asked.Value != null, onOpenChange: async open => _isQuestions.Value = open, content: view =>
                view.Column(props: Private, style: ["gap-5"], content: view =>
                {
                    foreach (var (ask, number) in (_asked.Value ?? []).Select((ask, n) => (ask, n)))
                    {
                        view.Column(["gap-2"], key: $"ask-{number}", content: view =>
                        {
                            view.Text(["text-[14px] font-semibold"], ask.Offer);

                            for (var i = 0; i < ask.Questions.Count; i++)
                            {
                                view.Text(["text-[14px] leading-snug"], $"{i + 1}. {ask.Questions[i]}", key: $"q{i}");
                            }

                            view.CopyField(string.Join("\n", ask.Questions.Select((q, i) => $"{i + 1}. {q}")), style: ["default", "w-full"], label: "Copy these");
                        });
                    }

                    view.Text([Small], _isAskedByAi.Value
                        ? "An AI is asked to word these questions, and only for the cells that are not stated. Code writes a plain question when the AI wrote none, or used a number, a date or a name that your requirement does not have."
                        : "The AI could not be reached, so code wrote these in plain words from your requirements.", key: "asked-by");
                }));

    private void AboutDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-md overflow-y-auto"], title: "About Shortlist", description: "", open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                view.Column(["gap-2", Small], content: view =>
                {
                    view.Text(["block"], "Add the offers you received and say what you need. You get a table in which every answer comes with a quote from the supplier's own document, and every score is arithmetic you can check.");
                    view.Text(["block"], "An AI only finds: for each requirement and offer it copies the words that answer it, or says that the offer does not state it. Ordinary code then looks for those words in the offer, word for word, reads the number or the date from them, and works out prices: per unit times your units, yearly times your years, VAT taken off, converted at example exchange rates that the app carries (they are not a bank's). A cell is proven only when the number that the AI named stands in the quoted words: the code never puts another number in its place. A number that can be read two ways is shown both ways for you to choose, and is not scored until you have.");
                    view.Text(["block"], "The code can't tell whether a quote really means what the cell says, or whether the AI found every fee. Press a cell and read the words. Shortlist is not procurement or legal advice.");
                    view.Text(["block"], $"Offers are to be in English. A PDF or Word file is read on this server and only its words are kept, not the file. An offer has at most {OfferLimits.Pages} pages, {OfferLimits.Chars / 1000},000 characters and {LargestFile / 1024 / 1024} MB, and a comparison takes {MostOffers} offers and {Requirements.Most} requirements. A scanned PDF has no words to read.");
                    view.Text(["block"], $"For a comparison, your requirements and the whole of each offer go to Claude from Anthropic, run by Amazon, which keeps nothing and trains on nothing. An offer of more than {Brief.Budget / 1000},000 characters is read in parts, each of which counts as one reading. Until every part has been read, the offer is marked \u201Cread in part\u201D and is not ranked. The same AI drafts requirements from a request you paste and words the questions for suppliers. What you say into the microphone goes to Whisper at Groq, which keeps nothing.");
                    view.Text(["block"], "Your offers and your comparison are yours alone. The table gets a link only when you share it. OpenAI then checks its words first and keeps nothing, and a reader gets the requirements, the scores and the quoted words, with each offer's name when that passed the check too. A reader never gets an offer, or any word of it besides the quoted ones.");
                    view.Text(["block"], "Offers, your comparison and your link are deleted when nobody has opened them for 90 days.");
                    view.Text(["block"], $"In a day you get {DailyLimit.Most(Costly.Reading)} readings by the AI (a long offer is one for each part), {DailyLimit.Most(Costly.Draft)} drafts, {DailyLimit.Most(Costly.Questions)} lists of questions, {DailyLimit.Most(Costly.Talk)} uses of the microphone, {DailyLimit.Most(Costly.Link)} links and {DailyLimit.Most(Costly.Offer)} new offers. That count is kept for two days, also when you delete your data.");
                    view.Text(["block"], "Typefaces: Manrope and DM Mono, SIL Open Font License.");
                });

                if (_isGuest.Value)
                {
                    view.Column(["items-start gap-1.5"], key: "guest", content: view =>
                    {
                        view.Text([Small], "You are not signed in, so your offers and your link belong to this browser. In another browser, or after its data is cleared, you can't open, stop or delete them. Signing in starts an account with no offers: add them again there.");
                        view.Button([Button.OutlineSm], "Sign in", key: "sign-in", onClick: async () => await ClientFunctions.LoginShowAsync("Sign in to keep your offers with your account. What you added as a guest stays with this browser."));
                    });
                }

                view.AlertDialog(title: "Delete your data?", description: "This deletes your offers, your comparison and your link. You can't undo it.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true,
                    onAction: DeleteMineAsync, key: "erase", trigger: view => view.Button([Button.OutlineErrorSm, "self-start"], "Delete my data"));
            }));
}
