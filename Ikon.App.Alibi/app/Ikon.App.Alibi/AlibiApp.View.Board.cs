/// <summary>The board: who says they were where, and when. Two cards that can't both be true catch a liar.</summary>
public partial class AlibiApp
{
    private void Board(UIView view, Screen screen) =>
        view.Column([$"shrink-0 gap-1.5 rounded-lg p-2 lg:min-h-max lg:max-h-[42rem] lg:flex-1 lg:gap-2 lg:p-4 {Paper}"], key: "board", content: view =>
        {
            view.Text(["px-1 text-sm leading-snug lg:text-lg"], RuleOf(screen));

            view.Box(["grid flex-1 auto-rows-fr grid-cols-[2.75rem_repeat(4,minmax(0,1fr))] grid-rows-[auto] gap-1 lg:grid-cols-[4.25rem_repeat(4,minmax(0,1fr))] lg:gap-1.5"], content: view =>
            {
                view.Box([], key: "corner");

                for (var t = 0; t < screen.Times.Count; t++)
                {
                    view.Text(["text-center font-bold tabular-nums lg:text-lg"], key: $"time-{t}", text: screen.Times[t]);
                }

                for (var i = 0; i < screen.Suspects.Count; i++)
                {
                    var (who, suspect) = (i, screen.Suspects[i]);
                    var isChosen = _chosen.Value == who && !IsBigScreen;
                    view.Row(["items-center justify-center rounded-md", isChosen ? "bg-muted" : ""], key: $"face-{i}", content: view =>
                        view.Button(["bg-transparent p-0"], ariaLabel: $"Choose {suspect.Name}", tooltip: suspect.Name, onClick: async () => Choose(who), content: view => view.Face(["size-11 lg:size-16"], suspect.Look)));

                    for (var t = 0; t < screen.Times.Count; t++)
                    {
                        Cell(view, screen, $"cell-{i}-{t}", [.. screen.Board.Where(c => c.Card == Card.Of(who, t))]);
                    }
                }

                view.Text(["self-center text-center text-xs font-bold lg:text-sm"], key: "things", text: "Things");

                for (var t = 0; t < screen.Times.Count; t++)
                {
                    Cell(view, screen, $"things-{t}", [.. screen.Board.Where(c => c.Card.IsThing && c.Time == t)]);
                }
            });
        });

    /// <summary>The one rule a person needs at this point.</summary>
    private string RuleOf(Screen screen) =>
        _lifted.Value != null ? "Now tap a card that can't be true with it." :
        screen.Culprit == null && screen.Board.Count >= 2 && !screen.CanName ? "Tap two cards that can't both be true." : "Things never lie. Suspects lie once at most.";

    private void Cell(UIView view, Screen screen, string key, IReadOnlyList<CardOnScreen> cards) =>
        view.Column(["min-h-11 min-w-0 gap-1 lg:min-h-14"], key: key, content: view =>
        {
            if (cards.Count == 0)
            {
                view.Box(["flex-1 rounded-md border-2 border-dashed border-border opacity-60"]);
            }

            foreach (var card in cards)
            {
                var isLifted = _lifted.Value == card.Card;
                view.Button(["flex w-full flex-1 flex-col items-center justify-center gap-0.5 whitespace-normal rounded-md px-0.5 py-1 text-foreground transition-transform disabled:pointer-events-none", Appear,
                        isLifted ? "-translate-y-1 rotate-[-2deg] bg-[#F0BD4A] shadow-[0_5px_0_rgb(45_23_54/0.35)]" : card.Card.IsThing ? "bg-[#CFE3EA] hover:-translate-y-0.5" : "bg-muted hover:-translate-y-0.5"],
                    key: $"card-{card.Card.Index}", disabled: screen.Culprit != null || IsBigScreen, ariaLabel: InWords(screen, card), onClick: async () => Tap(card.Card), content: view => CardFace(view, screen, card));
            }
        });

    /// <summary>The first tap lifts a card, and the second one lays the two together.</summary>
    private void Tap(Card card)
    {
        _problem.Value = null;

        if (_lifted.Value is not { } lifted)
        {
            _lifted.Value = card;
        }
        else if (lifted == card)
        {
            _lifted.Value = null;
        }
        else
        {
            Lay(lifted, card);
        }
    }

    private static void CardFace(UIView view, Screen screen, CardOnScreen card, bool isBig = false)
    {
        if (card.Lie != null)
        {
            view.Text(["max-w-full text-center leading-none text-destructive line-through", isBig ? "text-lg" : "text-[0.7rem] lg:text-sm"], card.Lie);
        }

        view.Text(["max-w-full text-center font-bold leading-[1.05] [overflow-wrap:anywhere]", isBig ? "text-2xl lg:text-4xl" : "text-xs lg:text-lg"], card.Place);
        view.Row(["items-center justify-center"], content: view =>
        {
            if (card.Card.IsThing)
            {
                view.Thing([isBig ? "size-16 lg:size-24" : "size-6 lg:size-11"], screen.Things[card.Card.Index].Kind);
            }

            foreach (var other in card.People)
            {
                view.Face([isBig ? "size-16 lg:size-24" : "size-6 lg:size-11"], screen.Suspects[other].Look, key: $"with-{other}");
            }

            if (card.IsEmpty)
            {
                view.Text([isBig ? "text-xl" : "text-xs lg:text-sm"], card.Card.IsThing ? "nobody" : "alone");
            }
        });
    }

    private static string InWords(Screen screen, CardOnScreen card)
    {
        var people = string.Join(" and ", card.People.Select(p => screen.Suspects[p].Name));
        return card.Card.Suspect is { } who
            ? $"{screen.Suspects[who].Name}, {screen.Times[card.Time]}: {card.Place}, {(card.IsEmpty ? "alone" : $"with {people}")}"
            : $"{screen.Things[card.Card.Index].Name}, {screen.Times[card.Time]}: {card.Place}, {(card.IsEmpty ? "nobody" : people)}";
    }

    private void Choices(UIView view, Screen screen)
    {
        if (screen.Culprit != null || IsBigScreen)
        {
            return;
        }

        view.Row(["shrink-0 flex-wrap items-center gap-2"], key: "choices", content: view =>
        {
            if (screen.Phase == Phase.Voting)
            {
                view.Button([Button.PrimaryMd], $"Who did it? {screen.Votes.Count} of {Voters().Count} voted", onClick: async () => _isNaming.Value = true);
            }
            else if (screen.CanName)
            {
                view.Button([Button.PrimaryMd], "Name the culprit", onClick: async () => _isNaming.Value = true);
            }

            view.Button([Button.SecondaryMd, "border-0", Paper], "Hint", icon: "lightbulb", tooltip: $"Counts as {Rules.PriceOfHint} questions", onClick: async () => AskForHint());
            view.Text(["ml-auto font-bold tabular-nums"], $"{CountOf(screen.Questions)}{(ToBeat(screen) is { } theirs ? $", {theirs.Questions} to beat" : "")}");

            if (_hint.Value is { } hint)
            {
                view.Text([$"w-full rounded-md bg-[#F0BD4A] px-3 py-2 font-medium {Appear}"], key: "hint", text: hint);
            }
        });
    }

    private static string CountOf(int questions) => questions == 1 ? "1 question" : $"{questions} questions";

    /// <summary>What somebody else needed for this case, when their link opened it.</summary>
    private (int Seconds, int Questions)? ToBeat(Screen screen) =>
        app.ClientParameters is { Case: { } shared, Time: { } time, Questions: { } questions } && shared == screen.CaseId ? (time, questions) : null;

    /// <summary>Two cards fly at each other. Either somebody is torn in two, or the cards bounce off.</summary>
    private void ClashView(UIView view, Screen screen, Moment moment) =>
        view.Column(["absolute inset-0 z-40 items-center justify-center gap-4 overflow-hidden bg-[#2D1736]/85 p-4 motion-[0:opacity-0,100:opacity-100] motion-duration-200ms"], key: $"moment-{moment.Number}", props: new Dictionary<string, object> { ["role"] = "status" }, content: view =>
        {
            var isCaught = moment.Liar != null;
            view.Row(["w-full max-w-4xl items-stretch justify-center gap-3 lg:gap-6"], key: "cards", content: view =>
            {
                var apart = isCaught ? "2deg" : "9deg";
                Big(view, screen, moment.A, $"motion-[0:translate-x-[-90vw]_rotate-[-14deg],100:translate-x-0_rotate-[-{apart}]]");
                Big(view, screen, moment.B, $"motion-[0:translate-x-[90vw]_rotate-[14deg],100:translate-x-0_rotate-[{apart}]]");
            });

            if (moment.Liar is { } liar)
            {
                var talk = _talks.Value[liar];

                // The figure is torn by the server at the moment the cards meet, so it is there just before
                view.Box(["relative h-[42dvh] w-full max-w-sm motion-[0:opacity-0_scale-50,100:opacity-100_scale-100] motion-duration-200ms motion-delay-500ms motion-fill-both"], key: "liar", content: view =>
                    view.Suspect(["absolute inset-0 size-full"], screen.Suspects[liar].Look, talk.Mood, SlotOf(liar), talk.Torn));
                view.Text([$"max-w-xl rounded-lg px-5 py-3 text-center text-xl font-bold leading-snug lg:text-3xl {Paper}", "motion-[0:opacity-0_scale-90,100:opacity-100_scale-100] motion-duration-250ms motion-delay-1400ms motion-fill-both"], key: "words", text: moment.Words);
            }
            else
            {
                view.Text([$"rounded-lg px-5 py-3 text-xl font-bold {Paper}", "motion-[0:opacity-0,100:opacity-100] motion-duration-200ms motion-delay-700ms motion-fill-both"], key: "miss", text: "Both can be true");
            }
        });

    private static void Big(UIView view, Screen screen, CardOnScreen card, string flight) =>
        view.Column(["min-w-0 max-w-xs flex-1 items-center justify-center gap-2 rounded-lg p-3 text-foreground", card.Card.IsThing ? "bg-[#CFE3EA]" : "bg-card", flight, "motion-duration-700ms motion-ease-[cubic-bezier(0.7,0,0.9,0.4)] motion-fill-both"], key: $"big-{card.Card}", content: view =>
        {
            view.Text(["text-center font-medium"], card.Card.Suspect is { } who ? $"{screen.Suspects[who].Name}, {screen.Times[card.Time]}" : $"{screen.Things[card.Card.Index].Name}, {screen.Times[card.Time]}");
            CardFace(view, screen, card, isBig: true);
        });
}
