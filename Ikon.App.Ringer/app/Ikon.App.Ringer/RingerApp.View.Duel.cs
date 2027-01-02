/// <summary>The riddles: two answers under one name, the last table, and the card.</summary>
public partial class RingerApp
{
    private void OpenPage(UIView view, Game game)
    {
        if (game.Duel is not { } duel)
        {
            return;
        }

        var writer = _library.WriterOf(duel);
        var isTold = game.Beat == Beat.Reveal;
        view.Column(["my-auto w-full items-center gap-3 md:gap-5"], content: view =>
        {
            view.Heading([Title, "text-center text-2xl md:text-5xl"], text: !isTold ? $"Which one did {writer.Name} write?" : duel.Fooled > 0 ? "The Ringer fooled you" : "You saw through it", level: 1);

            if (!isTold)
            {
                view.Row(["w-full flex-wrap items-center justify-center gap-2"], key: "lines", content: view =>
                {
                    view.Text(["font-semibold max-md:w-full max-md:text-center max-md:text-sm"], $"{writer.Name} writes like this:");

                    foreach (var sample in _library.SamplesOf(writer, duel.Question.Id, Library.Shown))
                    {
                        view.Text([$"block max-w-[22rem] rounded-2xl px-3.5 py-1.5 text-sm leading-snug md:text-base", $"bg-[{Look.Inks[writer.Color]}]"], key: sample.Answer.Text, text: sample.Answer.Text);
                    }
                });
            }

            Sides(view, duel, game.Beat, writer.ToPlayer(), duel.Guesses.TryGetValue(ReactiveScope.UserId, out var mine) ? mine : null, isTold || game.Beat == Beat.Hush, GuessAsync);

            if (isTold)
            {
                view.Row(["flex-wrap justify-center gap-3"], key: "next", content: view =>
                {
                    view.Button([Button.PrimaryLg, Pill, "px-8 text-lg"], "Now you", onClick: async () => ToLobby());
                    view.Button([Button.OutlineLg, Pill], "One more", onClick: async () => AnotherReady());
                });
            }
        });
    }

    private void DuelPage(UIView view, Game game)
    {
        if (game.Duel is not { } duel || game.Find(duel.Who) is not { } person)
        {
            return;
        }

        var me = ReactiveScope.UserId;
        var isTold = game.Beat == Beat.Reveal;
        var isMine = duel.Who == me;
        view.Column(["my-auto w-full items-center gap-3 md:gap-5"], content: view =>
        {
            view.Heading([Title, "text-center text-2xl md:text-6xl"], level: 1, text:
                isTold ? duel.Guesses.Count == 0 ? "Nobody guessed" : duel.Fooled == 0 ? "Nobody fell for it" : $"{duel.Fooled} of {duel.Guesses.Count} fooled" :
                isMine ? "Keep a straight face" :
                RiddleOf(duel, person.Name));

            if (!isTold)
            {
                view.Box(["w-full max-w-xl"], content: view => Clock(view, game, Rules.GuessSeconds));
            }

            Sides(view, duel, game.Beat, person, duel.Guesses.TryGetValue(me, out var mine) ? mine : null, isMine || IsBigScreen || game.Beat != Beat.Guess || game.Find(me) == null, async side => Guess(side));

            if (isTold)
            {
                view.Text(["block text-center font-semibold md:text-xl"], key: "read", text: ReadOf(duel, person));
            }
            else
            {
                Guessers(view, game, duel);
            }
        });
    }

    private void Guess(int side)
    {
        var id = ReactiveScope.UserId;
        Act(g => Rules.WhyNotGuess(g, id, side), g => Rules.Guess(g, id, side));
    }

    private static string RiddleOf(Duel duel, string name) => $"Which one did {name} {duel.Question.Kind switch { Kind.Draw => "draw", Kind.Say => "say", _ => "write" }}?";

    private static string ReadOf(Duel duel, Player person) => duel.Question.Kind == Kind.Draw
        ? $"The Ringer had seen {duel.Read} {(duel.Read == 1 ? "drawing" : "drawings")} by {person.Name}."
        : $"The Ringer had read {duel.Read} {(duel.Read == 1 ? "line" : "lines")} by {person.Name}.";

    /// <summary>Who has guessed, but not what.</summary>
    private static void Guessers(UIView view, Game game, Duel duel) =>
        view.Row(["flex-wrap justify-center gap-2"], key: "guessers", content: view =>
        {
            foreach (var player in game.Players.Where(p => p.Id != duel.Who))
            {
                var isIn = duel.Guesses.ContainsKey(player.Id);
                view.Box([isIn ? "" : "opacity-35"], key: player.Id, ariaLabel: $"{player.Name}{(isIn ? " has guessed" : "")}", content: view => Face(view, player, "size-10 md:size-12"));
            }
        });

    /// <summary>The two answers. Until the reveal both are drawn in the same way, so that nothing in the page tells them apart.</summary>
    private void Sides(UIView view, Duel duel, Beat beat, Player person, int? mine, bool isLocked, Func<int, Task> guess)
    {
        var isTold = beat == Beat.Reveal;

        if (!isTold)
        {
            view.Text(["block text-center font-semibold text-muted-foreground md:text-xl"], key: "question", text: duel.Question.Text);
            view.Spot(["h-28 w-full max-w-md", duel.Real.IsDrawing ? "md:h-[19dvh]" : "md:h-[min(15rem,26dvh)]"]);
            view.KeyboardListener(global: true, keys: ["1", "2"], onKeyDown: async args =>
            {
                if (!isLocked)
                {
                    await guess(args.Key == "1" ? 0 : 1);
                }
            });
        }

        view.Box(["grid w-full max-w-6xl gap-3 md:grid-cols-2 md:gap-6", isTold ? duel.Real.IsDrawing ? "md:pt-[19dvh]" : "md:pt-[min(15rem,26dvh)]" : ""], key: "sides", content: view =>
        {
            for (var i = 0; i < 2; i++)
            {
                Side(view, duel, i, beat, person, mine == i, isLocked, guess);
            }
        });
    }

    private void Side(UIView view, Duel duel, int side, Beat beat, Player person, bool isChosen, bool isLocked, Func<int, Task> guess)
    {
        var answer = duel.Side(side);
        var isTold = beat == Beat.Reveal;
        var isReal = side == duel.RealSide;
        view.Column(["relative min-w-0 gap-2", isTold && !isReal ? "max-md:pt-24" : ""], key: $"side-{side}", content: view =>
        {
            if (isTold && !isReal)
            {
                view.Spot(["absolute inset-x-0 h-24 max-md:top-0 md:bottom-full", answer.IsDrawing ? "md:h-[19dvh]" : "md:h-[min(15rem,26dvh)]"]);
            }

            view.Button(["flex w-full flex-1 cursor-pointer flex-col items-center justify-center gap-3 whitespace-normal rounded-[2rem] px-5 py-6 text-center outline-none transition-transform duration-150 focus-visible:ring-4 focus-visible:ring-foreground disabled:pointer-events-none md:min-h-[30dvh] md:px-10 md:py-6",
                    isTold ? isReal ? $"bg-[{Look.Inks[person.Color]}] text-foreground" : $"bg-[{Look.Ringer}] text-foreground motion-[0:rotate-0,25:-rotate-2,50:rotate-2,100:rotate-0] motion-duration-450ms" :
                    isChosen ? "bg-foreground text-card scale-[1.02]" : "bg-card text-foreground hover:scale-[1.02] active:scale-[0.98]"],
                key: "answer", disabled: isLocked, ariaLabel: $"{(side == 0 ? "First" : "Second")} answer: {(answer.IsDrawing ? "a drawing" : answer.Text)}", onClick: () => guess(side), content: view =>
                {
                    if (answer.IsDrawing)
                    {
                        view.Ink(["aspect-square w-full max-w-[18dvh] md:max-w-[32dvh]"], answer.Ink, side == 0 ? "First drawing" : "Second drawing", 2600);
                    }
                    else
                    {
                        view.Text([$"block text-balance font-semibold leading-tight {SizeOf(answer.Text)}"], answer.Text);
                    }

                    if (isTold)
                    {
                        view.Row(["items-center gap-2"], content: view =>
                        {
                            if (isReal)
                            {
                                view.Box(["rounded-full bg-card p-1"], content: view => Face(view, person, "size-10"));
                            }

                            view.Text(["font-heading font-extrabold md:text-xl"], isReal ? person.Name : "The Ringer");
                        });
                    }
                });

            if (isTold)
            {
                view.Row(["min-h-10 flex-wrap justify-center gap-1.5"], key: "takers", content: view =>
                {
                    foreach (var id in duel.Guesses.Where(g => g.Value == side).Select(g => g.Key))
                    {
                        if (_game.Value.Find(id) is { } taker)
                        {
                            Face(view, taker, "size-10 motion-[0:scale-0,60:scale-120,100:scale-100] motion-duration-350ms", id);
                        }
                    }
                });
            }
        });
    }

    // Both sides get their size by the same rule, so that size says nothing
    private static string SizeOf(string text) => text.Length < 24 ? "text-2xl md:text-5xl" : text.Length < 70 ? "text-xl md:text-4xl" : "text-lg md:text-3xl";

    private void TablePage(UIView view, Game game)
    {
        var me = ReactiveScope.UserId;
        var isTold = game.Beat == Beat.Reveal;
        var mine = game.Hunches.TryGetValue(me, out var hunch) ? hunch : -1;
        view.Column(["my-auto w-full items-center gap-3 md:gap-5"], content: view =>
        {
            var found = game.Hunches.Count(h => game.Seats[h.Value].Who.Length == 0);
            view.Heading([Title, "text-center text-2xl md:text-5xl"], text: !isTold ? "Which one is the machine?" : found == 0 ? "Nobody found the Ringer" : $"{found} of {game.Hunches.Count} found the Ringer", level: 1);
            view.Text(["block text-center font-semibold text-muted-foreground md:text-xl"], game.Question!.Text);

            if (!isTold)
            {
                view.Box(["w-full max-w-xl"], content: view => Clock(view, game, Rules.TableSeconds));
                view.Spot(["h-20 w-full max-w-md md:h-32"]);
            }

            view.Row(["w-full flex-wrap items-stretch justify-center gap-2 md:gap-4", isTold ? "md:pt-28" : ""], key: "seats", content: view =>
            {
                for (var i = 0; i < game.Seats.Count; i++)
                {
                    Place(view, game, i, i == mine, me);
                }
            });
        });
    }

    private void Place(UIView view, Game game, int index, bool isChosen, string me)
    {
        var seat = game.Seats[index];
        var isTold = game.Beat == Beat.Reveal;
        var who = game.Find(seat.Who);
        view.Column(["relative w-full min-w-0", isTold && who == null ? "max-md:pt-20" : "", game.Seats.Count > 4 ? "md:w-[calc((100%-2rem)/3)]" : "md:w-[calc((100%-1rem)/2)]"], key: $"seat-{index}", content: view =>
        {
            if (isTold && who == null)
            {
                view.Spot(["absolute inset-x-0 h-20 max-md:top-0 md:bottom-full md:h-28"]);
            }

            view.Button(["flex w-full flex-1 cursor-pointer flex-col items-start gap-1.5 whitespace-normal rounded-3xl px-5 py-4 text-left outline-none transition-transform duration-150 focus-visible:ring-4 focus-visible:ring-foreground disabled:pointer-events-none md:px-7 md:py-5",
                    isTold ? who == null ? $"bg-[{Look.Ringer}] text-foreground" : $"bg-[{Look.Inks[who.Color]}] text-foreground" : isChosen ? "bg-foreground text-card" : "bg-card text-foreground hover:scale-[1.02]"],
                key: "answer", disabled: IsBigScreen || game.Beat != Beat.Guess || seat.Who == me || game.Find(me) == null, ariaLabel: $"{seat.Alias}: {seat.Answer.Text}", onClick: async () => Hunch(index), content: view =>
                {
                    view.Text(["block font-heading text-sm font-bold md:text-base"], isTold ? $"{seat.Alias} was {who?.Name ?? "the Ringer"}" : seat.Who == me ? $"{seat.Alias} (you)" : seat.Alias);
                    view.Text(["block text-lg font-semibold leading-snug md:text-2xl"], seat.Answer.Text);

                    if (isTold)
                    {
                        view.Row(["flex-wrap gap-1"], content: view =>
                        {
                            foreach (var taker in game.Hunches.Where(h => h.Value == index).Select(h => game.Find(h.Key)).OfType<Player>())
                            {
                                view.Box(["rounded-full bg-card p-0.5"], key: taker.Id, content: view => Face(view, taker, "size-8"));
                            }
                        });
                    }
                });
        });
    }

    /// <summary>What a link to a card shows: the riddle first, and the person's story when it is solved.</summary>
    private void CardPage(UIView view)
    {
        var card = _card.Value;
        var isTold = _cardGuess.Value != null;
        var person = card == null ? null : new Player("", card.Name, card.Color, card.Face);
        Problem(view);
        view.Column(["min-h-0 w-full flex-1 overflow-y-auto"], content: view =>
            view.Column(["m-auto w-full max-w-[88rem] items-center gap-3 px-4 py-6 md:gap-5 md:px-10"], content: view =>
            {
                if (card == null || person == null)
                {
                    view.Heading([Title, "text-center text-3xl md:text-5xl"], text: "This card isn't here any more", level: 1);
                    view.Spot(["h-52 w-full"]);
                    view.Button([Button.PrimaryLg, Pill], "Play Ringer", onClick: PlayOwnAsync);
                    return;
                }

                view.Heading([Title, "text-center text-2xl md:text-5xl"], text: !isTold ? RiddleOf(card.Duel, card.Name) : _cardGuess.Value == card.Duel.RealSide ? $"You know {card.Name}" : "That was a machine", level: 1);
                Sides(view, card.Duel, isTold ? Beat.Reveal : Beat.Guess, person, _cardGuess.Value, isTold, async side => _cardGuess.Value = side);

                if (isTold)
                {
                    CardStory(view, card);
                }
            }));
        view.Stage(!isTold && person != null ? Pose.Face : _cardGuess.Value == card?.Duel.RealSide ? Pose.Sorry : Pose.Proud, new Cue(), isTold ? null : person?.Face, isTold || person == null ? Look.Ringer : Look.Inks[person.Color], HasSound, hasMusic: false);
    }

    private void CardStory(UIView view, Card card)
    {
        if (card.Judged > 0)
        {
            view.Text(["block text-center text-lg font-semibold md:text-2xl"], $"{card.Fooled} of {card.Judged} guesses at the table were wrong.");
        }

        if (card.Tell.Length > 0)
        {
            view.Text(["block text-center text-lg md:text-2xl"], $"{card.Name} {card.Tell}.");
        }

        view.Row(["flex-wrap justify-center gap-3"], content: view =>
        {
            view.Button([Button.PrimaryLg, Pill], "Play Ringer", onClick: PlayOwnAsync);
            view.ActionButton([Button.OutlineLg, Pill], text: "Share", options: new ShareActionOptions { Title = "Ringer", Text = RiddleOf(card.Duel, card.Name), Url = app.JoinUrl(new { card = card.Id }) });

            if (card.Owner == HashOf(ReactiveScope.UserId))
            {
                view.AlertDialog(title: "Delete this card?", description: "The link to the card will stop working.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true, onAction: () => DeleteCardAsync(card),
                    trigger: view => view.Button([Button.GhostMd], icon: "trash-2", ariaLabel: "Delete this card"));
            }
        });
        SmallPrint(view);
    }
}
