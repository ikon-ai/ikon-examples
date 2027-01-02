/// <summary>
/// Two rooms side by side, 10 by 5 metres each, on one floor: the lit one to the west and the dark one to the east, with a door between.
/// The guard stands in the west of the lit room and looks east.
/// </summary>
public static class TestHouse
{
    public static Blueprint Blueprint { get; } = new(
        "test", "Test House", Errand.Return, "book", "the book", "", "Put the book back",
        [["AABB"]],
        [new('A', 0, "Study", "wood", "#888888", "#888888"), new('B', 0, "Cellar", "wood", "#888888", "#888888", IsLit: false)],
        [new(0, 'A', 'B', DoorKind.Door), new(0, 'B', '.', DoorKind.Locked), new(0, 'A', '.', DoorKind.Door, 0.9f)],
        [new(0, 'A', "pendant", 4, 2), new(0, 'B', "pendant", 4, 2), new(0, 'B', "wardrobe", 6, 0)],
        new(0, 'B', "book", 8, 1),
        [new(0, 'A', "mop", 9, 0)],
        new(0, 'A', "stairs", 0, 0),
        null,
        [new("Ada", 0, "Alice", "tall", "#888888", 5, "", "", [new('A', 1, 2, 1000, 3)]), new("Bo", 0, "Bill", "tall", "#888888", 5, "", "", [new('A', 1, 4, 1000, 3)])],
        []);

    public static Job Job() => new(new Plan(Blueprint), seed: 3);

    public static Spot In(this Job job, char room, float x, float z)
    {
        var corner = job.Plan.Inside(0, room, 0, 0);
        return new Spot(0, corner.X + x, corner.Z + z);
    }

    /// <summary>Lets time pass in the small steps of a real job.</summary>
    public static void Pass(this Job job, float seconds, Func<bool>? until = null)
    {
        for (var t = 0f; t < seconds && until?.Invoke() != true; t += 0.05f)
        {
            job.Step(0.05f);
        }
    }

    /// <summary>Walks to a spot as a browser would, a little at a time.</summary>
    /// <param name="until">Stops the walk, for a test that looks at the moment something happens.</param>
    public static void WalkTo(this Job job, Spot to, bool isRunning = false, Func<bool>? until = null)
    {
        foreach (var corner in job.Plan.WayTo(job.At, to, throughLocks: false) ?? throw new InvalidOperationException("No way"))
        {
            while (job.At.To(corner) > 0.01f && job.Phase == JobPhase.Sneaking && until?.Invoke() != true)
            {
                var far = job.At.To(corner);
                var step = Math.Min(far, (isRunning ? Feel.Run : Feel.Tiptoe) * 0.05f);
                var next = new Spot(0, job.At.X + (corner.X - job.At.X) / far * step, job.At.Z + (corner.Z - job.At.Z) / far * step);
                Assert.True(job.Move(job.Placing, next, 0, isRunning, 0.05f));
                job.Step(0.05f);
            }
        }
    }
}
