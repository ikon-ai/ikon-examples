/// <summary>What the controller says on her own: who is near, who waves, what there is to do.</summary>
public sealed partial class Sky
{
    private void WatchTraffic(Pilot pilot, double now)
    {
        if (pilot.Fix.IsOnGround || pilot.Fix.IsInSea)
        {
            return;
        }

        foreach (var (id, fix) in Everybody().Where(o => o.Id != pilot.Id && !o.Fix.IsOnGround && !o.Fix.IsInSea))
        {
            var key = $"near {id}";

            if (pilot.Fix.DistanceTo(fix) > NearTraffic || HiddenFrom(pilot).Contains(id))
            {
                continue;
            }

            // Those who go on flying together know about each other
            var isNew = !pilot.Last.TryGetValue(key, out var last) || now - last > 40;
            pilot.Last[key] = now;

            if (isNew && now - pilot.JoinedAt > 20 && pilot.Coach == null && pilot.IsTime("traffic", now, 45))
            {
                var side = Geo.Turn(pilot.Fix.Yaw, Geo.Bearing(pilot.Fix.X, pilot.Fix.Z, fix.X, fix.Z));
                Say(pilot, "traffic", now, Urgency.Tip, 5, words: [("other", new Word.Name(NameOf(id))), ("side", Word.Side(side))]);
            }
        }
    }

    private void Wave(Pilot pilot)
    {
        var now = pilot.Fix.At;
        var near = Everybody().Where(o => o.Id != pilot.Id && o.Fix.DistanceTo(pilot.Fix) < 700).OrderBy(o => o.Fix.DistanceTo(pilot.Fix)).Take(3).ToList();

        foreach (var (id, _) in near)
        {
            if (Find(id) is { } person)
            {
                if (!person.Standing.Hides.Contains(pilot.UserId) && person.IsTime($"waved {pilot.Id}", now, 25))
                {
                    Say(person, "wave", now, words: [("other", new Word.Name(pilot.Name))]);
                }
            }
            else if (_computers.TryGetValue(id, out var computer))
            {
                computer.Pilot.WaveBack(now + 0.8);
            }
        }
    }

    /// <summary>Small words at the right moment: a first job, the evening, and that somebody has arrived.</summary>
    private void Accompany(Pilot pilot, double now, DateTimeOffset clock)
    {
        if (GoalOf(pilot) is { } goal && pilot.Job == null && pilot.Coach == null && pilot.Guide is { } guide && pilot.Fix.DistanceTo(goal.X, goal.Z) < 750)
        {
            pilot.Guide = null;
            _news.Add(new SkyNews.Changed(pilot));
            Say(pilot, "arrived", now, words: [("place", WordFor(pilot, guide)), ("side", Word.Side(Geo.Turn(pilot.Fix.Yaw, Geo.Bearing(pilot.Fix.X, pilot.Fix.Z, goal.X, goal.Z))))]);
        }

        var hour = Day.Hour(pilot.Dawn, clock);

        if (hour is > 19.2 and < 20 && pilot.IsTime("dusk", now, 900))
        {
            Say(pilot, "dusk", now, Urgency.Tip);
        }

        if (pilot is { Job: null, Offer: null, Coach: null, HasFlown: true } && !pilot.Fix.IsInSea && now - pilot.Last["offer"] > (pilot.Had.Count == 0 ? 26 : 75) && SuggestJob(pilot, clock) is { } kind)
        {
            Offer(pilot, kind, now);
            Say(pilot, $"offer.{kind.ToString().ToLowerInvariant()}", now, Urgency.Tip, 20);
        }
    }
}
