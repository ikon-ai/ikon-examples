/// <summary>A job that is written already, so the app can be tried without a camera. The page draws its picture.</summary>
/// <param name="Key">Its name in a job and on the page, which draws the picture that goes with it.</param>
public sealed record Sample(string Key, string Name, Seen Seen, Card Card);

/// <summary>The three sample jobs. People wrote them; no model did. They pass the same checks as a model's card, which the tests hold them to.</summary>
public static class Samples
{
    private static Step S(string action, string result, int minutes, Act act, Part part, Way way = Way.None, Tool tool = Tool.Hand, int count = 1, string caution = "") =>
        new(action, result, minutes, Diagram.From(act.ToString(), part.ToString(), way.ToString(), count, tool.ToString()), caution);

    public static readonly IReadOnlyList<Sample> All =
    [
        new("tap", "Dripping tap",
            new Seen("A kitchen tap", "A chrome tap that drips from the spout while it is turned off.",
            [
                new("Which side drips?", ["Hot", "Cold", "Can't tell"]),
                new("Does the handle turn more than once round?", ["Yes", "No"]),
            ]),
            new Card("The rubber washer inside the tap is worn, so it no longer seals.",
            [new("Adjustable spanner", false), new("Flat screwdriver", false), new("Cloth", false), new("Tap washer, same size as the old one", true)],
            [
                S("Turn the small valve under the sink clockwise until it stops.", "The valve's slot sits across the pipe.", 1, Act.Turn, Part.Valve, Way.Clockwise),
                S("Open the tap and let the water run out.", "Nothing comes out of the spout.", 1, Act.Turn, Part.Handle, Way.Anticlockwise),
                S("Loosen the screw on top of the handle.", "The screw is out.", 2, Act.Loosen, Part.Screw, tool: Tool.Screwdriver, caution: "Put the plug in first, so the screw can't fall down the drain."),
                S("Lift the handle off.", "The brass top of the valve is bare.", 1, Act.Lift, Part.Handle, Way.Up),
                S("Loosen the big brass nut with the spanner.", "The valve comes out of the tap in one piece.", 3, Act.Loosen, Part.Nut, tool: Tool.Spanner, caution: "Hold the spout with your other hand so the tap doesn't twist."),
                S("Swap the old washer on the bottom for the new one.", "A new, flat washer sits on the bottom of the valve.", 2, Act.Fit, Part.Washer, Way.Up),
                S("Tighten the brass nut back into the tap.", "The valve is firm and does not turn by hand.", 2, Act.Tighten, Part.Nut, tool: Tool.Spanner),
                S("Screw the handle back on.", "The handle is on and turns the tap.", 2, Act.Tighten, Part.Screw, tool: Tool.Screwdriver),
                S("Turn the valve under the sink back on.", "The tap runs when open, and the spout stays dry when it is closed.", 1, Act.Turn, Part.Valve, Way.Anticlockwise),
            ])),
        new("chair", "Wobbly chair",
            new Seen("A wooden dining chair", "A wooden chair with a gap where one back leg meets the seat.",
            [
                new("Which leg moves when you rock it?", ["A front leg", "A back leg", "All of them"]),
                new("What holds the joint?", ["A bolt", "Only glue", "Can't see"]),
            ]),
            new Card("One corner joint has worked loose, so the leg rocks where it meets the seat.",
            [new("Allen key", false), new("Wood glue", false), new("Strap or rope", false), new("Damp cloth", false)],
            [
                S("Lay the chair on its back on a table.", "The loose leg points at you.", 1, Act.Lower, Part.Thing, Way.Down),
                S("Pull the loose leg out of its joint as far as it goes.", "A gap of a few millimetres shows bare wood.", 1, Act.Pull, Part.Leg, Way.Out),
                S("Wipe the dust and old glue out of the gap.", "The wood in the gap is clean.", 2, Act.Wipe, Part.Leg, tool: Tool.Cloth),
                S("Squeeze wood glue into the gap.", "Glue shows all round the joint.", 1, Act.Squeeze, Part.Leg),
                S("Push the leg fully home.", "The gap is closed and glue squeezes out.", 1, Act.Push, Part.Leg, Way.In),
                S("Tighten the corner bolt with the Allen key.", "The bolt is firm and the leg does not rock.", 2, Act.Tighten, Part.Bolt, tool: Tool.AllenKey),
                S("Pull a strap tight around all four legs.", "The strap holds the joint closed.", 2, Act.Squeeze, Part.Leg, count: 4),
                S("Wipe off the glue that squeezed out.", "No wet glue shows on the wood.", 1, Act.Wipe, Part.Leg, tool: Tool.Cloth),
                S("Leave it strapped until tomorrow.", "After a night the leg does not move when you rock the chair.", 1, Act.Wait, Part.Thing),
            ])),
        new("brake", "Rubbing bike brake",
            new Seen("A bicycle rim brake", "A rim brake on a bicycle wheel, with one pad closer to the rim than the other.",
            [
                new("When does it rub?", ["All the way round", "Once per turn"]),
                new("Which wheel?", ["Front", "Back"]),
            ]),
            new Card("The brake sits off centre, so one pad touches the rim.",
            [new("5 mm Allen key", false), new("Small screwdriver", false), new("Cloth", false)],
            [
                S("Lift the wheel and spin it.", "You can see which pad touches the rim.", 1, Act.Turn, Part.Wheel, Way.Clockwise),
                S("Loosen the brake's mounting bolt half a turn.", "The whole brake moves a little from side to side.", 1, Act.Loosen, Part.Bolt, tool: Tool.AllenKey),
                S("Squeeze the brake lever and hold it.", "Both pads press on the rim.", 1, Act.Squeeze, Part.Lever),
                S("Tighten the mounting bolt while you hold the lever.", "The brake no longer moves from side to side.", 1, Act.Tighten, Part.Bolt, tool: Tool.AllenKey),
                S("Let go and spin the wheel.", "The wheel spins freely, with the same gap at both pads.", 1, Act.Turn, Part.Wheel, Way.Clockwise),
                S("Turn the small centring screw a quarter turn if a pad still touches.", "Neither pad touches the rim.", 2, Act.Turn, Part.Screw, Way.Clockwise, Tool.Screwdriver),
                S("Wipe the rim where the pads grip.", "The rim is clean and dry.", 1, Act.Wipe, Part.Wheel, tool: Tool.Cloth),
                S("Squeeze the lever hard twice.", "The lever stops well short of the handlebar, and the wheel can't turn.", 1, Act.Squeeze, Part.Lever, count: 2),
            ])),
    ];

    public static Sample? Find(string? key) => All.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.Ordinal));
}
