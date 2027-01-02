/// <summary>
/// A season with a scripted crew: the real tree, the real tools and the real crew, with code in place of
/// the models. The agents decide from the tree as a person's script would and act only through their
/// tools, so a tool that stops binding, a rule that changes or an agent acting as another shows up as a
/// tree that loses its shape or a wrong name in the log.
/// </summary>
public class SeasonTests
{
    internal const int Days = 240;

    private static readonly TimeSpan HangGuard = TimeSpan.FromSeconds(120);

    // Cuts what is far outside or too low, pinches tips at the edge, and lightens a trunk that is being pulled over
    internal static Brain Cuts(Bonsai tree) => Brain.Scripted(async (context, ct) =>
    {
        var shape = tree.Shape();
        var limbs = tree.Limbs().ToDictionary(limb => limb.Id);
        var cut = shape.Low.Concat(shape.Outside.Where(id => limbs[id].Outside >= Bonsai.FarOutside)).ToHashSet();

        foreach (int foot in shape.Tipping.Concat(shape.Watch.Where(id => limbs[id].Parent < 0)))
        {
            var from = limbs[foot];
            var heaviest = limbs.Values.Where(limb => limb.Trunk == from.Trunk && limb.Parent >= 0 && limb.Carries < 7)
                .MaxBy(limb => limb.Load * new Vector2(limb.Tip.X - from.Base.X, limb.Tip.Z - from.Base.Z).Length());

            if (heaviest is not null)
            {
                cut.Add(heaviest.Id);
            }
        }

        if (cut.Count > 0 && (shape.Tipping.Count > 0 || shape.Leaves - cut.Count > Bonsai.EnoughLeaves))
        {
            await context.CallAsync("cut", new { segments = string.Join(",", cut) }, ct);
        }

        if (shape.Near.Count > 0)
        {
            await context.CallAsync("pinch", new { segments = string.Join(",", shape.Near.Where(id => !cut.Contains(id))) }, ct);
        }

        await context.ReplyAsync("Done", ct);
    });

    // Wires up whatever is close to snapping, and bends stray tips back into the shape
    private static Brain Wires(Bonsai tree) => Brain.Scripted(async (context, ct) =>
    {
        var shape = tree.Shape();
        var stray = shape.Outside.Select(id => tree.Limbs().First(limb => limb.Id == id)).ToList();
        var high = stray.Where(limb => limb.Tip.Y > Bonsai.DomeCentre.Y).Select(limb => limb.Id).ToList();
        var wide = stray.Select(limb => limb.Id).Except(high).ToList();

        foreach (var (segments, up) in new[] { (shape.Heavy, 12), (high, -25), (wide, 25) })
        {
            if (segments.Count > 0)
            {
                await context.CallAsync("bend", new { segments = string.Join(",", segments), up, turn = 0 }, ct);
            }
        }

        await context.ReplyAsync("Done", ct);
    });

    private static Brain Waters(Bonsai tree) => Brain.Scripted(async (context, ct) =>
    {
        if (tree.Sky.Value.Soil < 0.35)
        {
            await context.CallAsync("water", null, ct);
        }

        await context.ReplyAsync("Done", ct);
    });

    internal static async Task<Bonsai> KeepAsync(Crew crew, Bonsai tree, int days, bool cutter = true, bool wirer = true)
    {
        List<Agent> agents = [];
        var hana = await crew.AddAsync("Hana", "You water.", Tool.From(new Can(tree, "Hana")));
        await hana.UseBrainAsync(Waters(tree));
        agents.Add(hana);

        if (cutter)
        {
            var kenji = await crew.AddAsync("Kenji", "You cut.", Tool.From(new Eyes(tree), new Shears(tree, "Kenji")));
            await kenji.UseBrainAsync(Cuts(tree));
            agents.Add(kenji);
        }

        if (wirer)
        {
            var aiko = await crew.AddAsync("Aiko", "You wire.", Tool.From(new Eyes(tree), new Wire(tree, "Aiko")));
            await aiko.UseBrainAsync(Wires(tree));
            agents.Add(aiko);
        }

        for (var day = 0; day < days; day++)
        {
            tree.Grow();

            // One agent at a time, as each acts on the tree the one before it left
            foreach (var agent in agents)
            {
                await agent.TellAsync("A day passed");
                await crew.SettledAsync().WaitAsync(HangGuard);
            }
        }

        return tree;
    }

    [Fact]
    public async Task A_crew_keeps_every_trunk_standing_and_the_tree_in_better_shape_than_one_left_alone()
    {
        var wild = new Bonsai();

        for (var day = 0; day < Days; day++)
        {
            wild.Grow();
        }

        await using var crew = Crew.InMemory();
        var kept = await KeepAsync(crew, new Bonsai(), Days);

        var did = string.Join(" ", crew.Log.Value.GroupBy(call => $"{call.Who}.{call.Tool}{(call.IsError ? "!" : "")}").Select(group => $"{group.Key}×{group.Count()}"));
        Assert.True(kept.Fallen.Value == 0, $"{kept.Fallen.Value} fell; {did}");
        Assert.True(kept.Shape().Score > wild.Shape().Score + 15 && kept.Shape().Score >= 75, $"kept {kept.Shape().Score}, wild {wild.Shape().Score}");
        Assert.True(kept.Shape().Outside.Count <= wild.Shape().Outside.Count && kept.Shape().Leaves > wild.Shape().Leaves, $"kept {kept.Shape().Outside.Count} outside of {kept.Shape().Leaves} pads, {kept.Shape().Height:0} tall; wild {wild.Shape().Outside.Count} of {wild.Shape().Leaves}, {wild.Shape().Height:0} tall; {did}");
        Assert.True(crew.Log.Value.Any(call => call is { Who: "Kenji", Tool: "cut", IsError: false }) && crew.Log.Value.Any(call => call is { Who: "Kenji", Tool: "pinch", IsError: false }), did);
        Assert.DoesNotContain(crew.Log.Value, call => call.Who == "Hana" && call.Tool != "water");
        Assert.DoesNotContain(crew.Log.Value, call => call.Who == "Aiko" && call.Tool != "bend");
    }

    [Fact]
    public async Task One_call_cuts_several_segments_and_says_which_were_already_gone()
    {
        var tree = new Bonsai();
        var tips = tree.Limbs().Where(limb => limb.IsTip && limb.Parent >= 0).Take(2).Select(limb => limb.Id).ToList();
        await using var crew = Crew.InMemory();
        var kenji = await crew.AddAsync("Kenji", "You cut.", Tool.From(new Shears(tree, "Kenji")));
        await kenji.UseBrainAsync(Brain.Scripted(async (context, ct) =>
        {
            var done = await context.CallAsync("cut", new { segments = $"{tips[0]}, b{tips[1]}, 9999" }, ct);
            await context.ReplyAsync(done.Output.Value, ct);
        }));

        var answer = await kenji.AskAsync("Cut them").WaitAsync(HangGuard);

        Assert.DoesNotContain(tree.Limbs(), limb => tips.Contains(limb.Id));
        Assert.Contains("b9999: not done", answer, StringComparison.Ordinal);
        Assert.False(Assert.Single(crew.Log.Value).IsError);
    }
}
