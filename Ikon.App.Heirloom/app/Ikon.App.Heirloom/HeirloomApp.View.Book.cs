/// <summary>The book on a screen, the same book as printed pages, and the spoken words behind a sentence.</summary>
public partial class HeirloomApp
{
    private const string Reading = "font-heading text-2xl leading-[1.6] lg:text-[1.75rem]";
    private const string Sheet = "@container relative mx-auto aspect-[148/210] w-full max-w-[148mm] shrink-0 overflow-hidden bg-card shadow-xl print:h-[210mm] print:w-[148mm] print:max-w-none print:shadow-none";

    private void BookBody(UIView view, BookView book, Shown shown, Place place, Desk desk)
    {
        var made = new Moment(desk.Number, desk.Sitting);
        var whose = shown == Shown.Sample ? null : Private;

        TopBar(view, view =>
        {
            if (place == Place.Print)
            {
                view.Button([Button.GhostMd, TextButton], W("back"), key: "back", onClick: async () => _place.Value = Place.Book);
                view.PrintButton(["heirloom-print-button"], W("print"));
                return;
            }

            if (shown != Shown.Shared)
            {
                view.Button([Button.GhostMd, TextButton], W("home"), key: "home", onClick: async () => Open(Place.Home, isSample: false));
            }

            view.Button([Button.GhostMd, TextButton], W("print"), key: "print", onClick: async () => _place.Value = Place.Print);

            if (shown == Shown.Mine)
            {
                view.Button([Button.GhostMd, TextButton, "hidden md:inline-flex"], desk.Invite == null ? W("invite") : W("family.link"), key: "invite", onClick: async () => _isInvite.Value = true);
            }

            view.Button([Button.GhostMd, TextButton], W("about"), key: "about", onClick: async () => _isAbout.Value = true);
        });
        Problem(view);

        if (place == Place.Print)
        {
            Printed(view, book, shown, whose);
            return;
        }

        view.Box(["min-h-0 flex-1 overflow-y-auto"], key: $"book-{shown}", content: view =>
        {
            view.Box(["bg-blue-900 px-5 py-14 lg:px-10 lg:py-24"], key: "front", props: whose, content: view =>
                view.Column(["mx-auto w-full max-w-3xl gap-6"], content: view =>
                {
                    if (shown == Shown.Sample)
                    {
                        view.Text(["self-start bg-red-700 px-3 py-1 text-sm font-bold uppercase tracking-[0.16em] text-amber-100"], W("sample.label"));
                    }

                    view.Box(["h-1 w-16 bg-brand-solid"]);
                    view.Text(["break-words font-heading text-6xl font-light leading-none tracking-tight text-amber-100 lg:text-8xl"], book.Title);
                    view.Text(["text-lg font-bold uppercase tracking-[0.18em] text-amber-100"], Texts.Of(book.Tongue, "cover.sub"));
                    view.Text(["text-lg text-amber-100"], Told(book));
                }));

            view.Column(["mx-auto w-full max-w-3xl gap-16 px-5 py-12 lg:px-10 lg:py-16"], key: "pages", content: view =>
            {
                if (shown == Shown.Mine)
                {
                    NameRow(view, book, made);
                }

                view.Text(["text-lg text-muted-foreground"], W("tap.hint"), key: "hint");

                foreach (var (chapter, number) in book.Chapters.Select((c, n) => (c, n + 1)))
                {
                    view.Column(["gap-6"], key: chapter.Chapter.ToString(), props: whose, content: view =>
                    {
                        view.Column(["gap-2"], content: view =>
                        {
                            view.Text([Label], Texts.Of(book.Tongue, "chapter.n", number.ToString(CultureInfo.InvariantCulture)));
                            view.Text(["font-heading text-5xl font-light leading-tight tracking-tight lg:text-6xl"], chapter.Title);
                        });

                        foreach (var (paragraph, n) in chapter.Paragraphs.Select((p, n) => (p, n)))
                        {
                            view.Box(["block", Reading], key: paragraph[0].Id, content: view =>
                            {
                                foreach (var line in paragraph)
                                {
                                    view.Box(["inline cursor-pointer rounded-sm decoration-2 underline-offset-4 hover:bg-amber-100", line.IsHidden ? "underline decoration-dotted" : ""], key: line.Id, ariaLabel: W("show.spoken", line.Text),
                                        onClick: () => OpenSourceAsync(shown, line.Id), content: view => view.Text(["inline font-heading"], $"{line.Text} "));
                                }
                            });

                            if (n == 0 && chapter.Quote is { } quote)
                            {
                                view.Column(["gap-4 border-l-4 border-brand py-2 pl-6 lg:pl-8"], key: "quote", content: view =>
                                    view.Text(["font-heading text-4xl font-light italic leading-[1.2] tracking-tight lg:text-5xl"], quote));
                            }
                        }
                    });
                }

                if (book.Timeline.Count > 0)
                {
                    view.Column(["gap-6"], key: "years", props: whose, content: view =>
                    {
                        view.Text(["font-heading text-5xl font-light leading-tight tracking-tight lg:text-6xl"], Texts.Of(book.Tongue, "years"));
                        view.Column(["gap-0"], content: view =>
                        {
                            foreach (var entry in book.Timeline)
                            {
                                view.Box(["grid cursor-pointer grid-cols-[5.5rem_1fr] gap-x-5 border-t-2 border-foreground py-5 hover:bg-amber-100 lg:grid-cols-[8rem_1fr]"], key: entry.SentenceId, ariaLabel: W("show.spoken", $"{entry.Year.ToString(CultureInfo.InvariantCulture)}. {entry.Text}"),
                                    onClick: () => OpenSourceAsync(shown, entry.SentenceId), content: view =>
                                    {
                                        view.Text(["font-heading text-4xl font-light leading-none lg:text-5xl"], entry.Year.ToString(CultureInfo.InvariantCulture));
                                        view.Column(["gap-1"], content: view =>
                                        {
                                            if (entry.Place is { } where)
                                            {
                                                view.Text([Label], where);
                                            }

                                            view.Text(["font-heading text-2xl leading-snug"], entry.Text);
                                        });
                                    });
                            }
                        });
                    });
                }

                view.Text(["border-t-2 border-foreground pt-6 text-lg leading-relaxed text-muted-foreground"], Colophon(book, shown), key: "colophon", props: whose);

                // What the teller took out is in nobody's book, and stays here for them to put back
                if (shown == Shown.Mine && book.Out.Count > 0)
                {
                    view.Column(["gap-2 border-t-2 border-foreground pt-6"], key: "out", props: Private, content: view =>
                    {
                        view.Text([Label], W("out.title"));
                        view.Text(["text-lg text-muted-foreground"], W("out.more"));

                        foreach (var line in book.Out)
                        {
                            view.Row(["items-baseline justify-between gap-4 border-b border-border py-3"], key: line.Id, content: view =>
                            {
                                view.Text(["min-w-0 font-heading text-xl leading-snug text-muted-foreground"], line.Text);
                                view.Button([Button.OutlineMd, "h-11 shrink-0 text-base"], W("put.back"), key: "back", ariaLabel: W("put.back.this", line.Text), onClick: () => SetOutAsync(made, line.Id, false));
                            });
                        }
                    });
                }

                if (shown == Shown.Shared)
                {
                    NoteForm(view, book);
                }
                else if (shown == Shown.Mine)
                {
                    view.Button([Button.PrimaryMd, Big, "self-start"], desk.Sitting.Length > 0 ? W("go.on") : W("tell.more"), key: "more", onClick: async () =>
                    {
                        await BeginSittingAsync(made);
                        _place.Value = Place.Sitting;
                    });
                }
                else
                {
                    view.Button([Button.PrimaryMd, Big, "self-start"], W("own.story"), key: "own", onClick: async () => Open(Place.Home, isSample: false));
                }
            });
        });
    }

    /// <summary>What a book says about how it was made, in the book's language.</summary>
    private static string Colophon(BookView book, Shown shown)
    {
        var made = shown == Shown.Mine ? Texts.Of(book.Tongue, "colophon.you", Told(book))
            : book.Name.Length > 0 ? Texts.Of(book.Tongue, "colophon.name", Told(book), book.Name)
            : Texts.Of(book.Tongue, "colophon.teller", Told(book));
        return shown == Shown.Sample ? $"{made} {Texts.Of(book.Tongue, "colophon.sample")}" : made;
    }

    /// <summary>The name on the cover, which the teller types and can change.</summary>
    private void NameRow(UIView view, BookView book, Moment made)
    {
        if (book.Name.Length > 0 && !_isNaming.Value)
        {
            view.Button([Button.GhostMd, TextButton, "self-start"], W("name.change"), key: "name-change", onClick: async () =>
            {
                _nameDraft.Value = book.Name;
                _isNaming.Value = true;
            });
            return;
        }

        view.Column(["gap-3 border-2 border-foreground p-5"], key: "name", props: Private, content: view =>
        {
            view.Text(["text-xl font-bold"], W("name.q"));
            view.Row(["flex-wrap items-end gap-3"], content: view =>
            {
                view.Box(["min-w-0 flex-1 basis-64"], content: view => view.TextField(["default", Field, "h-14"], key: "name-field", ariaLabel: W("name.place"), placeholder: W("name.place"), maxLength: LongestName, bind: _nameDraft, clearOnSubmit: false, onSubmit: text => SetNameAsync(made, text)));
                view.Button([Button.OutlineMd, Quiet], W("name.put"), key: "name-set", onClick: () => SetNameAsync(made, _nameDraft.Value));
            });
        });
    }

    /// <summary>Where a reader leaves a question for the teller's next sitting.</summary>
    private void NoteForm(UIView view, BookView book) =>
        view.Column(["gap-4 border-2 border-foreground p-5 lg:p-7 print:hidden"], key: "note", content: view =>
        {
            view.Text(["font-heading text-4xl font-light leading-tight"], W("note.title"));
            view.Text(["text-lg text-muted-foreground"], W("note.text"));

            if (_isNoteSent.Value)
            {
                view.Text(["text-xl font-bold"], W("note.sent"), key: "sent");
            }

            view.TextField(["default", Field, "h-14"], key: "note-from", label: W("note.from"), maxLength: FamilyQuestion.LongestName, bind: _noteFrom);
            view.TextArea(["default", Field, "py-4"], key: "note-text", label: W("note.q"), rows: 3, maxLength: FamilyQuestion.LongestText, bind: _noteText);
            view.Button([Button.PrimaryMd, Big, "self-start"], W("note.send"), key: "note-send", onClick: LeaveNoteAsync);
        });

    /// <summary>The book as sheets of paper of the size it prints on. What a sheet holds is decided by Rules/Pages.cs.</summary>
    /// <param name="whose">The mark of what only the person at the screen may read, or null for the sample.</param>
    private void Printed(UIView view, BookView book, Shown shown, IReadOnlyDictionary<string, object>? whose) =>
        view.Box(["min-h-0 flex-1 overflow-y-auto bg-muted print:overflow-visible print:bg-card"], key: $"print-{shown}", props: whose, content: view =>
            view.Column(["items-center gap-8 px-4 py-8 print:block print:gap-0 print:p-0"], content: view =>
            {
                foreach (var (page, n) in Pages.Lay(book, Colophon(book, shown == Shown.Mine ? Shown.Shared : shown), Texts.Of(book.Tongue, "years")).Select((p, n) => (p, n)))
                {
                    view.Box([Sheet, page.Pieces[0].Kind == PieceKind.Cover ? "bg-blue-900" : "", n > 0 ? "break-before-page" : ""], key: $"p{n.ToString(CultureInfo.InvariantCulture)}", content: view =>
                    {
                        view.Column(["absolute inset-0 px-[12cqw] pb-[9cqw] pt-[8cqw]"], content: view =>
                        {
                            foreach (var (piece, i) in page.Pieces.Select((p, i) => (p, i)))
                            {
                                Printed(view, piece, book, $"{n.ToString(CultureInfo.InvariantCulture)}-{i.ToString(CultureInfo.InvariantCulture)}");
                            }
                        });

                        if (page.Number > 0)
                        {
                            view.Text(["absolute inset-x-0 bottom-[3.5cqw] text-center font-heading text-[2.6cqw]"], page.Number.ToString(CultureInfo.InvariantCulture));
                        }
                    });
                }
            }));

    private static void Printed(UIView view, Piece piece, BookView book, string key)
    {
        switch (piece.Kind)
        {
            case PieceKind.Cover:
                view.Column(["h-full justify-between py-[10cqw]"], key: key, content: view =>
                {
                    view.Column(["gap-[4cqw]"], content: view =>
                    {
                        view.Box(["h-[0.8cqw] w-[12cqw] bg-brand-solid"]);
                        view.Text(["break-words font-heading text-[12cqw] font-light leading-none tracking-tight text-amber-100"], piece.Text);
                    });
                    view.Text(["text-[3cqw] font-bold uppercase tracking-[0.18em] text-amber-100"], Texts.Of(book.Tongue, "cover.sub"));
                });
                break;
            case PieceKind.TitlePage:
                view.Column(["h-full justify-center gap-[3cqw] text-center"], key: key, content: view =>
                {
                    view.Text(["break-words font-heading text-[8cqw] font-light leading-none tracking-tight"], piece.Text);
                    view.Text(["text-[2.4cqw] font-bold uppercase tracking-[0.18em]"], Texts.Of(book.Tongue, "cover.sub"));
                    view.Text(["pt-[6cqw] font-heading text-[2.8cqw]"], Told(book));
                });
                break;
            case PieceKind.ChapterTitle or PieceKind.TimelineTitle:
                view.Text(["flex h-[32.55cqw] shrink-0 items-end pb-[7cqw] font-heading text-[7cqw] font-light leading-none tracking-tight"], piece.Text, key: key);
                break;
            case PieceKind.Quote:
                view.Text(["my-[4.65cqw] shrink-0 border-l-[0.6cqw] border-brand pl-[4cqw] font-heading text-[4.4cqw] font-light italic leading-[6.975cqw]"], piece.Text, key: key);
                break;
            case PieceKind.TimelineRow:
                view.Column(["shrink-0 pb-[4.65cqw]"], key: key, content: view =>
                {
                    view.Text(["font-heading text-[3.1cqw] font-bold leading-[4.65cqw]"], piece.Label);
                    view.Text(["font-heading text-[3.1cqw] leading-[4.65cqw]"], piece.Text);
                });
                break;
            case PieceKind.Colophon:
                view.Column(["h-full justify-end"], key: key, content: view => view.Text(["font-heading text-[2.8cqw] leading-[4.65cqw]"], piece.Text));
                break;
            default:
                view.Text(["shrink-0 pb-[4.65cqw] font-heading text-[3.1cqw] leading-[4.65cqw]"], piece.Text, key: key);
                break;
        }
    }

    /// <summary>The spoken words behind the sentence that was tapped, with the stretch the sentence came from marked.</summary>
    private void SourceDialog(UIView view, Desk desk)
    {
        var source = _source.Value;
        var made = new Moment(desk.Number, desk.Sitting);
        var isLink = app.Clients[ReactiveScope.ClientId]?.Parameters.Book is { Length: > 0 };
        var isMine = !_isSample.Value && !isLink;

        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-2xl overflow-y-auto rounded-[24px] print:hidden"], title: source?.IsTyped == true ? W("typed.title") : W("spoken.title"), description: "", open: source != null, onOpenChange: async open =>
        {
            if (!open)
            {
                _source.Value = null;
            }
        }, content: view =>
        {
            if (source == null)
            {
                return;
            }

            view.Column(["gap-5"], props: _isSample.Value && !isLink ? null : Private, content: view =>
            {
                view.Column(["gap-1"], content: view =>
                {
                    view.Text([Label], W("in.book"));
                    view.Text(["font-heading text-2xl leading-snug"], source.Sentence);
                });
                view.Column(["gap-1"], content: view =>
                {
                    view.Text([Label], W(source.IsTyped ? "typed.on" : "said.on", Tongues.Date(source.Day, PageTongue())));
                    view.Box(["block text-xl leading-relaxed"], content: view =>
                    {
                        view.Text(["inline text-muted-foreground"], source.Before);
                        view.Text(["inline rounded-sm bg-amber-100 font-bold"], source.Used);
                        view.Text(["inline text-muted-foreground"], source.After);
                    });
                });

                if (source.Asked.Length > 0)
                {
                    view.Column(["gap-1"], content: view =>
                    {
                        view.Text([Label], W("the.question"));
                        view.Text(["text-xl leading-snug"], source.Asked);
                    });
                }

                if (source.IsHidden)
                {
                    view.Text(["text-lg text-muted-foreground"], W("hidden.note"));
                }

                if (isMine)
                {
                    view.Button([Button.OutlineErrorSm, "h-12 self-start text-lg"], W("take.out"), key: "out", onClick: () => SetOutAsync(made, source.SentenceId, true));
                }
            });
        });

        if (isMine && _takenOut.Value is { } out_)
        {
            view.Row(["absolute inset-x-0 bottom-0 z-10 items-center justify-center gap-5 border-t-2 border-foreground bg-card px-5 py-4 print:hidden"], key: "undo", content: view =>
            {
                view.Text(["text-lg"], W("out.bar"));
                view.Button([Button.OutlineMd, Quiet, "min-h-12 py-2 text-lg"], W("put.back"), key: "put-back", onClick: () => SetOutAsync(made, out_, false));
                view.Button([Button.GhostMd, TextButton], W("fine"), key: "fine", onClick: async () => _takenOut.Value = null);
            });
        }
    }
}
