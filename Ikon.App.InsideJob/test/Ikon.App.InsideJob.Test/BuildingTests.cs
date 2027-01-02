/// <summary>Every building in the app, and every one the AI makes, must be possible to finish.</summary>
public class BuildingTests
{
    public static TheoryData<string> Ready => [.. Buildings.All.Select(b => b.Id)];

    [Theory]
    [MemberData(nameof(Ready))]
    public void Ready_buildings_can_be_done_unseen(string id)
    {
        var plan = new Plan(Buildings.Find(id)!);
        var found = Proof.Find(plan);
        Assert.NotNull(found);
        Assert.InRange(found.Seconds, 25, 200);
    }

    [Theory]
    [MemberData(nameof(Ready))]
    public void Nothing_stands_in_a_doorway_and_everything_can_be_reached(string id)
    {
        var plan = new Plan(Buildings.Find(id)!);
        var problems = new List<string>();

        foreach (var door in plan.Doors)
        {
            var (a, b) = door.AlongX
                ? (door.Spot with { Z = door.Z - 0.5f }, door.Spot with { Z = door.Z + 0.5f })
                : (door.Spot with { X = door.X - 0.5f }, door.Spot with { X = door.X + 0.5f });
            Expect(plan.Walks(a, b, _ => true) && plan.IsOpen(a.Floor, (int)a.X, (int)a.Z), $"{plan.NameOf(door.From)} to {plan.NameOf(door.To)} is blocked");
        }

        foreach (var use in plan.Uses.Where(u => u.Kind != UseKind.Hide))
        {
            var home = plan.Uses.First(u => u.Kind == UseKind.Stairs && u.Spot.Floor == use.Spot.Floor).Spot;
            Expect(plan.WayTo(plan.NearestOpen(home), plan.NearestOpen(use.Spot), throughLocks: true) != null, $"{use.Kind} {use.Name} in {plan.NameOf(plan.RoomAt(use.Spot))} can't be reached");
        }

        foreach (var guard in plan.Blueprint.Guards)
        {
            foreach (var stop in guard.Route)
            {
                var spot = plan.Inside(guard.Floor, stop.Room, stop.X, stop.Z);
                Expect(plan.IsOpen(guard.Floor, (int)spot.X, (int)spot.Z), $"{guard.Name} would stop inside something in {plan.NameOf(plan.RoomAt(spot))} ({stop.X}, {stop.Z})");
            }
        }

        Assert.Empty(problems);

        void Expect(bool isTrue, string problem)
        {
            if (!isTrue)
            {
                problems.Add(problem);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Ready))]
    public void Props_do_not_stand_in_each_other_or_in_a_wall(string id)
    {
        var plan = new Plan(Buildings.Find(id)!);
        var taken = new Dictionary<(int, int, int), string>();

        foreach (var prop in plan.Props.Where(p => Catalog.Of(p.Kind).Block != Block.None))
        {
            for (var z = prop.Z - prop.D / 2; z < prop.Z + prop.D / 2 - 0.1f; z++)
            {
                for (var x = prop.X - prop.W / 2; x < prop.X + prop.W / 2 - 0.1f; x++)
                {
                    Assert.True(plan.RoomAt(new Spot(prop.Floor, x, z)) == prop.Room, $"The {prop.Kind} of {plan.NameOf(prop.Room)} sticks out at {x}, {z}");
                    Assert.True(taken.TryAdd((prop.Floor, (int)x, (int)z), prop.Kind), $"In {plan.NameOf(prop.Room)} the {prop.Kind} stands in the {taken.GetValueOrDefault((prop.Floor, (int)x, (int)z))} at {x}, {z}");
                }
            }
        }
    }
}
