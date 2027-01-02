/// <summary>What the guards do by themselves.</summary>
public sealed partial class Job
{
    private Spot PlaceOf(GuardCard card, Stop stop) => Plan.NearestOpen(Plan.Inside(card.Floor, stop.Room, stop.X, stop.Z));

    private void Act(Guard guard, float dt)
    {
        guard.Left -= dt;
        guard.SinceChat += dt;

        switch (guard.Doing)
        {
            case Doing.Round when Follow(guard, Feel.GuardWalks, dt):
                Arrive(guard);
                break;

            case Doing.Wait:
                var stop = guard.Card.Route[guard.NextStop];
                TurnTo(guard, stop.Face is { } face ? -face * MathF.PI / 2 : guard.Heading + MathF.Sin(guard.Left * 1.3f) * 0.8f * dt, dt * 0.6f);

                if (guard.Left <= 0)
                {
                    guard.NextStop = (guard.NextStop + 1) % guard.Card.Route.Count;
                    SetOff(guard);
                }

                break;

            case Doing.Wonder:
                LookAt(guard, guard.Interest!.Value, dt);

                if (guard.Left <= 0)
                {
                    Send(guard, Plan.NearestOpen(guard.Interest!.Value), Doing.Check, Feel.GuardWalks);
                }

                break;

            case Doing.Check when Follow(guard, Feel.GuardWalks * 1.15f, dt):
            case Doing.Errand when Follow(guard, Feel.GuardHurries, dt):
                if (guard.RoomToLight is { } room)
                {
                    guard.RoomToLight = null;

                    if (!_isLit[room])
                    {
                        Switch(room);
                    }

                    guard.Left = 0.8f;
                }
                else
                {
                    guard.Left = guard.Doing == Doing.Errand ? 14 : 3.4f;
                }

                guard.Doing = Doing.LookRound;
                break;

            case Doing.LookRound:
                TurnTo(guard, guard.Heading + MathF.Sin(guard.Left * 1.6f) * 1.6f, dt * 0.35f);

                if (guard.Left <= 0)
                {
                    if (guard.Notice > 0)
                    {
                        Say(guard, Lines.Nothing);
                    }

                    GoBack(guard);
                }

                break;

            case Doing.Chat when guard.Left <= 0:
                SetOff(guard);
                break;

            case Doing.Talk:
                // Comes closer, and stays at a polite distance
                LookAt(guard, At, dt);
                guard.Speed = 0;

                if (guard.At.To(At) > 1.7f)
                {
                    if (guard.Way.Count == 0 && Plan.WayTo(guard.At, Plan.NearestOpen(At), throughLocks: true) is { } way)
                    {
                        way.ToList().ForEach(guard.Way.Enqueue);
                    }

                    Follow(guard, Feel.GuardWalks * 1.4f, dt);
                }

                break;
        }
    }

    /// <summary>Walks on along the way. True when there is nothing left of it.</summary>
    private bool Follow(Guard guard, float speed, float dt)
    {
        guard.Speed = speed;
        var left = speed * dt;

        while (guard.Way.TryPeek(out var next))
        {
            var far = guard.At.To(next);

            if (far <= left)
            {
                guard.At = next;
                guard.Way.Dequeue();
                left -= far;
                continue;
            }

            var towards = MathF.Atan2(next.X - guard.At.X, next.Z - guard.At.Z);
            TurnTo(guard, towards, dt);

            // Turns on the spot before walking off to the side
            if (MathF.Abs(Turned(guard.Heading, towards)) < 0.9f)
            {
                guard.At = new Spot(guard.At.Floor, guard.At.X + (next.X - guard.At.X) / far * left, guard.At.Z + (next.Z - guard.At.Z) / far * left);
            }

            return false;
        }

        guard.Speed = 0;
        return true;
    }

    private void Arrive(Guard guard)
    {
        var stop = guard.Card.Route[guard.NextStop];
        guard.Doing = Doing.Wait;
        guard.Left = stop.Wait;

        if (_random.NextSingle() < 0.3f)
        {
            Say(guard, _random.NextSingle() < 0.5f ? Lines.Yawn : Lines.Alone);
        }
        else if (_random.NextSingle() < 0.3f)
        {
            var next = guard.Card.Route[(guard.NextStop + 1) % guard.Card.Route.Count];
            _news.Add(new News(NewsKind.Radio, guard.At, guard.Number, $"All quiet. {Lines.The(Plan.NameOf(Plan.IndexOf(guard.Card.Floor, next.Room)), isFirst: true)} is next."));
        }
    }

    private void SetOff(Guard guard)
    {
        guard.Doing = Doing.Round;
        guard.Way.Clear();

        foreach (var spot in Plan.WayTo(guard.At, PlaceOf(guard.Card, guard.Card.Route[guard.NextStop]), throughLocks: true) ?? [])
        {
            guard.Way.Enqueue(spot);
        }
    }

    private void GoBack(Guard guard)
    {
        guard.Interest = null;
        guard.Notice = Math.Min(guard.Notice, 0.3f);
        SetOff(guard);
    }

    private void Send(Guard guard, Spot to, Doing doing, float speed)
    {
        guard.Doing = doing;
        guard.Speed = speed;
        guard.Way.Clear();

        foreach (var spot in Plan.WayTo(guard.At, to, throughLocks: true) ?? [])
        {
            guard.Way.Enqueue(spot);
        }
    }

    private void Chase(Guard guard, float sight, float dt)
    {
        guard.SinceSeen = sight > 0 ? 0 : guard.SinceSeen + dt;

        if (guard.Left > 0)
        {
            LookAt(guard, At, dt);
            return;
        }

        if (guard.At.Floor == At.Floor && guard.At.To(At) < 1.15f && HiddenIn == null && Plan.Walks(guard.At, At, IsOpen))
        {
            StartTalk(guard);
            return;
        }

        if (guard.SinceSeen > 3.5f || guard.At.Floor != At.Floor || At.Floor == 0 && At.To(Plan.Start) < 2)
        {
            guard.Notice = 0.5f;
            Say(guard, guard.At.Floor != At.Floor ? Lines.Knees : Lines.Lost);
            _news.Add(new News(NewsKind.Lost, guard.At, guard.Number));
            guard.Doing = Doing.LookRound;
            guard.Left = 4;
            guard.Speed = 0;
            return;
        }

        // Knows for a moment where somebody went, also behind a corner
        if (guard.SinceSeen < 1.2f && Plan.WayTo(guard.At, Plan.NearestOpen(At), throughLocks: true) is { } way)
        {
            guard.Way.Clear();
            way.ToList().ForEach(guard.Way.Enqueue);
        }

        Follow(guard, Feel.GuardRuns, dt);
    }

    /// <summary>Two guards who meet on their rounds stop for a word.</summary>
    private void LetChat()
    {
        foreach (var a in Guards)
        {
            foreach (var b in Guards.Where(b => b.Number > a.Number))
            {
                if (a.Doing != Doing.Round || b.Doing != Doing.Round || a.SinceChat < 45 || b.SinceChat < 45 || a.At.Floor != b.At.Floor || a.At.To(b.At) > 2.4f || !Plan.Walks(a.At, b.At, IsOpen))
                {
                    continue;
                }

                foreach (var (guard, other) in new[] { (a, b), (b, a) })
                {
                    guard.Doing = Doing.Chat;
                    guard.Left = 5.5f;
                    guard.SinceChat = 0;
                    guard.Speed = 0;
                    guard.Heading = MathF.Atan2(other.At.X - guard.At.X, other.At.Z - guard.At.Z);
                }

                var chatter = Plan.Blueprint.Chatter;

                if (chatter.Count > 0)
                {
                    _news.Add(new News(NewsKind.Bubble, a.At, a.Number, chatter[_chatter++ % chatter.Count]));
                }
            }
        }
    }

    private static void LookAt(Guard guard, Spot spot, float dt) => TurnTo(guard, MathF.Atan2(spot.X - guard.At.X, spot.Z - guard.At.Z), dt);

    private static void TurnTo(Guard guard, float heading, float dt)
    {
        var turn = Turned(guard.Heading, heading);
        guard.Heading = MathF.IEEERemainder(guard.Heading + Math.Clamp(turn, -Feel.GuardTurns * dt, Feel.GuardTurns * dt), MathF.Tau);
    }
}
