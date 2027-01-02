public enum JobPhase
{
    Sneaking,
    Talking,

    /// <summary>A guard walks the sneaker to the door.</summary>
    Escorted,
    Done,

    /// <summary>Shown the door too often.</summary>
    Over,
}

public enum NewsKind
{
    Bubble,
    Noise,
    Seen,
    Lost,
    Item,
    Lights,
    Unlocked,
    Ding,
    Goal,
    LetGo,
    Escort,
    Back,
    Done,
    Over,
    Radio,
}

/// <summary>Something that happened, for the screens, the sounds, the radio and the replay.</summary>
/// <param name="Guard">Number of the guard it is about, or -1.</param>
public sealed record News(NewsKind Kind, Spot At, int Guard = -1, string Text = "", int Target = 0);

/// <summary>
/// One night in one building. It knows no screens, no clock and no AI: the app moves the sneaker, calls <see cref="Step"/>
/// and passes on what <see cref="Drain"/> gives.
/// </summary>
public sealed partial class Job
{
    private readonly Random _random;
    private readonly List<News> _news = [];
    private readonly bool[] _isLit;
    private readonly bool[] _isUnlocked;
    private readonly bool[] _isOpen;
    private readonly float[] _darkFor;
    private readonly List<(float Left, Claim Claim)> _onAir = [];
    private int _chatter;

    public Job(Plan plan, int seed)
    {
        Plan = plan;
        _random = new Random(seed);
        _isLit = [.. plan.Blueprint.Rooms.Select(r => r.IsLit)];
        _darkFor = new float[_isLit.Length];
        _isUnlocked = new bool[plan.Doors.Count];
        _isOpen = new bool[plan.Doors.Count];
        Guards = [.. plan.Blueprint.Guards.Select((card, i) => new Guard(i, card, PlaceOf(card, card.Route[0])))];
        At = plan.Start;
        HasThing = plan.Blueprint.Errand == Errand.Return;

        foreach (var guard in Guards)
        {
            SetOff(guard);
        }
    }

    public Plan Plan { get; }
    public IReadOnlyList<Guard> Guards { get; }
    public JobPhase Phase { get; private set; }

    /// <summary>Seconds of the night, which go slowly during a talk.</summary>
    public float Time { get; private set; }

    /// <summary>Seconds a person has played.</summary>
    public float Played { get; private set; }

    public Spot At { get; private set; }
    public float Heading { get; private set; } = MathF.PI;
    public bool IsRunning { get; private set; }

    /// <summary>Goes up when the rules put the sneaker somewhere, and a browser has to follow.</summary>
    public int Placing { get; private set; }

    /// <summary>Whether the sneaker has the thing that the job is about.</summary>
    public bool HasThing { get; private set; }

    /// <summary>Whether the thing is where it belongs, or with its owner, and only leaving is left.</summary>
    public bool IsGoalMet { get; private set; }
    public string? Holding { get; private set; }

    /// <summary>The prop that the sneaker hides in.</summary>
    public int? HiddenIn { get; private set; }
    public int TimesWalkedOut { get; private set; }

    /// <summary>0 to 1 while a lock is being picked or a lift is on its way.</summary>
    public float Work { get; private set; }

    /// <summary>What the sneaker stands beside and can use.</summary>
    public int? Reach { get; private set; }

    /// <summary>What the sneaker has told, and to whom.</summary>
    public List<Claim> Story { get; } = [];

    /// <summary>The guard who talks with the sneaker.</summary>
    public Guard? Talker { get; private set; }

    /// <summary>Seconds left to say something.</summary>
    public float Patience { get; private set; }
    public int Answers { get; private set; }

    /// <summary>While somebody writes or speaks, or the guard thinks, patience waits.</summary>
    public bool IsPatienceHeld { get; set; }

    public bool IsLit(int room) => room != Plan.Outside ? _isLit[room] : true;

    /// <summary>For seeing and light: a door is open while somebody stands in it.</summary>
    public bool IsOpen(int door) => _isOpen[door];

    public bool IsUnlocked(int door) => Plan.Doors[door].Kind != DoorKind.Locked || _isUnlocked[door];

    public IReadOnlyList<News> Drain()
    {
        var news = _news.ToArray();
        _news.Clear();
        return news;
    }

    /// <summary>Takes in where the sneaker's browser has moved them. Refuses a move that nobody could make.</summary>
    /// <returns>False when the browser has to go back to where the rules have the sneaker.</returns>
    public bool Move(int placing, Spot to, float heading, bool isRunning, float seconds)
    {
        if (placing != Placing || Phase != JobPhase.Sneaking || !float.IsFinite(to.X + to.Z + heading))
        {
            return true;
        }

        var far = At.To(to);
        IsRunning = isRunning && far > 0.02f;

        if (far < 0.01f)
        {
            Heading = heading;
            return true;
        }

        // A little more than possible, because messages come unevenly
        var isPossible = to.Floor == At.Floor && far <= Feel.Run * 1.15f * seconds + 0.5f
            && Plan.IsOpen(to.Floor, (int)MathF.Floor(to.X), (int)MathF.Floor(to.Z)) && Plan.Walks(At, to, IsUnlocked);

        if (!isPossible)
        {
            Place(At);
            return false;
        }

        HiddenIn = null;
        Work = 0;
        At = to;
        Heading = heading;
        return true;
    }

    /// <summary>Lets some of the night go by.</summary>
    /// <param name="dt">Seconds on a real clock.</param>
    public void Step(float dt)
    {
        if (Phase is JobPhase.Done or JobPhase.Over)
        {
            return;
        }

        Played += dt;
        var night = Phase == JobPhase.Talking ? dt * Feel.TalkSlows : dt;
        Time += night;
        MoveDoors();
        Broadcast(night);
        KeepLights(night);

        foreach (var guard in Guards)
        {
            Act(guard, guard == Talker ? dt : night);
        }

        LetChat();

        switch (Phase)
        {
            case JobPhase.Sneaking:
                Sneak(dt);
                break;

            case JobPhase.Talking:
                Wait(dt);
                break;

            case JobPhase.Escorted:
                _escort -= dt;

                if (_escort <= 0)
                {
                    BackToStart();
                }

                break;
        }
    }

    private float _sinceStep;
    private float _escort;

    private void Sneak(float dt)
    {
        Reach = FindReach();

        if (Work > 0)
        {
            KeepWorking(dt);
        }

        _sinceStep += dt;

        if (IsRunning && _sinceStep > 0.45f)
        {
            _sinceStep = 0;
            Hear(At, Feel.RunIsHeard);

            if (HasThing && Plan.Blueprint.Thing == "cat" && _random.NextSingle() < 0.3f)
            {
                _news.Add(new News(NewsKind.Bubble, At, Text: "Miaow!"));
                Hear(At, Feel.MeowIsHeard);
            }
        }

        // Nobody chases or stops somebody at home beside their own bicycle
        foreach (var guard in Guards)
        {
            Watch(guard, dt);

            if (Phase != JobPhase.Sneaking)
            {
                return;
            }
        }
    }

    private void MoveDoors()
    {
        for (var i = 0; i < _isOpen.Length; i++)
        {
            var door = Plan.Doors[i];
            _isOpen[i] = door.Kind == DoorKind.Arch
                || IsUnlocked(i) && At.Floor == door.Floor && At.To(door.Spot) < 0.95f
                || Guards.Any(g => g.At.Floor == door.Floor && g.At.To(door.Spot) < 0.95f);
        }
    }

    /// <summary>Puts the sneaker somewhere, and their browser follows.</summary>
    public void Place(Spot at)
    {
        At = at;
        Placing++;
    }

    // ---------- what the sneaker does ----------

    /// <summary>Why the thing the sneaker stands beside can't be used now, or null.</summary>
    public string? WhyNotUse() =>
        Phase != JobPhase.Sneaking ? "Not now." :
        Reach is null && HiddenIn == null ? "There is nothing to use here." : null;

    /// <summary>Uses what the sneaker stands beside.</summary>
    public void Use()
    {
        if (WhyNotUse() != null)
        {
            return;
        }

        if (HiddenIn != null)
        {
            HiddenIn = null;
            Place(At);
            return;
        }

        var use = Plan.Uses[Reach!.Value];

        switch (use.Kind)
        {
            case UseKind.Goal:
                HasThing = Plan.Blueprint.Errand == Errand.Fetch;
                IsGoalMet = true;
                _news.Add(new News(NewsKind.Goal, use.Spot));
                break;

            case UseKind.Item:
                Holding = Holding == use.Name ? null : use.Name;
                _news.Add(new News(NewsKind.Item, use.Spot, Text: Holding ?? ""));
                break;

            case UseKind.Switch:
                Switch(use.Target);
                break;

            case UseKind.Hide:
                // Nobody disappears before a guard's eyes
                if (Guards.All(g => g.Doing != Doing.Chase && g.Notice < Feel.Wonders))
                {
                    HiddenIn = use.Target;
                    IsRunning = false;
                }

                break;

            case UseKind.Lock or UseKind.Stairs or UseKind.Lift:
                Work = Math.Max(Work, 0.001f);
                break;

            case UseKind.Leave:
                Phase = JobPhase.Done;
                _news.Add(new News(NewsKind.Done, At));
                break;
        }
    }

    public string? WhyNotWhistle() => Phase != JobPhase.Sneaking ? "Not now." : _sinceWhistle > Time - 1.5f && Time > 1.5f ? "Take a breath first." : null;

    public void Whistle()
    {
        if (WhyNotWhistle() != null)
        {
            return;
        }

        _sinceWhistle = Time;
        Hear(At, Feel.WhistleIsHeard);
    }

    private float _sinceWhistle;

    private int? FindReach()
    {
        if (HiddenIn != null)
        {
            return null;
        }

        const float Reaches = 1.25f;
        int? best = null;
        var nearest = float.MaxValue;

        for (var i = 0; i < Plan.Uses.Count; i++)
        {
            var use = Plan.Uses[i];
            var far = use.Spot.Floor == At.Floor ? use.Spot.To(At) : float.MaxValue;

            if (far > Reaches)
            {
                continue;
            }

            // A door, a lock or another thing is chosen before a hiding place that is about as near
            if (use.Kind == UseKind.Hide)
            {
                far += 0.4f;
            }

            if (far < nearest && CanUse(use) && Plan.Sees(At, use.Spot, d => use.Kind == UseKind.Lock || IsOpen(d)))
            {
                (best, nearest) = (i, far);
            }
        }

        return best;
    }

    private bool CanUse(Use use) => use.Kind switch
    {
        UseKind.Goal => !IsGoalMet,
        UseKind.Lock => !_isUnlocked[use.Target],
        UseKind.Leave => IsGoalMet,
        _ => true,
    };

    private void KeepWorking(float dt)
    {
        if (Reach is not { } reach)
        {
            Work = 0;
            return;
        }

        var use = Plan.Uses[reach];
        var takes = use.Kind switch { UseKind.Lock => Feel.SecondsToPick, UseKind.Lift => Feel.SecondsInLift, _ => Feel.SecondsOnStairs };
        var before = Work * takes;
        Work += dt / takes;

        if (use.Kind == UseKind.Lock && (int)before != (int)(Work * takes))
        {
            Hear(At, Feel.LockIsHeard);
        }

        if (Work < 1)
        {
            return;
        }

        Work = 0;

        if (use.Kind == UseKind.Lock)
        {
            Unlock(use.Target);
            return;
        }

        if (use.Kind == UseKind.Lift)
        {
            Ding(use.Spot);
        }

        var up = Plan.Uses.First(u => u.Kind == use.Kind && u.Spot.Floor != At.Floor).Spot;
        Place(Plan.NearestOpen(up));
    }

    // ---------- what the building does, for the sneaker and the crew ----------

    public void Switch(int room)
    {
        _isLit[room] = !_isLit[room];
        _darkFor[room] = 0;
        var (x, z, w, d) = Plan.AreaOf(room);
        _news.Add(new News(NewsKind.Lights, new Spot(Plan.Blueprint.Rooms[room].Floor, x + w / 2f, z + d / 2f), Target: room));
    }

    public void Unlock(int door)
    {
        _isUnlocked[door] = !_isUnlocked[door];
        _news.Add(new News(NewsKind.Unlocked, Plan.Doors[door].Spot, Target: door));
    }

    /// <summary>The lift arrives on a floor with a ding that guards want to look into.</summary>
    public void SendLift(int floor)
    {
        if (Plan.Uses.FirstOrDefault(u => u.Kind == UseKind.Lift && u.Spot.Floor == floor) is { } lift)
        {
            Ding(lift.Spot);
        }
    }

    private void Ding(Spot at)
    {
        _news.Add(new News(NewsKind.Ding, at));
        Hear(at, Feel.LiftIsHeard, isShown: false);
    }

    /// <summary>When a room has been dark for a while, a guard on its floor who is free goes and turns the lamps on again.</summary>
    private void KeepLights(float night)
    {
        for (var room = 0; room < _isLit.Length; room++)
        {
            if (_isLit[room] || !Plan.Blueprint.Rooms[room].IsLit)
            {
                continue;
            }

            _darkFor[room] += night;

            if (_darkFor[room] < Feel.SecondsOfDarkness)
            {
                continue;
            }

            var floor = Plan.Blueprint.Rooms[room].Floor;
            var guard = Guards.Where(g => g.At.Floor == floor && g.Doing is Doing.Round or Doing.Wait).OrderBy(g => Plan.RoomAt(g.At) == room ? 0 : 1).FirstOrDefault();

            if (guard != null && Plan.Uses.FirstOrDefault(u => u.Kind == UseKind.Switch && u.Target == room) is { } lamp)
            {
                _darkFor[room] = 0;
                guard.RoomToLight = room;
                Send(guard, lamp.Spot, Doing.Errand, Feel.GuardWalks);
                Say(guard, Lines.Dark);
                _news.Add(new News(NewsKind.Radio, guard.At, guard.Number, $"The light has gone in {Lines.The(Plan.NameOf(room))}. I'll see to it."));
            }
        }
    }

    // ---------- being seen ----------

    /// <summary>How well a guard sees a spot, 0 to 1. The proof asks this too.</summary>
    public float Sight(Guard guard, Spot spot)
    {
        if (guard.At.Floor != spot.Floor)
        {
            return 0;
        }

        var far = guard.At.To(spot);

        if (far > Feel.SeesInLight)
        {
            return 0;
        }

        if (far > Feel.Bumps)
        {
            var towards = MathF.Atan2(spot.X - guard.At.X, spot.Z - guard.At.Z);

            if (MathF.Abs(Turned(guard.Heading, towards)) > Feel.HalfCone)
            {
                return 0;
            }
        }

        if (!Plan.Sees(guard.At, spot, IsOpen))
        {
            return 0;
        }

        // A guard's own torch counts for a little, so nobody is safe right before one
        var light = Plan.LightAt(spot, IsLit, IsOpen);
        var reach = Feel.SeesInDark + (Feel.SeesInLight - Feel.SeesInDark) * light;
        return far > reach ? 0 : 1 - far / (reach + 0.5f);
    }

    private void Watch(Guard guard, float dt)
    {
        guard.Pass = Math.Max(0, guard.Pass - dt);

        // Running looks bad, whatever one has said
        if (IsRunning && guard.Pass > 3 && Sight(guard, At) > 0)
        {
            guard.Pass = 3;
        }

        var sight = HiddenIn != null || guard.IsBusy && guard.Doing != Doing.Chase || guard.Pass > 0 || At.To(Plan.Start) < 2 && At.Floor == 0 ? 0 : Sight(guard, At);

        if (guard.Doing == Doing.Chase)
        {
            Chase(guard, sight, dt);
            return;
        }

        if (sight <= 0)
        {
            guard.Notice = Math.Max(0, guard.Notice - Feel.Forgets * dt);
            return;
        }

        var hurry = (IsRunning ? 1.5f : 1) * (0.8f + guard.Doubt / 100);
        guard.Notice += (Feel.NoticesFar + (Feel.NoticesClose - Feel.NoticesFar) * sight) * hurry * dt;
        guard.Interest = At;

        if (guard.Notice >= 1)
        {
            StartTalk(guard);
        }
        else if (guard.Notice >= Feel.Wonders && guard.Doing is not (Doing.Wonder or Doing.Check))
        {
            Wonder(guard, At);
        }
    }

    private void Wonder(Guard guard, Spot about)
    {
        guard.Interest = about;
        guard.Doing = Doing.Wonder;
        guard.Left = 1.1f;
        guard.Speed = 0;
        guard.RoomToLight = null;
        guard.Way.Clear();
        Say(guard, Lines.Wonder);
    }

    /// <summary>A sound goes round corners, so what counts is how far a guard would have to walk to it.</summary>
    private void Hear(Spot at, float reach, bool isShown = true)
    {
        if (isShown)
        {
            _news.Add(new News(NewsKind.Noise, at, Target: (int)(reach * 10)));
        }

        foreach (var guard in Guards)
        {
            if (guard.At.Floor != at.Floor || guard.IsBusy || guard.Pass > 0 || guard.At.To(at) > reach)
            {
                continue;
            }

            if (guard.Doing is Doing.Wonder or Doing.Check)
            {
                guard.Interest = at;
                continue;
            }

            var way = Plan.WayTo(guard.At, Plan.NearestOpen(at), throughLocks: true);

            if (way != null && LengthOf(guard.At, way) <= reach * 1.3f)
            {
                Wonder(guard, at);
            }
        }
    }

    // ---------- talking ----------

    private void StartTalk(Guard guard)
    {
        Phase = JobPhase.Talking;
        Talker = guard;
        Answers = 0;
        Work = 0;
        IsRunning = false;
        Patience = Feel.SecondsToAnswer;
        IsPatienceHeld = false;
        guard.Notice = 1;
        guard.Doing = Doing.Talk;
        guard.Way.Clear();
        guard.Interest = At;

        foreach (var other in Guards.Where(g => g != guard && g.Doing == Doing.Chase))
        {
            GoBack(other);
        }

        _news.Add(new News(NewsKind.Seen, guard.At, guard.Number));
    }

    private void Wait(float dt)
    {
        if (!IsPatienceHeld)
        {
            Patience -= dt;
        }

        if (Patience <= 0)
        {
            Escort(Talker!);
        }
    }

    public string? WhyNotAnswer() => Phase != JobPhase.Talking || Talker == null ? "Nobody is asking you anything." : null;

    /// <summary>Applies what a guard made of an answer.</summary>
    public Decision Answer(Judgement judgement, string words)
    {
        var guard = Talker ?? throw new InvalidOperationException("Nobody is talking with the sneaker");
        Answers++;
        var decision = Judge.Decide(guard.Doubt, Answers, Story, Holding, judgement);
        guard.Doubt = decision.Doubt;

        if (judgement.Claim.Length > 0)
        {
            var claim = new Claim(guard.Number, judgement.Claim, words, Holding);
            Story.Add(claim);
            _onAir.Add((Feel.RadioTakes, claim));
        }

        Patience = Feel.SecondsToAnswer;
        IsPatienceHeld = false;

        if (decision.Outcome == Outcome.LetGo)
        {
            guard.Pass = Feel.Pass * (0.6f + (100 - guard.Doubt) / 100);
            guard.Notice = 0;
            Phase = JobPhase.Sneaking;
            Talker = null;
            _news.Add(new News(NewsKind.LetGo, guard.At, guard.Number));
            GoBack(guard);
        }
        else if (decision.Outcome == Outcome.ToTheDoor)
        {
            Escort(guard);
        }

        return decision;
    }

    /// <summary>The sneaker runs instead of answering.</summary>
    public void Bolt()
    {
        if (Talker is not { } guard)
        {
            return;
        }

        Phase = JobPhase.Sneaking;
        Talker = null;
        guard.Doubt = Math.Min(95, guard.Doubt + 25);
        guard.Doing = Doing.Chase;
        guard.Left = 0.9f;
        guard.SinceSeen = 0;
        Say(guard, Lines.Hey);
        _news.Add(new News(NewsKind.Radio, guard.At, guard.Number, $"Somebody is running, near {Lines.The(Plan.NameOf(Plan.RoomAt(At)))}!"));
    }

    /// <summary>What the sneaker told one guard reaches the other guards by radio after a moment.</summary>
    private void Broadcast(float night)
    {
        for (var i = _onAir.Count - 1; i >= 0; i--)
        {
            var (left, claim) = _onAir[i];
            left -= night;

            if (left > 0)
            {
                _onAir[i] = (left, claim);
                continue;
            }

            _onAir.RemoveAt(i);
            claim.IsKnownToAll = true;
            _news.Add(new News(NewsKind.Radio, Guards[claim.Guard].At, claim.Guard, $"I met somebody who says: {claim.Text}."));
        }
    }

    private void Escort(Guard guard)
    {
        Phase = JobPhase.Escorted;
        guard.Doing = Doing.Escort;
        _escort = 4.2f;
        TimesWalkedOut++;
        _news.Add(new News(NewsKind.Escort, guard.At, guard.Number));
    }

    private void BackToStart()
    {
        var guard = Talker!;
        Talker = null;

        // At the door the guard gives back a thing that the sneaker brought. A thing that the sneaker came to fetch goes back to its place
        if (!IsGoalMet)
        {
            HasThing = Plan.Blueprint.Errand == Errand.Return;
        }

        Holding = null;
        Place(Plan.Start);
        guard.Doubt = Judge.FirstDoubt(guard.Card) + 10;
        guard.Notice = 0;
        GoBack(guard);

        if (TimesWalkedOut >= Feel.WalksToTheDoor)
        {
            Phase = JobPhase.Over;
            _news.Add(new News(NewsKind.Over, At, guard.Number));
            return;
        }

        Phase = JobPhase.Sneaking;
        _news.Add(new News(NewsKind.Back, At, guard.Number));
    }

    // ---------- phone calls ----------

    public string? WhyNotCall(int guard) =>
        Phase is JobPhase.Done or JobPhase.Over ? "The job is over." :
        guard < 0 || guard >= Guards.Count ? "Nobody has that number." :
        Guards[guard].IsBusy ? $"{Guards[guard].Card.Name} is busy." :
        Guards[guard].Calls.Count >= 4 ? $"{Guards[guard].Card.Name} has stopped answering." : null;

    /// <summary>Applies a phone call. Returns whether the guard goes where the caller wants.</summary>
    public bool Call(int number, CallJudgement judgement)
    {
        var guard = Guards[number];
        guard.Calls.Add(judgement.Claim);

        if (!Judge.GoesAlong(guard, judgement))
        {
            guard.Doubt = Math.Min(90, guard.Doubt + 8);
            return false;
        }

        guard.Doubt = Math.Max(5, guard.Doubt - 6);
        var room = Plan.Blueprint.Rooms.ToList().FindIndex(r => r.Floor == guard.Card.Floor && r.Name.Equals(judgement.Room.Trim(), StringComparison.OrdinalIgnoreCase));

        if (room < 0 || guard.IsBusy)
        {
            return false;
        }

        guard.TimesSentAway++;
        var (x, z, w, d) = Plan.AreaOf(room);
        Send(guard, Plan.NearestOpen(new Spot(guard.Card.Floor, x + w / 2f, z + d / 2f)), Doing.Errand, Feel.GuardHurries);
        _news.Add(new News(NewsKind.Radio, guard.At, guard.Number, $"I'm off to {Lines.The(Plan.NameOf(room))}. Back in a moment."));
        return true;
    }

    private void Say(Guard guard, IReadOnlyList<string> lines) => _news.Add(new News(NewsKind.Bubble, guard.At, guard.Number, lines[_random.Next(lines.Count)]));

    private static float Turned(float from, float to) => MathF.IEEERemainder(to - from, MathF.Tau);

    private static float LengthOf(Spot from, IReadOnlyList<Spot> way)
    {
        var length = 0f;

        foreach (var spot in way)
        {
            length += from.To(spot);
            from = spot;
        }

        return length;
    }
}
