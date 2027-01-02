public partial class HeirloomApp
{
    private const string Label = "text-sm font-bold uppercase tracking-[0.16em] text-muted-foreground";
    private const string TextButton = "h-auto min-h-12 rounded-none px-0 py-2 text-lg font-bold text-foreground underline decoration-2 underline-offset-4 hover:bg-transparent hover:text-foreground";
    private const string Big = "h-auto min-h-16 rounded-full bg-brand-solid px-9 py-4 text-2xl font-bold text-primary-foreground hover:bg-brand-solid";
    private const string Quiet = "h-auto min-h-14 rounded-full border-2 border-foreground bg-transparent px-7 py-3 text-xl font-bold text-foreground hover:bg-muted";
    private const string Field = "w-full rounded-2xl border-2 border-foreground bg-card px-5 text-xl";

    private static readonly ClientAudioCaptureOptions Microphone = new() { AutoGainControl = true, EchoCancellation = true, NoiseSuppression = true };

    // What only the person at the screen may read: the story, the questions about it and the link that opens it. The platform leaves such a node out of the text its tools
    // and agents read, and paints it grey in the picture of the page that its feedback button sends
    private static readonly IReadOnlyDictionary<string, object> Private = new Dictionary<string, object> { [UIViewNode.PrivateProp] = "1" };

    private enum Place
    {
        Home,
        Sitting,
        Book,
        Print,
    }

    /// <summary>Whose book a page shows.</summary>
    private enum Shown
    {
        Mine,
        Sample,
        Shared,
    }

    private readonly ClientReactive<Place> _place = new(Place.Home);
    private readonly ClientReactive<bool> _isSample = new(false);
    private readonly ClientReactive<bool> _isAbout = new(false);
    private readonly ClientReactive<bool> _isInvite = new(false);
    private readonly ClientReactive<bool> _isTyping = new(false);
    private readonly ClientReactive<bool> _isNaming = new(false);

    // The page's visitor has not signed in, so what they tell is tied to their browser
    private readonly ClientReactive<bool> _isGuest = new(false);
    private readonly ClientReactive<string> _typed = new("");
    private readonly ClientReactive<Source?> _source = new(null);

    private void Render(UIView view)
    {
        if (app.Clients[ReactiveScope.ClientId] is not { } client)
        {
            return;
        }

        var desk = _desk.Value;
        var isLink = client.Parameters.Book is { Length: > 0 };
        var place = _place.Value;

        view.Box(["relative flex h-dvh w-full flex-col overflow-hidden bg-background text-foreground print:block print:h-auto print:overflow-visible"], content: view =>
        {
            if (isLink)
            {
                SharedBody(view, _shared.Value, place);
            }
            else if (_isSample.Value && place is Place.Book or Place.Print)
            {
                BookBody(view, Sample.Book, Shown.Sample, place, desk);
            }
            else if (place is Place.Book or Place.Print && !desk.Book.IsEmpty)
            {
                BookBody(view, desk.Book, Shown.Mine, place, desk);
            }
            else if (place == Place.Sitting && desk.Sitting.Length > 0)
            {
                SittingBody(view, desk);
            }
            else
            {
                HomeBody(view, desk);
            }

            SourceDialog(view, desk);
            AboutDialog(view);
            InviteDialog(view, desk);
        });
    }

    private void TopBar(UIView view, Action<UIView> actions) =>
        view.Row(["shrink-0 items-center justify-between gap-4 px-5 py-4 lg:px-10 print:hidden"], key: "top", content: view =>
        {
            view.Text(["font-heading text-2xl font-semibold tracking-tight"], "Heirloom");
            view.Row(["items-center gap-6"], content: actions);
        });

    private void Problem(UIView view)
    {
        if (_problem.Value is { } problem)
        {
            view.Box(["shrink-0 px-5 pb-2 lg:px-10 print:hidden"], key: "problem", content: view => view.Alert(problem, tone: SemanticTone.Warning, style: ["default", "text-lg"], onDismiss: async () => _problem.Value = null));
        }
    }

    private void HomeBody(UIView view, Desk desk)
    {
        var made = new Moment(desk.Number, desk.Sitting);
        var hasBook = !desk.Book.IsEmpty;

        TopBar(view, view => view.Button([Button.GhostMd, TextButton], W("about"), key: "about", onClick: async () => _isAbout.Value = true));
        Problem(view);
        view.Box(["min-h-0 flex-1 overflow-y-auto"], key: "home", content: view =>
            view.Box(["mx-auto grid w-full max-w-6xl grid-cols-1 items-center gap-10 px-5 pb-14 pt-4 lg:grid-cols-[1.15fr_1fr] lg:gap-16 lg:px-10 lg:pt-10"], content: view =>
            {
                view.Column(["gap-7"], content: view =>
                {
                    view.Text(["font-heading text-5xl font-light leading-[1.04] tracking-tight lg:text-7xl"], hasBook ? W("home.waiting") : W("home.pitch"));

                    if (!desk.IsLoaded)
                    {
                        view.Text(["text-xl text-muted-foreground"], desk.IsFailed ? W("book.cantopen") : W("book.opening"));

                        if (desk.IsFailed)
                        {
                            view.Button([Button.PrimaryMd, Big, "self-start"], W("retry"), key: "retry", onClick: () => LoadBookAsync(ReactiveScope.UserId));
                        }
                    }
                    else
                    {
                        view.Row(["flex-wrap items-center gap-4"], content: view =>
                        {
                            view.Button([Button.PrimaryMd, Big], desk.Sitting.Length > 0 ? W("go.on") : hasBook ? W("tell.more") : W("begin"), key: "begin", onClick: async () =>
                            {
                                await BeginSittingAsync(made);
                                _isSample.Value = false;
                                _place.Value = Place.Sitting;
                            });

                            if (hasBook)
                            {
                                view.Button([Button.OutlineMd, Quiet], W("read.mine"), key: "read", onClick: async () => Open(Place.Book, isSample: false));
                            }
                        });

                        if (hasBook)
                        {
                            view.Row(["flex-wrap items-center gap-x-8 gap-y-1"], content: view =>
                            {
                                view.Button([Button.GhostMd, TextButton], desk.Invite == null ? W("invite") : W("family.link"), key: "invite", onClick: async () => _isInvite.Value = true);
                                view.Button([Button.GhostMd, TextButton], W("read.sample"), key: "sample", onClick: async () => Open(Place.Book, isSample: true));
                            });

                            // Signing in now would open the account's own, empty book: the one told as a guest stays with this browser, and the page says so
                            if (_isGuest.Value)
                            {
                                view.Text(["max-w-xl text-lg leading-relaxed text-muted-foreground"], W("guest.book"), key: "guest");
                            }
                        }
                        else
                        {
                            view.Text(["max-w-xl text-xl leading-relaxed text-muted-foreground"], W("home.how"));

                            // Before the first sitting is the time to sign in: a book told as a guest can't be moved to an account afterwards
                            if (_isGuest.Value && desk.Sitting.Length == 0)
                            {
                                view.Column(["max-w-xl items-start gap-1"], key: "guest", content: view =>
                                {
                                    view.Text(["text-lg leading-relaxed text-muted-foreground"], W("guest.before"));
                                    view.Button([Button.GhostMd, TextButton], W("guest.signin"), key: "sign-in", onClick: async () => await ClientFunctions.LoginShowAsync(W("guest.reason")));
                                });
                            }

                            // A book's language is chosen before anything is in it
                            if (desk.Sitting.Length == 0)
                            {
                                view.Column(["gap-1"], key: "tongues", content: view =>
                                {
                                    view.Text([Label], W("home.language"));
                                    view.Row(["flex-wrap items-center gap-x-6 gap-y-0"], content: view =>
                                    {
                                        foreach (var tongue in Tongues.All)
                                        {
                                            view.Button([Button.GhostMd, TextButton, tongue == desk.Tongue ? "decoration-brand decoration-4" : "font-normal no-underline"], Tongues.Name(tongue), key: Tongues.Code(tongue),
                                                onClick: () => ChooseTongueAsync(made, tongue));
                                        }
                                    });
                                });
                            }
                        }
                    }

                    Waiting(view, desk, made);
                });

                view.Column(["items-center gap-6"], content: view =>
                {
                    if (hasBook)
                    {
                        view.Button([Button.GhostMd, "h-auto w-full max-w-sm rounded-none p-0 hover:bg-transparent"], key: "cover", ariaLabel: W("open.mine"), props: Private, onClick: async () => Open(Place.Book, isSample: false), content: view => Cover(view, desk.Book.Title, desk.Book.Tongue));
                        view.Text(["text-lg text-muted-foreground"], Told(desk.Book));
                    }
                    else
                    {
                        view.Button([Button.GhostMd, "h-auto w-full max-w-sm rounded-none p-0 hover:bg-transparent"], key: "cover", ariaLabel: W("open.sample"), onClick: async () => Open(Place.Book, isSample: true), content: view => Cover(view, Sample.Name, Tongue.English));
                        view.Murmur(["w-full max-w-sm"], Sample.Quotes, "Elsie", W("sample.murmur", "Elsie"));
                        view.Button([Button.GhostMd, TextButton], W("read.sample"), key: "sample", onClick: async () => Open(Place.Book, isSample: true));
                    }
                });
            }));
    }

    private void Open(Place place, bool isSample)
    {
        _isSample.Value = isSample;
        _place.Value = place;
    }

    /// <summary>The questions that readers left, which the interviewer will ask.</summary>
    private void Waiting(UIView view, Desk desk, Moment made)
    {
        if (desk.Waiting.Count == 0)
        {
            return;
        }

        view.Column(["gap-1 border-t-2 border-foreground pt-4"], key: "waiting", props: Private, content: view =>
        {
            view.Text([Label], desk.Waiting.Count == 1 ? W("family.one") : W("family.many"));

            foreach (var question in desk.Waiting)
            {
                view.Row(["items-baseline justify-between gap-4 border-b border-border py-3"], key: question.Id, content: view =>
                {
                    view.Text(["min-w-0 text-xl leading-snug"], question.Spoken(desk.Tongue));
                    view.Button([Button.OutlineErrorSm, "h-11 shrink-0 text-base"], W("remove"), key: "remove", ariaLabel: W("remove.from", question.From), onClick: () => RemoveQuestionAsync(made, question.Id));
                });
            }
        });
    }

    private static void Cover(UIView view, string name, Tongue tongue) =>
        view.Box(["relative aspect-[3/4] w-full overflow-hidden rounded-l-[6px] rounded-r-[18px] bg-blue-900 text-left shadow-2xl"], content: view =>
        {
            view.Box(["absolute inset-y-0 left-0 w-[7%] bg-blue-800"]);
            view.Box(["absolute right-[9%] top-0 h-[11%] w-[5%] bg-red-700"]);
            view.Column(["absolute inset-0 justify-between pb-[14%] pl-[16%] pr-[10%] pt-[22%]"], content: view =>
            {
                view.Column(["gap-4"], content: view =>
                {
                    view.Box(["h-1 w-14 bg-brand-solid"]);
                    view.Text(["whitespace-normal break-words font-heading text-5xl font-light leading-[1.02] tracking-tight text-amber-100"], name);
                });
                view.Text(["whitespace-normal text-lg font-bold uppercase tracking-[0.18em] text-amber-100"], Texts.Of(tongue, "cover.sub"));
            });
        });

    /// <summary>How many sittings a book was told in and when, in the book's language.</summary>
    private static string Told(BookView book)
    {
        var tongue = book.Tongue;
        var days = book.First is { } first && book.Last is { } last
            ? first == last ? Tongues.Date(first, tongue) : Texts.Of(tongue, "days.range", Tongues.Date(first, tongue, withYear: first.Year != last.Year), Tongues.Date(last, tongue))
            : "";
        return book.Sittings == 1 ? Texts.Of(tongue, "told.one", days) : Texts.Of(tongue, "told.many", book.Sittings.ToString(CultureInfo.InvariantCulture), days);
    }

    private void SittingBody(UIView view, Desk desk)
    {
        var made = new Moment(desk.Number, desk.Sitting);
        var question = desk.Question;

        TopBar(view, view =>
        {
            view.Button([Button.GhostMd, TextButton], _isMuted.Value ? W("sound.off") : W("sound.on"), key: "sound", onClick: () => MuteAsync(!_isMuted.Value));
            view.Button([Button.GhostMd, TextButton], W("about"), key: "about", onClick: async () => _isAbout.Value = true);
        });
        Problem(view);
        view.Box(["min-h-0 flex-1 overflow-y-auto"], key: "sitting", content: view =>
            view.Column(["mx-auto w-full max-w-4xl items-center gap-8 px-5 pb-8 pt-2 text-center lg:gap-10 lg:px-10 lg:pt-8"], content: view =>
            {
                view.Column(["items-center gap-3"], key: $"q{question.ToString(CultureInfo.InvariantCulture)}", props: Private, content: view =>
                {
                    view.Text([Label], desk.AskedBy.Length > 0 ? W("asks.from", desk.AskedBy) : W("asks"));
                    view.Text(["font-heading text-4xl font-light leading-[1.12] tracking-tight lg:text-6xl"], desk.Asked);
                });

                view.Row(["flex-wrap items-center justify-center gap-x-8 gap-y-1"], key: "ways", content: view =>
                {
                    view.Button([Button.GhostMd, TextButton], W("hear.again"), key: "again", onClick: () => HearAgainAsync(made, question));
                    view.Button([Button.GhostMd, TextButton], W("another"), key: "skip", onClick: () => AnotherQuestionAsync(made, question));
                    view.Button([Button.GhostMd, TextButton], _isTyping.Value ? W("dont.type") : W("type.instead"), key: "type", onClick: async () => _isTyping.Value = !_isTyping.Value);
                });

                if (_isTyping.Value)
                {
                    view.Column(["w-full gap-3"], key: "typing", content: view =>
                    {
                        view.TextArea(["default", Field, "py-4 text-left"], key: "typed", label: W("typed.label"), placeholder: W("typed.place"), rows: 4, maxLength: LongestTyped, bind: _typed, props: Private);

                        // While an answer is being written down the button rests, so that a second press does not put the same answer in the book again
                        view.Button([Button.OutlineMd, Quiet, "self-center"], W("put.in"), key: "send", disabled: desk.IsWriting, disabledReason: desk.IsWriting ? W("why.writing") : null, onClick: async () =>
                        {
                            // What can't be taken stays in the field, and so does what was typed while this was being written down
                            var sent = _typed.Value;
                            await TypeAsync(made, question, sent);

                            if (_typed.Value == sent)
                            {
                                _typed.Value = "";
                            }
                        });
                    });
                }

                if (desk.Fresh.Count > 0)
                {
                    view.Column(["w-full gap-3 border-t-2 border-foreground pt-6 text-left"], key: "fresh", props: Private, content: view =>
                    {
                        view.Text([Label], W("fresh"));

                        foreach (var (sentence, n) in desk.Fresh.Select((s, n) => (s, n)))
                        {
                            view.Text(["font-heading text-2xl leading-snug", n == desk.Fresh.Count - 1 ? "" : "text-muted-foreground"], sentence, key: $"f{n.ToString(CultureInfo.InvariantCulture)}");
                        }
                    });
                }
            }));

        // The button has one place on the page and stays there through every state of the sitting: taking it away would close an open microphone
        var whyNot = desk.IsListening ? W("why.listening") : desk.IsWriting ? W("why.writing") : null;
        view.Column(["group shrink-0 items-center gap-3 border-t-2 border-foreground bg-card px-5 pb-5 pt-4 text-center"], key: "dock", content: view =>
        {
            view.Text(["min-h-7 text-xl font-bold"], key: "state", text: desk.IsListening ? W("listening") : desk.IsWriting ? W("writing") : desk.Unsaved > 0 ? W("saving") : "");
            view.MicToggleButton(["default", MicButton.States, "h-36 w-36 shrink-0 touch-none select-none rounded-full bg-brand-solid text-xl font-bold leading-tight text-primary-foreground shadow-xl hover:bg-brand-solid lg:h-44 lg:w-44 lg:text-2xl"],
                key: "talk", permissionText: W("mic.on"), permissionDeniedText: W("mic.blocked"), audioOptions: Microphone, spaceToTalk: true,
                onPermissionChanged: async args =>
                {
                    // Without a microphone the story can still be typed
                    if (args.State != MediaPermissionState.Granted)
                    {
                        _isTyping.Value = true;
                        _problem.Value = W("mic.cant");
                    }
                }, content: view =>
                {
                    view.Text([MicButton.UnlessCapturing, "whitespace-normal px-3"], W("tap.talk"));
                    view.Text([MicButton.WhileCapturing, "whitespace-normal px-3"], W("tap.done"));
                });
            view.Button([Button.GhostMd, TextButton, "min-h-10 py-1"], W("enough"), key: "enough", disabled: whyNot != null, disabledReason: whyNot, onClick: async () =>
            {
                await EndSittingAsync(made);
                _place.Value = desk.Book.IsEmpty ? Place.Home : Place.Book;
            });
        });
    }

    private void SharedBody(UIView view, SharedPage? page, Place place)
    {
        if (page is { Book: { IsEmpty: false } book })
        {
            BookBody(view, book, Shown.Shared, place, _desk.Value);
            return;
        }

        TopBar(view, view => view.Button([Button.GhostMd, TextButton], W("about"), key: "about", onClick: async () => _isAbout.Value = true));
        Problem(view);
        view.Column(["mx-auto w-full max-w-3xl gap-6 px-5 pt-10 lg:px-10"], key: "shared-none", content: view =>
        {
            var (title, more) = page switch
            {
                null or { IsLoaded: false } => (W("shared.opening"), ""),
                { IsFailed: true } => (W("shared.failed"), W("shared.failed.more")),
                { Book: not null } => (W("shared.empty"), W("shared.empty.more")),
                _ => (W("shared.gone"), W("shared.gone.more")),
            };
            view.Text(["font-heading text-5xl font-light leading-tight"], title);

            if (more.Length > 0)
            {
                view.Text(["text-xl text-muted-foreground"], more);
            }

            if (page is { IsLoaded: true })
            {
                view.Button([Button.PrimaryMd, Big, "self-start"], W("own.story"), key: "own", onClick: async () => await ClientFunctions.NavigateToAsync(app.JoinUrl(new { })));
            }
        });
    }

    private void AboutDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-xl overflow-y-auto rounded-[24px] print:hidden"], title: W("about.title"), description: "", open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, content: view =>
            view.Column(["gap-5"], content: view =>
            {
                view.Column(["gap-3 text-lg leading-relaxed"], content: view =>
                {
                    foreach (var paragraph in new[] { "about.1", "about.2", "about.3", "about.4", "about.5" })
                    {
                        view.Text(["block"], W(paragraph), key: paragraph);
                    }

                    view.Text(["block text-base text-muted-foreground"], W("about.6"));
                });
                view.AlertDialog(title: W("delete.title"), description: W("delete.desc"), cancelLabel: W("cancel"), actionLabel: W("delete"), destructive: true,
                    onAction: DeleteMineAsync, key: "erase", trigger: view => view.Button([Button.OutlineErrorSm, "h-12 self-start text-lg"], W("delete.mine")));
            }));

    private void InviteDialog(UIView view, Desk desk)
    {
        var made = new Moment(desk.Number, desk.Sitting);

        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-xl overflow-y-auto rounded-[24px] print:hidden"], title: W("invite"), description: "", open: _isInvite.Value, onOpenChange: async open => _isInvite.Value = open, content: view =>
            view.Column(["gap-5 text-lg leading-relaxed"], content: view =>
            {
                if (desk.Invite is { } invite)
                {
                    view.Text(["block"], W("invite.has"));
                    view.Box(["contents"], props: Private, content: view => view.CopyField(app.JoinUrl(new { book = invite }), label: W("family.link"), style: ["default", "w-full"]));
                }
                else
                {
                    view.Text(["block"], W("invite.none"));
                }

                if (desk.Book.Hidden > 0)
                {
                    view.Text(["block"], desk.Book.Hidden == 1
                        ? W("hidden.one")
                        : W("hidden.many", desk.Book.Hidden.ToString(CultureInfo.InvariantCulture)), key: "hidden");

                    // Only what no check has read yet can be read again. What the check refused stays hidden
                    if (desk.Book.Unread > 0)
                    {
                        view.Button([Button.GhostMd, TextButton, "self-start"], W("check.again"), key: "recheck", onClick: () => CheckAgainAsync(made));
                    }
                }

                if (desk.Invite == null)
                {
                    view.Button([Button.PrimaryMd, Big, "self-start"], W("make.link"), key: "make", onClick: () => InviteAsync(made));
                }
                else
                {
                    view.AlertDialog(title: W("stop.title"), description: W("stop.desc"), cancelLabel: W("cancel"), actionLabel: W("stop"), destructive: true,
                        onAction: () => StopSharingAsync(made), key: "stop", trigger: view => view.Button([Button.OutlineErrorSm, "h-12 self-start text-lg"], W("stop")));
                }
            }));
    }
}
