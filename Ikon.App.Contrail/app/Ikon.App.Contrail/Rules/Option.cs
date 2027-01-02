/// <summary>One thing that the controller may do now for a pilot who called her.</summary>
/// <param name="Meaning">For the AI: when to choose it.</param>
/// <param name="Words">The values that she may say with it. The AI writes their names in braces and never sees a number that it could get wrong.</param>
/// <param name="Phrase">A phrase that says the same without the AI.</param>
/// <param name="Do">Does it, and returns a phrase to say instead when the world has changed meanwhile.</param>
public sealed record Option(string Id, string Meaning, IReadOnlyDictionary<string, Word> Words, string Phrase, Func<string?> Do);

/// <summary>What the controller may do. Rules make this list, the AI chooses from it.</summary>
public static class Options
{
    private const int MostPilots = 6;

    public static IReadOnlyList<Option> For(Sky sky, Pilot pilot, double now, DateTimeOffset clock)
    {
        var state = State(sky, pilot, clock);
        List<Option> all = [new("talk", "Only an answer: small talk, a question about flying, or anything that no other option fits.", state, "say.again", () => null)];
        all.Add(new("report", "The pilot asks about their own height, speed, fuel, heading, the wind, the time or how long it stays light.", state, "report", () => null));

        foreach (var airfield in sky.World.Airfields)
        {
            all.Add(Guide(sky, pilot, state, airfield.Id, $"Shows the way to the airfield {airfield.Name}, without a landing.", airfield.X, airfield.Z));

            if (!pilot.Fix.IsOnGround && !pilot.Fix.IsInSea)
            {
                all.Add(Landing(sky, pilot, state, airfield, now));
            }
        }

        if (pilot.Fix.IsOnGround && sky.World.Airfields.FirstOrDefault(a => a.IsOnRunway(pilot.Fix.X, pilot.Fix.Z, 40)) is { } here)
        {
            var words = With(state, ("place", Word.Of(here)), ("runway", new Word.Heading(pilot.Fix.Yaw)));
            all.Add(new("takeoff", $"The pilot wants to take off from {here.Name}, where they stand.", words, "cleared.off", () => sky.AskOff(pilot, here, now).Landing == null ? "wait.off" : null));
        }

        foreach (var place in sky.World.Places)
        {
            all.Add(Guide(sky, pilot, state, place.Id, $"Shows the way to {(place.Name.Length > 0 ? $"the town {place.Name}" : $"the {place.Kind}")}.", place.X, place.Z));
        }

        all.Add(Guide(sky, pilot, state, "balloon", "Shows the way to the hot air balloon.", sky.Life.BalloonX, sky.Life.BalloonZ));
        all.Add(Guide(sky, pilot, state, "whales", "Shows the way to the whales.", sky.Life.WhalesX, sky.Life.WhalesZ));
        AddJobs(all, sky, pilot, state, now, clock);
        AddOthers(all, sky, pilot, state, now);

        if (pilot.Coach != null || pilot.Guide != null)
        {
            all.Add(new("stop", "The pilot does not want to be shown the way or to land any more.", state, "stop", () =>
            {
                pilot.Guide = null;
                sky.Quit(pilot);
                return null;
            }));
        }

        return all;
    }

    private static Dictionary<string, Word> State(Sky sky, Pilot pilot, DateTimeOffset clock)
    {
        var fix = pilot.Fix;
        var hour = Day.Hour(pilot.Dawn, clock);
        return new Dictionary<string, Word>
        {
            ["name"] = new Word.Name(pilot.Name),
            ["height"] = new Word.Metres(fix.Y),
            ["myheading"] = new Word.Heading(fix.Yaw),
            ["speed"] = new Word.Speed(fix.Speed),
            ["fuel"] = new Word.Minutes(Sky.MinutesOfFuel(pilot)),
            ["wind"] = new Word.Wind(sky.Weather),
            ["time"] = new Word.Clock(hour),
            ["light"] = new Word.Minutes((int)Math.Round(Day.MinutesOfLight(hour))),
        };
    }

    private static Dictionary<string, Word> With(IReadOnlyDictionary<string, Word> state, params (string Slot, Word Word)[] more)
    {
        var words = new Dictionary<string, Word>(state);

        foreach (var (slot, word) in more)
        {
            words[slot] = word;
        }

        return words;
    }

    private static Option Guide(Sky sky, Pilot pilot, IReadOnlyDictionary<string, Word> state, string goal, string meaning, float x, float z)
    {
        var fix = pilot.Fix;
        var heading = Geo.Bearing(fix.X, fix.Z, x, z);
        var words = With(state,
            ("place", sky.WordFor(pilot, goal)),
            ("heading", new Word.Heading(heading)),
            ("turn", Word.Turn(Geo.Turn(fix.Yaw, heading))),
            ("side", Word.Side(Geo.Turn(fix.Yaw, heading))),
            ("distance", new Word.Metres(fix.DistanceTo(x, z))));

        if (OnTheWay(sky, fix, goal, x, z) is { } seen)
        {
            words["see"] = sky.WordFor(pilot, seen);
        }

        return new Option($"guide {goal}", meaning, words, "guide", () =>
        {
            sky.Quit(pilot);
            pilot.Guide = goal;
            return null;
        });
    }

    /// <summary>Something that the pilot will see on the way, near the line from here to there.</summary>
    private static string? OnTheWay(Sky sky, Fix fix, string goal, float x, float z)
    {
        var whole = fix.DistanceTo(x, z);
        return sky.World.Places.Where(p => p.Id != goal && fix.DistanceTo(p.X, p.Z) > 500 && fix.DistanceTo(p.X, p.Z) + Geo.Distance(p.X, p.Z, x, z) < whole * 1.07f)
            .OrderBy(p => fix.DistanceTo(p.X, p.Z)).FirstOrDefault()?.Id;
    }

    private static Option Landing(Sky sky, Pilot pilot, IReadOnlyDictionary<string, Word> state, Airfield airfield, double now)
    {
        var landing = Tower.WayTo(airfield, pilot.Fix, sky.Weather);
        var first = Approach.Next(pilot.Fix, landing, false);
        var words = With(state,
            ("place", Word.Of(airfield)),
            ("runway", new Word.Heading(landing.Heading)),
            ("heading", new Word.Heading(first.Heading)),
            ("turn", Word.Turn(Geo.Turn(pilot.Fix.Yaw, first.Heading))),
            ("distance", new Word.Metres(pilot.Fix.DistanceTo(airfield.X, airfield.Z))));
        var isNearest = sky.World.Nearest(pilot.Fix.X, pilot.Fix.Z) == airfield;
        var blocker = sky.Tower.HolderOf(airfield.Id) is { IsComputer: false } slot && slot.Pilot != pilot.Id ? slot.Pilot : sky.OnRunway(airfield).Where(p => p != pilot.Id).Cast<int?>().FirstOrDefault();

        if (blocker is { } other)
        {
            words["other"] = new Word.Name(sky.NameFor(pilot, other));
            return new Option($"land {airfield.Id}", $"The pilot wants to land at {airfield.Name}{(isNearest ? ", the nearest" : "")}. The runway is taken by {{other}}: they have to fly circles until you call them.", words, "wait", () => sky.AskFor(pilot, airfield, now).Landing != null ? "cleared" : null);
        }

        return new Option($"land {airfield.Id}", $"The pilot wants to land at {airfield.Name}{(isNearest ? ", the nearest" : "")}. The runway is free: clears them to land, and the talk-down begins.", words, "cleared", () =>
        {
            var answer = sky.AskFor(pilot, airfield, now);
            return answer.Landing == null ? "wait" : null;
        });
    }

    private static void AddJobs(List<Option> all, Sky sky, Pilot pilot, IReadOnlyDictionary<string, Word> state, double now, DateTimeOffset clock)
    {
        if (pilot.Job is { } job)
        {
            all.Add(new("drop", $"The pilot does not want to go on with their job ({About(job.Kind)}).", state, "drop", () =>
            {
                sky.Drop(pilot, now);
                return null;
            }));
            return;
        }

        if (pilot.Offer != null)
        {
            all.Add(new("no job", "The pilot says no to the job you offered.", state, "drop", () =>
            {
                sky.Decline(pilot, now);
                return null;
            }));
        }

        foreach (var kind in Enum.GetValues<JobKind>().Where(k => sky.WhyNotGive(pilot, k, clock) == null))
        {
            var goal = new Job(kind, sky.World, now).Next(pilot.Fix, sky.Life)!;
            var heading = Geo.Bearing(pilot.Fix.X, pilot.Fix.Z, goal.X, goal.Z);
            var words = With(state,
                ("place", sky.WordFor(pilot, goal.PlaceId)),
                ("heading", new Word.Heading(heading)),
                ("turn", Word.Turn(Geo.Turn(pilot.Fix.Yaw, heading))),
                ("distance", new Word.Metres(pilot.Fix.DistanceTo(goal.X, goal.Z))));
            var isOffered = pilot.Offer == kind;
            all.Add(new($"job {kind.ToString().ToLowerInvariant()}", $"Gives the pilot this job: {About(kind)}.{(isOffered ? " You have just offered it, so a yes means this one." : pilot.Had.Contains(kind) ? " They have done it before." : "")}", words, $"take.{kind.ToString().ToLowerInvariant()}",
                () => sky.Give(pilot, kind, now, clock) == null ? null : "say.again"));
        }
    }

    public static string About(JobKind kind) => kind switch
    {
        JobKind.Balloon => "find the hot air balloon that got away, by flying up close to it",
        JobKind.Whales => "photograph the whales, low and close, when they come up to breathe",
        JobKind.Post => "drop the post over the towns Marrow, Fennel and Pell, low over the roofs, before dark",
        JobKind.Doctor => "fetch the doctor at Linnet and fly her to the island Tern, with a landing at both",
        JobKind.Ring => "draw a ring of trail around the castle, for a wedding there",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static void AddOthers(List<Option> all, Sky sky, Pilot pilot, IReadOnlyDictionary<string, Word> state, double now)
    {
        var others = sky.Everybody().Where(o => o.Id != pilot.Id).OrderBy(o => o.Fix.DistanceTo(pilot.Fix)).Take(MostPilots).ToList();

        foreach (var (id, fix) in others)
        {
            var name = sky.NameFor(pilot, id);
            all.Add(Guide(sky, pilot, state, id.ToString(CultureInfo.InvariantCulture), $"Shows the way to the other pilot {name}{(id < 0 ? ", who is a computer pilot" : "")}, or tells where they are.", fix.X, fix.Z) with { Id = $"find {name}" });

            if (sky.Find(id) is { Job: { } job } person && job != pilot.Job)
            {
                all.Add(new($"join {name}", $"The pilot wants to help {name} with their job: {About(job.Kind)}.", With(state, ("other", new Word.Name(name))), "join", () => sky.Share(pilot, person, now) == null ? null : "say.again"));
            }
        }

        var words = With(state, ("count", new Word.Number(sky.Everybody().Count(o => o.Id != pilot.Id))));

        for (var i = 0; i < Math.Min(3, others.Count); i++)
        {
            words[$"pilot{(char)('a' + i)}"] = new Word.Name(sky.NameFor(pilot, others[i].Id));
        }

        all.Add(new("who", $"The pilot asks who else is in the sky. {{count}} is how many aeroplanes there are besides theirs, with the computer pilots, and the nearest pilots are {(others.Count == 0 ? "nobody" : string.Join(" and ", Enumerable.Range(0, Math.Min(3, others.Count)).Select(i => $"{{pilot{(char)('a' + i)}}}{(others[i].Id < 0 ? " (a computer pilot)" : "")}")))}.", words, "who", () => null));
    }
}

/// <summary>Checks the words of the AI before they go on the air.</summary>
public static class RadioCheck
{
    public const int Longest = 260;

    /// <returns>Why this may not be said with this option, or null.</returns>
    public static string? WhyNotSay(string? say, Option option)
    {
        if (string.IsNullOrWhiteSpace(say))
        {
            return "nothing to say";
        }

        if (say.Length > Longest)
        {
            return "too long";
        }

        if (Phrasebook.SlotsOf(say).FirstOrDefault(s => !option.Words.ContainsKey(s)) is not null)
        {
            // The slot is a word of the AI, and this goes to the log
            return "a slot that nothing fills";
        }

        // Numbers come from the rules, in braces
        var bare = Regex.Replace(say, @"\{[a-z]+\}", "");
        return bare.Any(char.IsDigit) ? "a number of its own" : bare.Contains('{') || bare.Contains('}') ? "a broken slot" : null;
    }
}
