/// <summary>A number that the simulation computed, ready to be read.</summary>
/// <param name="Name">The slot for it in a text, such as {now_lost}.</param>
/// <param name="About">What it is, for the writer.</param>
public sealed record Fact(string Name, string About, string Text);

/// <summary>Everything a text may say about a season. Whoever writes the text chooses among these and never writes a number.</summary>
public static class Facts
{
    public static IReadOnlyList<Fact> Of(Business now, SeasonResult nowResult, Business? then = null, SeasonResult? thenResult = null, Outlook? outlook = null)
    {
        var facts = new List<Fact>();
        AddSeason("now", "as it is", now, nowResult);

        if (then != null && thenResult != null)
        {
            AddSeason("then", "with the change", then, thenResult);
            var money = now.Money;
            var gain = thenResult.Ledger.Result - nowResult.Ledger.Result;
            facts.Add(new Fact("gain", gain >= 0 ? "how much more money is left with the change" : "how much less money is left with the change", money.Round(Math.Abs(gain))));
            var lost = thenResult.Lost - nowResult.Lost;
            facts.Add(new Fact("lost_change", $"with the change, how many {(lost >= 0 ? "more" : "fewer")} {Words.LostOnes(now.Mode)}", Words.Number(Math.Abs(lost))));
            var served = thenResult.Served - nowResult.Served;
            facts.Add(new Fact("served_change", served >= 0 ? "how many more people are served with the change" : "how many fewer people are served with the change", Words.Number(Math.Abs(served))));
        }

        if (outlook != null)
        {
            facts.Add(new Fact("seasons", "how many seasons were tried, with other weather and guesses each time", Words.Number(outlook.Now.Seasons)));
            facts.Add(new Fact("now_losing", "in how many of them money is lost as it is", Words.Number(outlook.Now.Losing)));

            if (outlook.Then != null)
            {
                facts.Add(new Fact("then_losing", "in how many of them money is lost with the change", Words.Number(outlook.Then.Losing)));
                facts.Add(new Fact("better", "in how many of them the change is better than no change", Words.Number(outlook.Better)));
            }
        }

        return facts;

        void AddSeason(string when, string how, Business b, SeasonResult r)
        {
            var money = b.Money;
            Add("result", r.Ledger.Result >= 0 ? "money left after all costs and taxes" : "money lost after all costs", money.Round(Math.Abs(r.Ledger.Result)));

            if (r.Ledger.Result < 0 && BiggestCost(b, r) is { } cost)
            {
                Add("biggest_cost", $"the biggest cost, which is {cost.Name}", money.Round(cost.Amount));
            }

            Add("till", "all that customers paid", money.Round(r.Ledger.Till));
            Add("served", b.Mode == Mode.Orders ? "orders done" : "people served", Words.Number(r.Served));
            Add("lost", $"how many {Words.LostOnes(b.Mode)}", Words.Number(r.Lost));

            foreach (var (fate, about) in new[] { (Fate.WalkedOn, "saw the line and walked on"), (Fate.GaveUp, b.Mode == Mode.Orders ? "cancelled because it took too long" : "gave up waiting"), (Fate.SoldOut, "came when all was sold out"), (Fate.NoPlace, "found no free place") })
            {
                var count = r.Days.Sum(d => fate switch { Fate.WalkedOn => d.WalkedOn, Fate.GaveUp => d.GaveUp, Fate.SoldOut => d.SoldOut, _ => d.NoPlace });

                if (count > 0)
                {
                    Add($"lost_{fate.ToString().ToLowerInvariant()}", $"people who {about}", Words.Number(count));
                }
            }

            if (b.Mode is Mode.Counter or Mode.Orders)
            {
                Add("wait", "the usual wait before being served", Words.Minutes(r.Wait));
            }

            if (b.Mode == Mode.Counter)
            {
                Add("line", "the longest line", Words.Number(r.LongestLine));
            }

            Add("wages", "wages with side costs", money.Round(r.Ledger.Wages));
            Add("goods", "goods", money.Round(r.Ledger.Goods));
            Add("start", b.Bought.Length > 0 ? $"this {b.Period}'s part of what {b.Bought} cost" : $"this {b.Period}'s part of what was paid once to get started", money.Round(r.Ledger.Start));
            Add("other", "other bills", money.Round(r.Ledger.Other));
            Add("rent", "rent", money.Round(r.Ledger.Rent));
            Add("rainy", b.Climate.IsSnowy(b.From, b.To) ? "days with snow" : "rainy days", Words.Number(r.Days.Count(d => d.Weather.IsRainy)));

            AddBest("month", d => d.Date.Month, m => CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(m));
            AddBest("weekday", d => (int)d.Date.DayOfWeek, d => ((DayOfWeek)d).ToString());

            if (PerOwnerHour(r) is { } hour)
            {
                Add("owner_hour", "what an hour of an owner's own work brings, before the tax on the profit", money.Exact(hour));
            }

            // The name is for the writer, who says it in the reader's language. Only the money is a number
            void AddBest(string kind, Func<DayResult, int> of, Func<int, string> nameOf)
            {
                var all = r.Days.Where(d => d.IsOpen).GroupBy(of).Select(g => (Name: nameOf(g.Key), Till: g.Sum(d => d.Till))).OrderByDescending(g => g.Till).ToList();

                if (all.Count > 1)
                {
                    Add($"best_{kind}", $"what customers paid in all in {all[0].Name}, the best {kind}", money.Round(all[0].Till));
                    Add($"worst_{kind}", $"what customers paid in all in {all[^1].Name}, the weakest {kind}", money.Round(all[^1].Till));
                }
            }

            void Add(string name, string about, string text) => facts.Add(new Fact($"{when}_{name}", $"{about}, {how}", text));
        }
    }

    /// <summary>Where most of the money went, leaving out taxes. Null when nothing cost anything.</summary>
    public static (string Name, long Amount)? BiggestCost(Business b, SeasonResult r)
    {
        var ledger = r.Ledger;
        (string Name, long Amount)[] all =
        [
            (b.Mode == Mode.Stays ? "the costs of each night" : b.Mode == Mode.Classes ? "the costs for each person" : "goods and supplies", ledger.Goods),
            ("wages", ledger.Wages),
            ("rent", ledger.Rent),
            ("other bills", ledger.Other),
            (b.Bought.Length > 0 ? b.Bought : Nouns.AnyStart, ledger.Start),
        ];
        var most = all.MaxBy(c => c.Amount);
        return most.Amount > 0 ? most : null;
    }

    /// <summary>What an owner's hour brings when nobody pays them a wage.</summary>
    public static long? PerOwnerHour(SeasonResult result) => result.OwnerHours >= 1 ? (long)Math.Round(result.Ledger.BeforeTax / result.OwnerHours) : null;
}
