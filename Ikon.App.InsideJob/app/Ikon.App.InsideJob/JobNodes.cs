/// <summary>The building in 3D and the crew's plan of it, drawn by frontend-node/src/lib/job. What moves comes by messages (schema/), not through here.</summary>
public static class JobNodes
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    /// <param name="building">From <see cref="ToJson(Plan)"/>.</param>
    /// <param name="replay">Shown instead of the job.</param>
    public static void JobScene(this UIView view, int job, string building, Scene scene, Role role, bool isQuiet, bool isPaused, Replay? replay, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        view.AddNode(
            "job-scene",
            new Dictionary<string, object?>
            {
                ["job"] = job,
                ["building"] = building,
                ["isSneaker"] = role == Role.Sneaker,
                ["isPaused"] = isPaused,
                ["isTalking"] = scene.Talk != null,
                ["hasThing"] = scene.HasThing,
                ["isGoalMet"] = scene.IsGoalMet,
                ["holding"] = scene.Holding ?? "",
                ["quiet"] = isQuiet,
                ["replay"] = replay == null ? "" : ToJson(replay),
                ["content"] = replay != null ? $"Replay in {replay.Blueprint.Name}" : $"{scene.Blueprint.Name} at night, seen from above. {scene.Blueprint.Task}",
            },
            file: file,
            line: line);

    /// <summary>The blueprint for the crew. It shows only what their role may see.</summary>
    public static void JobMap(this UIView view, int job, string building, Role role, bool isQuiet, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        view.AddNode(
            "job-map",
            new Dictionary<string, object?>
            {
                ["job"] = job,
                ["building"] = building,
                ["seesGuards"] = role.HasFlag(Role.Map),
                ["hasHands"] = role.HasFlag(Role.Hands),
                ["hasRadio"] = role.HasFlag(Role.Radio),
                ["quiet"] = isQuiet,
                ["content"] = "Plan of the building",
            },
            file: file,
            line: line);

    public static string ToJson(Plan plan)
    {
        var blueprint = plan.Blueprint;
        return JsonSerializer.Serialize(new
        {
            blueprint.Id,
            blueprint.Name,
            blueprint.Errand,
            blueprint.Thing,
            plan.Width,
            plan.Depth,
            Garden = Plan.Garden,
            Start = plan.Start,
            Floors = Enumerable.Range(0, plan.Floors).Select(plan.Squares).Select(s => new { s.Rooms, s.North, s.West }),
            Rooms = blueprint.Rooms.Select(r => new { r.Name, r.Floor, r.Ground, r.GroundColor, r.WallColor, r.IsLit, r.LampColor }),
            plan.Doors,
            plan.Props,
            plan.Lights,
            plan.Uses,
            Guards = blueprint.Guards.Select(g => new { g.Name, g.Floor, g.Shape, g.Coat, Route = g.Route.Select(s => plan.Inside(g.Floor, s.Room, s.X, s.Z)) }),
        }, Json);
    }

    private static string ToJson(Replay replay) =>
        JsonSerializer.Serialize(new { replay.Id, replay.Name, replay.Moments, replay.Path, replay.Marks, replay.Lines, replay.IsDone, Guards = replay.Blueprint.Guards.Count }, Json);
}
