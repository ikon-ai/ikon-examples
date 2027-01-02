/// <summary>Who gets a runway, and how the controller talks somebody down.</summary>
public sealed partial class Sky
{
    /// <summary>Somebody asks for a runway to land on.</summary>
    /// <returns>What the tower answers, which has happened already.</returns>
    public Answer AskFor(Pilot pilot, Airfield airfield, double now)
    {
        pilot.WaitsToTakeOff = false;
        var answer = Ask(pilot, airfield, now);

        if (answer.Landing is { } landing && !pilot.Fix.IsOnGround)
        {
            pilot.Coach = new Coach(landing);
            pilot.Guide = null;
            MakeWay(pilot, airfield, now);
        }

        return answer;
    }

    /// <summary>Somebody on the ground asks for the runway to take off from. Nobody is talked down for this, also when they are in the air by the time the answer comes.</summary>
    public Answer AskOff(Pilot pilot, Airfield airfield, double now)
    {
        if (!pilot.Fix.IsOnGround)
        {
            // They did not wait for the answer, and need no runway any more
            pilot.WaitsToTakeOff = false;
            return new Answer(Tower.WayTo(airfield, pilot.Fix, Weather));
        }

        var answer = Ask(pilot, airfield, now);
        pilot.WaitsToTakeOff = answer.Landing == null;
        return answer;
    }

    private Answer Ask(Pilot pilot, Airfield airfield, double now)
    {
        var answer = Tower.Ask(pilot.Id, false, airfield, pilot.Fix, Weather, OnRunway(airfield), now);

        if (answer.SentAround is { } sent && _computers.TryGetValue(sent, out var computer))
        {
            computer.Pilot.Wait(now);

            foreach (var ear in Near(computer.Pilot.Fix, pilot.Id))
            {
                Say(ear, "pip.round", now, Urgency.Overheard, 20, words: [("other", new Word.Name(computer.Who.Name)), ("name", new Word.Name(NameFor(ear, pilot.Id)))]);
            }
        }

        _news.Add(new SkyNews.Changed(pilot));
        return answer;
    }

    /// <summary>Tells everybody who flies near the way down that somebody is coming.</summary>
    private void MakeWay(Pilot pilot, Airfield airfield, double now)
    {
        foreach (var other in Here.Where(p => p != pilot && !p.Fix.IsOnGround && p.Coach == null && p.Fix.Y < 420 && p.Fix.DistanceTo(airfield.X, airfield.Z) < 2300))
        {
            Say(other, "makeway", now, goodFor: 10, words: [("place", Word.Of(airfield)), ("other", new Word.Name(NameFor(other, pilot.Id)))]);
        }
    }

    private void ClearFor(Pilot pilot, Airfield airfield, double now, string phrase)
    {
        // Somebody who flew away has no use for the runway any more
        if (!pilot.Fix.IsOnGround && pilot.Fix.DistanceTo(airfield.X, airfield.Z) > 6500)
        {
            Tower.Leave(pilot.Id);
            return;
        }

        if ((pilot.Fix.IsOnGround ? AskOff(pilot, airfield, now) : AskFor(pilot, airfield, now)).Landing is { } landing)
        {
            Say(pilot, pilot.Fix.IsOnGround ? "cleared.off" : phrase, now, words: [("place", Word.Of(airfield)), ("runway", new Word.Heading(landing.Heading)), ("wind", new Word.Wind(Weather))]);
        }
    }

    private void TalkDown(Pilot pilot, double now)
    {
        // Somebody who had the runway for taking off is in the air and doesn't need it
        if (pilot.Coach == null && Tower.HeldBy(pilot.Id) is { Slot.Landing: null } held && !pilot.Fix.IsOnGround && pilot.Fix.DistanceTo(held.Airfield.X, held.Airfield.Z) > 900)
        {
            Tower.Leave(pilot.Id);
        }

        // Somebody who waited for a runway to take off from, and took off without it, is told nothing about that runway later
        if (pilot.WaitsToTakeOff && !pilot.Fix.IsOnGround)
        {
            pilot.WaitsToTakeOff = false;
            Tower.Leave(pilot.Id);
            _news.Add(new SkyNews.Changed(pilot));
        }

        if (pilot.Coach is not { } coach || pilot.Fix.IsOnGround || pilot.Fix.IsInSea)
        {
            return;
        }

        if (pilot.Fix.DistanceTo(coach.Landing.Airfield.X, coach.Landing.Airfield.Z) > 9000)
        {
            Quit(pilot);
            return;
        }

        if (Tower.HeldBy(pilot.Id)?.Airfield != coach.Landing.Airfield)
        {
            // Their page slept for so long that the runway went to somebody else, so they ask again
            Quit(pilot);

            if (AskFor(pilot, coach.Landing.Airfield, now) is { Landing: null, Blocker: { } blocker })
            {
                Say(pilot, "wait", now, words: [("other", new Word.Name(NameFor(pilot, blocker)))]);
            }

            return;
        }

        // The way down can take longer than a runway is kept for somebody silent
        Tower.Keep(pilot.Id, now);

        if (coach.Watch(pilot.Fix, now) is not { } step)
        {
            return;
        }

        var key = step.Advice switch
        {
            Advice.Turn => "way.turn",
            Advice.Straight => "way.straight",
            Advice.Lower => "way.lower",
            Advice.Higher => "way.higher",
            Advice.Slower => "way.slower",
            Advice.LiftNose => "way.nose",
            Advice.GoAround => "way.around",
            _ => step.ToGo > 500 ? "way.good" : "way.near",
        };
        Say(pilot, key, now, step.Advice is Advice.LiftNose or Advice.GoAround ? Urgency.Now : Urgency.ToYou, goodFor: 2.2,
            words: [("turn", Word.Turn(Geo.Turn(pilot.Fix.Yaw, step.Heading), straight: 0)), ("heading", new Word.Heading(step.Heading)), ("distance", new Word.Metres(step.ToGo)), ("place", Word.Of(coach.Landing.Airfield))]);
    }
}
