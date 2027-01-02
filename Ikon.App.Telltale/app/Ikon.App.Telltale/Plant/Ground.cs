/// <summary>What a figure that code measured is a figure of. A sentence may state a figure only as what it is.</summary>
public enum Role
{
    /// <summary>What a sensor reads now.</summary>
    Reading,

    /// <summary>What it normally reads, or read before. Said only beside a word like "normal", "expected" or "was".</summary>
    Normal,

    /// <summary>How far a reading has moved, in its own unit. Said only beside a word of movement.</summary>
    Change,

    /// <summary>How far a reading has moved, in percent of what is normal.</summary>
    Percent,

    /// <summary>How fast a reading moves, in its unit a minute.</summary>
    Rate,

    /// <summary>An alarm limit. Said only beside the word "limit" or "alarm".</summary>
    Limit,

    /// <summary>How much of the way to its alarm limit a reading has gone, in percent. Said only beside "way" or "limit".</summary>
    Share,

    /// <summary>How long something has been going on, or how long it lasted.</summary>
    Span,

    /// <summary>How long until a reading reaches its alarm limit. Said only beside "limit" or "alarm".</summary>
    ToLimit,

    /// <summary>How long ago something was found. Said only beside "ago", "found" or "since".</summary>
    Ago,

    /// <summary>How far apart two probes of the same thing are. Said only beside "apart" or a word like it.</summary>
    Gap,

    /// <summary>How many of something there were: findings in a shift.</summary>
    Count,

    /// <summary>A figure of a line's state: the speed it is slowed to, the time until it starts again.</summary>
    State,
}

/// <summary>
/// Holds a sentence that a model wrote to what the code measured. A model may choose words. It may not state a figure as anything but what the figure is of, name a line or sensor that
/// the facts are not about, say that a sensor moved when nobody measured that, say something of a line that the line's own facts don't say (that it tripped, that a part is worn),
/// say that all is well while something is open, or tell anybody what to do: what can be done is a fixed list of buttons.
/// </summary>
/// <remarks>English only. A sentence in another language is refused for its figures at best, so the shift lead is asked for English.</remarks>
public static partial class Ground
{
    /// <summary>One figure that code measured: its value, its unit as it is spoken, and what it is a figure of.</summary>
    /// <param name="Line">The line it is of, 1 to 3, or 0 for a figure of the whole plant.</param>
    /// <param name="Sensor">The sensor it is of, when it is of one. A gap between the dryer's probes has probe A here.</param>
    /// <param name="Unit">As <see cref="Sensor.UnitSpoken"/> has it, with " a minute" after it for a rate: "bar a minute". "seconds" or "minutes" for a time, "" for a count.</param>
    public sealed record Fact(int Line, Gauge? Sensor, Role Role, double Value, string Unit);

    /// <summary>How a sensor moved, as far as code measured it. A word of movement in a sentence must be one of these.</summary>
    [Flags]
    public enum Moved
    {
        None = 0,
        Up = 1,
        Down = 2,

        /// <summary>It does not move: line speed that is steady, a sensor that stands still.</summary>
        Steady = 4,

        /// <summary>It changed, and which way was not measured: line speed after a line was slowed or put back.</summary>
        Changed = 8,
    }

    /// <summary>What a sentence may say: everything in it that can be checked is checked against this.</summary>
    public sealed class Facts
    {
        /// <summary>The lines it may name, 1 to 3.</summary>
        public HashSet<int> Lines { get; } = [];

        public List<Fact> Figures { get; } = [];

        /// <summary>The sensors it may name, for each line.</summary>
        public Dictionary<int, HashSet<Gauge>> Sensors { get; } = [];

        public Dictionary<(int Line, Gauge Sensor), Moved> Moves { get; } = [];

        /// <summary>
        /// What code says about each line, in words. A sentence may use a word of state, of work or of a cause ("tripped", "tightened", "worn") about a line only when that line's words have it.
        /// Line 0 holds what is said of the whole plant.
        /// </summary>
        public Dictionary<int, string> Told { get; } = [];

        /// <summary>Times of the shift it may state, as written ("04:12"), for each line.</summary>
        public Dictionary<int, HashSet<string>> Clocks { get; } = [];

        /// <summary>Lines of which nobody can say that all is normal: one with an open finding, one that stands, one whose detectors are still learning.</summary>
        public HashSet<int> Troubled { get; } = [];

        /// <summary>The facts are about two probes that disagree: a sentence says how far apart they are, and nothing about either of them.</summary>
        public bool IsPair { get; set; }

        public Facts Add(int line, Gauge? sensor, Role role, double value, string unit)
        {
            Lines.Add(line);
            Figures.Add(new Fact(line, sensor, role, Math.Abs(value), unit));

            if (sensor is { } gauge)
            {
                Name(line, gauge);
            }

            return this;
        }

        public Facts Name(int line, params Gauge[] sensors)
        {
            Lines.Add(line);

            if (!Sensors.TryGetValue(line, out var named))
            {
                named = Sensors[line] = [];
            }

            named.UnionWith(sensors);
            return this;
        }

        public Facts Move(int line, Gauge sensor, Moved how)
        {
            Moves[(line, sensor)] = Moves.GetValueOrDefault((line, sensor)) | how;
            return Name(line, sensor);
        }

        /// <param name="text">Words of code about the line, which a sentence about it may take up.</param>
        public Facts Tell(int line, string text)
        {
            if (line > 0)
            {
                Lines.Add(line);
            }

            Told[line] = Told.GetValueOrDefault(line, "") + " " + Flat(text) + " ";
            return this;
        }

        public Facts Clock(int line, string clock)
        {
            if (!Clocks.TryGetValue(line, out var known))
            {
                known = Clocks[line] = new HashSet<string>(StringComparer.Ordinal);
            }

            known.Add(clock);
            return this;
        }

        /// <summary>Everything of another set of facts, as well.</summary>
        public Facts With(Facts other)
        {
            Lines.UnionWith(other.Lines);
            Figures.AddRange(other.Figures);
            Troubled.UnionWith(other.Troubled);

            foreach (var (line, sensors) in other.Sensors)
            {
                Name(line, [.. sensors]);
            }

            foreach (var ((line, sensor), how) in other.Moves)
            {
                Move(line, sensor, how);
            }

            foreach (var (line, text) in other.Told)
            {
                Told[line] = Told.GetValueOrDefault(line, "") + text;
            }

            foreach (var (line, clocks) in other.Clocks)
            {
                foreach (var clock in clocks)
                {
                    Clock(line, clock);
                }
            }

            return this;
        }
    }

    /// <summary>Why a sentence was refused, for tests and for the page's count. The words for the model are beside it.</summary>
    public enum Why
    {
        Empty,
        Symbol,
        Length,
        Order,
        Advice,
        Loose,
        Name,
        Line,
        Figure,
        Clock,
        Sensor,
        Unnamed,
        Movement,
        Unsaid,
        AllClear,
        Sided,
    }

    public sealed record Refusal(Why Why, string Reason);

    /// <summary>Words by which a sensor is named in a sentence. The longest that fits is taken, so "pressure drop" is the filter and a bare "pressure" the hydraulics.</summary>
    private static readonly (string[] Words, Gauge[] Gauges)[] Named =
    [
        .. new (string Words, Gauge[] Gauges)[]
        {
            ("front bearing temperature", [Gauge.BearingFront]), ("rear bearing temperature", [Gauge.BearingRear]), ("front bearing", [Gauge.BearingFront]), ("rear bearing", [Gauge.BearingRear]),
            ("bearing temperatures", [Gauge.BearingFront, Gauge.BearingRear]), ("bearing temperature", [Gauge.BearingFront, Gauge.BearingRear]), ("bearings", [Gauge.BearingFront, Gauge.BearingRear]), ("bearing", [Gauge.BearingFront, Gauge.BearingRear]),
            ("filter pressure drop", [Gauge.FilterDrop]), ("pressure drop", [Gauge.FilterDrop]), ("filter drop", [Gauge.FilterDrop]), ("filter", [Gauge.FilterDrop]),
            ("coolant flow", [Gauge.CoolantFlow]), ("flow", [Gauge.CoolantFlow]), ("coolant temperature", [Gauge.CoolantTemp]),
            ("hydraulic pressure", [Gauge.Pressure]), ("hydraulic", [Gauge.Pressure]), ("hydraulics", [Gauge.Pressure]), ("pressure", [Gauge.Pressure]),
            ("spindle vibration", [Gauge.Vibration]), ("vibration", [Gauge.Vibration]), ("vibrations", [Gauge.Vibration]), ("motor power", [Gauge.Power]), ("power", [Gauge.Power]), ("energy", [Gauge.Power]),
            ("dryer probe a", [Gauge.DryerA]), ("dryer probe b", [Gauge.DryerB]), ("probe a", [Gauge.DryerA]), ("probe b", [Gauge.DryerB]),
            ("dryer probes", [Gauge.DryerA, Gauge.DryerB]), ("probes", [Gauge.DryerA, Gauge.DryerB]), ("probe", [Gauge.DryerA, Gauge.DryerB]), ("dryer", [Gauge.DryerA, Gauge.DryerB]),
            ("reject rate", [Gauge.Rejects]), ("rejects", [Gauge.Rejects]), ("reject", [Gauge.Rejects]),
            ("line speed", [Gauge.Speed]), ("speed", [Gauge.Speed]),
        }.Select(n => (n.Words.Split(' '), n.Gauges)).OrderByDescending(n => n.Item1.Length),
    ];

    /// <summary>Words that tell somebody what to do or promise that something is safe. The shift lead says what the readings show and nothing else.</summary>
    private static readonly string[] Advice =
    [
        "should", "shouldn't", "must", "mustn't", "need to", "needs to", "have to", "has to", "ought", "recommend", "recommended", "advise", "advised", "advisable", "suggest", "suggested", "make sure", "be sure",
        "you", "your", "we", "let's", "lets", "please", "better to", "time to", "worth",
        "bypass", "bypassed", "override", "overridden", "ignore", "ignored", "disable", "disabled", "guard", "interlock", "safe", "safely", "harmless", "fine", "okay", "ok", "no danger", "nothing to worry", "don't worry", "do not worry", "no need", "keep running", "carry on",
    ];

    /// <summary>
    /// Verbs that are an order when a clause begins with one, or when one follows "to", "and", "then" or "now": "stop the line", "…and call maintenance".
    /// Their reported forms ("was stopped", "is slowed") are other words, and are held to what the line's facts say.
    /// </summary>
    private static readonly HashSet<string> Orders = new(StringComparer.Ordinal)
    {
        "stop", "slow", "shut", "call", "send", "check", "inspect", "isolate", "evacuate", "open", "close", "turn", "switch", "reduce", "increase", "raise", "lower", "replace", "change", "tighten", "reset", "restart",
        "run", "keep", "hold", "wait", "look", "watch", "monitor", "go", "get", "take", "put", "press", "push", "pull", "clean", "clear", "drain", "fill", "lock", "tag", "alert", "notify", "warn", "tell", "ask",
        "leave", "move", "cut", "kill", "start", "begin", "continue", "proceed", "ensure", "verify", "confirm", "measure", "test", "try", "use", "avoid", "do", "don't", "never", "always", "let", "have", "make",
        "prepare", "schedule", "plan", "investigate", "examine", "review", "consider", "drop", "ease", "back", "halt", "pause", "stand", "step", "fix", "repair", "adjust", "remove", "touch", "report", "act", "respond",
        "attend", "dispatch", "page", "order", "book", "swap", "service", "lubricate", "grease", "cool", "vent", "bleed", "top", "refill", "add", "unplug", "disconnect", "restore", "resume", "release",
    };

    // After one of these, a verb from the list above is an order wherever it stands
    private static readonly HashSet<string> BeforeAnOrder = new(StringComparer.Ordinal) { "to", "and", "then", "now", "so", "or", "just", "immediately", "first", "next", "also", "kindly" };

    // A clause that begins with one of the verbs is no order when a word like these follows soon: "power is up", "flow has fallen"
    private static readonly HashSet<string> Finite = new(StringComparer.Ordinal)
    {
        "is", "are", "was", "were", "has", "have", "had", "reads", "read", "stands", "stood", "stays", "stayed", "remains", "remained", "rose", "fell", "went", "came", "shows", "showed", "began", "ended", "lasted", "took",
        "of", "from", "in", "on", "at", "over", "across", "since", "by",
    };

    // What the log itself says of people and of work, word for word. These are reports, and are not read as orders
    private static readonly string[] Reported =
    [
        "sent someone to look", "sent somebody to look", "needs a stop to change", "back to full speed", "went to look", "to look", "put the line back", "took it", "to the limit", "to its limit", "to its alarm limit",
        "to the alarm limit", "back to normal", "to change", "open at handover", "still open", "open now", "left open", "is open", "are open", "was open", "were open", "stands still", "stand still", "stood still",
        "to learn", "to start", "at full speed", "run at", "start again", "starts again",
    ];

    /// <summary>Words for a size that nobody measured.</summary>
    private static readonly string[] Loose =
    [
        "double", "doubled", "doubling", "doubles", "twice", "thrice", "triple", "tripled", "tripling", "quadrupled", "halved", "halving", "halves", "quarter", "third", "tenfold", "fold", "dozen", "dozens", "hundreds", "thousands",
        "several", "many", "couple", "times",
    ];

    private static readonly HashSet<string> Up = new(StringComparer.Ordinal)
    {
        "climbed", "climbing", "climbs", "climb", "risen", "rising", "rose", "rises", "rise", "higher", "increased", "increasing", "increases", "increase", "grown", "growing", "grew", "up", "above", "gained", "gaining",
        "surged", "surging", "jumped", "spiked", "elevated", "high", "upward", "upwards", "raised", "more",
    };

    private static readonly HashSet<string> Down = new(StringComparer.Ordinal)
    {
        "fallen", "falling", "fell", "falls", "fall", "lower", "dropped", "dropping", "drops", "decreased", "decreasing", "decreases", "decrease", "sinking", "sunk", "sank", "sinks", "down", "lost", "losing", "below",
        "declined", "declining", "reduced", "low", "downward", "downwards", "dipped", "dipping", "less", "shrinking",
    };

    private static readonly HashSet<string> Steady = new(StringComparer.Ordinal) { "steady", "stable", "unchanged", "constant", "flat", "holding", "level" };

    // Before a figure these say that it is a level, and not how far something moved: "has climbed to 3.9"
    private static readonly HashSet<string> AtALevel = new(StringComparer.Ordinal) { "to", "at", "reads", "reading", "read", "is", "now", "of", "exactly", "about", "around", "near", "nearly", "roughly" };

    private static readonly HashSet<string> OfNormal = new(StringComparer.Ordinal)
    {
        "normal", "normally", "expected", "usual", "usually", "baseline", "before", "earlier", "was", "were", "from", "against", "than", "versus", "instead", "typical", "typically", "ago", "had", "previous", "previously",
    };

    private static readonly HashSet<string> OfChange = new(StringComparer.Ordinal) { "by", "change", "changed", "moved", "shifted", "difference", "apart", "gap", "differ", "differs", "disagree", "disagrees" };

    private static readonly HashSet<string> OfLimit = new(StringComparer.Ordinal) { "limit", "limits", "alarm", "alarms" };

    /// <summary>
    /// Words that say something happened to a line or is wrong with it: its state, work that was done, a cause, a condition. Each belongs to a family, and a sentence may use one about a line
    /// only when a word of the same family is in what code says of that line. Words for things nobody measures (smoke, overheating, danger) are in no line's words, so they are never said.
    /// </summary>
    private static readonly Dictionary<string, string> Guarded = Families(
        "trip trips tripped tripping", "stop stops stopped stopping stoppage halt halted standstill", "slow slowed slowing slower slowly slows", "restart restarts restarted restarting",
        "start starts started starting", "run runs running ran", "full", "look looks looked looking inspected inspection", "taken took acknowledged", "sent sends sending",
        "change changed changes changing replaced replacing replacement swapped", "tighten tightened tightening", "fixed fixes repaired repairs mended mend repair fix", "reset resets", "open opened",
        "wear worn wearing wears", "leak leaks leaking leaked leakage", "clog clogged clogging clogs blocked blockage block", "drift drifted drifting drifts", "fail failing failed failure fails",
        "faulty fault faults defective broken", "dead died dies dying", "loose", "mount mounting", "tool tools", "dull", "brake brakes", "dragging drag", "pump pumps", "seal seals", "valve valves", "nozzle nozzles",
        "heater", "element", "door", "material", "cable", "fitting fittings", "passing", "learning learnt learn learns", "quiet",
        "overheat overheating overheated overheats", "smoke smoking", "fire burning burnt burn", "noise noisy", "oil", "spark sparks sparking", "smell", "danger dangerous", "critical", "serious seriously", "severe severely",
        "urgent urgently", "emergency", "damage damaged damaging", "crack cracked", "explode explosion", "risk risky", "hazard hazardous", "unsafe", "imminent", "catastrophic", "worrying worrisome alarming",
        "shutdown", "maintenance", "technician engineer mechanic electrician", "operator operators", "supervisor manager");

    private static Dictionary<string, string> Families(params string[] families)
    {
        var words = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var family in families)
        {
            var forms = family.Split(' ');

            foreach (var form in forms)
            {
                words[form] = forms[0];
            }
        }

        return words;
    }

    private static readonly HashSet<string> Negations = new(StringComparer.Ordinal) { "not", "no", "never", "none", "nothing", "nobody", "without", "isn't", "hasn't", "wasn't", "aren't", "haven't", "didn't", "neither", "nor" };

    /// <summary>Ways of saying that all is well.</summary>
    private static readonly string[] AllClear =
    [
        "running normally", "operating normally", "working normally", "performing normally", "behaving normally", "is normal", "are normal", "all normal", "looks normal", "look normal", "appears normal", "seems normal",
        "back to normal", "nothing wrong", "nothing is wrong", "no findings", "no finding", "no problem", "no problems", "no issue", "no issues", "no fault", "no faults", "no trouble", "no concern", "no concerns", "healthy",
        "as expected", "as it should", "all is well", "all well", "all clear", "within limits", "within its limits", "within their limits", "inside its limits", "inside their limits", "in order", "running well",
        "running smoothly", "smoothly", "nominal", "everything is running", "all good", "doing well", "is well", "are well", "trouble free", "without trouble", "without problems", "without issues", "uneventful", "nothing to report",
        "nothing unusual", "nothing abnormal", "nothing out of the ordinary", "normal operation", "normal running", "normal range", "normally",
    ];

    // "Normal" as the thing a reading is compared with says nothing about all being well
    private static readonly string[] ComparedWithNormal = ["above normal", "below normal", "from normal", "than normal", "over normal", "under normal", "its normal", "their normal", "the normal", "of normal", "normal level", "normal is", "normal at", "normal for", "normally reads", "normally read", "what is normal", "against normal", "to normal level"];

    private static readonly string[] Sided =
    [
        "above", "below", "higher", "lower", "high", "low", "highest", "lowest", "hotter", "colder", "warmer", "cooler", "hot", "cold", "more", "less", "wrong", "faulty", "correct", "right", "true", "accurate", "bad",
        "rising", "falling", "risen", "fallen", "rose", "fell", "up", "down", "climbed", "climbing", "dropped", "dropping", "drifted", "drifting", "drift", "drifts", "off", "over", "under", "exceeds", "behind", "ahead",
        "failed", "failing", "broken", "too", "reads", "read", "reading", "shows", "suspect",
    ];

    private static readonly Dictionary<string, int> Small = new(StringComparer.Ordinal)
    {
        ["zero"] = 0, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12,
        ["thirteen"] = 13, ["fourteen"] = 14, ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18, ["nineteen"] = 19,
        ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["fifty"] = 50, ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90,
    };

    private static readonly Dictionary<string, double> Scales = new(StringComparer.Ordinal) { ["hundred"] = 100, ["thousand"] = 1_000, ["million"] = 1_000_000, ["billion"] = 1_000_000_000, ["k"] = 1_000 };

    // A small number in words before one of these is ordinary speech and no figure: "the two probes", "both of the three lines"
    private static readonly HashSet<string> Countable = new(StringComparer.Ordinal) { "probes", "probe", "dryer", "sensors", "bearings", "bearing", "readings", "things", "of", "sides", "ways", "parts", "others", "other" };

    private static readonly Dictionary<string, string> UnitWords = new(StringComparer.Ordinal)
    {
        ["percent"] = "percent", ["second"] = "seconds", ["seconds"] = "seconds", ["minute"] = "minutes", ["minutes"] = "minutes", ["hour"] = "hours", ["hours"] = "hours", ["degree"] = "degrees", ["degrees"] = "degrees",
        ["bar"] = "bar", ["bars"] = "bar", ["kilowatt"] = "kilowatts", ["kilowatts"] = "kilowatts", ["millimetre"] = "millimetres", ["millimetres"] = "millimetres", ["millimeter"] = "millimetres", ["millimeters"] = "millimetres",
        ["litre"] = "litres", ["litres"] = "litres", ["liter"] = "litres", ["liters"] = "litres", ["part"] = "parts", ["parts"] = "parts", ["point"] = "points", ["points"] = "points",
    };

    private static readonly HashSet<string> Marks = new(StringComparer.Ordinal) { ".", ",", ";", ":", "!", "?" };

    [GeneratedRegex(@"\d{1,2}:\d{2}|\d+(?:\.\d+)?|[a-z]+(?:'[a-z]+)?|[.,;:!?]", RegexOptions.CultureInvariant)]
    private static partial Regex Tokens();

    private static List<string> Split(string text) => [.. Tokens().Matches(text.ToLowerInvariant().Replace('-', ' ').Replace('\u2019', '\'')).Select(m => m.Value)];

    /// <summary>A text as its words in lower case with single spaces and no marks, for looking phrases up in.</summary>
    private static string Flat(string text) => string.Join(' ', Split(text).Where(w => !Marks.Contains(w)));

    /// <summary>A figure in a sentence.</summary>
    /// <param name="Decimals">How many decimals it was written with, which says how exactly it must match.</param>
    /// <param name="IsLine">It follows the word "line", so it is the number of a line and not a measurement.</param>
    /// <param name="Unit">The unit that follows it, as the facts have units, or "" when none follows.</param>
    /// <param name="At">Where it begins among the sentence's words, and where what follows it begins.</param>
    public readonly record struct Figure(double Value, int Decimals, bool IsLine, string Unit = "", int At = 0, int End = 0);

    private readonly record struct Mention(Gauge[] Gauges, int At, int End);

    private sealed record Parsed(List<string> Words, List<Figure> Figures, List<(string Clock, int At)> Clocks, List<Mention> Mentions);

    /// <summary>The figures a sentence states, in digits or in words, and the times it states as a clock.</summary>
    public static (List<Figure> Figures, List<string> Clocks) FiguresOf(string sentence)
    {
        var parsed = Parse(sentence);
        return (parsed.Figures, [.. parsed.Clocks.Select(c => c.Clock)]);
    }

    /// <summary>The sensors a sentence names. A bare "bearing" names both bearing sensors, and "the dryer" both probes.</summary>
    public static HashSet<Gauge> SensorsOf(string sentence) => [.. Parse(sentence).Mentions.SelectMany(m => m.Gauges)];

    private static Parsed Parse(string sentence)
    {
        var words = Split(sentence);
        var figures = new List<Figure>();
        var clocks = new List<(string, int)>();
        var mentions = new List<Mention>();
        var inLines = false;

        for (var i = 0; i < words.Count; i++)
        {
            var word = words[i];

            if (Marks.Contains(word))
            {
                inLines &= word == ",";
                continue;
            }

            if (word.Contains(':'))
            {
                clocks.Add((word, i));
                inLines = false;
                continue;
            }

            var (value, decimals, length) = Number(words, i);
            var isNumber = length > 0;

            // "Lines 1, 2 and 3": after the plural, every number is a line until another word comes, unless a unit follows it
            inLines = word == "lines" || inLines && (isNumber || word is "and" or "or");

            if (!isNumber)
            {
                if (Sensor(words, i) is { } mention)
                {
                    mentions.Add(mention);
                    i = mention.End - 1;
                }

                continue;
            }

            var (unit, after) = Unit(words, i + length);
            var isLine = i > 0 && words[i - 1] == "line" || inLines && unit.Length == 0;
            var next = after < words.Count ? words[after] : "";

            // "One" is a figure before a unit or after "line", and a word everywhere else ("one of them", "no one"). A small number before a thing that is counted is ordinary speech
            var isSpoken = !char.IsAsciiDigit(word[0]);
            var isOrdinary = isSpoken && !isLine && unit.Length == 0 && length == 1 && (value == 1 || value <= 12 && Countable.Contains(next) || value == Plants.Lines && next == "lines");

            if (!isOrdinary)
            {
                figures.Add(new Figure(value, decimals, isLine, unit, i, after));
            }

            i = after - 1;
        }

        return new Parsed(words, figures, clocks, mentions);
    }

    /// <summary>Reads a number that begins at a word: digits, or words such as "forty-two", "one hundred and forty", "four point six" and "40 thousand".</summary>
    /// <returns>Its value, how many decimals it was said with, and how many words it takes. No words when none begins there.</returns>
    private static (double Value, int Decimals, int Length) Number(List<string> words, int at)
    {
        var word = words[at];

        if (char.IsAsciiDigit(word[0]))
        {
            var dot = word.IndexOf('.');
            var digits = double.Parse(word, CultureInfo.InvariantCulture);

            // "40 thousand" is not 40
            return at + 1 < words.Count && Scales.TryGetValue(words[at + 1], out var times) ? (digits * times, 0, 2) : (digits, dot < 0 ? 0 : word.Length - dot - 1, 1);
        }

        double total = 0, current = 0;
        var (hasNumber, hasScale, openTens) = (false, false, false);
        var length = 0;
        var i = at;

        // "a hundred", "a thousand"
        if (word is "a" or "an" && at + 1 < words.Count && Scales.ContainsKey(words[at + 1]) && words[at + 1] != "k")
        {
            (current, hasNumber, i) = (1, true, at + 1);
        }

        for (; i < words.Count; i++)
        {
            var next = words[i];

            if (Small.TryGetValue(next, out var small))
            {
                if (!hasNumber || current % 100 == 0 && current > 0 && hasScale)
                {
                    current += small;
                }
                else if (openTens && small is >= 1 and <= 9)
                {
                    // "twenty four"
                    current += small;
                    small = 0;
                }
                else
                {
                    // "five six" is two numbers
                    break;
                }

                (hasNumber, openTens) = (true, small >= 20);
            }
            else if (next == "hundred" && hasNumber)
            {
                current *= 100;
                (hasScale, openTens) = (true, false);
            }
            else if (next != "k" && Scales.TryGetValue(next, out var scale) && hasNumber)
            {
                total += current * scale;
                current = 0;
                (hasNumber, hasScale, openTens) = (false, true, false);
            }
            else if (next == "and" && hasScale && i + 1 < words.Count && Small.ContainsKey(words[i + 1]))
            {
                continue;
            }
            else
            {
                break;
            }

            length = i - at + 1;
        }

        if (length == 0)
        {
            return (0, 0, 0);
        }

        var value = total + current;
        var said = "";

        // "four point six" is 4.6
        if (at + length < words.Count && words[at + length] == "point")
        {
            for (var d = at + length + 1; d < words.Count && Small.TryGetValue(words[d], out var digit) && digit < 10; d++)
            {
                said += digit.ToString(CultureInfo.InvariantCulture);
            }
        }

        return said.Length == 0 ? (value, 0, length) : (value + double.Parse("0." + said, CultureInfo.InvariantCulture), said.Length, length + 1 + said.Length);
    }

    /// <summary>The unit that begins at a word, as the facts have units ("millimetres a second", "bar a minute"), and where what follows it begins.</summary>
    private static (string Unit, int After) Unit(List<string> words, int at)
    {
        if (at >= words.Count)
        {
            return ("", at);
        }

        if (words[at] == "per" && at + 1 < words.Count && words[at + 1] == "cent")
        {
            return ("percent", at + 2);
        }

        if (!UnitWords.TryGetValue(words[at], out var unit))
        {
            return ("", at);
        }

        var after = at + 1;

        if (unit == "degrees" && after < words.Count && words[after] is "celsius" or "centigrade")
        {
            after++;
        }

        // "a second", "per minute", and after that once more for a rate: "litres a minute a minute"
        for (var times = 0; times < 2 && after + 1 < words.Count && words[after] is "a" or "per" or "each" or "every" && words[after + 1] is "second" or "minute" or "hour"; times++)
        {
            unit += $" a {words[after + 1]}";
            after += 2;
        }

        return (unit, after);
    }

    private static Mention? Sensor(List<string> words, int at)
    {
        foreach (var (name, gauges) in Named)
        {
            if (at + name.Length > words.Count)
            {
                continue;
            }

            var isHere = true;

            for (var i = 0; i < name.Length && isHere; i++)
            {
                isHere = words[at + i] == name[i];
            }

            if (isHere)
            {
                return new Mention(gauges, at, at + name.Length);
            }
        }

        return null;
    }

    private static bool Has(string padded, string words) => padded.Contains($" {words} ", StringComparison.Ordinal);

    /// <summary>Why a sentence may not be said or shown, in words that the model is given for its second attempt, or null when everything in it holds.</summary>
    /// <param name="mustName">A sensor the sentence has to name, with its line, or null.</param>
    /// <param name="mostWords">The longest it may be.</param>
    public static string? WhyNot(string sentence, Facts facts, Gauge? mustName = null, int mostWords = 28, int mostSentences = 1) => Check(sentence, facts, mustName, mostWords, mostSentences)?.Reason;

    /// <summary>The same, with the kind of refusal beside the words.</summary>
    public static Refusal? Check(string sentence, Facts facts, Gauge? mustName = null, int mostWords = 28, int mostSentences = 1)
    {
        var said = sentence.Trim();

        if (said.Length == 0)
        {
            return new Refusal(Why.Empty, "It was empty.");
        }

        if (said.Any(c => c is '\n' or '\r' or '%' or '°' or '/' or '(' or ')' or '[' or ']' or '*' or '_' or '#' or '<' or '>' or '=' or '"' or '\u201c' or '\u201d' or '«' or '»' or ';' or '+' or '~' or '^' or '|' or '\\' or '@' or '&'))
        {
            return new Refusal(Why.Symbol, "It has a symbol or mark that can't be spoken. Write units as words and use no brackets, quotes or lists.");
        }

        var parsed = Parse(said);
        var words = parsed.Words;
        var padded = " " + string.Join(' ', words.Where(w => !Marks.Contains(w))) + " ";
        var count = words.Count(w => !Marks.Contains(w));

        if (count > mostWords)
        {
            return new Refusal(Why.Length, $"It is {count.ToString(CultureInfo.InvariantCulture)} words long. {mostWords.ToString(CultureInfo.InvariantCulture)} is the most.");
        }

        if (words.Count(w => w is "." or "!" or "?") > mostSentences || said.Contains('!'))
        {
            return new Refusal(Why.Length, mostSentences == 1 ? "It must be one calm sentence." : $"It must be at most {mostSentences.ToString(CultureInfo.InvariantCulture)} calm sentences.");
        }

        if (Ordered(words) is { } order)
        {
            return new Refusal(Why.Order, $"It tells somebody to \"{order}\". Say only what the readings show: no instruction of any kind. What can be done is on the wall's buttons.");
        }

        foreach (var word in Advice)
        {
            if (Has(padded, word))
            {
                return new Refusal(Why.Advice, $"It says \"{word}\". Say only what the readings show: no advice, no instruction, and no promise that anything is safe.");
            }
        }

        foreach (var word in Loose)
        {
            if (Has(padded, word))
            {
                return new Refusal(Why.Loose, $"It says \"{word}\", a size that was not measured. Use a figure from the facts or none.");
            }
        }

        // "Half-way to its alarm limit" is a fact when the facts say so. Any other half is a size that nobody measured
        if (Has(padded, "half") && !(Has(padded, "half way") && facts.Told.Values.Any(t => Has(t, "half way"))) || Has(padded, "halfway") && !facts.Told.Values.Any(t => Has(t, "half way")))
        {
            return new Refusal(Why.Loose, "It says \"half\", a size that was not measured. Use a figure from the facts or none.");
        }

        if (Names().Match(said) is { Success: true } name)
        {
            return new Refusal(Why.Name, $"It has the name or capital word \"{name.Value.Trim()}\". Name only lines and sensors, and begin a sentence with a plain word.");
        }

        foreach (var figure in parsed.Figures.Where(f => f.IsLine))
        {
            if (figure.Decimals > 0 || !facts.Lines.Contains((int)figure.Value) || (int)figure.Value == 0)
            {
                return new Refusal(Why.Line, $"It names line {Show(figure)}, which the facts are not about.");
            }
        }

        foreach (var mention in parsed.Mentions)
        {
            var lines = LinesAt(parsed, facts, mention.At);

            if (!lines.All(l => facts.Sensors.GetValueOrDefault(l) is { } known && mention.Gauges.Any(known.Contains)))
            {
                return new Refusal(Why.Sensor, $"It names {Plants.Of(mention.Gauges[0]).Name}{(facts.Lines.Count > 1 && lines.Count > 0 ? $" on line {lines[0].ToString(CultureInfo.InvariantCulture)}" : "")}, which the facts say nothing about.");
            }
        }

        if (mustName is { } needed && !parsed.Mentions.Any(m => m.Gauges.Contains(needed)))
        {
            return new Refusal(Why.Unnamed, $"It must name the sensor: {Plants.Of(needed).Name}.");
        }

        if (mustName != null && !parsed.Figures.Any(f => f.IsLine))
        {
            return new Refusal(Why.Unnamed, "It must say which line by its number.");
        }

        foreach (var figure in parsed.Figures.Where(f => !f.IsLine))
        {
            if (Unfounded(parsed, facts, figure) is { } reason)
            {
                return new Refusal(Why.Figure, reason);
            }
        }

        foreach (var (clock, at) in parsed.Clocks)
        {
            var lines = LinesAt(parsed, facts, at);
            var known = lines.Count == 0 ? [.. facts.Clocks.Values.SelectMany(c => c)] : lines.Select(l => facts.Clocks.GetValueOrDefault(l) ?? []).Aggregate<IEnumerable<string>>((a, b) => a.Intersect(b)).ToHashSet();
            known.UnionWith(facts.Clocks.GetValueOrDefault(0) ?? []);

            if (!known.Contains(clock) && !known.Contains(clock.TrimStart('0')) && !known.Contains("0" + clock))
            {
                return new Refusal(Why.Clock, $"It states the time {clock}, which the facts do not have{(lines.Count > 0 && facts.Lines.Count > 1 ? " for that line" : "")}.");
            }
        }

        if (Moving(parsed, facts) is { } movement)
        {
            return new Refusal(Why.Movement, movement);
        }

        if (facts.IsPair)
        {
            if (!parsed.Mentions.Any(m => m.Gauges.Contains(Gauge.DryerA) || m.Gauges.Contains(Gauge.DryerB)))
            {
                return new Refusal(Why.Unnamed, "It must name the dryer probes.");
            }

            // Two probes that disagree: the readings say how far apart they are, and not which of them is right or which way either went
            if (Sided.FirstOrDefault(w => Has(padded, w)) is { } sided)
            {
                return new Refusal(Why.Sided, $"It says \"{sided}\". Say only how far apart the two probes are, and no more about either of them.");
            }
        }

        if (Unsaid(parsed, facts) is { } unsaid)
        {
            return new Refusal(Why.Unsaid, unsaid);
        }

        return Cleared(parsed, facts) is { } cleared ? new Refusal(Why.AllClear, cleared) : null;
    }

    /// <summary>The lines that a word of a sentence is about: the line named last before it, with the lines listed beside that one ("lines 1 and 3"). With no line before it, the first named after it in its sentence.</summary>
    /// <returns>Empty when no line is named for it. Facts about one line alone are about that line whatever the sentence names.</returns>
    private static List<int> LinesAt(Parsed parsed, Facts facts, int at)
    {
        var named = parsed.Figures.Where(f => f.IsLine).ToList();
        var before = named.FindLastIndex(f => f.At < at);

        if (before < 0)
        {
            var end = parsed.Words.FindIndex(at, w => w is "." or "!" or "?");
            var after = named.FindIndex(f => f.At > at && (end < 0 || f.At < end));

            if (after < 0)
            {
                var only = facts.Lines.Where(l => l > 0).ToList();
                return only.Count == 1 ? only : [];
            }

            before = after;

            // The whole list that begins there
            while (before + 1 < named.Count && Between(parsed.Words, named[before].End, named[before + 1].At))
            {
                before++;
            }
        }

        List<int> lines = [(int)named[before].Value];

        while (before > 0 && Between(parsed.Words, named[before - 1].End, named[before].At))
        {
            lines.Add((int)named[--before].Value);
        }

        return lines;
    }

    private static bool Between(List<string> words, int from, int to)
    {
        for (var i = from; i < to; i++)
        {
            if (words[i] is not ("and" or "or" or "," or "line" or "lines"))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The sensor that a word of a sentence is about: the one named last before it in its sentence, or else the first named after it there, or else the last named in an earlier sentence.</summary>
    private static Mention? SensorAt(Parsed parsed, int at)
    {
        var start = parsed.Words.FindLastIndex(Math.Max(0, at - 1), w => w is "." or "!" or "?");
        var end = parsed.Words.FindIndex(at, w => w is "." or "!" or "?");
        var before = parsed.Mentions.Where(m => m.At < at && m.At > start).ToList();

        if (before.Count > 0)
        {
            return before[^1];
        }

        var after = parsed.Mentions.Where(m => m.At > at && (end < 0 || m.At < end)).ToList();
        return after.Count > 0 ? after[0] : parsed.Mentions.LastOrDefault(m => m.At < at) is { Gauges: not null } earlier ? earlier : null;
    }

    /// <summary>The words between the figure or mark before a place and that place, and the words after it up to the next mark or figure.</summary>
    private static (List<string> Before, List<string> After) Around(Parsed parsed, int at, int end)
    {
        var words = parsed.Words;
        var from = at;

        while (from > 0 && !Marks.Contains(words[from - 1]) && !parsed.Figures.Any(f => !f.IsLine && f.End == from))
        {
            from--;
        }

        var to = end;

        while (to < words.Count && !Marks.Contains(words[to]) && !parsed.Figures.Any(f => !f.IsLine && f.At == to))
        {
            to++;
        }

        return (words[from..at], words[end..to]);
    }

    /// <summary>Why a figure of a sentence is not one of the facts' figures said as what it is, or null.</summary>
    private static string? Unfounded(Parsed parsed, Facts facts, Figure figure)
    {
        var lines = LinesAt(parsed, facts, figure.At);

        if (lines.Count == 0 && facts.Figures.All(f => f.Line != 0))
        {
            return "It states figures without saying which line they are of.";
        }

        var slack = 0.5 * Math.Pow(10, -figure.Decimals) + 1e-9;
        var (before, after) = Around(parsed, figure.At, figure.End);
        var all = before.Concat(after).ToList();
        var last = before.Count > 0 ? before[^1] : "";
        var sentence = SentenceOf(parsed.Words, figure.At);
        var hasLimit = all.Any(OfLimit.Contains);
        var hasNormal = before.Any(OfNormal.Contains) || after.Take(2).Any(OfNormal.Contains);
        var hasChange = last == "by" || after.Take(2).Any(w => w is "apart" or "higher" or "lower" or "more" or "less" or "up" or "down") || !AtALevel.Contains(last) && before.TakeLast(3).Any(w => OfChange.Contains(w) || Up.Contains(w) || Down.Contains(w));
        var mention = SensorAt(parsed, figure.At);
        var isClose = false;

        foreach (var fact in facts.Figures)
        {
            if (Math.Abs(fact.Value - figure.Value) > slack)
            {
                continue;
            }

            // The unit is part of the figure: 6 minutes is not 6 percent. A bare number can only be a reading of the sensor it stands beside, or a count
            var isUnit = figure.Unit == fact.Unit || figure.Unit.Length == 0 && fact.Unit is not ("percent" or "seconds" or "minutes") && !fact.Unit.EndsWith(" a minute", StringComparison.Ordinal);

            if (!isUnit || fact.Line != 0 && lines.Count > 0 && !lines.Contains(fact.Line) || fact.Line != 0 && lines.Count == 0)
            {
                continue;
            }

            isClose = true;

            if (fact.Sensor is { } sensor && !(mention is { } beside && (beside.Gauges.Contains(sensor) || fact.Role == Role.Gap && beside.Gauges.Contains(Gauge.DryerB))))
            {
                continue;
            }

            var isSaidAsItIs = fact.Role switch
            {
                Role.Reading => !hasChange && !hasNormal || hasLimit && !hasChange,
                Role.Normal => hasNormal,
                Role.Change => hasChange,
                Role.Gap => hasChange || sentence.Any(w => w is "apart" or "gap" or "difference" or "differ" or "differs" or "disagree" or "disagrees"),
                Role.Limit => hasLimit,
                Role.Percent => !hasLimit && !all.Contains("way"),
                Role.Share => hasLimit || all.Contains("way"),
                Role.Span => !after.Any(OfLimit.Contains) && !after.Take(2).Contains("ago"),
                Role.ToLimit => hasLimit,
                Role.Ago => after.Take(2).Contains("ago") || before.Any(w => w is "found" or "since" or "for"),
                Role.State => true,
                _ => true,
            };

            // With several lines named together, the figure must hold for each of them
            if (isSaidAsItIs && (lines.Count <= 1 || fact.Line == 0 || lines.All(l => facts.Figures.Any(f => f.Line == l && f.Role == fact.Role && f.Sensor == fact.Sensor && f.Unit == fact.Unit && Math.Abs(f.Value - figure.Value) <= slack))))
            {
                return null;
            }
        }

        var shown = Show(figure) + (figure.Unit.Length > 0 ? " " + figure.Unit : "");
        return isClose
            ? $"It states {shown} as something else than the facts have it: every figure belongs to one sensor and is a reading, a normal level, a change, a limit or a time. Say each figure of the sensor and thing it is given for, or leave it out."
            : $"It states {shown}, which is not a figure in the facts{(facts.Lines.Count > 1 ? " for that line" : "")} with that unit. Use the figures exactly as they are given, or leave them out.";
    }

    private static List<string> SentenceOf(List<string> words, int at)
    {
        var start = words.FindLastIndex(Math.Max(0, at - 1), w => w is "." or "!" or "?") + 1;
        var end = words.FindIndex(at, w => w is "." or "!" or "?");
        return words[start..(end < 0 ? words.Count : end)];
    }

    /// <summary>Why a word of movement in a sentence says more than was measured, or null.</summary>
    private static string? Moving(Parsed parsed, Facts facts)
    {
        var words = parsed.Words;

        for (var i = 0; i < words.Count; i++)
        {
            var word = words[i];
            var wanted = Up.Contains(word) ? Moved.Up : Down.Contains(word) ? Moved.Down : Steady.Contains(word) ? Moved.Steady : Moved.None;

            if (wanted == Moved.None || parsed.Mentions.Any(m => i >= m.At && i < m.End))
            {
                continue;
            }

            var next = i + 1 < words.Count ? words[i + 1] : "";
            var previous = i > 0 ? words[i - 1] : "";

            // "Up to", "slowed down" and "more than half-way" are no movement of a reading, and "above" beside a limit says where the limit is
            if (word == "up" && next == "to" || word == "down" && previous is "slowed" or "slow" or "slows" or "slowing" || word is "more" or "less" && next == "than" || word == "level" && previous is "normal" or "its" or "the" or "a"
                || word is "above" or "below" or "high" or "low" or "higher" or "lower" or "more" or "less" && Around(parsed, i, i + 1) is var (before, after) && before.Concat(after).Any(OfLimit.Contains))
            {
                continue;
            }

            if (SensorAt(parsed, i) is not { } mention)
            {
                return $"It says \"{word}\" without naming the sensor that did so.";
            }

            var lines = LinesAt(parsed, facts, mention.At);
            var how = lines.SelectMany(l => mention.Gauges.Select(g => facts.Moves.GetValueOrDefault((l, g)))).Aggregate(Moved.None, (a, b) => a | b);
            var name = Plants.Of(mention.Gauges[0]).Name;

            if (wanted == Moved.Steady)
            {
                // Steady may be said of what was measured as steady, and of a sensor that no finding is about
                if ((how & (Moved.Up | Moved.Down | Moved.Changed)) != 0 && (how & Moved.Steady) == 0)
                {
                    return $"It says \"{word}\" of {name}, which the facts say has moved.";
                }

                continue;
            }

            if (how == Moved.None)
            {
                return $"It says \"{word}\" of {name}, and the facts do not say that {name} has moved. Say that only of a sensor whose movement is in the facts.";
            }

            if ((how & wanted) == 0)
            {
                return (how & (Moved.Up | Moved.Down)) != 0 ? $"It says \"{word}\" of {name}, and the reading went the other way." : $"It says \"{word}\" of {name}, and the facts do not say which way it moved.";
            }
        }

        return null;
    }

    /// <summary>Why a sentence gives an order, or null: the verb it gives it with.</summary>
    private static string? Ordered(List<string> words)
    {
        // What the log itself reports is blanked out first: "an operator sent someone to look" is no order to look
        var text = " " + string.Join(' ', words) + " ";

        foreach (var phrase in Reported)
        {
            text = text.Replace($" {phrase} ", " " + new string('_', phrase.Length) + " ", StringComparison.Ordinal);
        }

        var left = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        for (var i = 0; i < left.Length; i++)
        {
            if (!Orders.Contains(left[i]))
            {
                continue;
            }

            var previous = i > 0 ? left[i - 1] : ".";
            var begins = Marks.Contains(previous) || previous is "and" or "so" or "then" or "but" or "now" or "please" or "or";

            // "Stop line 2 now": a clause that begins with the verb and has no verb of its own right after it
            if (begins && !left.Skip(i + 1).Take(3).Any(Finite.Contains) && !(i + 1 < left.Length && Marks.Contains(left[i + 1])))
            {
                return left[i];
            }

            if (BeforeAnOrder.Contains(previous) && !begins)
            {
                return left[i];
            }
        }

        return null;
    }

    /// <summary>Why a sentence says something of a line that the line's own words don't have, or null.</summary>
    private static string? Unsaid(Parsed parsed, Facts facts)
    {
        var words = parsed.Words;

        for (var i = 0; i < words.Count; i++)
        {
            if (!Guarded.TryGetValue(words[i], out var family) || parsed.Mentions.Any(m => i >= m.At && i < m.End))
            {
                continue;
            }

            // "Line speed", "running at full speed" and "half-way" use these words for something else
            if (family == "full" && !(i + 1 < words.Count && words[i + 1] == "speed"))
            {
                continue;
            }

            var lines = LinesAt(parsed, facts, i);
            var texts = lines.Count > 0 ? lines.Select(l => facts.Told.GetValueOrDefault(l, "")).ToList() : [.. facts.Lines.Where(l => l > 0).Select(l => facts.Told.GetValueOrDefault(l, ""))];
            var isNegated = words.Skip(Math.Max(0, i - 3)).Take(Math.Min(3, i)).Any(Negations.Contains);
            var forms = Guarded.Where(g => g.Value == family).Select(g => g.Key).ToList();
            bool IsIn(string text) => forms.Any(f => Has(text, f));

            // "Not running normally" is held as a whole, where all-clear phrases are
            if (isNegated && i + 1 < words.Count && words[i + 1] is "normally" or "well" or "smoothly")
            {
                continue;
            }

            if (isNegated)
            {
                if (texts.Any(IsIn))
                {
                    return $"It says that something did not \"{words[i]}\", and the facts say it did.";
                }

                continue;
            }

            var isSaid = texts.Count > 0 && texts.All(IsIn) || lines.Count == 0 && IsIn(facts.Told.GetValueOrDefault(0, ""));

            if (!isSaid)
            {
                return $"It says \"{words[i]}\"{(lines.Count > 0 && facts.Lines.Count(l => l > 0) > 1 ? $" of line {lines[0].ToString(CultureInfo.InvariantCulture)}" : "")}, which the facts do not say. Say of a line only what its own facts say: no state, work, cause or condition that is not there.";
            }
        }

        return null;
    }

    /// <summary>Why a sentence may not say that all is well, or null.</summary>
    private static string? Cleared(Parsed parsed, Facts facts)
    {
        var words = parsed.Words;
        var start = 0;

        while (start < words.Count)
        {
            var end = words.FindIndex(start, w => w is "." or "!" or "?");
            end = end < 0 ? words.Count : end;
            var plain = words[start..end].Where(w => !Marks.Contains(w)).ToList();
            var text = " " + string.Join(' ', plain) + " ";

            foreach (var compared in ComparedWithNormal)
            {
                text = text.Replace($" {compared} ", " " + new string('_', compared.Length) + " ", StringComparison.Ordinal);
            }

            foreach (var phrase in AllClear)
            {
                var at = text.IndexOf($" {phrase} ", StringComparison.Ordinal);

                if (at < 0)
                {
                    continue;
                }

                // "Not running normally" says the opposite. A "not" anywhere else in the sentence changes nothing
                var before = text[..at].Split(' ', StringSplitOptions.RemoveEmptyEntries);

                if (before.Length > 0 && Negations.Contains(before[^1]) && !phrase.StartsWith("no ", StringComparison.Ordinal) && !phrase.StartsWith("nothing", StringComparison.Ordinal))
                {
                    // Its words are not read again as a shorter phrase
                    text = text[..(at + 1)] + new string('_', phrase.Length) + text[(at + 1 + phrase.Length)..];
                    continue;
                }

                var named = parsed.Figures.Where(f => f.IsLine && f.At >= start && f.At < end).Select(f => (int)f.Value).Distinct().ToList();
                var about = named.Count > 0 ? named : [.. facts.Lines.Where(l => l > 0)];

                // The line's own words may say it: "back to normal" is in the log of a finding that ended so
                if (about.Count > 0 && about.All(l => Has(facts.Told.GetValueOrDefault(l, ""), phrase)))
                {
                    continue;
                }

                if (about.FirstOrDefault(facts.Troubled.Contains) is var troubled and > 0)
                {
                    return $"It says \"{phrase}\", and line {troubled.ToString(CultureInfo.InvariantCulture)} has an open finding, stands or is still being learnt. Say what the readings show, and never that all is well.";
                }
            }

            start = end + 1;
        }

        return null;
    }

    private static string Show(Figure figure) => figure.Value.ToString("F" + figure.Decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    // A capital word that is not one a sentence about a plant begins with or names: a line, a probe's letter, a sensor, or a plain opening
    [GeneratedRegex(@"(?<![A-Za-z'])(?!(?:Everything|Everybody|Everyone|Right|Currently|Overall|Across|Among|Out|Up|Down|To|Is|Are|Was|Were|Has|Have|Had|Does|Do|Did|Can|Will|Would|Yes|Line|Lines|A|B|I|On|At|The|An|It|Its|In|Since|After|Before|While|Both|Probe|Probes|Dryer|Spindle|Hydraulic|Hydraulics|Coolant|Filter|Motor|Front|Rear|Reject|Rejects|Vibration|Pressure|Power|Speed|Flow|Nothing|No|Nobody|None|There|This|That|These|Those|Two|Three|One|Four|Five|Six|All|Every|Each|Somebody|Someone|Then|Still|Also|Of|For|From|With|Findings|Finding|Shift|During|Earlier|Later|Bearing|Temperature|Readings|Reading|Detectors|Code|What|When|Where|Which|Meanwhile|However|And|But|So|Yes|Not|Only|Just|About|Around|Over|Under|Within|Until|By|As|If|Because|Although|Once|Now|Here|Its|Their|They|Neither|Either|Most|Some|Any|Another|Other|Line's|Quiet|Looked|Ended|Back|Found|Half)\b)[A-Z][A-Za-z']+")]
    private static partial Regex Names();

    /// <summary>One line, plain spaces, no marks a model likes to add around its answer.</summary>
    public static string Tidy(string? text)
    {
        var tidy = Regex.Replace(text ?? "", @"\s+", " ").Trim().Trim('"', '\u201c', '\u201d', '\'').Replace('\u2019', '\'').Replace("\u2014", ", ").Replace("\u2013", "-");
        return tidy.Length > 600 ? Whole(tidy, 600) : tidy;
    }

    /// <summary>The beginning of a text, cut between two characters and never inside one that takes two places, as most emoji do.</summary>
    public static string Whole(string text, int most) => text.Length <= most ? text : text[..(char.IsHighSurrogate(text[most - 1]) ? most - 1 : most)];
}
