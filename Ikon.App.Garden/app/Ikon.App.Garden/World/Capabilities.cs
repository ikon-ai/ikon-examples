// What an agent can do to the tree. Each is a plain object given to one agent; its public methods are that
// agent's tools (Tool.From), and the ones that change the tree know which agent they act for.

public sealed class Eyes(Bonsai tree)
{
    [Description("The tree in words: its shape score, the weather, and every segment that is outside the shape, close to snapping or pulling a trunk over, with what it carries")]
    [System.ComponentModel.ReadOnly(true)]
    public string Survey() => tree.Survey();

    [Description("Shows the tree from the front as a picture")]
    [System.ComponentModel.ReadOnly(true)]
    public ToolResult Look() => ToolResult.Image(tree.Picture(), "image/png",
        "The tree from the front. Wood is brown and orange where it is strained, foliage is green and red where it is outside the shape, and the grey line is the shape.");
}

public sealed class Shears(Bonsai tree, string who)
{
    [Description("Cuts segments off, each with everything it carries. The foot of a trunk cannot be cut")]
    public string Cut([Description("The segments' numbers, separated by commas: 7,12 for b7 and b12")] string segments) =>
        Each(segments, segment =>
        {
            // These shears may not strip the tree: without leaves it cannot grow the wood that holds it up.
            // A trunk about to fall is the one case where the load has to come off whatever it costs
            var shape = tree.Shape();
            var lost = tree.Limbs().FirstOrDefault(limb => limb.Id == segment) is { } limb ? limb.Carries + 1 : 0;

            var saving = tree.Limbs().FirstOrDefault(limb => limb.Id == segment) is { } on && shape.Tipping.Any(foot => tree.Limbs().First(other => other.Id == foot).Trunk == on.Trunk);

            if (lost > Bonsai.MostInOneCut)
            {
                throw new InvalidOperationException($"b{segment} carries {lost - 1} more: too much to take in one cut. Cut something smaller further out");
            }

            if (!saving && shape.Leaves - lost < Bonsai.EnoughLeaves)
            {
                throw new InvalidOperationException($"Cutting b{segment} would leave the tree too bare (it has {shape.Leaves} pads and needs {Bonsai.EnoughLeaves}); pinch the tip or leave it to the wirer");
            }

            return tree.Cut(who, segment);
        });

    [Description("Pinches tips so they stop growing for 80 days; they keep their leaves")]
    public string Pinch([Description("The tips' numbers, separated by commas: 7,12 for b7 and b12")] string segments) =>
        Each(segments, segment => tree.Pinch(who, segment));

    // One answer per segment, so a segment that is already gone does not lose the rest of the call
    internal static string Each(string segments, Func<int, string> act)
    {
        var numbers = segments.Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries)
            .Select(part => int.TryParse(part.TrimStart('b', 'B'), out var number) ? number : throw new InvalidOperationException($"'{part}' is not a segment number; write 7,12 for b7 and b12")).ToList();

        if (numbers.Count == 0)
        {
            throw new InvalidOperationException("Name at least one segment, such as 7 for b7");
        }

        return string.Join("\n", numbers.Select(number =>
        {
            try
            {
                return act(number);
            }
            catch (InvalidOperationException refused)
            {
                return $"b{number}: not done. {refused.Message}";
            }
        }));
    }
}

public sealed class Wire(Bonsai tree, string who)
{
    [Description("Wires segments and bends each the same way with everything it carries. The wire then carries its load, so it cannot sag or snap, for 90 days")]
    public string Bend(
        [Description("The segments' numbers, separated by commas: 7,12 for b7 and b12")] string segments,
        [Description("Degrees to raise them; negative lowers them. At most 30")] double up,
        [Description("Degrees to swing them around the pot, counter-clockwise seen from above; negative is clockwise. At most 30")] double turn = 0) =>
        Shears.Each(segments, segment => tree.Bend(who, segment, up, turn));
}

public sealed class Can(Bonsai tree, string who)
{
    [Description("Waters the pot")]
    public string Water() => tree.Water(who);
}
