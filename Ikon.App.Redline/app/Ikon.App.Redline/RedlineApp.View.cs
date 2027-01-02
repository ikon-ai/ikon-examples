public partial class RedlineApp
{
    private const string Quiet = "h-9 rounded-full px-3 text-[13px] font-medium text-muted-foreground hover:bg-muted hover:text-foreground";
    private const string Small = "text-[12.5px] leading-relaxed text-muted-foreground";
    private const string Chip = "h-8 shrink-0 whitespace-nowrap rounded-full border border-border bg-card px-3 text-[13px] font-normal text-foreground hover:border-foreground hover:bg-card";

    private readonly ClientReactive<bool> _isNew = new(false);
    private readonly ClientReactive<bool> _isEarlier = new(false);
    private readonly ClientReactive<bool> _isAbout = new(false);
    private readonly ClientReactive<bool> _isMicBlocked = new(false);

    // The visitor has not signed in, so what they make belongs to this browser
    private readonly ClientReactive<bool> _isGuest = new(false);

    // Which of the two versions the page is pasting text for: "old", "new" or nothing
    private readonly ClientReactive<string?> _pasting = new(null);
    private readonly ClientReactive<string> _pasteText = new("");

    // The party that the reader says they are, as the contract writes it, or nothing
    private readonly ClientReactive<string> _me = new("");

    private void Render(UIView view)
    {
        var (shown, asking, answer, preview) = (_shown.Value, _asking.Value, _answer.Value, _preview.Value);
        var isPreview = preview != null && shown is { IsReader: false, IsSample: false };
        var isReader = shown is { IsReader: true } || isPreview;

        view.RedlineRoom(
            new RoomProps(
                // While the owner looks at what a link would show, the page draws that text and nothing else of the comparison
                View: isPreview ? preview! : shown?.View ?? "",
                Notes: isPreview ? "" : shown?.Notes ?? "",
                Picked: isPreview ? 0 : _picked.Value,
                Me: _me.Value,
                IsReader: isReader,
                IsSample: shown is { IsSample: true },
                State: _isComparing.Value ? "comparing" : shown is { IsExplaining: true } ? "explaining" : "",
                Unexplained: isPreview ? 0 : shown?.Missing ?? 0,
                Asking: asking?.Question ?? (_isHearing.Value ? " " : ""),
                Answer: answer == null ? "" : JsonSerializer.Serialize(new { change = answer.Change, question = answer.Question, sentences = answer.Sentences, refused = answer.Refused, none = answer.IsNone }, Stored.Json),
                Missing: _missing.Value is { } missing ? missing.IsFailed ? "failed" : "gone" : _opening.Value != null && shown == null ? "opening" : "",
                Summary: shown == null ? "" : shown.Changes == 1 ? "1 change" : $"{shown.Changes} changes",
                Showing: shown == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(shown.Token),
                IsPreview: isPreview),
            onPick: PickAsync,
            onMe: async me => _me.Value = me.Length <= 60 ? me : "",
            content: view =>
            {
                Header(view, isReader, isPreview);
                Tools(view, isPreview ? null : shown);
                Composer(view, isPreview ? null : shown);
                Problem(view);
            });

        NewDialog(view);
        EarlierDialog(view);
        AboutDialog(view);
    }

    /// <summary>What went wrong, over the top of the page whichever view it is on.</summary>
    private void Problem(UIView view) => view.Box([_problem.Value == null ? "hidden" : "w-full overflow-hidden rounded-xl bg-card shadow-lg"], key: "problem", content: view =>
    {
        if (_problem.Value is { } problem)
        {
            view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null, key: "alert");
        }
    });

    /// <summary>The right end of the top bar.</summary>
    private void Header(UIView view, bool isReader, bool isPreview) => view.Row(["flex-wrap items-center justify-end gap-1"], key: "header", content: view =>
    {
        if (isPreview)
        {
            var busy = _shown.Value is { } shown && _works.IsTaken(shown.Key) ? "The words are being checked" : null;
            view.Button([Button.GhostSm, Quiet], "Back", key: "preview-back", disabled: busy != null, disabledReason: busy, onClick: async () => _preview.Value = null);
            view.Button([Button.PrimarySm, "h-9 rounded-full px-4 text-[13px]"], "Make the link", key: "preview-share", disabled: busy != null, disabledReason: busy, onClick: ShareAsync);
            return;
        }

        if (isReader || _missing.Value != null)
        {
            if (_missing.Value is { IsFailed: true, Id.Length: > 0 } failed)
            {
                view.Button([Button.GhostSm, Quiet], "Try again", key: "again", onClick: async () => await OpenAsync(ReactiveScope.ClientId, ReactiveScope.UserId, failed.Id, byLink: true));
            }

            view.Button([Button.PrimarySm, "h-9 rounded-full px-4 text-[13px]"], "Compare your own", key: "home", onClick: async () => await ClientFunctions.NavigateToAsync(app.JoinUrl(new { })));
            return;
        }

        view.Button([Button.GhostSm, Quiet, "max-sm:px-2"], key: "earlier", ariaLabel: "Earlier comparisons", onClick: async () =>
        {
            _isEarlier.Value = true;
            await LoadCardsAsync(ReactiveScope.UserId);
        }, content: view =>
        {
            view.Icon(["size-4 sm:hidden"], name: "history");
            view.Text(["max-sm:hidden"], text: "Earlier");
        });
        view.Button([Button.GhostSm, Quiet, "max-sm:px-2"], key: "about", ariaLabel: "About", onClick: async () => _isAbout.Value = true, content: view =>
        {
            view.Icon(["size-4 sm:hidden"], name: "info");
            view.Text(["max-sm:hidden"], text: "About");
        });
        view.Button([Button.PrimarySm, "h-9 shrink-0 gap-2 rounded-full px-4 text-[13px] font-medium max-sm:px-3"], key: "new", ariaLabel: "Compare two versions", onClick: async () => _isNew.Value = true, content: view =>
        {
            view.Icon(["size-4"], name: "plus");
            view.Text(["max-sm:hidden"], text: "Compare two versions");
            view.Text(["sm:hidden"], text: "Compare");
        });
    });

    /// <summary>Beside the summary: what can be done with the comparison on the page.</summary>
    private void Tools(UIView view, Shown? shown) => view.Column(["gap-2"], key: "tools", content: view =>
    {
        if (shown is not { IsReader: false, IsSample: false })
        {
            return;
        }

        view.Row(["flex-wrap items-center gap-1"], content: view =>
        {
            if (shown.Missing > 0)
            {
                var whyNot = WhyNotExplainAgain(shown);
                view.Button([Button.GhostSm, Quiet, "gap-2 pl-2"], key: "again", disabled: whyNot != null, disabledReason: whyNot, onClick: ExplainAgainAsync, content: view =>
                {
                    view.Icon(["size-4"], name: "refresh-cw");
                    view.Text(text: "Explain the rest");
                });
            }

            if (shown.Id.Length > 0)
            {
                var whyNot = shown.IsShared ? null : WhyNotShare(shown);
                view.Button([Button.GhostSm, Quiet, "gap-2 pl-2"], key: "share", disabled: whyNot != null, disabledReason: whyNot, onClick: () => shown.IsShared ? UnshareAsync() : PreviewAsync(), content: view =>
                {
                    view.Icon(["size-4"], name: shown.IsShared ? "link-2-off" : "link-2");
                    view.Text(text: shown.IsShared ? "Stop sharing" : "Share by link");
                });
                view.AlertDialog(title: "Delete this comparison?", description: "Both versions, the explanations and the link are deleted for good.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true,
                    onAction: () => DeleteOneAsync(shown.Id), key: $"delete-{shown.Id}", trigger: view => view.Button([Button.GhostSm, Quiet, "h-9 px-2"], ariaLabel: "Delete this comparison", content: view => view.Icon(["size-4"], name: "trash-2")));
            }
        });

        if (shown.IsShared && shown.Link.Length > 0)
        {
            view.CopyField(app.JoinUrl(new { compare = shown.Link }), label: "Anybody with this link reads what the preview showed you: the words that went and came, and the explanations. Nobody gets the two versions.", style: ["default", "w-full"]);
        }
    });

    /// <summary>The question field of the picked change, with the microphone and questions to try.</summary>
    private void Composer(UIView view, Shown? shown) => view.Column(["gap-2"], key: "composer", content: view =>
    {
        if (shown is not { IsReader: false } || _missing.Value != null || _picked.Value == 0)
        {
            return;
        }

        var busy = _isAnswering.Value ? "A question is being answered" : null;

        if (_asking.Value == null && _answer.Value == null && busy == null)
        {
            view.Row(["gap-1.5 [scrollbar-width:none] overflow-x-auto"], key: "try", content: view =>
            {
                foreach (var question in Samples.Questions)
                {
                    view.Button([Button.OutlineSm, Chip], question, key: question, onClick: async () => Ask(ReactiveScope.ClientId, ReactiveScope.UserId, question));
                }
            });
        }

        view.Row(["group items-end gap-1.5 rounded-3xl border border-border bg-card p-1 pl-3.5 focus-within:border-foreground"], content: view =>
        {
            view.TextArea(["min-h-8 flex-1 resize-none border-0 bg-transparent px-0 py-1.5 text-[14px] leading-snug shadow-none outline-none ring-0 focus:ring-0 focus-visible:ring-0"], bind: _question, key: "question",
                placeholder: "Ask about this change", ariaLabel: "Your question about this change", rows: 1, autoResize: true, maxRows: 4, maxLength: LongestQuestion, submitOnEnter: true,
                onSubmit: async text => Ask(ReactiveScope.ClientId, ReactiveScope.UserId, text));

            // The colours of a press come from the page itself, so they show in the frame of the press
            view.PushToTalkButton([
                    "relative flex size-8 shrink-0 cursor-pointer touch-none select-none items-center justify-center rounded-full text-muted-foreground outline-none transition-all duration-150 hover:bg-muted hover:text-foreground",
                    "focus-visible:ring-2 focus-visible:ring-foreground disabled:cursor-default disabled:opacity-40",
                    "data-[ikon-capture-state=pressed]:scale-95 data-[ikon-capture-state=pressed]:bg-foreground data-[ikon-capture-state=pressed]:text-background",
                    "data-[ikon-capture-state=live]:scale-110 data-[ikon-capture-state=live]:bg-foreground data-[ikon-capture-state=live]:text-background",
                    "data-[ikon-capture-state=ready]:ring-2 data-[ikon-capture-state=ready]:ring-foreground",
                    "data-[ikon-capture-state=denied]:text-error-primary data-[ikon-capture-state=unavailable]:text-error-primary",
                ],
                key: "talk", holdReleaseDelayMs: 250, disabled: busy != null, ariaLabel: "Hold to ask aloud", tooltip: "Hold to ask aloud", permissionText: "", permissionDeniedText: "",
                audioOptions: new ClientAudioCaptureOptions { SpeechOnly = true },
                onPermissionChanged: async e => _isMicBlocked.Value = e.State is MediaPermissionState.Denied or MediaPermissionState.Unavailable,
                content: view => view.Icon(["size-4"], name: "mic"));
            view.Button([Button.PrimarySm, "size-8 shrink-0 rounded-full p-0"], key: "ask", ariaLabel: "Ask", disabled: busy != null, disabledReason: busy,
                onClick: async () => Ask(ReactiveScope.ClientId, ReactiveScope.UserId, _question.Value), content: view => view.Icon(["size-4"], name: "arrow-up"));
        });

        if (_isMicBlocked.Value)
        {
            view.Text([Small], "The microphone is blocked. Allow it in the browser's site settings, or type.");
        }
    });

    private static string Limits => $"PDF, Word (.docx) or text, in English · up to {SourceLimits.Usual.Pages} pages, {SourceLimits.Usual.Chars / 1000},000 characters and {LargestFile / 1024 / 1024} MB each";

    private void NewDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-h-[92dvh] max-w-2xl overflow-y-auto"], title: "Compare two versions", description: Limits, open: _isNew.Value, onOpenChange: async open => _isNew.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                view.Row(["gap-3 max-sm:flex-col"], content: view =>
                {
                    Slot(view, isOld: true);
                    Slot(view, isOld: false);
                });

                var whyNot = WhyNotCompare(ReactiveScope.ClientId);
                view.Row(["flex-wrap items-center justify-between gap-3"], content: view =>
                {
                    view.Text([Small, "flex-1 basis-64"], "Your files are read on this server. Only the clauses that changed go to an AI, which keeps nothing.");
                    view.Button([Button.PrimaryMd, "rounded-full px-5"], "Compare", key: "compare", disabled: whyNot != null, disabledReason: whyNot, onClick: CompareAsync);
                });

                if (whyNot != null && _oldName.Value != null && _newName.Value != null)
                {
                    view.Text([Small], whyNot);
                }
            }));

    /// <summary>One of the two versions in the dialog: empty, being read, pasted into, or in.</summary>
    private void Slot(UIView view, bool isOld) => view.Column(["min-w-0 flex-1 gap-2.5 rounded-2xl border border-border bg-background p-4"], key: isOld ? "slot-old" : "slot-new", content: view =>
    {
        var (side, name) = (isOld ? "old" : "new", (isOld ? _oldName : _newName).Value);
        view.Text(["text-[11px] font-semibold uppercase tracking-[0.08em] text-muted-foreground"], isOld ? "Earlier version" : "Later version");

        if (_reading.Value == side)
        {
            view.Text(["text-[14px] text-foreground"], "Reading this version", key: "reading");
            return;
        }

        if (_pasting.Value == side)
        {
            view.TextArea(["default", "min-h-40 text-[13px]"], bind: _pasteText, ariaLabel: isOld ? "Text of the earlier version" : "Text of the later version", rows: 7, maxLength: LongestPaste, key: "paste-text");
            view.Row(["justify-end gap-2"], content: view =>
            {
                view.Button([Button.GhostSm], "Cancel", key: "paste-cancel", onClick: async () => _pasting.Value = null);
                view.Button([Button.OutlineSm], "Use this text", key: "paste-use", onClick: () => PasteAsync(isOld, _pasteText.Value));
            });
            return;
        }

        if (name != null)
        {
            view.Row(["items-start gap-2"], content: view =>
            {
                view.Icon(["mt-0.5 size-4 shrink-0 text-foreground"], name: "check");
                view.Text(["min-w-0 break-words text-[14px] font-medium leading-snug text-foreground"], name);
            });
        }

        var whyNot = WhyNotRead();
        view.Row(["flex-wrap items-center gap-2"], content: view =>
        {
            view.FileUpload([name == null ? Button.OutlineSm : Button.GhostSm, "h-9 min-h-0 shrink-0 gap-2 rounded-full px-3.5 text-[13px] font-medium"], accept: Kinds, maxFileSize: LargestFile, key: "file",
                ariaLabel: isOld ? "Choose the earlier version" : "Choose the later version", disabled: whyNot != null,
                onValidationError: async _ => _problem.Value = $"Choose a PDF, a Word file (.docx) or a text file of at most {LargestFile / 1024 / 1024} MB.",
                onUploadStart: args => UploadStartAsync(args, isOld), onUploadComplete: args => UploadCompleteAsync(args, isOld), onUploadError: async _ => UploadFailed("The file didn't arrive. Try again."),
                content: view =>
                {
                    view.Icon(["size-4"], name: "upload");
                    view.Text(text: name == null ? "Choose a file" : "Replace");
                });
            view.Button([Button.GhostSm, Quiet], "Paste text", key: "paste", disabled: whyNot != null, disabledReason: whyNot, onClick: async () => (_pasting.Value, _pasteText.Value) = (side, ""));
        });
    });

    private void EarlierDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-lg overflow-y-auto"], title: "Earlier comparisons", description: $"You can keep up to {MostKept} comparisons. A comparison is deleted when nobody has opened it for 90 days.", open: _isEarlier.Value, onOpenChange: async open => _isEarlier.Value = open, content: view =>
            view.Column(["gap-0"], content: view =>
            {
                Line(view, "sample", $"{Samples.OldName} → {Samples.NewName}", "A sample that comes with the app", async () => await OpenSampleAsync(ReactiveScope.ClientId));

                foreach (var card in _mine.Value)
                {
                    Line(view, card.Id, $"{card.OldName} → {card.NewName}",
                        FormattableString.Invariant($"{card.Changes} {(card.Changes == 1 ? "change" : "changes")} · {card.MadeAt.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}{(card.IsShared ? " · shared by link" : "")}"),
                        async () => await OpenAsync(ReactiveScope.ClientId, ReactiveScope.UserId, card.Id, byLink: false));
                }
            }));

    private void Line(UIView view, string key, string title, string under, Func<Task> open) =>
        view.Button([Button.GhostMd, "h-auto w-full flex-col items-start gap-0.5 whitespace-normal rounded-none border-t border-border px-0 py-3 text-left hover:bg-transparent"], key: key, ariaLabel: $"Open {title}",
            onClick: async () =>
            {
                _isEarlier.Value = false;
                _missing.Value = null;
                await open();
            }, content: view =>
            {
                view.Text(["text-[15px] font-medium leading-snug"], title);
                view.Text([Small], under);
            });

    private void AboutDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-md overflow-y-auto"], title: "About Redline", description: "", open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                view.Column(["gap-2", Small], content: view =>
                {
                    view.Text(["block"], "Add two versions of a contract and see what changed in meaning. Redline is not legal advice, and it does not tell you whether to sign.");
                    view.Text(["block"], "Ordinary code does the comparing. It splits both versions into clauses, finds each clause again even when it was renumbered or moved, and compares the words. A clause is set aside in a list of its own only when code finds nothing else different: it only moved, was renumbered, was written with other gaps, marks or capital letters, or was joined to the clause beside it. A changed figure, a “not”, a pointer at what is now another clause, a capital that makes a defined term and an item under another introduction are always shown as changes, and so is every clause that came or went.");
                    view.Text(["block"], "An AI writes one or two sentences about each change and says whom it thinks the change favours and how much it matters. Code checks each sentence before you see it. Every number, amount with its currency, rate, date, length of time, name and quoted word in it has to stand in the old or the new words of that clause. What it says about which way a change went (“from 90 to 30”, “up from”, “instead of”, “no longer”, “longer”) has to agree with the words that changed. Advice is refused. A sentence that fails, or that the code can't decide, is refused, and the page says how many were. The code can't tell whether a sentence is fair, for example whether it names the right party, and whom a change favours is the AI's view alone, so read the words. The AI never rewrites the contract.");
                    view.Text(["block"], "Redline reads contracts in English. Its checks and the signs on the cards know English numbers, months, weekdays and words such as “not” and “shall”. In another language a removed “not” gets no sign and fair sentences are refused.");
                    view.Text(["block"], $"Your files are read on this server. Only their words and names are kept, not the files. A version has at most {SourceLimits.Usual.Pages} pages, {SourceLimits.Usual.Chars / 1000},000 characters and {LargestFile / 1024 / 1024} MB, pasted text {LongestPaste / 1000},000 characters, and a scanned PDF has no words to read. A Word file is read as if every tracked change had been accepted, with its footnotes and endnotes, and its automatic numbers are not in its text. For the first {Sheet.MostExplained} changes, both versions of the clauses go to Claude from Anthropic, run by Amazon, which keeps nothing and trains on nothing. A question you ask goes there too, with both versions of the clause it is about. If you speak the question, the sound first goes to Whisper at Groq, which keeps nothing.");
                    view.Text(["block"], "Your versions are yours alone. A comparison gets a link only when you share it. You first see exactly what a reader will get: the words that went and came, what code saw, and the explanations that name no number, date or name which did not change. No heading, no name of a file and no name of a company is in it, and where a change is a long stretch in which most words stayed, the reader gets no words of it. OpenAI then checks that text and keeps nothing. A reader never gets the two versions. Each link has an address of its own, and stopping it ends that address for good. A comparison is deleted when nobody has opened it for 90 days.");
                    view.Text(["block"], $"In a day you get {DailyLimit.Most(Costly.Comparison)} comparisons, {DailyLimit.Most(Costly.Question)} questions, {DailyLimit.Most(Costly.Talk)} of them spoken, {DailyLimit.Most(Costly.Link)} links and {DailyLimit.Most(Costly.Version)} files or pasted texts. These counts are kept for two days, also when you delete your data.");
                    view.Text(["block"], "Typefaces: Instrument Sans and JetBrains Mono, SIL Open Font License.");
                });
                if (_isGuest.Value)
                {
                    view.Column(["items-start gap-1.5"], key: "guest", content: view =>
                    {
                        view.Text([Small], "You are not signed in, so your comparisons and links belong to this browser. In another browser, or after its data is cleared, you can't open, stop or delete them. Signing in starts an account with no comparisons: make them again there.");
                        view.Button([Button.OutlineSm], "Sign in", key: "sign-in", onClick: async () => await ClientFunctions.LoginShowAsync("Sign in to keep your comparisons with your account. What you made as a guest stays with this browser."));
                    });
                }

                view.AlertDialog(title: "Delete your data?", description: "All your comparisons are deleted for good, with both versions and the link of each.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true,
                    onAction: DeleteMineAsync, key: "erase", trigger: view => view.Button([Button.OutlineErrorSm, "self-start"], "Delete my data"));
            }));
}
