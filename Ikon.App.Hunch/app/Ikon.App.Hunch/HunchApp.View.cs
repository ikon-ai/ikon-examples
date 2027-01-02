public partial class HunchApp
{
    private void Render(UIView view)
    {
        var sheet = SheetOf(_open.Value);

        view.Column(["h-dvh bg-background"], content: view =>
        {
            Header(view, sheet);
            view.ScrollArea(rootStyle: ["min-h-0 flex-1"], content: view =>
            {
                view.Column(["mx-auto w-full max-w-6xl gap-4 px-4 pb-6 md:px-8"], content: view =>
                {
                    if (sheet != null)
                    {
                        Board(view, sheet);
                    }
                });
            });

            if (sheet != null)
            {
                Asking(view, sheet);
            }
        });
    }

    private void Header(UIView view, Sheet? sheet) => view.Row(["mx-auto w-full max-w-6xl items-center justify-between gap-3 px-4 py-3 md:px-8 md:py-5"], content: view =>
    {
        view.Heading(["text-xl font-semibold tracking-tight"], text: "Hunch", level: 1);
        view.Row(["min-w-0 items-center gap-2"], content: view =>
        {
            var mine = _mine.Value.Where(s => !IsSample(s.Id)).Reverse().Select(s => new SelectOption(s.Id, s.Name)).ToList();
            var client = ReactiveScope.ClientId;
            view.Select(["default", "w-32 min-w-0 sm:w-52"], ariaLabel: "File", placeholder: "File", value: sheet?.Id ?? "", options: [.. mine, .. Samples.All.Select(s => new SelectOption(s.Id, s.Name))], onValueChange: async id => await OpenAsync(client, id));

            if (sheet != null && !IsSample(sheet.Id))
            {
                view.AlertDialog(title: $"Delete {sheet.Name}?", description: "The file and its board are deleted from Hunch at once and can't be brought back. What the AI was sent to answer you stays with OpenAI for up to 30 days.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true, onAction: async () => await DeleteAsync(sheet.Id),
                    trigger: view => view.Button([Button.GhostMd], icon: "trash-2", ariaLabel: "Delete this file", disabled: _busy.ContainsKey(sheet.Id)));
            }

            view.FileUpload([Button.PrimaryMd, "shrink-0 gap-2 max-sm:px-3"], accept: [".csv", ".tsv", ".txt", ".xlsx", ".xls"], maxFileSize: LargestFile, disabled: _reading.Value,
                onValidationError: async _ => _problem.Value = $"Choose a CSV or Excel file of at most {LargestFile / 1024 / 1024} MB.",
                onUploadStart: UploadStartAsync, onUploadComplete: UploadCompleteAsync, onUploadError: async _ =>
                {
                    _reading.Value = false;
                    _problem.Value = "The file didn't arrive. Try again.";
                },
                content: view =>
                {
                    view.Icon(["size-4"], name: "plus");
                    view.Text(["max-sm:sr-only"], text: "Your file");
                });
        });
    });

    private void Board(UIView view, Sheet sheet)
    {
        var drawings = _drawings.Value;

        if (_problem.Value is { } problem)
        {
            view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null);
        }

        if (sheet.Charts.Count == 0 && _busy.ContainsKey(sheet.Id))
        {
            view.Column(["items-center gap-3 py-32"], key: "wait", content: view =>
            {
                view.Spinner(size: SpinnerSize.Md);
                view.Text(["text-muted-foreground"], $"Reading {sheet.Name}");
            });
            return;
        }

        view.Box(["grid auto-cols-fr grid-flow-col gap-3 empty:hidden max-md:grid-flow-row max-md:grid-cols-3 max-sm:gap-2"], key: "numbers", content: view =>
        {
            foreach (var chart in sheet.Charts.Where(c => c.Kind == ChartKind.Number))
            {
                view.Column(["group relative gap-1 rounded-2xl bg-card p-5 max-sm:p-3"], key: chart.Id, content: view =>
                {
                    var drawing = drawings.GetValueOrDefault(chart.Id);
                    view.Text(["block truncate text-sm text-muted-foreground max-sm:text-xs"], chart.Title);
                    view.Text(["block truncate text-4xl font-semibold tracking-tight tabular-nums max-sm:text-xl"], drawing?.Labels.FirstOrDefault() ?? "–");
                    Remove(view, sheet, chart);
                });
            }
        });

        view.Box(["grid grid-flow-dense gap-3 md:grid-cols-2"], key: "charts", content: view =>
        {
            foreach (var chart in sheet.Charts.Where(c => c.Kind != ChartKind.Number))
            {
                view.Column(["group relative min-w-0 gap-3 rounded-2xl bg-card p-5 max-sm:p-4", chart.Kind is ChartKind.Map or ChartKind.Line ? "md:col-span-2" : ""], key: chart.Id, content: view =>
                {
                    view.Heading(["pr-8 text-base font-semibold"], text: chart.Title, level: 2);

                    if (drawings.GetValueOrDefault(chart.Id) is not { } drawing)
                    {
                        view.Skeleton(["h-56 w-full"]);
                    }
                    else if (drawing.Problem != null || drawing.IsEmpty)
                    {
                        view.Text(["block py-16 text-center text-sm text-muted-foreground"], drawing.Problem ?? "No rows match what you picked.");
                    }
                    else
                    {
                        var client = ReactiveScope.ClientId;
                        view.HunchChart(drawing, chart.Title, chart.Unit, chart.Pick is { } by ? async label => await PickAsync(client, SheetOf(sheet.Id)!, new Pick(by, label, label)) : null);
                    }

                    Remove(view, sheet, chart);
                });
            }
        });

        if (Samples.All.FirstOrDefault(s => s.Id == sheet.Id) is { } sample)
        {
            view.Row(["flex-wrap gap-x-2 text-xs text-muted-foreground"], key: "credit", content: view =>
            {
                view.Text(text: sample.Credit);
                view.Link(["underline"], text: "Source", href: sample.Link, target: "_blank");
            });
        }
    }

    private void Remove(UIView view, Sheet sheet, Chart chart) =>
        view.Button([Button.GhostSm, "absolute right-2 top-2 size-8 p-0 text-muted-foreground opacity-0 group-hover:opacity-100 focus-visible:opacity-100 max-md:hidden"], icon: "x", ariaLabel: $"Remove {chart.Title}",
            disabled: _busy.ContainsKey(sheet.Id), onClick: async () => await RemoveAsync(sheet.Id, chart.Id));

    private void Asking(UIView view, Sheet sheet) => view.Column(["mx-auto w-full max-w-3xl gap-2 px-4 pb-4 pt-2 md:pb-6"], key: "asking", content: view =>
    {
        var busy = _busy.TryGetValue(sheet.Id, out var step);
        var client = ReactiveScope.ClientId;
        var usedUp = Allowance.WhyNotAsk(Allowance.On(_used.Value, Today));

        if (_said.Value is { } said && !busy)
        {
            view.Row(["items-start gap-2 rounded-2xl bg-foreground p-4 text-background motion-[0:opacity-0_translate-y-2,100:opacity-100_translate-y-0] motion-duration-300ms"], key: "said", content: view =>
            {
                view.Text(["block flex-1 text-base leading-snug text-background max-sm:text-sm"], said.Words);
                view.Button(["-m-1 p-1 text-background opacity-60 hover:opacity-100"], icon: "x", ariaLabel: "Close", onClick: async () => _said.Value = null);
            });
        }

        view.Row(["-mx-4 items-center gap-1.5 overflow-x-auto px-4 [scrollbar-width:none]"], key: "chips", props: new Dictionary<string, object> { ["data-scroll-fade"] = "clear" }, content: view =>
        {
            if (busy)
            {
                view.Row(["h-8 items-center gap-2 text-sm text-muted-foreground"], key: "busy", content: view =>
                {
                    view.Spinner(size: SpinnerSize.Sm);
                    view.Text(text: step!);
                });
                return;
            }

            foreach (var pick in _picks.Value)
            {
                view.Button([Button.PrimarySm, "shrink-0 gap-1.5 rounded-full"], key: $"pick-{pick.By}", ariaLabel: $"Stop showing only {pick.Label}", onClick: async () => await PickAsync(client, sheet, pick), content: view =>
                {
                    view.Text(["max-w-48 truncate"], pick.Label);
                    view.Icon(["size-3.5"], name: "x");
                });
            }

            if (sheet.Before != null)
            {
                view.Button([Button.OutlineSm, "shrink-0 rounded-full"], key: "undo", text: "Undo", icon: "undo-2", onClick: async () => await UndoAsync(sheet));
            }

            foreach (var question in usedUp == null && _picks.Value.Count == 0 && _said.Value is null or { Asked: "" } ? sheet.Questions : [])
            {
                view.Button([Button.OutlineSm, "shrink-0 rounded-full"], key: question, text: question, onClick: async () => Ask(client, sheet.Id, question));
            }
        });

        // A press that was counted keeps its bar until the words have come
        var mayTalk = usedUp == null || _heard.Value;

        if (usedUp != null && !busy && !_heard.Value)
        {
            view.Text(["block rounded-2xl bg-card p-4 text-sm text-muted-foreground"], usedUp, key: "used-up");
        }
        else
        {
            view.Composer(["default", "rounded-2xl border-0 bg-card"], key: "ask", placeholder: "Ask anything", ariaLabel: "Ask about the file", busy: busy, maxRows: 4,
                onSubmit: async words => Ask(client, sheet.Id, words),
                onCaptureStart: mayTalk ? async _ => await HearAsync() : null, onTalk: mayTalk ? async words => AskSpoken(client, sheet.Id, words) : null);
        }

        view.Row(["flex-wrap items-center justify-center gap-x-1.5 text-xs text-muted-foreground"], key: "where", content: view =>
        {
            view.Text(text: "Your questions and parts of your file go to an AI at OpenAI.");
            AboutHunch(view);
        });
    });

    /// <summary>Where a person's file and questions go and what is kept, and the way to delete all of it.</summary>
    private void AboutHunch(UIView view) => view.Dialog(title: "About Hunch", closeLabel: "Close", key: "about",
        trigger: view => view.Button(["underline underline-offset-2 hover:text-foreground"], "About Hunch"),
        content: view => view.Column(["gap-3 text-sm leading-relaxed"], content: view =>
        {
            view.Text(["block"], "Add a spreadsheet, and Hunch lays out a board of charts that you can question.");
            view.Text(["block"], "Your file is kept with this app, and nobody else who uses Hunch can see it. To lay out the board and to answer you, an AI model at OpenAI gets your questions, the names of the file's columns, their most common values and some of its rows, at most 40 for each thing it looks up. OpenAI doesn't train its models on them and keeps them for up to 30 days. A question that you speak is written down by a model at Groq, which keeps nothing.");
            view.Text(["block"], "A spreadsheet often holds details of other people. Add it only if you may pass them on.");
            view.Text(["block"], $"A file and its board are deleted when you haven't opened them for {Expiry.Kept.Days} days, or when you delete them. After that they can't be brought back.");
            view.Text(["block"], $"In a day Hunch takes up to {Allowance.FilesPerDay} new files from you and answers up to {Allowance.AsksPerDay} questions, or fewer when they take a lot of work. A new file counts as one of them.");
            view.AlertDialog(title: "Delete your data?", description: "All your files and boards are deleted from Hunch at once and can't be brought back. What the AI was sent to answer you stays with OpenAI for up to 30 days.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true, onAction: DeleteMineAsync, key: "erase",
                trigger: view => view.Button([Button.OutlineErrorSm, "w-fit rounded-full"], "Delete my data"));
        }));
}
