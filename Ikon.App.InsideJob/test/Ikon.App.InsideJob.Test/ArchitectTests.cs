public class ArchitectTests
{
    private static Design Factory(params string[] upper)
    {
        var letters = "ABCDE" + string.Concat(upper.SelectMany(r => r).Where(c => c != '.').Distinct());
        return new Design
        {
            Name = "Chocolate Factory", Errand = "return", Thing = "cake", ThingName = "the lost cake", Story = "", Task = "Put it back",
            GroundFloor = ["AABB", "CCDD", "EEDD"],
            UpperFloor = [.. upper],
            Rooms = [.. letters.Select((c, i) => new Design.DesignedRoom { Letter = c.ToString(), Floor = i < 5 ? 0 : 1, Name = $"Room {c}", Ground = "tiles", GroundColor = "#000000", WallColor = "red", IsLit = i % 3 != 0, Props = ["vat", "conveyor", "shelf", "machine", "crates", "barrel", "nonsense", "lamp", "bookcase"] })],
            GoalRoom = "B",
            Items = ["mop", "sword", "tray"],
            Guards = [.. Enumerable.Range(0, upper.Length > 0 ? 3 : 2).Select(i => new Design.DesignedGuard { Name = $"Guard {i}", Floor = i == 2 ? 1 : 0, Voice = "Bill", Trust = 5, Rooms = i == 2 ? ["F", "G"] : ["A", "D", "C"] })],
        };
    }

    // Each case furnishes one building and has the proof walk it, which is the slow part, so there are three and not every pair
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    public void What_is_built_can_be_done_and_leaves_every_door_free(int seed, bool hasUpperFloor)
    {
        foreach (var design in new[] { hasUpperFloor ? Factory("FFGG", "FFGG", "HHH.") : Factory() })
        {
            var (blueprint, found) = Architect.Build(design, "x", seed);
            var plan = new Plan(blueprint);
            Assert.True(found.Seconds > 10);
            Assert.Equal(["mop", "tray"], blueprint.Items.Select(i => i.Kind).Order());
            Assert.Equal(blueprint.Guards.Count, blueprint.Guards.Select(g => g.Voice).Distinct().Count());

            foreach (var use in plan.Uses.Where(u => u.Kind is not (UseKind.Hide or UseKind.Lock)))
            {
                var foot = plan.Uses.FirstOrDefault(u => u.Kind == UseKind.Stairs && u.Spot.Floor == use.Spot.Floor)?.Spot ?? plan.Start;
                Assert.NotNull(plan.WayTo(plan.NearestOpen(foot), plan.NearestOpen(use.Spot), throughLocks: true));
            }
        }
    }

    [Fact]
    public void What_cannot_be_built_is_refused_with_a_reason()
    {
        Refuses(d => d.GroundFloor = ["AAB", "BBB"], Architect.Refusal.NotARectangle);
        Refuses(d => d.GroundFloor = ["AABB", "CCD"], Architect.Refusal.UnevenRows);
        Refuses(d => d.UpperFloor = ["AABB", "CCDD", "EEDD"], Architect.Refusal.LetterOnTwoFloors);
        Refuses(d => d.Rooms.RemoveAt(0), Architect.Refusal.RoomNotDescribed);
        Refuses(d => d.Guards.Clear(), Architect.Refusal.NoGuards);
        Refuses(d => d.GroundFloor = [], Architect.Refusal.FloorSize);

        static void Refuses(Action<Design> spoil, Architect.Refusal why)
        {
            var design = Factory();
            spoil(design);
            var refused = Assert.Throws<Architect.RefusedException>(() => Architect.Build(design, "x", 1));
            Assert.Equal(why, refused.Why);

            // The model reads the reason before its next attempt
            Assert.NotEmpty(refused.Message);
        }
    }
}
