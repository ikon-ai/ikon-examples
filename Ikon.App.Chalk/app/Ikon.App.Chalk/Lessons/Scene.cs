/// <summary>A year with something that happened in it.</summary>
public sealed record Event(double At, string Text);

/// <summary>A line, a curve or a word in a drawing that the AI made itself. Its places are formulas.</summary>
public sealed record Item(string Kind, string Name, IReadOnlyDictionary<string, Formula> Numbers, string Text = "", string Color = "", bool IsFilled = false, bool IsDashed = false);

/// <summary>What is on the board: one kind of drawing, its numbers, and what is worked out from them.</summary>
/// <param name="Knobs">With the values that the drawing starts from.</param>
/// <param name="Fixed">Knobs that only the teacher moves.</param>
/// <param name="Later">Parts that stay away until the teacher draws them.</param>
public sealed partial record Scene(string Block, string Title, IReadOnlyList<Knob> Knobs, IReadOnlyList<KeyValuePair<string, Formula>> Outputs, IReadOnlyDictionary<string, string> Options,
    IReadOnlyList<Event> Events, IReadOnlyList<Item> Items, IReadOnlyList<string> Parts, IReadOnlyList<string> Fixed, IReadOnlyList<string> Later)
{
    /// <summary>The size of a sketch in its own units. Its corner is at the bottom left.</summary>
    public const double Width = 100;
    public const double Height = 60;

    private const int MostKnobs = 5;
    private const int MostItems = 40;
    private const int LongestText = 60;
    private const string Time = "t";

    private static readonly string[] Colors = ["white", "yellow", "coral", "mint", "sky", "lilac"];

    /// <summary>Small drawings that the teacher knows by heart. The browser has them in frontend-node/src/lib/chalk/pictures.ts.</summary>
    public static readonly IReadOnlyList<string> Pictures = ["apple", "ball", "battery", "bird", "boat", "book", "bulb", "car", "cell", "clock", "cloud", "coin", "drop", "earth", "fish", "flame", "flower", "germ", "heart", "house", "ice", "leaf", "magnet", "moon", "mountain", "person", "plane", "rain", "rocket", "snowflake", "star", "sun", "tree", "volcano"];

    /// <summary>The numbers each thing in a sketch needs. A place is two numbers.</summary>
    private static readonly Dictionary<string, (string[] Places, string[] Numbers)> Shapes = new()
    {
        ["line"] = (["from", "to"], []),
        ["arrow"] = (["from", "to"], []),
        ["circle"] = (["at"], ["r"]),
        ["box"] = (["at", "size"], []),
        ["curve"] = ([], ["x", "y"]),
        ["text"] = (["at"], []),
        ["picture"] = (["at"], ["size"]),
        ["dots"] = (["at", "size"], ["n"]),
        ["drag"] = (["at"], []),
    };

    public IEnumerable<Knob> Free => Knobs.Where(k => !Fixed.Contains(k.Name));

    /// <summary>The question itself with some pictures under it, for the time in which the lesson is written.</summary>
    public static Scene Opening(string question, IEnumerable<string> pictures) =>
        new("opening", Short(question, 140), [], [], new Dictionary<string, string>(), [], [], [.. pictures.Intersect(Pictures).Take(3)], [], []);

    /// <summary>The numbers that the drawing starts from.</summary>
    public Dictionary<string, double> Start => Knobs.ToDictionary(k => k.Name, k => k.Value);

    /// <summary>The same drawing, starting from other numbers.</summary>
    public Scene From(IReadOnlyDictionary<string, double> numbers) => this with { Knobs = [.. Knobs.Select(k => k with { Value = numbers.GetValueOrDefault(k.Name, k.Value) })] };

    /// <summary>The knobs' numbers and everything that is worked out from them.</summary>
    public Dictionary<string, double> Work(IReadOnlyDictionary<string, double> knobs)
    {
        var all = new Dictionary<string, double>(knobs) { [Time] = knobs.GetValueOrDefault(Time) };

        foreach (var (name, formula) in Outputs)
        {
            all[name] = formula.Value(all);
        }

        return all;
    }

    /// <summary>Reads a drawing as the AI writes it: the kind and its numbers on the first line, and one thing on each line after it.</summary>
    /// <exception cref="FormatException">The drawing can't be made. The message tells the AI why.</exception>
    public static Scene Read(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Line.Of).ToList();

        if (lines.Count == 0 || Blocks.Find(lines[0].Kind) is not { } block)
        {
            throw new FormatException($"The first line has to start with one of {string.Join(", ", Blocks.All.Select(b => b.Name))}");
        }

        var first = new Dictionary<string, string>(lines[0].Named);
        var knobs = block.Knobs.ToList();
        var outputs = block.Outputs.Select(o => KeyValuePair.Create(o.Name, Formula.Parse(o.Formula))).ToList();
        var events = new List<Event>();
        var items = new List<Item>();
        var title = first.GetValueOrDefault("title", "");

        foreach (var line in lines.Skip(1))
        {
            switch (line.Kind)
            {
                case "title":
                    title = line.Text;
                    break;
                case "knob":
                    Add(knobs, line, block);
                    break;
                case "let" when block.TakesKnobs:
                    outputs.Add(line.Let());
                    break;
                case "event" when block.Name == "timeline":
                    events.Add(new Event(line.Number(1), Short(line.Text)));
                    break;
                case var kind when block.Name == "sketch" && Shapes.ContainsKey(kind):
                    items.Add(ItemOf(line, items.Count));

                    if (line.Named.ContainsKey("later"))
                    {
                        first["later"] = $"{first.GetValueOrDefault("later")},{items[^1].Name}";
                    }

                    break;
                case "" when line.Named.Count > 0:
                    // The first line, gone on over another one
                    foreach (var (name, value) in line.Named)
                    {
                        first[name] = value;
                    }

                    break;
                default:
                    throw new FormatException($"A {block.Name} can't have the line \"{line.Kind}\"");
            }
        }

        var options = block.Options.Where(o => first.ContainsKey(o.Name)).ToDictionary(o => o.Name, o => Short(first[o.Name], o.Name is "y" or "y2" ? 200 : LongestText));
        FitRanges(block, options, knobs);

        for (var i = 0; i < knobs.Count; i++)
        {
            if (first.TryGetValue(knobs[i].Name, out var value))
            {
                knobs[i] = StartingAt(knobs[i], NumberOf(value, knobs[i].Name));
            }
        }

        if (block.Name == "graph")
        {
            Plot(options, outputs);
        }

        if (block.Name == "timeline" && events.Count < 2)
        {
            throw new FormatException("A timeline needs at least two event lines");
        }

        var parts = block.Name == "sketch" ? [.. items.Where(i => i.Kind != "drag").Select(i => i.Name).Distinct()] : block.Parts;
        var still = Listed("fixed", knobs.Select(k => k.Name));

        if (block.Name == "fraction" && options.GetValueOrDefault("second") != "yes")
        {
            // A slider for something that isn't on the board would do nothing
            parts = [.. parts.Where(p => !p.EndsWith('2'))];
            still = [.. still.Union(["top2", "bottom2"])];
        }

        var scene = new Scene(block.Name, Short(title), knobs, outputs, options, events, items, parts, still, Listed("later", parts));
        scene.Check();
        return scene;

        string[] Listed(string name, IEnumerable<string> known) => [.. first.GetValueOrDefault(name, "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Intersect(known)];
    }

    private static string Short(string text, int longest = LongestText) => text.Trim() is var t && t.Length > longest ? t[..longest].TrimEnd() : t;

    private static double NumberOf(string text, string name) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number) ? number : throw new FormatException($"{name} has to be a number, not \"{text}\"");

    /// <summary>A number that the drawing has no room for is refused. Drawn as the nearest one that fits, it would be a wrong drawing.</summary>
    private static Knob StartingAt(Knob knob, double value) =>
        value >= knob.Min && value <= knob.Max ? knob with { Value = value } : throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"{knob.Name} goes from {knob.Min} to {knob.Max}, so it can't be {value}"));

    private static void Add(List<Knob> knobs, Line line, Block block)
    {
        var at = knobs.FindIndex(k => k.Name == line.Words.FirstOrDefault());
        var knob = line.Knob(at < 0 ? null : knobs[at].Value);

        if (at < 0 && !block.TakesKnobs)
        {
            throw new FormatException($"A {block.Name} has no number {knob.Name}");
        }

        if (at < 0)
        {
            knobs.Add(knob);
        }
        else
        {
            // The drawing has room for its own range only
            var (low, high) = block.TakesKnobs ? (knob.Min, knob.Max) : (Math.Max(knob.Min, knobs[at].Min), Math.Min(knob.Max, knobs[at].Max));
            knobs[at] = low < high ? knob with { Min = low, Max = high, Unit = knob.Unit.Length > 0 ? knob.Unit : knobs[at].Unit } : throw new FormatException($"{knob.Name} goes from {knobs[at].Min} to {knobs[at].Max}");
            knobs[at] = StartingAt(knobs[at], knob.Value);
        }

        if (knobs.Count > MostKnobs)
        {
            throw new FormatException($"A drawing has at most {MostKnobs} numbers");
        }
    }

    private static void FitRanges(Block block, Dictionary<string, string> options, List<Knob> knobs)
    {
        if (block.Name is not ("graph" or "numberline" or "timeline"))
        {
            return;
        }

        var (from, to) = block.Name == "timeline" ? (1900.0, 2000.0) : block.Name == "graph" ? (-5.0, 5.0) : (-10.0, 10.0);
        from = options.TryGetValue("from", out var low) ? NumberOf(low, "from") : from;
        to = options.TryGetValue("to", out var high) ? NumberOf(high, "to") : to;

        if (to <= from)
        {
            throw new FormatException("\"to\" has to be more than \"from\"");
        }

        (options["from"], options["to"]) = (from.ToString(CultureInfo.InvariantCulture), to.ToString(CultureInfo.InvariantCulture));
        var i = knobs.FindIndex(k => k.Name is "at" or "start");
        var step = block.Name == "graph" ? NiceStep((to - from) / 100) : Math.Max(1, NiceStep((to - from) / 200));
        knobs[i] = knobs[i] with { Min = from, Max = to, Step = step, Value = Math.Clamp(knobs[i].Value, from, to) };

        if (block.Name == "numberline")
        {
            var jump = knobs.FindIndex(k => k.Name == "jump");
            knobs[jump] = knobs[jump] with { Min = from - to, Max = to - from, Step = step };
        }
    }

    /// <summary>A step such as 0.1, 0.2, 0.5 or 1, so that a learner can stop on round numbers.</summary>
    private static double NiceStep(double about)
    {
        var ten = Math.Pow(10, Math.Floor(Math.Log10(about)));
        return about / ten <= 1.01 ? ten : about / ten <= 2 ? 2 * ten : about / ten <= 5 ? 5 * ten : 10 * ten;
    }

    private static void Plot(Dictionary<string, string> options, List<KeyValuePair<string, Formula>> outputs)
    {
        if (!options.TryGetValue("y", out var text))
        {
            throw new FormatException("A graph needs y=\"a formula of x\"");
        }

        var y = Formula.Parse(text);
        Formula At(string x) => y.With("x", Formula.Parse(x));
        outputs.Add(KeyValuePair.Create("value", At("at")));
        outputs.Add(KeyValuePair.Create("slope", new Formula([.. At("at+0.001").Tokens, .. At("at-0.001").Tokens, "-", "0.002", "/"])));

        if (options.TryGetValue("y2", out var second))
        {
            outputs.Add(KeyValuePair.Create("value2", Formula.Parse(second).With("x", Formula.Parse("at"))));
        }
    }

    private static Item ItemOf(Line line, int number)
    {
        var (places, numbers) = Shapes[line.Kind];
        var found = new Dictionary<string, Formula>();

        foreach (var place in places)
        {
            var two = Line.Split(line.Named.GetValueOrDefault(place) ?? throw new FormatException($"A {line.Kind} needs {place}=x,y"));

            if (two.Count != 2)
            {
                throw new FormatException($"{place} of a {line.Kind} has to be two numbers, x,y");
            }

            found[$"{place}_x"] = Formula.Parse(two[0]);
            found[$"{place}_y"] = Formula.Parse(two[1]);
        }

        foreach (var name in numbers)
        {
            found[name] = Formula.Parse(line.Named.GetValueOrDefault(name) ?? throw new FormatException($"A {line.Kind} needs {name}="));
        }

        if (line.Named.TryGetValue("turn", out var turn))
        {
            found["turn"] = Formula.Parse(turn);
        }

        var text = line.Kind == "picture" ? line.Named.GetValueOrDefault("is", "") : Short(line.Text);

        if (line.Kind == "picture" && !Pictures.Contains(text))
        {
            throw new FormatException($"There is no picture \"{text}\". The pictures are {string.Join(", ", Pictures)}");
        }

        var color = line.Named.GetValueOrDefault("color", "white");
        return number >= MostItems
            ? throw new FormatException($"A sketch has at most {MostItems} things")
            : new Item(line.Kind, line.Words.FirstOrDefault(w => w is not ("fill" or "dashed")) ?? $"{line.Kind}{number}", found, text, Colors.Contains(color) ? color : "white", line.Words.Contains("fill"), line.Words.Contains("dashed"));
    }

    /// <summary>Works the drawing out at the start and at the ends of every knob, so that a broken one never reaches the board.</summary>
    private void Check()
    {
        if (Knobs.Count == 0 || !Free.Any())
        {
            throw new FormatException("A drawing needs a knob that the learner can move");
        }

        if (Block == "sketch" && Items.All(i => i.Kind is "drag" or "text"))
        {
            throw new FormatException("A sketch needs something drawn");
        }

        foreach (var item in Items.Where(i => i.Kind == "drag"))
        {
            if (Knobs.All(k => k.Name != item.Name))
            {
                throw new FormatException($"drag needs the name of a knob, not {item.Name}");
            }
        }

        foreach (var numbers in Knobs.SelectMany(k => new[] { k.Min, k.Max }.Select(v => new Dictionary<string, double>(Start) { [k.Name] = v })).Prepend(Start))
        {
            var isStart = numbers.All(n => n.Value == Start[n.Key]);
            var all = Work(numbers);

            foreach (var (name, value) in all)
            {
                if (isStart && !double.IsFinite(value))
                {
                    throw new FormatException($"{name} can't be worked out at the start");
                }
            }

            CheckOnBoard(all, isStart);
        }
    }

    private void CheckOnBoard(Dictionary<string, double> all, bool isStart)
    {
        foreach (var graph in Options.Where(o => o.Key is "y" or "y2"))
        {
            Formula.Parse(graph.Value).Value(new Dictionary<string, double>(all) { ["x"] = 1 });
        }

        foreach (var item in Items)
        {
            foreach (var s in item.Kind == "curve" ? [0, 0.5, 1] : new[] { 0.0 })
            {
                var names = new Dictionary<string, double>(all) { ["s"] = s };
                var worked = item.Numbers.ToDictionary(n => n.Key, n => n.Value.Value(names));

                if (isStart && worked.Any(n => !double.IsFinite(n.Value) || (IsPlace(n.Key, out var most) && (n.Value < -8 || n.Value > most + 8))))
                {
                    throw new FormatException($"{item.Kind} {item.Name} is off the board at the start. x goes from 0 to {Width} and y from 0 to {Height}");
                }
            }
        }

        static bool IsPlace(string name, out double most)
        {
            most = name.EndsWith('y') ? Height : Width;
            return name.EndsWith("_x", StringComparison.Ordinal) || name.EndsWith("_y", StringComparison.Ordinal) || name is "x" or "y";
        }
    }

    /// <summary>One line of a drawing: a kind, bare words, one text in quotes and values by name.</summary>
    private sealed partial record Line(string Kind, IReadOnlyList<string> Words, string Text, IReadOnlyDictionary<string, string> Named, string Whole)
    {
        public static Line Of(string text)
        {
            var (words, quoted, named) = (new List<string>(), "", new Dictionary<string, string>());

            foreach (Match part in Pieces().Matches(text))
            {
                if (part.Groups["name"].Success)
                {
                    named[part.Groups["name"].Value] = part.Groups["value"].Value.Trim('"');
                }
                else if (part.Value.StartsWith('"'))
                {
                    quoted = part.Value.Trim('"');
                }
                else
                {
                    words.Add(part.Value);
                }
            }

            return new Line(words.FirstOrDefault("").ToLowerInvariant(), [.. words.Skip(1)], quoted, named, text);
        }

        /// <summary>Splits at the commas that are not inside brackets.</summary>
        public static List<string> Split(string text)
        {
            var (parts, depth) = (new List<string> { "" }, 0);

            foreach (var c in text)
            {
                depth += c == '(' ? 1 : c == ')' ? -1 : 0;

                if (c == ',' && depth == 0)
                {
                    parts.Add("");
                }
                else
                {
                    parts[^1] += c;
                }
            }

            return parts;
        }

        public double Number(int word) => NumberOf(word <= Words.Count ? Words[word - 1] : "", Kind);

        public KeyValuePair<string, Formula> Let() =>
            LetLine().Match(Whole) is { Success: true } let ? KeyValuePair.Create(let.Groups[1].Value, Formula.Parse(let.Groups[2].Value)) : throw new FormatException("Write it as: let name = formula");

        /// <param name="there">The value it has when the line gives none.</param>
        public Knob Knob(double? there)
        {
            if (KnobLine().Match(Whole) is not { Success: true } m)
            {
                throw new FormatException("Write a knob as: knob name \"Label\" 0..10 step 1 = 5 unit \"m\"");
            }

            double N(string group) => double.Parse(m.Groups[group].Value, CultureInfo.InvariantCulture);
            var knob = new Knob(m.Groups["name"].Value, Short(m.Groups["label"].Value, 24), N("min"), N("max"), m.Groups["step"].Success ? N("step") : NiceStep((N("max") - N("min")) / 50), m.Groups["value"].Success ? N("value") : there ?? N("min"), m.Groups["unit"].Value);
            return knob.Max > knob.Min && knob.Step > 0 && knob.Name is not (Time or "s" or "x") ? StartingAt(knob, knob.Value) : throw new FormatException($"The range of {knob.Name} makes no sense, or its name is taken");
        }

        [GeneratedRegex("""(?<name>\w+)=(?<value>"[^"]*"|[^\s"]+)|"[^"]*"|[^\s"]+""")]
        private static partial Regex Pieces();

        [GeneratedRegex(@"^let\s+([a-z_]\w*)\s*=\s*(.+)$", RegexOptions.IgnoreCase)]
        private static partial Regex LetLine();

        [GeneratedRegex("""^knob\s+(?<name>[a-z_]\w*)\s+"(?<label>[^"]*)"\s+(?<min>-?[\d.]+)\s*\.\.\s*(?<max>-?[\d.]*\d)(?:\s+step\s+(?<step>[\d.]+))?(?:\s*=\s*(?<value>-?[\d.]+))?(?:\s+unit\s+"(?<unit>[^"]*)")?\s*$""", RegexOptions.IgnoreCase)]
        private static partial Regex KnobLine();
    }
}
