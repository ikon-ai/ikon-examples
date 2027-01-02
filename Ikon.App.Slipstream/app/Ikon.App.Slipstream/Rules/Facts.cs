/// <summary>Collects what is true at this moment, for the AI to talk about in the quiet moments. It gets nothing else to go by.</summary>
public static class Facts
{
    public static IReadOnlyList<Fact> Of(Heat heat, Road road, Watch watch, IReadOnlyList<CarNow> cars, Season season, BestLap? best, DateTime now)
    {
        var facts = new List<Fact>();
        var order = watch.Order.Where(s => cars[s].Done <= 0).ToList();

        if (order.Count < 2)
        {
            return facts;
        }

        string Name(int seat) => heat.Seats[seat].Name;
        string Gap(double gap) => gap < 0.3 ? "almost nothing" : gap < 1 ? "less than a second" : $"{gap.ToString("0", CultureInfo.InvariantCulture)} {(gap < 1.5 ? "second" : "seconds")}";
        void Add(string text, params string[] names) => facts.Add(new Fact(text, names));

        var left = HeatRules.Laps - Math.Max(0, (int)Math.Floor(cars[order[0]].Progress));
        Add($"{Name(order[0])} leads the race, by {Gap(watch.GapOf(cars, order[0], order[1]))}, ahead of {Name(order[1])}. {(left <= 1 ? "This is the last lap." : $"{left} laps to go, this one included.")}", Name(order[0]), Name(order[1]));

        var pack = order.Count(s => watch.GapOf(cars, order[0], s) < 2);

        if (pack >= 4)
        {
            Add($"{pack} cars are within two seconds of each other at the front. {Name(order[0])} is the first of them.", Name(order[0]));
        }

        foreach (var seat in heat.People.Where(s => order.Contains(s.Number)))
        {
            if (cars[seat.Number].Progress > 1 && !watch.Crashes.Keys.Any(c => c.Seat == seat.Number))
            {
                Add($"{seat.Name} has not hit a wall in this race, though cars may have touched.", seat.Name);
            }

            var at = watch.Order.ToList().IndexOf(seat.Number);
            var start = seat.Number + 1;

            if (start - at - 1 >= 2)
            {
                Add($"{seat.Name} started the race in place {start} and is now in place {at + 1}.", seat.Name);
            }

            if (at > 0 && at != 1 && order.Contains(watch.Order[at - 1]))
            {
                var ahead = watch.Order[at - 1];
                Add($"{seat.Name} is in place {at + 1}, {Gap(watch.GapOf(cars, ahead, seat.Number))} behind {Name(ahead)}, who is next to catch.", seat.Name, Name(ahead));
            }

            foreach (var turn in road.Turns.Where(t => season.CrashesToday(seat.UserId, road.Track.Id, t.Number, now) + watch.Crashes.GetValueOrDefault((seat.Number, t.Number)) >= 2).Take(1))
            {
                Add($"{seat.Name} has crashed in turn {turn.Number} {season.CrashesToday(seat.UserId, road.Track.Id, turn.Number, now) + watch.Crashes.GetValueOrDefault((seat.Number, turn.Number))} times today, counting earlier races.", seat.Name);
            }

            foreach (var other in heat.People.Where(o => o.Number > seat.Number))
            {
                if (watch.Swaps(seat.Number, other.Number) >= 2)
                {
                    Add($"{seat.Name} and {other.Name} have changed places {watch.Swaps(seat.Number, other.Number)} times in this race.", seat.Name, other.Name);
                }

                if (season.Between(seat.UserId, other.UserId) is { Races: >= 2 } past)
                {
                    Add($"{seat.Name} has finished ahead of {other.Name} in {past.Ahead} of their {past.Races} earlier races here.", seat.Name, other.Name);
                }
            }
        }

        if (season.Table is [var first, var second, ..])
        {
            Add($"Before this race, {first.Name} led the season with {first.Points} points, and {second.Name} had {second.Points}.", first.Name, second.Name);
        }

        if (best != null)
        {
            Add($"The best lap ever on this track is {HeatRules.Show(best.Time)} seconds, by {best.Name}.", best.Name);
        }

        Add($"The track is called {road.Track.Name}. It has {road.Turns.Count} turns.");
        return facts;
    }

    /// <summary>What there is to say about a race that is over.</summary>
    public static Fact Verdict(Heat heat, Season season)
    {
        var results = heat.Results;
        var people = results.Where(r => r.IsPerson).ToList();
        var text = new StringBuilder($"The race is over. {results[0].Name} won.");
        text.Append(string.Concat(people.Where(p => p.Place > 1).Select(p => $" {p.Name} finished in place {p.Place}.")));
        var names = people.Select(p => p.Name).Append(results[0].Name).ToList();

        if (season.Table is [var first, var second, ..] && season.Results.Select(r => r.RaceId).Distinct().Count() > 1)
        {
            text.Append($" {first.Name} now leads the season with {first.Points} points, and {second.Name} has {second.Points}.");
            names.AddRange([first.Name, second.Name]);
        }

        return new Fact(text.ToString(), [.. names.Distinct()]);
    }
}

/// <summary>The best lap on a track.</summary>
/// <param name="Time">Seconds.</param>
/// <param name="Path">Where the car was, as Marks.cs writes it.</param>
/// <param name="IsForEverybody">False for a lap from a room, which stays among the friends there.</param>
public sealed record BestLap(string UserId, string Name, int Color, double Time, byte[] Path, bool IsForEverybody = true);
