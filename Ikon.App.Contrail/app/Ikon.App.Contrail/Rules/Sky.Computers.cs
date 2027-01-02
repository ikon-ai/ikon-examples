/// <summary>The computer pilots of this sky and what they say on the radio.</summary>
public sealed partial class Sky
{
    private void FlyComputers(double now)
    {
        var wanted = _pilots.Count == 0 ? _computers.Count : ComputerRounds.CountFor(_pilots.Count);

        // One that leaves does so far away from everybody, so nobody sees it go
        if (_computers.Count > wanted)
        {
            foreach (var id in _computers.Where(c => _pilots.Values.All(p => p.Fix.DistanceTo(c.Value.Pilot.Fix) > 3500)).Select(c => c.Key).Take(_computers.Count - wanted).ToList())
            {
                _computers.Remove(id);
                Tower.Leave(id);
            }
        }

        for (var i = 0; i < ComputerRounds.All.Count && _computers.Count < wanted; i++)
        {
            if (!_computers.ContainsKey(-1 - i))
            {
                var who = ComputerRounds.All[i];
                _computers[-1 - i] = (new ComputerPilot(who.Name, world, who.Round(world), i * 2, now), who, new Trail());
            }
        }

        foreach (var (id, (pilot, who, trail)) in _computers)
        {
            var news = pilot.Move(now);
            trail.Watch(pilot.Fix);

            if (pilot.IsLanding)
            {
                Tower.Keep(id, now);
            }

            switch (news)
            {
                case FlightNews.Inbound:
                    Overhear(pilot, now, $"pip.inbound.{who.Errand}", who.Name, pilot.Wants!);
                    Ask(id, pilot, now, isFirst: true);
                    break;
                case FlightNews.Landed:
                    Tower.Leave(id);
                    break;
                case FlightNews.TookOff:
                    Overhear(pilot, now, "pip.off", who.Name, pilot.Wants!);
                    break;
                default:
                    if (pilot.IsWaiting && Find(id) == null && (int)(now * 12) % 36 == 0)
                    {
                        Ask(id, pilot, now, isFirst: false);
                    }

                    break;
            }
        }
    }

    private void Ask(int id, ComputerPilot pilot, double now, bool isFirst)
    {
        var airfield = pilot.Wants!;

        // A person who waits for this runway goes first
        if (_pilots.Values.Any(p => Tower.WaitsFor(p.Id) == airfield.Id))
        {
            return;
        }

        var answer = Tower.Ask(id, true, airfield, pilot.Fix, Weather, OnRunway(airfield), now);

        if (answer.Landing is { } landing)
        {
            pilot.Clear(landing);
        }

        if (isFirst || answer.Landing != null)
        {
            Overhear(pilot, now, answer.Landing != null ? "pip.cleared" : "pip.wait", null, airfield);
        }
    }

    private void Overhear(ComputerPilot pilot, double now, string phrase, string? speaker, Airfield airfield)
    {
        foreach (var ear in Near(pilot.Fix, except: 0))
        {
            Say(ear, phrase, now, Urgency.Overheard, 14, speaker, ("other", new Word.Name(pilot.Name)), ("place", Word.Of(airfield)), ("wind", new Word.Wind(Weather)));
        }
    }

    private IEnumerable<Pilot> Near(Fix fix, int except) => Here.Where(p => p.Id != except && p.Fix.DistanceTo(fix) < Overhears).ToList();
}
