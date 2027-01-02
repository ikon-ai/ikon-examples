/// <summary>What the captain can want from a station, or remark on.</summary>
public enum Need
{
    TooDeep, Hunted, Fire, Flooding, PumpsStarved, Leak, Hot, Tripped, ThinAir, SpentAir, LowBattery, TooLoudPumps, TooLoudSpeed, TooLoudVent, Listened, Unknown, FindWreck, Depth, Course, Starved, Knots, Rocks,
    IntoWaves, UpForDiesel, Home, UnderLayer, Calm, IdleHand,
    Patched, DousedFire, Named, Misnamed, Heard, Charge, Shaken, TrippedNow, RockHit, FloodedNow, StormDone, HullGroan,
}

/// <summary>One thing the captain would say now.</summary>
/// <param name="Key">Tells orders about different things apart, so that one of them is not repeated at once.</param>
/// <param name="Words">What fills the gaps of a ready line: space, n.</param>
public sealed record Order(Need Need, Station To, int Urgency, string Key, IReadOnlyDictionary<string, string> Words)
{
    /// <summary>The numbers a line about this order may hold.</summary>
    public IEnumerable<string> Numbers => Words.Values.Where(v => v.Length > 0 && v.All(char.IsDigit));
}

/// <summary>What the captain sees. Every order starts as a fact here, and no AI decides what is wrong with the boat.</summary>
public static class Captain
{
    private static readonly string[] Spaces = ["bow", "control room", "reactor room", "stern"];

    public static string NameOf(Space space) => Spaces[(int)space];

    public static string NameOf(Kind kind) => kind switch { Kind.Patrol => "patrol boat", Kind.Whale => "whale", Kind.Wreck => "wreck", _ => "rocks" };

    /// <summary>A kind as a sentence has it: "a whale", but "rocks".</summary>
    public static string OneOf(Kind kind) => kind == Kind.Rocks ? NameOf(kind) : $"a {NameOf(kind)}";

    private static string Number(double value) => Math.Round(value).ToString(CultureInfo.InvariantCulture);

    private static string Tens(double value) => (Math.Round(value / 10) * 10).ToString(CultureInfo.InvariantCulture);

    /// <summary>Something the captain says that is not about a fault.</summary>
    public static Order Remark(Need need, Station to) => Make(need, to, 0);

    private static Order Make(Need need, Station to, int urgency, string? space = null, string? n = null) =>
        new(need, to, urgency, $"{need}{space}", new Dictionary<string, string> { ["space"] = space ?? "", ["n"] = n ?? "" });

    /// <summary>Everything that is wrong now, the worst first.</summary>
    public static IReadOnlyList<Order> Orders(Dive dive)
    {
        var orders = new List<Order>();
        var leg = dive.Leg;
        var patrol = dive.Contacts.Where(c => c.Thing.Kind == Kind.Patrol).MinBy(c => c.Range);
        var isPatrolKnown = patrol is { IsNamed: true };

        if (dive.Depth > dive.SafeDepth - 10)
        {
            orders.Add(Make(Need.TooDeep, Station.Helm, 10, n: Tens(dive.SafeDepth - 20)));
        }

        if (dive.IsHunted)
        {
            orders.Add(Make(Need.Hunted, Station.Helm, 9));
        }

        for (var i = 0; i < 4; i++)
        {
            var space = (Space)i;

            if (dive.Fire[i] > 0)
            {
                orders.Add(Make(Need.Fire, Station.Repairs, 9, NameOf(space)));
            }

            if (dive.Water[i] > 0.45)
            {
                var isStarved = dive[Control.Pumps] < 0.5 || dive.Supplied < 0.7;
                orders.Add(isStarved ? Make(Need.PumpsStarved, Station.Engine, 8, NameOf(space)) : Make(Need.Flooding, Station.Repairs, 8, NameOf(space)));
            }
            else if (dive.WorstLeak(space) != null)
            {
                orders.Add(Make(Need.Leak, Station.Repairs, 7, NameOf(space)));
            }
        }

        if (dive.ScramLeft > 0)
        {
            orders.Add(Make(Need.Tripped, Station.Engine, 6));
        }
        else if (dive.Heat > 84)
        {
            orders.Add(Make(Need.Hot, Station.Engine, 8));
        }

        if (dive.IsScrubberSpent)
        {
            orders.Add(Make(Need.SpentAir, Station.Helm, 9));
        }
        else if (dive.Air < 17.5)
        {
            orders.Add(Make(Need.ThinAir, Station.Engine, 7));
        }

        if (dive.Battery < 15 && dive.Demand > dive.Output && dive.Depth > 3)
        {
            orders.Add(Make(Need.LowBattery, Station.Engine, 6));
        }

        if (patrol != null && !dive.IsHunted)
        {
            var isNear = patrol.Range < 1000;

            if (isPatrolKnown && isNear && dive.Suspicion > 0.12)
            {
                orders.Add(dive[Control.Vent] > 0 ? Make(Need.TooLoudVent, Station.Engine, 8) : dive.PumpPower > 1 ? Make(Need.TooLoudPumps, Station.Engine, 8) : Make(Need.TooLoudSpeed, Station.Helm, 8));
            }
            else if (!isPatrolKnown && dive.Suspicion > 0.25)
            {
                orders.Add(Make(Need.Listened, Station.Sonar, 8));
            }

            if (isPatrolKnown && isNear && dive.Mission.Layer > 0 && dive.Depth < dive.Mission.Layer && leg.Kind is LegKind.Transit or LegKind.Hold)
            {
                orders.Add(Make(Need.UnderLayer, Station.Helm, 7, n: Tens(dive.Mission.Layer + 20)));
            }
        }

        foreach (var rocks in dive.Contacts.Where(c => c is { Thing.Kind: Kind.Rocks, IsNamed: true, Range: < 320 } && dive.Depth > c.Thing.Top - 5 && Math.Abs(Angles.Turn(dive.Heading, c.Bearing)) < 50))
        {
            orders.Add(Make(Need.Rocks, Station.Helm, 8, n: Tens(rocks.Thing.Top - 15)));
        }

        if (dive.Contacts.Where(c => c is { IsNamed: false, Signal: > 3 }).MaxBy(c => c.Signal) is { } unknown)
        {
            orders.Add(Make(Need.Unknown, Station.Sonar, 5, n: Tens(unknown.Bearing) is "360" ? "0" : Tens(unknown.Bearing)));
        }
        else if (!dive.IsWaypointKnown)
        {
            orders.Add(Make(Need.FindWreck, Station.Sonar, 5));
        }

        // What the helm has rung for, less what the engine lets the motors have
        var missing = (dive[Control.Telegraph] / 4 - Math.Sqrt(dive[Control.Motors])) * Dive.Feel.TopKnots;

        if (dive.Supplied < 0.8)
        {
            orders.Add(Make(Need.Starved, Station.Engine, 5));
        }
        else if (missing >= 1.5)
        {
            orders.Add(Make(Need.Knots, Station.Engine, 5, n: Number(missing)));
        }

        switch (leg.Kind)
        {
            case LegKind.Surface:
                orders.Add(Make(Need.Home, Station.Helm, 4));
                break;

            case LegKind.Snorkel when dive.Depth > 3:
                orders.Add(Make(Need.UpForDiesel, Station.Helm, 5));
                break;

            case LegKind.Snorkel when dive.Mission.Storm is { } storm && Math.Abs(Math.Sin((dive.Heading - storm.From) * Math.PI / 180)) > 0.5:
                orders.Add(Make(Need.IntoWaves, Station.Helm, 6, n: Tens(storm.From) is "360" ? "0" : Tens(storm.From)));
                break;

            case LegKind.Transit or LegKind.Hold:
                if (dive.Depth < leg.DepthMin - 15 || dive.Depth > leg.DepthMax + 15)
                {
                    orders.Add(Make(Need.Depth, Station.Helm, 4, n: Tens((leg.DepthMin + leg.DepthMax) / 2)));
                }

                var course = Angles.Bearing(dive.X, dive.Y, leg.X, leg.Y);

                if (dive.IsWaypointKnown && Math.Abs(Angles.Turn(dive.Heading, course)) > 30)
                {
                    orders.Add(Make(Need.Course, Station.Helm, 4, n: Tens(course) is "360" ? "0" : Tens(course)));
                }

                break;
        }

        return [.. orders.OrderByDescending(o => o.Urgency)];
    }

    /// <summary>What the captain says about something that has just happened, or null when it is not worth a word.</summary>
    public static Order? About(Happening happening) => happening.What switch
    {
        What.LeakPatched => Make(Need.Patched, Station.Repairs, 6, NameOf((Space)happening.Where)),
        What.FireOut => Make(Need.DousedFire, Station.Repairs, 6, NameOf((Space)happening.Where)),
        What.NamedRight => Make(Need.Named, Station.Sonar, 7, OneOf((Kind)happening.Where)),
        What.NamedWrong => Make(Need.Misnamed, Station.Sonar, 6),
        What.Heard => Make(Need.Heard, Station.Helm, 11),
        What.Charge => Make(Need.Charge, Station.Repairs, 11),
        What.Shaken => Make(Need.Shaken, Station.Helm, 8),
        What.Scram => Make(Need.TrippedNow, Station.Engine, 10),
        What.RockHit or What.BottomHit => Make(Need.RockHit, Station.Helm, 10),
        What.Flooded => Make(Need.FloodedNow, Station.Repairs, 10, NameOf((Space)happening.Where)),
        What.StormOver => Make(Need.StormDone, Station.Helm, 7),
        What.HullGroan when happening.Value > 0.25 => Make(Need.HullGroan, Station.Helm, 10),
        _ => null,
    };

    /// <summary>One of the order's ready lines, with its gaps filled.</summary>
    public static string Ready(Order order, Random random)
    {
        var lines = Lines.Of(order.Need);
        return Fill(lines[random.Next(lines.Length)], order);
    }

    /// <summary>A ready line with its gaps filled from an order.</summary>
    public static string Fill(string line, Order order) =>
        order.Words.Aggregate(line, (text, word) => text.Replace($"{{{word.Key}}}", word.Value, StringComparison.Ordinal)).Replace("{to}", order.To.ToString(), StringComparison.Ordinal);
}

/// <summary>Decides when the captain speaks and about what, so that he neither talks all the time nor repeats himself.</summary>
public sealed class Bridge
{
    private readonly Dictionary<string, double> _saidAt = [];
    private readonly Queue<Order> _news = new();
    private double _quietUntil;
    private double _lastAt;

    /// <summary>Something has happened that the captain may want to remark on.</summary>
    public void Hear(Happening happening)
    {
        if (Captain.About(happening) is { } order)
        {
            _news.Enqueue(order);
        }
    }

    /// <param name="isManned">Whether a person stands at a station. An order to a person counts as two steps more urgent than one to a computer hand.</param>
    /// <returns>What to say now, or null for silence.</returns>
    public Order? Next(Dive dive, Func<Station, bool> isManned)
    {
        var now = dive.Time;
        var orders = Captain.Orders(dive).Select(o => isManned(o.To) ? o with { Urgency = o.Urgency + 2 } : o).ToList();

        while (_news.TryDequeue(out var news))
        {
            orders.Add(news with { Key = $"{news.Key}{now:0}" });
        }

        var best = orders.Where(o => !_saidAt.TryGetValue(o.Key, out var at) || now - at > (o.Urgency >= 9 ? 12 : 22)).OrderByDescending(o => o.Urgency).FirstOrDefault();

        if (best == null && now - _lastAt > 28 && now > 6)
        {
            best = Captain.Remark(Need.Calm, Station.Helm);
        }

        // Only what is urgent cuts into the pause after a line
        if (best == null || now < _quietUntil - (best.Urgency >= 10 ? 2.5 : 0))
        {
            return null;
        }

        Said(best, now, 3);
        return best;
    }

    /// <summary>The captain says something that Next did not choose, such as an answer to the crew.</summary>
    public void Said(Order? order, double now, double seconds)
    {
        if (order != null)
        {
            _saidAt[order.Key] = now;
        }

        (_lastAt, _quietUntil) = (now, now + seconds + 3);
    }

    /// <summary>Whether the order still stands, for a line that was written a moment ago.</summary>
    public static bool IsCurrent(Order order, Dive dive) => Captain.Orders(dive).Any(o => o.Key == order.Key && o.Words["n"] == order.Words["n"]);
}

/// <summary>The captain's ready lines, and the test that a line somebody else wrote has to pass before he says it.</summary>
public static class Lines
{
    public const int Longest = 140;

    /// <summary>An answer to the crew may be a little longer than an order.</summary>
    public const int LongestAnswer = 170;

    private static readonly string[] Stations = ["helm", "engine", "sonar", "repairs"];

    private static readonly string[] Slips = ["the facts", "my rules", "these rules", "language model", "as an ai", "prompt"];

    private static readonly Dictionary<Kind, string[]> KindWords = new()
    {
        [Kind.Patrol] = ["patrol", "destroyer", "warship", "frigate", "hunter"],
        [Kind.Whale] = ["whale"],
        [Kind.Wreck] = [],
        [Kind.Rocks] = ["rock", "reef"],
    };

    private static readonly Dictionary<Need, string[]> Ready = new()
    {
        [Need.TooDeep] = ["Helm, too deep! Bring her up to {n}.", "Helm, the hull won't take this. Up to {n} metres, now."],
        [Need.Hunted] = ["They have us. Helm, deep and slow.", "Helm, they're hunting. Get us down and creep."],
        [Need.Fire] = ["Repairs, fire in the {space}!", "Fire in the {space}! Repairs, get on it."],
        [Need.Flooding] = ["Repairs, pump out the {space}.", "The {space} is filling. Repairs, pumps on it."],
        [Need.PumpsStarved] = ["Engine, give Repairs the pumps. The {space} is filling.", "Engine, power to the pumps, now."],
        [Need.Leak] = ["Repairs, leak in the {space}.", "Water in the {space}. Repairs, patch it."],
        [Need.Hot] = ["Engine, she's running hot. Ease the rods or vent.", "Engine, mind that reactor. It's cooking."],
        [Need.Tripped] = ["Reactor's down. Engine, we live on the battery. Spend it well."],
        [Need.ThinAir] = ["Engine, the air's getting thin. More to the scrubbers.", "Engine, I can taste this air. Scrubbers, please."],
        [Need.SpentAir] = ["The scrubbers are spent. Helm, take us up, now.", "Helm, we're out of air down here. Surface."],
        [Need.LowBattery] = ["Engine, the battery's nearly flat. More from the reactor.", "Engine, we're draining the battery. Fix it."],
        [Need.TooLoudPumps] = ["Engine, cut the pumps. They can hear us.", "Engine, those pumps are too loud. Off."],
        [Need.TooLoudSpeed] = ["Helm, slow down. We're too loud.", "Helm, ease off. They'll hear the screw."],
        [Need.TooLoudVent] = ["Engine, shut that vent. They can hear it.", "Engine, stop venting. Too loud."],
        [Need.Listened] = ["Sonar, something is listening to us. What is it?", "Sonar, who's up there? Find them."],
        [Need.Unknown] = ["Sonar, what is that near {n}?", "Sonar, I hear something around {n}. Name it."],
        [Need.FindWreck] = ["Sonar, find me that wreck.", "Sonar, the wreck is out there. Listen for it."],
        [Need.Depth] = ["Helm, make your depth {n}.", "Helm, {n} metres, please."],
        [Need.Course] = ["Helm, come to {n}.", "Helm, steer {n}."],
        [Need.Starved] = ["Engine, we're starved of power. More rods.", "Engine, everything's dimming. Give me power."],
        [Need.Knots] = ["Engine, I need {n} more knots.", "Engine, {n} more knots for the motors."],
        [Need.Rocks] = ["Helm, rocks ahead. Above {n} metres.", "Helm, climb over those rocks. {n} metres."],
        [Need.IntoWaves] = ["Helm, bow into the waves. Come to {n}.", "Helm, she's rolling. Steer {n}."],
        [Need.UpForDiesel] = ["Helm, surface. We need the diesel.", "Helm, take us up. The battery needs the diesel."],
        [Need.Home] = ["Helm, take us home. Surface.", "That's the job done. Helm, up we go."],
        [Need.UnderLayer] = ["Helm, get us under the layer. {n} metres.", "Helm, down to {n}. Hide under the cold water."],
        [Need.Calm] = ["Steady as she goes.", "Good. Keep her like this.", "Quiet boat. I like it.", "Eyes on your dials, all."],
        [Need.IdleHand] = ["{to}, are you with us?", "{to}, wake up. I need you."],
        [Need.Patched] = ["Good work, Repairs.", "Repairs, well patched."],
        [Need.DousedFire] = ["Fire's out. Well done, Repairs.", "Repairs, good. That was close."],
        [Need.Named] = ["Well heard, Sonar. That is {space}.", "Sonar has {space}. Thank you, Sonar."],
        [Need.Misnamed] = ["Sonar, that's not it. Listen again.", "No, Sonar. Try again."],
        [Need.Heard] = ["They've heard us!", "That's torn it. They know we're here."],
        [Need.Charge] = ["Depth charge! Hold on!", "Brace! Repairs, check for leaks."],
        [Need.Shaken] = ["They've lost us. Well done, all.", "Gone quiet up there. Good."],
        [Need.TrippedNow] = ["The reactor's tripped! Engine, what did you do?", "Reactor trip! We're on the battery."],
        [Need.RockHit] = ["We've hit something! Helm, watch where you go.", "That was the bottom of something. Helm!"],
        [Need.FloodedNow] = ["The {space} is flooded! Repairs, pump it!", "We're losing the {space}!"],
        [Need.StormDone] = ["Battery's charged. Helm, take us down out of this.", "Enough of this weather. Helm, dive."],
        [Need.HullGroan] = ["Hear that? Helm, up!", "She's groaning. Helm, bring her up."],
    };

    public static string[] Of(Need need) => Ready[need];

    /// <summary>The numbers that the captain's AI was told, which are the only ones an answer of his may hold.</summary>
    public static IReadOnlySet<string> NumbersOf(Dive dive) => Regex.Matches(Facts.Of(dive), @"\d+").Select(m => m.Value).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Whether the captain may say a line that an AI wrote. It has to be short, speak to the station of its order and to no other, hold no number
    /// that is not a fact, and not call a contact a patrol boat, a whale or rocks before sonar has named one. The mission's brief may say that there is
    /// a patrol boat, a wreck or rocks, and the check has no words for a wreck, but nothing says which contact is which.
    /// </summary>
    /// <param name="order">The order it is about, or null for an answer to the crew.</param>
    /// <param name="told">For an answer, the numbers that its writer was told. The boat has moved on since, so they are not worked out again.</param>
    public static bool MayBeSaid(string say, Order? order, Dive dive, IReadOnlySet<string>? told = null)
    {
        if (say.Length < 4 || say.Length > (order == null ? LongestAnswer : Longest) || say.Any(c => char.IsControl(c) || c is '{' or '}' or '<' or '>' or '«' or '»' or '*' or '#'))
        {
            return false;
        }

        var lower = say.ToLowerInvariant();

        // A captain does not know that he was given a prompt
        if (Slips.Any(s => lower.Contains(s, StringComparison.Ordinal)))
        {
            return false;
        }
        var allowed = order == null ? told ?? NumbersOf(dive) : new HashSet<string>(order.Numbers, StringComparer.Ordinal);

        if (Regex.Matches(say, @"\d+").Any(m => !allowed.Contains(m.Value)))
        {
            return false;
        }

        if (order != null)
        {
            var own = Stations[(int)order.To];

            if (order.Need != Need.Calm && !lower.Contains(own, StringComparison.Ordinal))
            {
                return false;
            }

            // An order may name the station that has to help, and nobody else
            var helper = order.Need == Need.PumpsStarved ? "repairs" : order.Need == Need.Charge ? "repairs" : own;

            if (Stations.Any(s => s != own && s != helper && Regex.IsMatch(lower, $@"\b{s}\b")))
            {
                return false;
            }
        }

        foreach (var (kind, words) in KindWords)
        {
            var isKnown = dive.Contacts.Any(c => c.Thing.Kind == kind && c.IsNamed) || (kind == Kind.Patrol && dive.IsHunted);

            if (!isKnown && words.Any(w => lower.Contains(w, StringComparison.Ordinal)))
            {
                return false;
            }
        }

        return true;
    }
}
