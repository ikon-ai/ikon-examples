public partial class StampedeApp
{
    // The sheet of paper that everything is printed on: as large as fits the window, and always in the shape of a projector's picture, 16 by 9
    private const string Sheet = "relative aspect-video w-[min(100vw,177.78dvh)] overflow-hidden";

    // A paper label with a hard ink shadow, like everything that can be pressed
    private const string Label = "border-2 border-border bg-card text-foreground shadow-[4px_4px_0_#2B1D14]";

    // The big screen's buttons grow with the sheet, so that they can be found on a projector
    private const string OnSheet = "h-[min(3.4vw,6dvh)] px-[min(1.3vw,2.3dvh)] text-[length:min(1.2vw,2.1dvh)] whitespace-nowrap font-bold";
    private const string StartOnSheet = "h-[min(4.4vw,7.8dvh)] px-[min(2.2vw,3.9dvh)] text-[length:min(2vw,3.5dvh)] whitespace-nowrap border-2 border-border font-heading uppercase shadow-[4px_4px_0_#2B1D14]";

    private void Render(UIView view)
    {
        var isScreen = !InRoom || (IsHall && app.Clients[ReactiveScope.ClientId] is { } client && IsScreen(client.Parameters));

        view.Box(["relative flex h-dvh w-full items-center justify-center overflow-hidden text-foreground", isScreen && InRoom ? "bg-foreground" : "bg-background"], content: view =>
        {
            if (!InRoom)
            {
                Front(view);
            }
            else if (!IsHall || (!isScreen && _host.Value == null))
            {
                // A code that nobody has opened a big screen for is no hall either, such as a mistyped one
                view.Column(["h-full items-center justify-center gap-4 px-8 text-center"], key: "nowhere", content: view =>
                {
                    view.Heading(["font-heading text-4xl uppercase leading-none"], text: "No hall here", level: 1);
                    view.Text(["block text-lg font-semibold"], "Check the code on the big screen.");
                    view.Button([Button.PrimaryLg, "border-2 border-border font-heading text-xl uppercase"], "Back", onClick: () => ClientFunctions.NavigateToAsync(app.JoinUrl(new { })));
                });
            }
            else if (isScreen)
            {
                Screen(view);
            }
            else
            {
                Phone(view);
            }

            About(view);
        });
    }

    private void Problem(UIView view, string style)
    {
        if (_problem.Value is { } problem)
        {
            view.Box([style], key: "problem", content: view => view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null));
        }
    }

    /// <summary>The page without a room: a herd of computer animals plays above, and the two ways in are below.</summary>
    private void Front(UIView view)
    {
        view.Column(["h-full w-full"], content: view =>
        {
            view.Box(["relative flex min-h-0 w-full flex-none items-center justify-center overflow-hidden h-[56.25vw] md:h-auto md:flex-1"], key: "herd", content: view =>
                view.Box(["relative aspect-video h-full max-w-full overflow-hidden"], content: view => view.Stage("front", "", null, OpenAsync)));

            view.Column(["w-full flex-1 gap-4 border-t-4 border-border bg-card px-5 py-5 md:flex-none md:flex-row md:items-center md:gap-8 md:px-10 md:py-6"], key: "ways", content: view =>
            {
                view.Column(["gap-1 md:flex-1"], content: view =>
                {
                    view.Heading(["font-heading text-5xl uppercase leading-none tracking-tight text-primary md:text-6xl"], text: "Stampede", level: 1);
                    view.Text(["block text-base font-semibold md:text-lg"], "A hall full of phones becomes one herd. One big screen, four crowd games, and a commentator who calls every move.");
                });

                view.Column(["gap-3 md:w-[22rem]"], content: view =>
                {
                    Problem(view, "w-full");
                    view.Button([Button.PrimaryLg, "w-full font-heading text-xl uppercase shadow-[4px_4px_0_#2B1D14]"], "Host a stampede", icon: "megaphone", onClick: HostAsync);
                    view.Row(["flex-wrap items-center gap-2"], content: view =>
                    {
                        view.TextField(["default", "h-12 min-w-32 flex-1 border-2 border-border bg-background text-center text-xl font-bold uppercase tracking-widest"], bind: _codeDraft, placeholder: "Code", ariaLabel: "Code of a hall", maxLength: CodeLength + 3, onSubmit: async _ => await EnterRoomAsync());
                        view.Button([Button.SecondaryLg, "border-2 border-border font-bold"], "Join", onClick: EnterRoomAsync);
                    });
                    AboutButton(view, "self-start");
                });
            });
        });
    }

    /// <summary>A big screen in a hall. The first one's person has the controls.</summary>
    private void Screen(UIView view)
    {
        var page = ReactiveScope.ClientId;
        var isHost = ReactiveScope.UserId == _host.Value;
        var look = _look.Value;
        var mine = _mine.Value;

        view.Box([Sheet], content: view =>
        {
            view.Stage(isHost ? "host" : "watch", app.SessionIdentity.Room!, mine, OpenAsync);

            if (look.Phase == Phase.Lobby)
            {
                view.Box(["absolute left-[5.6%] top-[30%] w-[21%] border-[0.35vw] border-border bg-white p-[1.2%]"], key: "qr", content: view =>
                    view.QR(["h-auto w-full"], value: app.JoinUrl(new { room = app.SessionIdentity.Room })));
            }

            if (!isHost)
            {
                return;
            }

            if (_hostNotice.Value is { } notice)
            {
                view.Box(["absolute left-1/2 top-[1.5%] w-[44%] -translate-x-1/2"], key: "notice", content: view => view.Alert(notice, tone: SemanticTone.Warning, onDismiss: async () => _hostNotice.Value = null));
            }

            Problem(view, "absolute left-1/2 top-[9%] w-[44%] -translate-x-1/2");

            if (look.Phase is Phase.Lobby or Phase.Final)
            {
                view.Row([look.Phase == Phase.Lobby ? "absolute bottom-[3.4%] right-[3.2%] items-center gap-[1%]" : "absolute left-1/2 top-[11%] -translate-x-1/2 items-center gap-[1%] whitespace-nowrap"], key: "controls", content: view =>
                {
                    if (look.Phase == Phase.Lobby)
                    {
                        if (look.Bots > 0)
                        {
                            view.Button([Button.GhostMd, OnSheet], "Send the crowd home", key: "clear", onClick: async () => ChangeCrowd(0));
                        }

                        view.Button([Button.SecondaryMd, Label, OnSheet], "Add 100 animals", key: "crowd", icon: "plus", disabled: look.Bots >= MostCrowd, disabledReason: "That is the largest crowd the computer plays.", onClick: async () => ChangeCrowd(100));

                        if (mine is not { Standing: Standing.In })
                        {
                            view.Button([Button.SecondaryMd, Label, OnSheet], "Play here", key: "here", icon: "keyboard", onClick: async () => PlayHere());
                        }
                    }
                    else
                    {
                        view.Button([Button.SecondaryMd, Label, OnSheet], "Back to the lobby", key: "lobby", onClick: async () => End());
                    }

                    // A switch, so that nobody has to guess whether the word is what is or what a press does
                    view.Row([Label, OnSheet, "items-center gap-[0.6vw]"], key: "voice", content: view =>
                    {
                        view.Icon(["h-[1.3em] w-[1.3em]"], name: _wantsVoice.Value ? "volume-2" : "volume-x");
                        view.Text(["font-bold"], "Voice");
                        view.Switch(value: _wantsVoice.Value, ariaLabel: "Commentator's voice", onValueChange: async on => SetVoice(on));
                    });
                    view.Button([Button.PrimaryLg, StartOnSheet], look.Phase == Phase.Final ? "Again" : "Start", key: "start", icon: "play", onClick: StartAsync);
                });

                if (look.Phase == Phase.Lobby)
                {
                    AboutButton(view, "absolute bottom-[3.4%] left-[3.2%] text-[length:min(1vw,1.8dvh)]");
                }
            }
            else
            {
                // Beside the name of the game, inside the frame of the sheet, where it covers nothing that is drawn
                view.Button([Button.SecondarySm, Label, "absolute left-[19%] top-[5.1%] h-[min(2.6vw,4.6dvh)] px-[min(1vw,1.8dvh)] text-[length:min(1vw,1.8dvh)] whitespace-nowrap font-bold"], "End the show", key: "end", onClick: async () => End());
            }
        });
    }

    /// <summary>A phone in a hall: its animal's controls fill the page.</summary>
    private void Phone(UIView view)
    {
        var mine = _mine.Value;

        view.Box(["absolute inset-0 bg-background"], content: view =>
        {
            if (mine is { Standing: Standing.In })
            {
                view.Pad(mine, OpenAsync);
                view.Button([Button.SecondarySm, Label, "absolute right-3 top-3 font-bold"], "Name", key: "name", icon: "pencil", onClick: async () =>
                {
                    _isDeleted.Value = false;
                    _isAboutOpen.Value = true;
                });
            }
            else if (mine != null)
            {
                view.Column(["h-full items-center justify-center gap-4 px-8 text-center"], key: "out", content: view =>
                {
                    view.Heading(["font-heading text-4xl uppercase leading-none"], text: mine.Standing == Standing.Full ? "The herd is full" : "You are out of the herd", level: 1);
                    view.Text(["block text-lg font-semibold"], mine.Standing == Standing.Full ? "Watch the big screen and cheer." : "Your animal has left the hall.");

                    // A full herd has room again when somebody leaves
                    view.Button([Button.PrimaryLg, "border-2 border-border font-heading text-xl uppercase shadow-[4px_4px_0_#2B1D14]"], mine.Standing == Standing.Full ? "Try again" : "Join again", onClick: async () => JoinAgain());

                    AboutButton(view, "");
                });
            }

            // In the dialog the same words stand under the name field
            if (!_isAboutOpen.Value)
            {
                Problem(view, "absolute inset-x-3 top-16");
            }
        });
    }

    private void AboutButton(UIView view, string style) =>
        view.Button([Button.GhostSm, style, "font-semibold text-muted-foreground"], "About and your data", key: "about", onClick: async () =>
        {
            _isDeleted.Value = false;
            _isAboutOpen.Value = true;
        });

    private void About(UIView view)
    {
        var mine = _mine.Value;
        var hasAnimal = InRoom && mine is { Standing: Standing.In };

        view.Dialog(contentStyle: ["default", "max-w-md border-2 border-border bg-card"], key: "about-dialog", title: hasAnimal ? "Your animal" : "About Stampede", open: _isAboutOpen.Value, onOpenChange: async open => _isAboutOpen.Value = open, content: view =>
        {
            if (!_isAboutOpen.Value)
            {
                return;
            }

            view.Column(["gap-3 text-sm"], content: view =>
            {
                if (hasAnimal)
                {
                    view.Row(["flex-wrap items-center gap-2"], key: "naming", content: view =>
                    {
                        view.TextField(["default", "h-12 min-w-40 flex-1 border-2 border-border bg-background text-lg font-bold"], bind: _nameDraft, placeholder: mine!.Name ?? "Name on the big screen", ariaLabel: "Name on the big screen", maxLength: Names.Longest, onSubmit: async _ => await SendNameAsync());
                        view.Button([Button.PrimaryMd, "border-2 border-border font-bold"], _isNaming.Value ? "Checking" : "Send", disabled: _isNaming.Value, disabledReason: "The name is being checked.", onClick: SendNameAsync);
                    });

                    if (_problem.Value is { } problem)
                    {
                        view.Text(["block font-semibold text-destructive"], key: "name-problem", text: problem);
                    }
                    else if (_notice.Value is { } notice)
                    {
                        view.Text(["block font-semibold"], key: "name-notice", text: notice);
                    }
                }

                view.Text(["block"], "A name you type is shown to the hall on the big screen. First it is checked by AI models of OpenAI and Google, and a name that isn't fit, or that nobody could check, is not shown. Neither trains on it. OpenAI keeps nothing, and Google keeps what looks like misuse for up to 90 days.");
                view.Text(["block"], "After a round, a model of xAI writes a line for the commentator from the results, the scores and the size of the herd, and OpenAI checks it. A voice of Google says the commentator's lines. They never have a name that somebody typed.");
                view.Text(["block"], "Stampede keeps no names and no points. A herd lives in its room and is gone when the room closes. Stampede counts the names you had checked and the shows with a voice you started today, and deletes the counts the next night.");

                if (_isDeleted.Value)
                {
                    view.Text(["block font-semibold"], key: "deleted", text: "Your animal and its name are gone from every hall. Today's counts stay until tomorrow.");
                }
                else
                {
                    view.Button([Button.OutlineErrorSm, "self-start"], "Delete my data", key: "delete", icon: "trash-2", onClick: ForgetMeAsync);
                }
            });
        });
    }
}
