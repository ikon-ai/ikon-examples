using Chess;

public partial class ChessApp
{
    private void RenderYou(UIView view)
    {
        var profile = _profile.Value;
        view.Column([Layout.Page, "gap-12"], content: view =>
        {
            view.Row(["default", "gap-10 md:gap-16 flex-wrap"], content: view =>
            {
                Figure(view, profile.Abilities.Count.ToString(), "learned");
                Figure(view, profile.Games.ToString(), profile.Games == 1 ? "game" : "games");
                Figure(view, profile.Wins.ToString(), profile.Wins == 1 ? "win" : "wins");
            });

            if (profile.Abilities.Count > 0)
            {
                view.Row(["default", "gap-x-6 gap-y-1 flex-wrap"], content: view =>
                {
                    foreach (var ability in profile.Abilities)
                    {
                        view.Text(["text-xl font-extrabold text-foreground"], Campaign.Get(ability.Chapter)?.Title ?? ability.Chapter);
                    }
                });
            }

            view.Column(["default", "gap-6 md:flex-row md:flex-wrap md:gap-x-16 md:gap-y-8"], content: view =>
            {
                view.Column(["default", "gap-2"], content: view =>
                {
                    view.Text([Text.Overline], "Next opponent");
                    view.Select(["min-w-56"], ariaLabel: "Next opponent", value: profile.LastOpponent,
                        options: Opponents.All.Select(o => new SelectOption(o.Id, o.Name)).ToList(),
                        onValueChange: async v =>
                        {
                            _pickOpponent.Value = null;
                            _profile.Value = _profile.Value with { LastOpponent = Opponents.Get(v).Id };
                        });
                });

                view.Column(["default", "gap-2"], content: view =>
                {
                    view.Text([Text.Overline], "Strength");
                    view.ToggleGroupSingle([ToggleGroup.Root, PillGroup], value: profile.LastLevel.ToString(), ariaLabel: "Strength",
                        onValueChange: async v =>
                        {
                            if (int.TryParse(v, out var n) && n is >= 1 and <= 5)
                            {
                                _pickLevel.Value = null;
                                _profile.Value = _profile.Value with { LastLevel = n };
                            }
                        },
                        content: group =>
                        {
                            for (var i = 1; i <= 5; i++)
                            {
                                var name = LevelNames[i - 1];
                                group.ToggleGroupItem([ToggleGroup.Item, Pill], value: i.ToString(), content: v => v.Text(text: name));
                            }
                        });
                });

                view.Column(["default", "gap-2"], content: view =>
                {
                    view.Text([Text.Overline], "Style");
                    StyleControls(view);
                });
            });
        });
    }

    private static void Figure(UIView view, string value, string label)
    {
        view.Column(["default", "gap-0"], content: view =>
        {
            view.Text(["text-7xl md:text-8xl font-black tracking-tighter leading-none text-foreground tabular-nums"], value);
            view.Text([Text.Body, "text-muted-foreground"], label);
        });
    }
}
