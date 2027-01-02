/// <summary>A number of a drawing that a hand can change.</summary>
/// <param name="Label">What the learner reads beside it.</param>
public sealed record Knob(string Name, string Label, double Min, double Max, double Step, double Value, string Unit = "")
{
    /// <summary>The nearest value that the knob can have.</summary>
    public double Snap(double value) => Math.Round(Math.Clamp(Min + (Math.Round((Math.Clamp(value, Min, Max) - Min) / Step, MidpointRounding.AwayFromZero) * Step), Min, Max), 6);
}

/// <summary>A kind of drawing that the browser knows how to draw. frontend-node/src/lib/chalk/blocks has the drawings.</summary>
/// <param name="About">What it shows, for the AI that chooses among them.</param>
/// <param name="Outputs">What is worked out from the knobs, by name.</param>
/// <param name="Parts">What the teacher can draw or point at one by one, in the order of drawing.</param>
/// <param name="Options">Words that the drawing can show, and what each is.</param>
/// <param name="TakesKnobs">Whether a scene may add knobs of its own.</param>
public sealed record Block(string Name, string About, Knob[] Knobs, (string Name, string Formula)[] Outputs, string[] Parts, (string Name, string About)[] Options, bool TakesKnobs = false);

/// <summary>Every kind of drawing. To add one, describe it here and draw it in the browser's blocks folder.</summary>
public static class Blocks
{
    public static IReadOnlyList<Block> All { get; } =
    [
        new("balance", "A plank on a stone with a load on each side. Levers, turning force, equations as a balance",
            [new("left", "Left load", 1, 100, 1, 6, "kg"), new("left_at", "Left distance", 1, 6, 0.5, 2, "m"), new("right", "Right load", 1, 100, 1, 3, "kg"), new("right_at", "Right distance", 1, 6, 0.5, 2, "m")],
            [("left_turn", "left*left_at"), ("right_turn", "right*right_at"), ("tilt", "right*right_at-left*left_at")],
            ["stone", "beam", "left", "right", "distances"], [("left_name", "the left load"), ("right_name", "the right load"), ("look", "people draws people instead of weights")]),
        new("forces", "A thing with arrows for the forces on it. It speeds up by the sum of them. Newton's laws, friction, thrust, drag",
            [new("right", "Push right", 0, 20, 1, 8, "N"), new("left", "Push left", 0, 20, 1, 3, "N"), new("up", "Up", 0, 20, 1, 10, "N"), new("down", "Down", 0, 20, 1, 10, "N"), new("mass", "Mass", 1, 10, 1, 2, "kg")],
            [("net_x", "right-left"), ("net_y", "up-down"), ("net", "hypot(right-left,up-down)"), ("acceleration", "hypot(right-left,up-down)/mass")],
            ["ground", "body", "right", "left", "up", "down", "net"], [("body", "one of box, car, rocket, plane, boat, ball"), ("right_name", "what pushes right"), ("left_name", "what pushes left"), ("up_name", "what pushes up"), ("down_name", "what pulls down")]),
        new("orbit", "Something flying round something heavy, by real gravity. Planets, moons, satellites, falling and missing. Speeds are compared with each other and have no unit",
            [new("distance", "Distance", 1, 4, 0.1, 2.5), new("speed", "Speed", 0, 2.5, 0.05, 1.25)],
            [("circular", "sqrt(4/distance)"), ("escape", "sqrt(8/distance)"), ("pull", "4/distance^2"), ("roundness", "speed/sqrt(4/distance)")],
            ["star", "planet", "pull", "speed", "path"], [("star_name", "the heavy one"), ("planet_name", "the one that flies")]),
        new("circuit", "A battery and one to four bulbs, one after another or side by side, with charge moving round. Current, voltage, resistance",
            [new("volts", "Battery", 0, 12, 1, 6, "V"), new("bulbs", "Bulbs", 1, 4, 1, 1), new("parallel", "Side by side", 0, 1, 1, 0), new("closed", "Switch", 0, 1, 1, 1), new("ohms", "Each bulb", 1, 10, 1, 3, "Ω")],
            [("resistance", "parallel ? ohms/bulbs : ohms*bulbs"), ("current", "closed ? volts/(parallel ? ohms/bulbs : ohms*bulbs) : 0"), ("each_power", "closed ? (parallel ? volts^2/ohms : (volts/bulbs)^2/ohms) : 0")],
            ["battery", "wire", "switch", "bulbs", "flow"], []),
        new("wave", "A travelling wave, and optionally a second one that adds to it. Sound, light, water, music, noise cancelling",
            [new("height", "Height", 0, 10, 0.5, 5), new("length", "Length", 1, 10, 0.5, 4, "m"), new("speed", "Speed", 0, 10, 0.5, 3, "m/s"), new("height2", "Second height", 0, 10, 0.5, 0), new("shift", "Shift", 0, 1, 0.05, 0)],
            [("frequency", "speed/length"), ("period", "speed>0 ? length/speed : 0"), ("sum_height", "sqrt(max(0,height^2+height2^2+2*height*height2*cos(2*pi*shift)))")],
            ["line", "wave", "height", "length", "wave2", "sum"], [("kind", "one of rope, water, sound, light"), ("name", "the first wave"), ("name2", "the second wave")]),
        new("particles", "Particles that bounce in a box with a wall to move. Gas, pressure, heat, boiling and freezing",
            [new("temperature", "Temperature", 50, 600, 10, 300, "K"), new("count", "Particles", 5, 60, 5, 25), new("space", "Space", 2, 10, 0.5, 6)],
            [("pressure", "count*temperature/(space*1250)"), ("state", "temperature<273 ? 0 : (temperature<373 ? 1 : 2)")],
            ["box", "particles", "wall", "gauge"], [("name", "what the particles are"), ("matter", "yes shows solid, liquid and gas as water does, instead of a gas")]),
        new("light", "Sunlight going through air to an eye, with the colours that are scattered on the way. Sky, sunset, colours of light",
            [new("sun", "Sun's height", 0, 90, 1, 60, "°")],
            [("air", "1/(sin(rad(sun))+0.50572*(sun+6.07995)^(-1.6364))"), ("blue_left", "100*exp(-0.21/(sin(rad(sun))+0.50572*(sun+6.07995)^(-1.6364)))"), ("red_left", "100*exp(-0.038/(sin(rad(sun))+0.50572*(sun+6.07995)^(-1.6364)))")],
            ["ground", "sun", "air", "beam", "blue", "eye"], []),
        new("graph", "A curve on axes with a point to move along it. Any function of x. Slopes, growth, supply and demand, rates",
            [new("at", "x", -5, 5, 0.1, 1)], [], ["axes", "curve", "curve2", "point", "slope"],
            [("y", "the formula of the curve, with x and the names of knobs"), ("y2", "the formula of a second curve"), ("from", "lowest x"), ("to", "highest x"), ("low", "lowest y"), ("high", "highest y"), ("x_name", "the x axis"), ("y_name", "the y axis")], TakesKnobs: true),
        new("numberline", "A line of numbers with a jump on it. Adding, subtracting, negative numbers, temperature",
            [new("start", "Start", -10, 10, 1, 2), new("jump", "Jump", -10, 10, 1, 3)], [("end", "start+jump")], ["line", "start", "jump", "end"], [("from", "lowest number"), ("to", "highest number")]),
        new("fraction", "One or two wholes cut in equal pieces with some of them taken. Fractions, percent, sharing, ratios",
            [new("top", "Taken", 0, 24, 1, 1), new("bottom", "Pieces", 1, 24, 1, 4), new("top2", "Taken, second", 0, 24, 1, 1), new("bottom2", "Pieces, second", 1, 24, 1, 2)],
            [("value", "top/bottom"), ("value2", "top2/bottom2"), ("difference", "top/bottom-top2/bottom2"), ("percent", "100*top/bottom")],
            ["whole", "pieces", "whole2", "pieces2"], [("kind", "bar or pie"), ("second", "yes shows the second whole"), ("name", "what the first whole is"), ("name2", "what the second whole is")]),
        new("triangle", "A triangle with a right angle, and the squares on its sides. Pythagoras, area, slope, angles",
            [new("a", "Side a", 1, 12, 1, 4), new("b", "Side b", 1, 12, 1, 3)],
            [("c", "hypot(a,b)"), ("area", "a*b/2"), ("a_squared", "a*a"), ("b_squared", "b*b"), ("c_squared", "a*a+b*b"), ("angle", "deg(atan2(b,a))")],
            ["triangle", "angle", "square_a", "square_b", "square_c"], [("squares", "yes shows the squares on the sides")]),
        new("circle", "A circle with an arm that turns. Pi, circumference, area, angles, sine and cosine",
            [new("radius", "Radius", 1, 10, 0.5, 5), new("angle", "Angle", 0, 360, 5, 50, "°")],
            [("circumference", "2*pi*radius"), ("circle_area", "pi*radius^2"), ("sine", "sin(rad(angle))"), ("cosine", "cos(rad(angle))"), ("arc", "2*pi*radius*angle/360")],
            ["circle", "radius", "angle", "sine", "cosine", "unrolled"], []),
        new("timeline", "Years on a line, with events and a pointer to move. History, the age of things, life of a person. Give two to seven event lines",
            [new("at", "Year", 1900, 2000, 1, 1950)], [], ["line", "events", "pointer"], [("from", "first year"), ("to", "last year")]),
        new("sketch", "A drawing of your own out of lines, curves and words whose places are formulas. For everything the others cannot show",
            [], [], [], [], TakesKnobs: true),
    ];

    public static Block? Find(string name) => All.FirstOrDefault(b => b.Name == name);

    /// <summary>The catalogue as the AI reads it.</summary>
    public static string Describe() => string.Join("\n\n", All.Select(b => string.Join("\n", new[]
    {
        $"{b.Name}: {b.About}.",
        b.Knobs.Length == 0 ? "" : $"  numbers: {string.Join(", ", b.Knobs.Select(k => string.Create(CultureInfo.InvariantCulture, $"{k.Name} {k.Min}..{k.Max} step {k.Step}{(k.Unit.Length > 0 ? $" {k.Unit}" : "")}")))}",
        b.Outputs.Length == 0 ? "" : $"  worked out: {string.Join(", ", b.Outputs.Select(o => $"{o.Name} = {o.Formula}"))}",
        b.Parts.Length == 0 ? "" : $"  parts: {string.Join(", ", b.Parts)}",
        b.Options.Length == 0 ? "" : $"  words: {string.Join("; ", b.Options.Select(o => $"{o.Name} ({o.About})"))}",
    }.Where(l => l.Length > 0))));
}
