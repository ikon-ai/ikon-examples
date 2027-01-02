public class MachineTests
{
    private static Machine Take(Machine machine, params string[] steps)
    {
        foreach (var name in steps)
        {
            var step = Machine.Steps.Single(s => s.Name == name);
            machine = machine.Press(step.Part).Machine;
            Assert.True(step.IsDone(machine), $"{name} did not do what it says");
        }

        return machine.Warm();
    }

    [Theory]
    [InlineData(Trouble.Stone, "E4")]
    [InlineData(Trouble.Dry, "E1")]
    [InlineData(Trouble.Cold, "LO")]
    [InlineData(Trouble.Pump, "E7")]
    public void EachFaultShowsTheCodeOfTheManual(Trouble trouble, string code)
    {
        var machine = Machine.With(trouble);

        Assert.Equal(code, machine.Display);
        Assert.False(machine.Press(Part.Brew).Machine.IsWell);
    }

    [Theory]
    [InlineData(Trouble.Stone, new[] { "switch_off", "open_lid", "take_stone_out", "close_lid", "switch_on" })]
    [InlineData(Trouble.Dry, new[] { "lift_tank_out", "put_tank_back", "open_steam", "close_steam" })]
    [InlineData(Trouble.Cold, new[] { "close_steam" })]
    public void TheRepairInTheManualEndsInAHotCoffee(Trouble trouble, string[] steps)
    {
        var machine = Take(Machine.With(trouble), steps);

        Assert.Equal("READY", machine.Display);
        var coffee = machine.Press(Part.Brew).Machine;
        Assert.True(coffee is { IsCupFull: true, IsWell: true });
    }

    [Fact]
    public void AWornPumpCannotBeRepairedByPressing()
    {
        // Every machine that any row of presses can reach
        var seen = new HashSet<Machine>();
        var open = new Queue<Machine>([Machine.With(Trouble.Pump)]);

        while (open.TryDequeue(out var machine))
        {
            foreach (var next in Enum.GetValues<Part>().Select(p => machine.Press(p).Machine).Append(machine.Warm()).Where(seen.Add))
            {
                Assert.False(next.IsWell);
                open.Enqueue(next);
            }
        }

        Assert.NotEmpty(seen);
    }

    [Theory]
    [InlineData(Trouble.Stone)]
    [InlineData(Trouble.Dry)]
    [InlineData(Trouble.Cold)]
    public void NoRowOfPressesLeavesAMachineThatCannotBeRepaired(Trouble trouble)
    {
        var seen = new HashSet<Machine>();
        var open = new Queue<Machine>([Machine.With(trouble)]);

        while (open.TryDequeue(out var machine))
        {
            foreach (var next in Enum.GetValues<Part>().Select(p => machine.Press(p).Machine).Append(machine.Warm()).Where(seen.Add))
            {
                open.Enqueue(next);
            }
        }

        foreach (var machine in seen)
        {
            var repaired = machine;

            foreach (var name in new[] { "switch_off", "open_lid", "take_stone_out", "close_lid", "lift_tank_out", "put_tank_back", "put_handle_in", "empty_cup", "close_steam", "switch_on", "open_steam", "close_steam" })
            {
                var step = Machine.Steps.Single(s => s.Name == name);
                repaired = step.IsDone(repaired) ? repaired : repaired.Press(step.Part).Machine;
            }

            Assert.True(repaired.Warm().Press(Part.Brew).Machine.IsWell, machine.Look());
        }
    }

    [Fact]
    public void TheLidIsLockedWhileTheMachineIsOn()
    {
        var pressed = Machine.With(Trouble.Stone).Press(Part.Lid);

        Assert.Equal("locked", pressed.Effect);
        Assert.False(pressed.Machine.IsLidOpen);
    }

    [Fact]
    public void TheStoneStaysUntilTheLidIsOpen()
    {
        Assert.True(Machine.With(Trouble.Stone).Press(Part.Power).Machine.Press(Part.Stone).Machine.HasStone);
    }

    [Fact]
    public void PuttingTheTankStraightLeavesAirInThePipes()
    {
        var machine = Take(Machine.With(Trouble.Dry), "lift_tank_out", "put_tank_back");

        Assert.Equal("E2", machine.Display);
        Assert.False(machine.Press(Part.Brew).Machine.IsCupFull);
    }

    [Fact]
    public void AColdMachineMakesACoffeeThatDoesNotCloseTheCase()
    {
        var machine = Machine.With(Trouble.Cold).Press(Part.Brew).Machine;

        Assert.True(machine is { IsCupFull: true, IsWell: false });
    }

    [Fact]
    public void AMachineJustSwitchedOnHasToWarmUpFirst()
    {
        var machine = Take(Machine.With(Trouble.Cold), "close_steam").Press(Part.Power).Machine.Press(Part.Power).Machine;

        Assert.Equal("HEAT", machine.Display);
        Assert.False(machine.Press(Part.Brew).Machine.IsWell);
    }

    [Fact]
    public void TheAgentIsNotToldOfAStoneUnderAClosedLid()
    {
        var machine = Machine.With(Trouble.Stone);

        Assert.DoesNotContain("stone", machine.Look(), StringComparison.Ordinal);
        Assert.Contains("stone", Take(machine, "switch_off", "open_lid").Look(), StringComparison.Ordinal);
    }
}
