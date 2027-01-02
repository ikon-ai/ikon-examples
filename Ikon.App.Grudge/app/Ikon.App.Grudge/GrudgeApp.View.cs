public partial class GrudgeApp
{
    private void Render(UIView view)
    {
        view.Box(["relative h-dvh w-full overflow-hidden bg-background text-foreground select-none"], content: view =>
        {
            if (app.Clients[ReactiveScope.ClientId] is not { } client)
            {
                return;
            }

            var stand = _stand.Value;
            var card = _card.Value;
            view.GrudgeArena(card?.No ?? stand.No, card?.Plan ?? stand.Plan, stand.People, client.SessionId, card != null, card == null ? _line.Value : "", _dialog.Value != Dialog.None, _isMuted.Value, async () => Show());

            if (card != null)
            {
                CardPage(view, card, client);
                return;
            }

            Buttons(view);

            if (stand.Mode is BossMode.Beaten or BossMode.Gloats || stand.Mode == BossMode.Preens)
            {
                ResultPanel(view, stand);
            }

            if (CanTalk(stand.Mode))
            {
                Talk(view, stand);
            }

            if (stand.People.All(p => p.Client != client.SessionId))
            {
                view.Box(["pointer-events-none absolute inset-x-4 top-1/3 flex justify-center"], key: "full", content: view =>
                    view.Text(["rounded-2xl bg-card px-5 py-3 text-lg font-bold"], "The arena is full. You get the next free place."));
            }

            if (_dialog.Value == Dialog.None)
            {
                view.Box(["absolute inset-x-3 top-24 z-20 mx-auto max-w-md"], key: "problem", content: Problem);
            }

            FriendsDialog(view);
            StoryDialog(view, stand);
            SettingsDialog(view);
            ForgetDialog(view);
        });
    }

    private void Problem(UIView view)
    {
        if (_problem.Value is { } problem)
        {
            view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null);
        }
    }

    private void Buttons(UIView view) =>
        view.Row(["absolute right-3 top-3 md:right-5 md:top-5 z-10 gap-2"], key: "buttons", content: view =>
        {
            RoundButton(view, "users", "Fight with friends", async () =>
            {
                _newRoom.Value = InRoom ? app.SessionIdentity.Room! : NewId();
                _dialog.Value = Dialog.Friends;
            });
            RoundButton(view, "book-open", "The Duke's story", async () =>
            {
                _dialog.Value = Dialog.Story;
                _story.Value = await StoryAsync();
            });
            RoundButton(view, _isMuted.Value ? "volume-x" : "volume-2", _isMuted.Value ? "Turn the sound on" : "Turn the sound off", () => MuteAsync(!_isMuted.Value));
            RoundButton(view, "user-round", "Your name", async () => _dialog.Value = Dialog.Settings);
        });

    private static void RoundButton(UIView view, string icon, string label, Func<Task> onClick) =>
        view.Button([Button.SecondaryMd, "size-11 rounded-full border-0 bg-card p-0 shadow-md"], key: icon, icon: icon, ariaLabel: label, onClick: onClick);

    /// <summary>The field for talking to the boss. It stays in its place while somebody talks, so that the microphone goes on.</summary>
    private void Talk(UIView view, Stand stand) =>
        view.Column(["pointer-events-none absolute inset-x-3 bottom-60 z-10 gap-2 md:inset-x-auto md:bottom-6 md:left-6 md:w-96"], key: "talk", content: view =>
        {
            var promise = stand.Deal switch
            {
                Deal.GentleStart => "The Duke promised to begin slowly",
                Deal.SparesPillars => "The Duke promised to spare the lipsticks",
                _ => null,
            };

            if ((promise ?? Temper.Show(stand.Mood)) is { } mood)
            {
                view.Text(["w-fit rounded-full bg-brand-solid px-4 py-1 text-sm font-semibold text-white"], mood);
            }

            view.Composer(["default", "pointer-events-auto rounded-full border-0 bg-card shadow-lg"], key: "say", placeholder: "Flatter the Duke, or insult his hair", ariaLabel: "Say something to the Duke", maxRows: 2, spaceToTalk: false,
                onSubmit: async words => await TalkAsync(words), onTalk: async words => await TalkAsync(words));
        });

    private void ResultPanel(UIView view, Stand stand)
    {
        // Whoever comes in later has nothing to do with it
        if (_result.Value is not { } result || result.People.All(p => p.Client != ReactiveScope.ClientId))
        {
            return;
        }

        view.Column(["absolute left-3 top-32 md:left-6 md:top-28 z-10 w-64 md:w-80 gap-3 rounded-3xl bg-card p-4 md:p-5 shadow-xl"], key: $"result-{result.No}-{result.IsWon}", content: view =>
        {
            view.Text(["text-2xl md:text-3xl font-extrabold leading-tight"], result.IsWon ? $"You beat form {result.No}!" : "The Duke keeps his hair");
            view.Column(["gap-1"], content: view =>
            {
                view.Text(["text-sm text-muted-foreground"], "Damage to the Duke's pride");

                foreach (var person in Shown(result.People))
                {
                    var isMe = person.Client == ReactiveScope.ClientId;
                    view.Row(["items-center justify-between gap-3", isMe ? "font-extrabold" : ""], key: $"person-{person.Seat}", content: view =>
                    {
                        view.Text(["min-w-0 truncate"], person.Name);
                        view.Text(["tabular-nums"], ((int)person.Damage).ToString(CultureInfo.InvariantCulture));
                    });
                }
            });

            if (PlanRules.ToAnswer(result.Habits).FirstOrDefault() is { } habit)
            {
                view.Column(["gap-0.5 rounded-2xl bg-muted px-3 py-2"], content: view =>
                {
                    view.Text(["text-sm text-muted-foreground"], "The Duke noticed");
                    view.Text(["font-semibold leading-snug"], habit.Text);
                });
            }

            // A win in a room is shown without the room, whose address is only for the friends in it
            if (result.CardId is { } card)
            {
                view.CopyField(app.JoinUrl(new { card }), label: "Show this win to somebody", style: ["default", "w-full"]);
            }
        });
    }

    /// <summary>The best few, and always the one who looks.</summary>
    private static IEnumerable<Arena.Person> Shown(IReadOnlyList<Arena.Person> people) =>
        people.Where((p, i) => i < 4 || p.Client == ReactiveScope.ClientId);

    private void CardPage(UIView view, Card card, IClient<ClientParameters> client) =>
        view.Column(["pointer-events-none absolute inset-0 items-center justify-end p-5 pb-24 md:p-10"], key: "card", content: view =>
        {
            view.Column(["items-center gap-4"], content: view =>
            {
                view.Text(["max-w-xl rounded-2xl bg-card px-5 py-3 text-center text-lg font-bold"], $"{Together(card.Winners)}, {card.BeatenAt.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}");
                view.Button([Button.PrimaryLg, "pointer-events-auto h-14 rounded-full px-10 text-xl font-extrabold"], "Now fight the Duke yourself", key: "fight", onClick: async () =>
                {
                    _card.Value = null;
                    await EnterAsync(client.SessionId, client.UserId, client.Context.Locale);
                });

                if (card.Winners.Any(w => w.UserId == client.UserId))
                {
                    view.Button([Button.SecondarySm, "pointer-events-auto rounded-full"], "Take my name off", key: "unname", onClick: TakeNameOffAsync);
                }
            });
        });

    /// <summary>Names in a sentence, and how many more there are.</summary>
    private static string Together(IReadOnlyList<Winner> winners) => Together([.. winners.Select(w => w.Name)]);

    private static string Together(IReadOnlyList<string> names) => names.Count switch
    {
        0 => "Somebody",
        1 => names[0],
        <= 4 => $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}",
        _ => $"{string.Join(", ", names.Take(3))} and {names.Count - 3} more",
    };

    private void FriendsDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-sm"], title: "Fight with friends", description: InRoom ? "Everybody with the link fights your room's boss." : "Your room gets a Duke of its own. He remembers only the people who fight him there.", open: _dialog.Value == Dialog.Friends, onOpenChange: async open => _dialog.Value = open ? Dialog.Friends : Dialog.None, content: view =>
            view.Column(["items-stretch gap-4"], content: view =>
            {
                var link = app.JoinUrl(new { room = _newRoom.Value });
                view.Box(["mx-auto rounded-2xl bg-white p-3"], content: view => view.QR(["size-48"], value: link, size: 192, alt: "Join the room with a phone"));
                view.CopyField(link, label: "Link to the room", style: ["default", "w-full"]);

                if (!InRoom)
                {
                    view.Button([Button.PrimaryMd, "rounded-full"], "Go to the room", onClick: async () => await ClientFunctions.NavigateToAsync(link));
                }
            }));

    private void StoryDialog(UIView view, Stand stand) =>
        view.Dialog(contentStyle: ["default", "max-w-lg max-h-[85dvh]"], title: InRoom ? "Your Duke's story" : "The Duke's story", description: "Every form the Duke has had, and who beat it.", open: _dialog.Value == Dialog.Story, onOpenChange: async open => _dialog.Value = open ? Dialog.Story : Dialog.None, content: view =>
            view.Column(["max-h-[60dvh] gap-0 overflow-y-auto pr-2"], content: view =>
            {
                if (_story.Value is not { } story)
                {
                    view.Spinner(["mx-auto size-6"]);
                    return;
                }

                foreach (var chapter in story)
                {
                    view.Row(["gap-4 border-b border-border py-3 last:border-0"], key: $"form-{chapter.No}", content: view =>
                    {
                        view.Text(["w-10 shrink-0 text-right text-3xl font-extrabold tabular-nums leading-none"], $"{chapter.No}");
                        view.Column(["min-w-0 gap-1"], content: view =>
                        {
                            view.Text(["text-lg font-bold leading-tight"], Capital(chapter.Plan.Title));

                            if (chapter.Plan.Learned.Count > 0)
                            {
                                view.Text(["text-sm"], $"The Duke had learned what to do about people who {string.Join(" and ", chapter.Plan.Learned.Select(Doing))}.");
                            }

                            view.Text(["text-sm text-muted-foreground"], chapter.BeatenAt is { } at
                                ? $"Beaten by {Together(chapter.Winners)}, {at.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}"
                                : chapter.Rounds == 0 ? "Not beaten yet" : $"Not beaten yet, after {chapter.Rounds} {(chapter.Rounds == 1 ? "round" : "rounds")}");
                        });
                    });
                }
            }));

    private static string Capital(string title) => title.Length == 0 ? title : char.ToUpperInvariant(title[0]) + title[1..];

    private static string Doing(HabitKind habit) => habit switch
    {
        HabitKind.DodgesLeft => "dodge left",
        HabitKind.DodgesRight => "dodge right",
        HabitKind.DodgesBack => "dodge backwards",
        HabitKind.HidesBehindPillar => "hide behind a lipstick",
        HabitKind.ThrowsFromFar => "throw from far away",
        HabitKind.StaysClose => "stand right under his nose",
        HabitKind.HelpsSameFriend => "always help the same friend",
        _ => "fall for the same trick",
    };

    private void SettingsDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-md"], title: "What should the Duke call you?", description: "", open: _dialog.Value == Dialog.Settings, onOpenChange: async open =>
        {
            _dialog.Value = open ? Dialog.Settings : Dialog.None;
            _problem.Value = null;
        }, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                view.Row(["items-end gap-2"], content: view =>
                {
                    view.TextField(["default", "flex-1"], bind: _nameDraft, label: "Your name", placeholder: _names.GetValueOrDefault(ReactiveScope.ClientId, ""), maxLength: Words.LongestName, onSubmit: async _ => await RenameAsync(), clearOnSubmit: false);
                    view.Button([Button.PrimaryMd, "rounded-full"], "Save", onClick: RenameAsync);
                });
                Problem(view);
                view.Column(["gap-2 text-sm text-muted-foreground"], content: view =>
                {
                    view.Text(["block"], "The Duke's voice is an AI voice, and an AI plans his next form. What he says you did is counted, never guessed. The name you choose is checked, and it is shown to others in the arena, in his story and on your wins. Without one you have a nickname. The counts are kept so that he knows you when you come back. After 90 days away you are forgotten.");
                    view.Text(["block"], "Drawn with three.js, MIT License. Letters: Bricolage Grotesque by Mathieu Triay, SIL Open Font License.");
                });
                view.Button([Button.OutlineErrorSm, "w-fit rounded-full"], "Delete my data", key: "forget", onClick: async () => _dialog.Value = Dialog.Forget);
            }));

    private void ForgetDialog(UIView view) =>
        view.AlertDialog(open: _dialog.Value == Dialog.Forget, onOpenChange: async open => _dialog.Value = open ? Dialog.Forget : Dialog.None, title: "Delete your data?", description: "Your name goes from the arena, his story and your wins, and he forgets what you did. This can't be undone.",
            cancelLabel: "Keep it", actionLabel: "Delete", actionStyle: [Button.ErrorMd], onAction: ForgetMeAsync);
}
