public partial class FootnoteApp
{
    private const string Quiet = "h-9 rounded-full px-3 text-[13px] font-medium text-muted-foreground hover:bg-muted hover:text-foreground";
    private const string Small = "text-[12.5px] leading-relaxed text-muted-foreground";
    private const string Chip = "h-8 shrink-0 whitespace-nowrap rounded-full border border-border bg-card px-3 text-[13px] font-normal text-foreground hover:border-foreground hover:bg-card";

    private readonly ClientReactive<bool> _isEarlier = new(false);
    private readonly ClientReactive<bool> _isAbout = new(false);
    private readonly ClientReactive<bool> _isPasting = new(false);
    private readonly ClientReactive<string> _pasteName = new("");
    private readonly ClientReactive<string> _pasteText = new("");
    private readonly ClientReactive<bool> _isMicBlocked = new(false);

    // The person has not signed in, so their documents belong to this browser
    private readonly ClientReactive<bool> _isGuest = new(false);

    // "loading" or "failed" while the list of earlier answers is not there, so that the dialog does not say "No answers yet" of a list it has not read
    private readonly ClientReactive<string> _earlierState = new("");

    private void Render(UIView view)
    {
        var (shown, asking, open, isMine) = (_answer.Value, _asking.Value, _open.Value, _isMine.Value);
        var isReader = shown is { IsReader: true };
        var docs = isMine ? _mine.Value : [.. Samples.All.Select(s => new DocCard(s.Id, s.Name, 0))];

        view.FootnoteRoom(
            new RoomProps(
                Docs: isReader || _missing.Value != null ? [] : docs.Select(d => (d.Id, d.Name)).ToList(),
                DocId: open?.Id ?? "",
                DocName: open?.Name ?? "",
                DocPages: open?.Pages ?? 0,
                Doc: open?.Json ?? "",
                Answer: shown?.Json ?? "",
                Asking: asking?.Question ?? (_isHearing.Value ? " " : ""),
                IsReader: isReader,
                IsMine: isMine,
                HasMine: _mine.Value.Count > 0,
                Adding: _adding.Value ?? "",
                Missing: _missing.Value is { } missing ? missing.IsFailed ? "failed" : "gone" : _opening.Value != null && shown == null ? "opening" : "",
                Summary: shown == null ? "" : string.Join("\n", shown.Answer.Sentences.Select(s => s.Text).Prepend(shown.Answer.Question))),
            onOpen: id =>
            {
                Turn(ReactiveScope.ClientId);
                return OpenDocAsync(ReactiveScope.ClientId, ReactiveScope.UserId, id);
            },
            onShelf: SetShelfAsync,
            content: view =>
            {
                Header(view, isReader);
                DocTools(view, open);
                AnswerTools(view, shown, asking != null);
                Composer(view, isMine, isReader, asking != null);
                Problem(view);
            });

        PasteDialog(view);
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

    /// <summary>The right end of the top bar: what a person can add, and where their things are.</summary>
    private void Header(UIView view, bool isReader) => view.Row(["flex-wrap items-center justify-end gap-1"], key: "header", content: view =>
    {
        if (isReader || _missing.Value != null)
        {
            if (_missing.Value is { IsFailed: true, Id.Length: > 0 } failed)
            {
                view.Button([Button.GhostSm, Quiet], "Try again", key: "again", onClick: async () => await OpenAnswerAsync(ReactiveScope.ClientId, ReactiveScope.UserId, failed.Id, byLink: true));
            }

            view.Button([Button.PrimarySm, "h-9 rounded-full px-4 text-[13px]"], "Ask your own documents", key: "home", onClick: async () => await ClientFunctions.NavigateToAsync(app.JoinUrl(new { })));
            return;
        }

        view.Button([Button.GhostSm, Quiet, "max-sm:px-2"], key: "earlier", ariaLabel: "Earlier questions", onClick: async () =>
        {
            var client = ReactiveScope.ClientId;
            _isEarlier.Value = true;
            _earlierState.Value = "loading";
            var isRead = await LoadEarlierAsync(ReactiveScope.UserId);

            if (app.Clients[client] != null)
            {
                _earlierState.SetFor(client, isRead ? "" : "failed");
            }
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

        var whyNot = WhyNotAdd();
        view.Button([Button.GhostSm, Quiet, "max-sm:px-2"], key: "paste", ariaLabel: "Paste text", disabled: whyNot != null, disabledReason: whyNot, onClick: async () => _isPasting.Value = true, content: view =>
        {
            view.Icon(["size-4 sm:hidden"], name: "clipboard");
            view.Text(["max-sm:hidden"], text: "Paste text");
        });
        view.FileUpload([Button.PrimarySm, "h-9 min-h-0 shrink-0 gap-2 rounded-full px-4 text-[13px] font-medium max-sm:w-9 max-sm:px-0"], accept: Kinds, maxFileSize: LargestFile, key: "add", ariaLabel: "Add a document",
            onValidationError: async _ => _problem.Value = $"Choose a PDF or a text file of at most {LargestFile / 1024 / 1024} MB.",
            onUploadStart: UploadStartAsync, onUploadComplete: UploadCompleteAsync, onUploadError: async _ => UploadFailed("The file didn't arrive. Try again."),
            content: view =>
            {
                view.Icon(["size-4"], name: "plus");
                view.Text(["max-sm:sr-only"], text: "Add a document");
            });
    });

    /// <summary>Beside the names of the documents: what can be done with the one that is open.</summary>
    private void DocTools(UIView view, Open? open) => view.Row(["items-center justify-end gap-2"], key: "doc-tools", content: view =>
    {
        // What a document may be is said where documents are, not only behind "About"
        if (_isMineUnread.Value)
        {
            view.Text([Small, "text-[12px]"], "Your documents can't be read right now", key: "unread");
            view.Button([Button.GhostSm, Quiet, "h-8"], "Try again", key: "unread-again", onClick: async () => await LoadMineAsync(ReactiveScope.UserId));
        }
        else
        {
            view.Text([Small, "text-[12px]"], $"PDF or text, in English · up to {DocLimits.Usual.Pages} pages and {LargestFile / 1024 / 1024} MB · deleted after 90 days unopened", key: "limits");
        }

        if (open is { IsSample: false, Json.Length: > 0 })
        {
            view.AlertDialog(title: $"Delete “{open.Name}”?", description: "This deletes the document, every answer that quotes it and their links. You can't undo it.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true,
                onAction: () => DeleteDocAsync(open.Id), key: $"delete-{open.Id}", trigger: view => view.Button([Button.GhostSm, Quiet, "h-8 px-2"], ariaLabel: "Delete this document", content: view => view.Icon(["size-4"], name: "trash-2")));
        }
    });

    /// <summary>Under an answer: hear it, give it a link.</summary>
    private void AnswerTools(UIView view, Shown? shown, bool isAsking) => view.Column(["gap-3"], key: "answer-tools", content: view =>
    {
        if (shown is not { Answer: { IsDone: true, Sentences.Count: > 0 } } || isAsking)
        {
            return;
        }

        if (shown.IsReader)
        {
            view.Text([Small], "Somebody shared this answer with you. The quoted words are here, the documents they come from are not.");
            return;
        }

        var isReading = _reading.Value is { } reading && ReferenceEquals(reading.Answer, shown.Token);
        view.Row(["flex-wrap items-center gap-1"], content: view =>
        {
            view.Button([Button.GhostSm, Quiet, "gap-2 pl-2"], key: "aloud", onClick: async () =>
            {
                if (isReading)
                {
                    Hush(ReactiveScope.ClientId);
                }
                else
                {
                    await ReadAloudAsync();
                }
            }, content: view =>
            {
                view.Icon(["size-4"], name: isReading ? "square" : "volume-2");
                view.Text(text: isReading ? "Stop" : "Read aloud");
            });

            if (shown.Id != null)
            {
                view.Button([Button.GhostSm, Quiet, "gap-2 pl-2"], key: "share", onClick: () => shown.IsShared ? UnshareAsync() : ShareAsync(), content: view =>
                {
                    view.Icon(["size-4"], name: shown.IsShared ? "link-2-off" : "link-2");
                    view.Text(text: shown.IsShared ? "Stop sharing" : "Share by link");
                });
            }
        });

        if (shown.IsShared && shown.Id != null)
        {
            // Exactly what a reader gets, which is what the list of footnotes above shows: no word of a document besides the quoted ones
            view.CopyField(app.JoinUrl(new { answer = shown.Id }), style: ["default", "w-full"], label: shown.IsNamed
                ? "Anybody with this link can read the question, the answer and the quoted words, with each document's name and the page or paragraph. Nobody gets the documents."
                : "Anybody with this link can read the question, the answer and the quoted words, with the page or paragraph of each. The documents' names are left out, because they could not be checked. Nobody gets the documents.");
        }
        else if (shown.IsUnsaved)
        {
            view.Text([Small], "This answer couldn't be saved, so it can't be shared and is not under \u201CEarlier\u201D.", key: "unsaved");
        }
    });

    /// <summary>The question field, with the microphone and, on the ready documents, questions to try.</summary>
    private void Composer(UIView view, bool isMine, bool isReader, bool isAsking) => view.Column(["gap-2.5"], key: "composer", content: view =>
    {
        if (isReader || _missing.Value != null)
        {
            return;
        }

        var busy = _isAnswering.Value ? "A question is being answered" : null;

        if (!isMine && !isAsking && busy == null)
        {
            view.Row(["gap-1.5 pb-0.5 [scrollbar-width:none] max-md:overflow-x-auto md:flex-wrap"], key: "try", content: view =>
            {
                foreach (var question in Samples.Questions.Where(q => q != _answer.Value?.Answer.Question).Take(3))
                {
                    view.Button([Button.OutlineSm, Chip], question, key: question, onClick: async () => Ask(ReactiveScope.ClientId, ReactiveScope.UserId, question));
                }
            });
        }

        view.Row(["group items-end gap-2 rounded-3xl border border-border bg-card p-1.5 pl-4 shadow-sm focus-within:border-foreground"], content: view =>
        {
            view.TextArea(["min-h-9 flex-1 resize-none border-0 bg-transparent px-0 py-2 text-[15px] leading-snug shadow-none outline-none ring-0 focus:ring-0 focus-visible:ring-0"], bind: _question, key: "question",
                placeholder: isMine ? "Ask your documents" : "Ask these documents", ariaLabel: "Your question", rows: 1, autoResize: true, maxRows: 4, maxLength: LongestQuestion, submitOnEnter: true,
                onSubmit: async text => Ask(ReactiveScope.ClientId, ReactiveScope.UserId, text));

            // The colours of a press come from the page itself, so they show in the frame of the press
            view.PushToTalkButton([
                    "relative flex size-9 shrink-0 cursor-pointer touch-none select-none items-center justify-center rounded-full text-muted-foreground outline-none transition-all duration-150 hover:bg-muted hover:text-foreground",
                    "focus-visible:ring-2 focus-visible:ring-foreground disabled:cursor-default disabled:opacity-40",
                    "data-[ikon-capture-state=pressed]:scale-95 data-[ikon-capture-state=pressed]:bg-foreground data-[ikon-capture-state=pressed]:text-background",
                    "data-[ikon-capture-state=live]:scale-110 data-[ikon-capture-state=live]:bg-foreground data-[ikon-capture-state=live]:text-background",
                    "data-[ikon-capture-state=ready]:ring-2 data-[ikon-capture-state=ready]:ring-foreground",
                    "data-[ikon-capture-state=denied]:text-error-primary data-[ikon-capture-state=unavailable]:text-error-primary",
                ],
                key: "talk", holdReleaseDelayMs: 250, disabled: busy != null, ariaLabel: "Hold to ask aloud", tooltip: "Hold to ask aloud", permissionText: "", permissionDeniedText: "",
                audioOptions: new ClientAudioCaptureOptions { SpeechOnly = true },
                onPermissionChanged: async e => _isMicBlocked.Value = e.State is MediaPermissionState.Denied or MediaPermissionState.Unavailable,
                content: view => view.Icon(["size-[18px]"], name: "mic"));
            view.Button([Button.PrimarySm, "size-9 shrink-0 rounded-full p-0"], key: "ask", ariaLabel: "Ask", disabled: busy != null, disabledReason: busy,
                onClick: async () => Ask(ReactiveScope.ClientId, ReactiveScope.UserId, _question.Value), content: view => view.Icon(["size-[18px]"], name: "arrow-up"));
        });

        view.Row(["items-baseline justify-between gap-3 px-1"], content: view =>
        {
            view.Text([Small], _isMicBlocked.Value ? "The microphone is blocked. Allow it in the browser's site settings, or type."
                : _isHearing.Value ? "Hearing your question"
                : "A sentence without proof is refused.");
            view.Button([Button.GhostSm, "h-auto shrink-0 p-0 text-[12.5px] font-normal text-muted-foreground underline underline-offset-4 hover:bg-transparent hover:text-foreground"], "Where your data goes", key: "where", onClick: async () => _isAbout.Value = true);
        });
    });

    private void PasteDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-xl overflow-y-auto"], title: "Paste text", description: $"Up to {LongestPaste / 1000},000 characters. It is kept as one of your documents.", open: _isPasting.Value,
            onOpenChange: async open => _isPasting.Value = open, content: view =>
                view.Column(["gap-3"], content: view =>
                {
                    view.TextField(["default"], bind: _pasteName, label: "Name", placeholder: "Rental agreement", maxLength: 60, key: "paste-name");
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

    private void EarlierDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-lg overflow-y-auto"], title: "Earlier questions", description: "", open: _isEarlier.Value, onOpenChange: async open => _isEarlier.Value = open, content: view =>
            view.Column(["gap-0"], content: view =>
            {
                if (_earlierState.Value == "failed")
                {
                    view.Text([Small, "pb-2"], "Your earlier answers can't be read right now. Try again in a moment.");
                }
                else if (_earlier.Value.Count == 0)
                {
                    view.Text([Small, "pb-2"], _earlierState.Value == "loading" ? "Reading your earlier answers" : "No answers yet. Your last 12 answers will be listed here.");
                }

                foreach (var card in _earlier.Value)
                {
                    view.Button([Button.GhostMd, "h-auto w-full flex-col items-start gap-0.5 whitespace-normal rounded-none border-t border-border px-0 py-3 text-left hover:bg-transparent"], key: card.Id, ariaLabel: $"Open {card.Question}",
                        onClick: async () =>
                        {
                            _isEarlier.Value = false;
                            await OpenAnswerAsync(ReactiveScope.ClientId, ReactiveScope.UserId, card.Id, byLink: false);
                        }, content: view =>
                        {
                            view.Text(["text-[15px] font-medium leading-snug"], card.Question);
                            view.Text([Small], $"{card.MadeAt.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}{(card.IsShared ? " · shared by link" : "")}");
                        });
                }
            }));

    private void AboutDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-md overflow-y-auto"], title: "About Footnote", description: "", open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                view.Column(["gap-2", Small], content: view =>
                {
                    view.Text(["block"], "Add documents, ask a question, and every sentence of the answer points at the exact words it came from. Press a number to see them on the page.");
                    view.Text(["block"], "An AI writes each sentence together with a quote. Ordinary code then looks for the quote in your document, word for word, and checks that every number and date of the sentence is in the quoted words, and that every name is in the passage around them, in your question or in the document's name. A sentence that fails, or that the code can't check, is refused, and the answer says how many were. The code can't tell whether a sentence puts its quote fairly, so press the number and read the quote.");
                    view.Text(["block"], "Footnote reads documents in English. Its checks know English numbers, months, weekdays and names, and the voice is English. In a document in another language a wrong date can pass and fair sentences are refused.");
                    view.Text(["block"], $"A PDF is read on this server and only its words are kept, not the file. A document has at most {DocLimits.Usual.Pages} pages, {DocLimits.Usual.Chars / 1000},000 characters and {LargestFile / 1024 / 1024} MB, and you keep up to {MostDocs}. A scanned PDF has no words to read.");
                    view.Text(["block"], "For a question, code picks the passages that share words with it, a few pages at most, and sends them with your question and the documents' names to Claude from Anthropic, run by Amazon, which keeps nothing and trains on nothing. A question you speak goes to Whisper at Groq, and an answer read aloud to Google's voice. Groq and Google keep nothing.");
                    view.Text(["block"], "Your documents and answers are yours alone. An answer gets a link only when you share it. OpenAI then checks its words first and keeps nothing, and a reader gets the question, the answer and the quoted words with the page or paragraph of each, and each document's name when that passed the check too. A reader never gets a document, or any word of it besides the quoted ones.");
                    view.Text(["block"], $"Your newest {MostAnswers} answers are kept, and an older one only while it has a link. Documents and answers are deleted when nobody has opened them for 90 days. Opening an answer keeps the documents it quotes, and an answer is deleted with any document it quotes.");
                    view.Text(["block"], $"In a day you get {DailyLimit.Most(Costly.Question)} questions, {DailyLimit.Most(Costly.Talk)} of them spoken, {DailyLimit.Most(Costly.Voice)} answers read aloud, {DailyLimit.Most(Costly.Link)} links and {DailyLimit.Most(Costly.Document)} new documents. That count is kept for two days, also when you delete your data.");
                    view.Text(["block"], "Typeface: Geist by Vercel, SIL Open Font License.");
                });
                if (_isGuest.Value)
                {
                    view.Column(["items-start gap-1.5"], key: "guest", content: view =>
                    {
                        view.Text([Small], "You are not signed in, so your documents and links belong to this browser. In another browser, or after its data is cleared, you can't open, stop or delete them. Signing in starts an account with no documents: add them again there.");
                        view.Button([Button.OutlineSm], "Sign in", key: "sign-in", onClick: async () => await ClientFunctions.LoginShowAsync("Sign in to keep your documents with your account. What you added as a guest stays with this browser."));
                    });
                }

                view.AlertDialog(title: "Delete your data?", description: "This deletes your documents, your answers and their links. You can't undo it.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true,
                    onAction: DeleteMineAsync, key: "erase", trigger: view => view.Button([Button.OutlineErrorSm, "self-start"], "Delete my data"));
            }));
}
