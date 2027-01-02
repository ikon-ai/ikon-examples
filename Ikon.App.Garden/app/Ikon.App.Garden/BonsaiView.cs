/// <summary>The tree in 3D: a custom node drawn in the browser with three.js (frontend-node/src/lib/bonsai).</summary>
public static class BonsaiViewExtensions
{
    private static string Number(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    // One row per segment: id, parent, base, tip, radius, leaves, flags, light, age in days
    private static string Rows(IEnumerable<Limb> limbs) => string.Join(';', limbs.Select(limb =>
    {
        var flags = (limb.Outside > 0 || limb.Low ? 1 : 0) | (limb.Wired ? 2 : 0) | (limb.Pinched ? 4 : 0) | (limb.Strain >= 0.7f ? 8 : 0) | (limb.IsTip && !limb.Pinched ? 16 : 0);
        return $"{limb.Id},{limb.Parent},{Number(limb.Base.X)},{Number(limb.Base.Y)},{Number(limb.Base.Z)},{Number(limb.Tip.X)},{Number(limb.Tip.Y)},{Number(limb.Tip.Z)},{Number(limb.Radius)},{Number(limb.Leaves)},{flags},{Number(limb.Light)},{limb.Age}";
    }));

    /// <param name="colourOf">The colour of whoever did something, as a CSS colour.</param>
    /// <param name="labelOf">The words shown over the tree where something happened; null shows none.</param>
    /// <param name="onCut">Called with a segment's id when a person presses it; null makes the tree not pressable.</param>
    /// <param name="quiet">A tree nobody acts on: no labels and no sound.</param>
    /// <param name="cinema">The camera moves by itself through wide, low and close shots, and the shape's outline is hidden.</param>
    public static void BonsaiView(
        this UIView view,
        Bonsai tree,
        string[]? style = null,
        Func<string, string>? colourOf = null,
        Func<Mark, string?>? labelOf = null,
        Func<int, Task>? onCut = null,
        bool quiet = false,
        bool cinema = false,
        bool sound = false,
        bool showDome = true,
        string? key = null,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
    {
        var limbs = tree.Limbs();
        var shape = tree.Shape();
        var sky = tree.Sky.Value;

        view.AddNode(
            "bonsai-view",
            new Dictionary<string, object?>
            {
                ["limbs"] = Rows(limbs),
                ["marks"] = quiet ? null : tree.Marks.Value.Select(mark => new
                {
                    stamp = mark.Stamp,
                    who = mark.Who,
                    what = mark.What,
                    label = labelOf?.Invoke(mark) ?? "",
                    colour = colourOf?.Invoke(mark.Who) ?? "#78716c",
                    at = new[] { mark.At.X, mark.At.Y, mark.At.Z },
                    fallen = Rows(mark.Fallen),
                }).ToList(),
                ["dome"] = new[] { Bonsai.DomeCentre.X, Bonsai.DomeCentre.Y, Bonsai.DomeCentre.Z, Bonsai.DomeSize.X, Bonsai.DomeSize.Y, Bonsai.DomeSize.Z, Bonsai.BareBelow },
                ["raining"] = sky.Raining,
                ["wind"] = sky.Wind,
                ["soil"] = sky.Soil,
                ["fog"] = sky.Fog,
                ["day"] = tree.Day.Value,
                ["quiet"] = quiet,
                ["cinema"] = cinema,
                ["sound"] = sound,
                ["showDome"] = showDome,
                ["cutId"] = onCut is null ? null : view.CreateAction<int>(args => onCut(args.Value)),
                // What a text reader of the page gets in place of the picture
                ["content"] = $"Bonsai in 3D: shape {shape.Score}, {shape.Leaves} pads on {shape.Segments} segments, {shape.Trunks} trunks, {shape.Outside.Count} outside, {shape.Heavy.Count} close to snapping, {shape.Tipping.Count} tipping",
            },
            style: style,
            key: key,
            file: file,
            line: line);
    }
}
