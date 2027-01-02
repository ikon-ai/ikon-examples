/// <summary>The points between the rounds, and the end with what gave each person away.</summary>
public partial class RingerApp
{
    private static void ScorePage(UIView view, Game game) =>
        view.Box(["my-auto grid w-full items-center gap-4 md:gap-12 lg:grid-cols-[1fr_1.3fr]"], content: view =>
        {
            view.Column(["gap-3"], content: view =>
            {
                view.Spot(["h-32 w-full md:h-72"]);
                view.Heading([Title, "text-center text-2xl md:text-4xl"], text: game.Duels.Count == 0 ? "The Ringer had nothing to show" : $"The Ringer {(game.RingerGained > 0 ? $"+{game.RingerGained}" : "got nothing")}", level: 1);
            });
            Standings(view, game);
        });

    /// <summary>Everybody by points, the Ringer among them.</summary>
    private static void Standings(UIView view, Game game)
    {
        var rows = new List<(Player? Player, int Score, int Gained)> { (null, game.RingerScore, game.RingerGained) };
        rows.AddRange(game.Players.Select(p => ((Player?)p, p.Score, p.Gained)));
        view.Column(["w-full gap-1.5 md:gap-2.5"], key: "standings", content: view =>
        {
            foreach (var row in rows.OrderByDescending(r => r.Score))
            {
                view.Row(["items-center gap-3 rounded-full bg-card py-1.5 pl-1.5 pr-5"], key: row.Player?.Id ?? "ringer", content: view =>
                {
                    if (row.Player is { } player)
                    {
                        Face(view, player, "size-10 md:size-12");
                    }
                    else
                    {
                        view.Box(["grid size-10 shrink-0 place-items-center rounded-full md:size-12", $"bg-[{Look.Ringer}]"], content: view => Moustache(view));
                    }

                    view.Text(["min-w-0 flex-1 truncate font-heading font-bold md:text-lg"], row.Player?.Name ?? "The Ringer");

                    if (row.Gained > 0 && game.Phase == Phase.Score)
                    {
                        view.Text(["font-semibold text-muted-foreground"], $"+{row.Gained}");
                    }

                    view.Text(["min-w-12 text-right font-heading font-extrabold tabular-nums md:text-xl"], $"{row.Score}");
                });
            }
        });
    }

    private static readonly int[][] MoustacheInk = [[500, 470, 420, 400, 320, 420, 240, 520, 150, 540, 90, 470], [500, 470, 580, 400, 680, 420, 760, 520, 850, 540, 910, 470]];

    private static void Moustache(UIView view) => view.Ink(["size-[80%]"], MoustacheInk, "", isBold: true);

    private void FinalPage(UIView view, Game game, Player? me)
    {
        var winners = Rules.Winners(game);
        var duels = game.AllDuels.Where(d => d.Guesses.Count > 0).ToList();
        view.Column(["my-auto w-full gap-6 md:gap-10"], content: view =>
        {
            view.Box(["grid w-full items-center gap-4 md:gap-12 lg:grid-cols-[1fr_1.1fr]"], content: view =>
            {
                view.Column(["items-center gap-3 text-center"], content: view =>
                {
                    view.Spot(["h-40 w-full md:h-80"]);
                    view.Heading([Title, "text-3xl md:text-6xl"], text: Rules.DoesRingerWin(game) ? "The Ringer wins" : winners.Count == 0 ? "Nobody wins" : $"{string.Join(" & ", winners.Select(w => w.Name))} {(winners.Count == 1 ? "wins" : "win")}", level: 1);

                    if (duels.Count > 0)
                    {
                        view.Text(["block font-semibold md:text-xl"], $"{duels.Sum(d => d.Fooled)} of {duels.Sum(d => d.Guesses.Count)} guesses were wrong.");
                    }

                    view.Row(["flex-wrap justify-center gap-3 pt-1"], content: view =>
                    {
                        if (me != null && Rules.BestOf(game, me.Id) != null)
                        {
                            view.Button([Button.PrimaryLg, Pill], "Make my card", disabled: _busy.Value == "card", onClick: MakeCardAsync);
                        }

                        if (IsHost)
                        {
                            view.Button([Button.OutlineLg, Pill], "Play again", onClick: async () => Again());
                        }
                    });
                });
                Standings(view, game);
            });
            GaveAway(view, game);
            SmallPrint(view);
        });
    }

    /// <summary>What gave each person away. Only counts, never a guess.</summary>
    private static void GaveAway(UIView view, Game game) =>
        view.Column(["gap-3"], key: "tells", content: view =>
        {
            view.Heading([Title, "text-2xl md:text-4xl"], text: "What gave you away", level: 2);
            view.Box(["grid w-full gap-3 md:grid-cols-2 lg:grid-cols-3"], content: view =>
            {
                foreach (var player in game.Players)
                {
                    view.Row(["items-start gap-3 rounded-3xl p-4", $"bg-[{Look.Inks[player.Color]}]"], key: player.Id, content: view =>
                    {
                        view.Box(["rounded-full bg-card/50"], content: view => Face(view, player, "size-12"));
                        view.Column(["min-w-0 gap-1"], content: view =>
                        {
                            view.Text(["block text-lg font-semibold leading-snug"], Tells.Of(player, game.Players) is { } tell ? $"{player.Name} {tell}." : $"{player.Name} gave nothing away.");

                            if (player.Judged > 0)
                            {
                                view.Text(["block leading-snug"], $"{player.Fooled} of {player.Judged} guesses about {player.Name} were wrong.");
                            }
                        });
                    });
                }
            });
        });

    private void SmallPrint(UIView view) =>
        view.Column(["items-start gap-1"], key: "small-print", content: view =>
        {
            view.AIDisclosure(AIDisclosureKind.GeneratedContent, text: "The Ringer is an AI. It writes, draws and speaks.");
            view.Text(["block text-sm text-muted-foreground"], "Lettering: Unbounded and Instrument Sans, SIL Open Font License. Music made with AI.");
            EraseButton(view);
        });
}
