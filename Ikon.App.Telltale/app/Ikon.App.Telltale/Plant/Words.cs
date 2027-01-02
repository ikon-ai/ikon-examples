/// <summary>The likely causes the shift lead may choose from. It never names one that is not here.</summary>
public static class Causes
{
    private static readonly string[] Dead = ["dead sensor", "broken cable"];
    private static readonly string[] Vibration = ["bearing wear", "worn tool", "loose mount"];
    private static readonly string[] Power = ["bearing wear", "dull tool", "dragging brake"];
    private static readonly string[] Hydraulics = ["leak at a fitting", "worn pump seal", "relief valve passing"];
    private static readonly string[] Coolant = ["clogging filter", "blocked nozzle", "failing coolant pump"];
    private static readonly string[] Dryer = ["drifting probe", "failing heater element", "leaking door seal"];
    private static readonly string[] Quality = ["worn tool", "change in the material"];

    public static readonly IReadOnlyList<string> All = [.. new[] { Dead, Vibration, Power, Hydraulics, Coolant, Dryer, Quality }.SelectMany(c => c).Distinct(StringComparer.Ordinal)];

    public static IReadOnlyList<string> Of(Method method, Gauge gauge) => method == Method.FlatLine ? Dead : Plants.Of(gauge).Part switch
    {
        Part.Spindle => gauge == Gauge.Power ? Power : Vibration,
        Part.Hydraulics => Hydraulics,
        Part.Coolant => Coolant,
        Part.Dryer => Dryer,
        _ => Quality,
    };
}

/// <summary>What the shift lead is given to put one finding into words, and what its sentence is then held to.</summary>
/// <param name="Plain">The sentence that code makes. It is said when the model's can't be used, and it is on the page at once.</param>
/// <param name="Sheet">The facts as the model reads them.</param>
/// <param name="Deeds">The buttons it may suggest one of.</param>
/// <param name="Names">The sensor a sentence about it has to name: the finding's own, or at the alarm the one that reached its limit. Null for two probes, which are named as a pair.</param>
public sealed record Brief(int Finding, int Line, Stage Stage, Gauge Gauge, Method Method, string Plain, string Sheet, Ground.Facts Facts, IReadOnlyList<string> Causes, IReadOnlyList<Deed> Deeds, Gauge? Names);

/// <summary>Every sentence the app makes without a model, and what a model is told and held to.</summary>
public static class Words
{
    public static string Num(double value, int decimals = 0) => Math.Round(value, decimals, MidpointRounding.AwayFromZero).ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    public static string Clock(int second)
    {
        var shift = Math.Max(0, second - Schedule.PreRollSeconds);
        return $"{(shift / 60).ToString("00", CultureInfo.InvariantCulture)}:{(shift % 60).ToString("00", CultureInfo.InvariantCulture)}";
    }

    /// <summary>A stretch of time as it is said: seconds to the nearest five below a minute and a half, whole minutes above.</summary>
    public static (int Count, string Unit) Span(int seconds)
    {
        if (seconds < 90)
        {
            var rounded = Math.Max(5, (int)Math.Round(seconds / 5.0, MidpointRounding.AwayFromZero) * 5);
            return (rounded, "seconds");
        }

        var minutes = (int)Math.Round(seconds / 60.0, MidpointRounding.AwayFromZero);
        return (minutes, minutes == 1 ? "minute" : "minutes");
    }

    private static string Said((int Count, string Unit) span) => $"{span.Count.ToString(CultureInfo.InvariantCulture)} {span.Unit}";

    public static string DeedName(Deed deed) => deed switch
    {
        Deed.Slow => "Slow the line",
        Deed.FullSpeed => "Full speed",
        Deed.Look => "Send someone to look",
        _ => "Stop the line",
    };

    private static string DeedKey(Deed deed) => deed.ToString().ToLowerInvariant();

    public static Deed? DeedOf(string? key) => Enum.GetValues<Deed>().Cast<Deed?>().FirstOrDefault(d => string.Equals(DeedKey(d!.Value), key?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The buttons the shift lead may suggest for a finding. Stopping a line is only ever suggested, and a person confirms it on the page.</summary>
    public static IReadOnlyList<Deed> DeedsFor(Finding finding) => finding.Method == Method.FlatLine ? [Deed.Look]
        : finding.Stage == Stage.Early ? [Deed.Look, Deed.Slow]
        : finding.Stage == Stage.Rising ? [Deed.Slow, Deed.Look, Deed.Stop]
        : [];

    public static string MethodName(Method method) => method switch
    {
        Method.FlatLine => "it stands still",
        Method.Relation => "it left what line speed says it should be",
        Method.Rate => "it moves faster than it wanders",
        Method.Twin => "two probes of the same thing disagree",
        Method.Baseline => "it left its own recent level",
        _ => "it is past its alarm limit",
    };

    private static string TimeUnit(string unit) => unit.StartsWith("minute", StringComparison.Ordinal) ? "minutes" : "seconds";

    /// <summary>Everything about a finding that may be said now, with the figures rounded as they will be said, each with what it is a figure of.</summary>
    /// <param name="state">The state of the finding's line, when the sentence may speak of it.</param>
    public static Brief Brief(Finding finding, int second, Watch.LineState? state = null)
    {
        var sensor = Plants.Of(finding.Gauge);
        var line = finding.Line + 1;
        var part = Plants.PartName(finding.Part);
        var lasted = Span(Math.Max(5, second - finding.From));
        var facts = new Ground.Facts();
        var sheet = new StringBuilder();
        Gauge? names = finding.Gauge;
        string plain;

        void Fact(string text)
        {
            sheet.Append(text).Append('\n');
            facts.Tell(line, text);
        }

        string Say(double value, Sensor? of = null) => Num(value, (of ?? sensor).Decimals);

        sheet.Append("Line: ").Append(line.ToString(CultureInfo.InvariantCulture)).Append('\n');
        facts.Name(line, finding.Gauge);
        Fact($"Part: {part}");
        Fact(finding.Method == Method.Twin ? "Sensor: the dryer's two probes, A and B" : $"Sensor: {sensor.Name}");
        Fact($"How it was found: {MethodName(finding.Method)}");

        if (state is { IsStopped: false })
        {
            Fact(state.IsSlowed ? "The line is running slowed" : "The line is running at full speed");
        }

        facts.Add(line, null, Role.Span, lasted.Count, TimeUnit(lasted.Unit));
        var toLimit = finding.ToLimit is { } left ? Span(left) : ((int Count, string Unit)?)null;

        switch (finding.Method)
        {
            case Method.FlatLine:
                plain = $"Line {line}: {sensor.Name} has read exactly {Say(finding.Now)} {sensor.UnitSpoken} for {Said(lasted)}, without the small movement a live sensor has.";
                Fact($"It has read exactly {Say(finding.Now)} {sensor.UnitSpoken} for {Said(lasted)}, without the small movement a live sensor always has");
                facts.Add(line, finding.Gauge, Role.Reading, Shown(finding.Now, sensor), sensor.UnitSpoken).Move(line, finding.Gauge, Ground.Moved.Steady);
                break;
            case Method.Twin:
                // Only how far apart they are. What each of them reads is left out, because that would say which reads more, and the readings can't say which is right
                var gap = Math.Abs(finding.Gap);
                plain = $"Line {line}, dryer: probes A and B are {Num(gap, 1)} degrees apart after {Said(lasted)}, and they measure the same air.";
                Fact($"Dryer probes A and B measure the same air and are now {Num(gap, 1)} degrees apart. The gap opened over the last {Said(lasted)}");
                facts.Add(line, Gauge.DryerA, Role.Gap, Shown(gap, 1), "degrees").Name(line, Gauge.DryerA, Gauge.DryerB);
                facts.IsPair = true;
                names = null;
                break;
            case Method.Rate:
                var perMinute = Math.Abs(finding.Rate) * 60;
                var isMoving = Shown(perMinute, sensor) > 0;
                var way = isMoving ? Math.Sign(finding.Rate) : Math.Sign(finding.Change);
                var verb = way > 0 ? "rising" : "falling";
                var moved = way > 0 ? "gained" : "lost";

                // A reading that has stopped moving is said by how far it has gone, and not as "falling 0.0 bar a minute"
                plain = isMoving
                    ? $"Line {line}, {part}: {sensor.Name} is {verb} {Say(perMinute)} {sensor.UnitSpoken} a minute, now {Say(finding.Now)}."
                    : $"Line {line}, {part}: {sensor.Name} has {moved} {Say(Math.Abs(finding.Change))} {sensor.UnitSpoken} in {Said(lasted)}, now {Say(finding.Now)}.";

                if (isMoving)
                {
                    Fact($"It is {verb} by {Say(perMinute)} {sensor.UnitSpoken} a minute");
                    facts.Add(line, finding.Gauge, Role.Rate, Shown(perMinute, sensor), sensor.UnitSpoken + " a minute");
                }

                Fact($"It reads {Say(finding.Now)} {sensor.UnitSpoken} now");
                Fact($"It was {Say(finding.Normal)} {sensor.UnitSpoken} {Said(lasted)} ago, so it has {moved} {Say(Math.Abs(finding.Change))}");
                facts.Add(line, finding.Gauge, Role.Reading, Shown(finding.Now, sensor), sensor.UnitSpoken).Add(line, finding.Gauge, Role.Normal, Shown(finding.Normal, sensor), sensor.UnitSpoken)
                    .Add(line, finding.Gauge, Role.Change, Shown(Math.Abs(finding.Change), sensor), sensor.UnitSpoken).Move(line, finding.Gauge, way > 0 ? Ground.Moved.Up : Ground.Moved.Down);
                break;
            case Method.Limit:
                plain = $"Line {line}: {sensor.Name} is past its alarm limit at {Say(finding.Now)} {sensor.UnitSpoken}.";
                Fact($"It reads {Say(finding.Now)} {sensor.UnitSpoken}, past its alarm limit");
                facts.Add(line, finding.Gauge, Role.Reading, Shown(finding.Now, sensor), sensor.UnitSpoken);
                break;
            default:
                var change = finding.IsHeld ? finding.LastPercent : finding.Percent;
                var percent = Math.Round(Math.Abs(change), MidpointRounding.AwayFromZero);
                var up = change > 0;

                // Under half a percent is not "1 percent"
                var size = percent >= 1 ? $"{Num(percent)} percent" : "by a fraction of a percent";
                facts.Move(line, finding.Gauge, up ? Ground.Moved.Up : Ground.Moved.Down);

                if (percent >= 1)
                {
                    facts.Add(line, finding.Gauge, Role.Percent, percent, "percent");
                }

                facts.Add(line, finding.Gauge, Role.Reading, Shown(finding.Now, sensor), sensor.UnitSpoken);

                if (finding.IsHeld)
                {
                    // The line runs at another speed now, and nobody has measured what is normal there. The last figure that could be measured is said as what it was
                    plain = $"Line {line}, {part}: {sensor.Name} reads {Say(finding.Now)} {sensor.UnitSpoken} now, and was {(up ? "up" : "down")} {size} before the line changed speed.";
                    Fact($"It was {(up ? "up" : "down")} {size} before the line changed speed");
                    Fact($"It reads {Say(finding.Now)} {sensor.UnitSpoken} now");
                    Fact("Line speed has changed since it was found. What is normal at the new speed has not been measured, so nothing can be said about how far the reading is from normal now");
                    facts.Move(line, Gauge.Speed, Ground.Moved.Changed);
                    break;
                }

                var steady = finding.Method == Method.Relation && finding.IsSpeedSteady ? " while line speed is steady" : "";
                plain = $"Line {line}, {part}: {sensor.Name} is {(up ? "up" : "down")} {size} in {Said(lasted)}{steady}.";
                Fact($"It is {(up ? "up" : "down")} {size} over the last {Said(lasted)}");
                Fact($"It reads {Say(finding.Now)} {sensor.UnitSpoken} now. {(finding.Method == Method.Relation ? "Its normal at this line speed is" : "Its level before was")} {Say(finding.Expected)}");
                facts.Add(line, finding.Gauge, Role.Normal, Shown(finding.Expected, sensor), sensor.UnitSpoken);

                if (finding.Method == Method.Relation && finding.HasSpeed)
                {
                    Fact(finding.IsSpeedSteady ? "Line speed is steady, so speed does not explain it" : "Line speed has changed a little since it was found");
                    facts.Move(line, Gauge.Speed, finding.IsSpeedSteady ? Ground.Moved.Steady : Ground.Moved.Changed);
                }

                break;
        }

        // The alarm limit that the finding's sensor is heading for, and that of the sensor which is nearest to its own
        if (finding.Method == Method.Twin)
        {
            // Of the pair, not of either probe: which of them is heading for a limit would say which of them moved
            if (sensor is { AlarmLow: { } coldest, AlarmHigh: { } hottest })
            {
                Fact($"The dryer's alarm limits are {Say(coldest)} and {Say(hottest)} degrees");
                facts.Add(line, Gauge.DryerA, Role.Limit, Shown(coldest, sensor), "degrees").Add(line, Gauge.DryerA, Role.Limit, Shown(hottest, sensor), "degrees")
                    .Add(line, Gauge.DryerB, Role.Limit, Shown(coldest, sensor), "degrees").Add(line, Gauge.DryerB, Role.Limit, Shown(hottest, sensor), "degrees");
            }
        }
        else if (finding.Method is not (Method.FlatLine or Method.Limit))
        {
            foreach (var gauge in new[] { finding.Gauge, finding.NearLimit ?? finding.Gauge }.Distinct())
            {
                var other = Plants.Of(gauge);
                var now = gauge == finding.Gauge ? finding.Now : finding.Also.FirstOrDefault(a => a.Gauge == gauge)?.Now ?? double.NaN;
                var heading = gauge == finding.Gauge ? finding.Rate : 0;

                // With a limit on either side: the one the reading moves towards, or else the one it is nearer to
                var hard = other is { AlarmLow: { } low, AlarmHigh: { } high } ? heading > 0 ? high : heading < 0 ? low : Math.Abs(now - low) < Math.Abs(now - high) ? low : high : other.AlarmHigh ?? other.AlarmLow;

                if (hard is { } limit)
                {
                    Fact($"The alarm limit of {other.Name} is {Say(limit, other)} {other.UnitSpoken}");
                    facts.Add(line, gauge, Role.Limit, Shown(limit, other), other.UnitSpoken);
                }
            }
        }

        if (toLimit is { } away && finding.NearLimit is { } nearest && finding.Method != Method.FlatLine)
        {
            Fact($"{(finding.Method == Method.Twin ? "The dryer" : Capital(Plants.Of(nearest).Name))} is about {Said(away)} from {(finding.Method == Method.Twin ? "an" : "its")} alarm limit if it goes on like this");
            facts.Add(line, null, Role.ToLimit, away.Count, TimeUnit(away.Unit));
        }

        if (finding.Stage == Stage.Rising && finding.Method != Method.FlatLine)
        {
            var share = Math.Round(Watch.Share(finding) * 100, MidpointRounding.AwayFromZero);
            var near = finding.NearLimit ?? finding.Gauge;
            plain = (finding.Method == Method.Twin ? plain.Replace(", and they measure the same air", "", StringComparison.Ordinal) : plain).TrimEnd('.') + (toLimit is not { } soon ? finding.Method == Method.Twin ? ", and the dryer is past half-way to an alarm limit." : ", and more than half-way to its alarm limit."
                : finding.Method == Method.Twin ? $", and the dryer is about {Said(soon)} from an alarm limit."
                : near == finding.Gauge ? $", about {Said(soon)} from its alarm limit."
                : $", and {Plants.Of(near).Name} is about {Said(soon)} from its alarm limit.");
            Fact($"It has gone {Num(share)} percent of the way from normal to its alarm limit, which is more than half-way");
            facts.Add(line, null, Role.Share, share, "percent");
        }

        foreach (var also in finding.Also)
        {
            var other = Plants.Of(also.Gauge);
            var change = also.Now - also.Normal;

            // Only a sensor whose reading can be held against its normal: not one whose normal is of another line speed
            if (also.IsComparable && Shown(Math.Abs(change), other) > 0)
            {
                Fact($"Also on this line: {other.Name} is {(change > 0 ? "up" : "down")} {Num(Math.Abs(change), other.Decimals)} {other.UnitSpoken}");
                facts.Add(line, also.Gauge, Role.Change, Shown(Math.Abs(change), other), other.UnitSpoken).Move(line, also.Gauge, change > 0 ? Ground.Moved.Up : Ground.Moved.Down);
            }
        }

        if (finding.Stage == Stage.Alarm)
        {
            // The sensor whose limit was reached, which is the one that trips the line. It need not be the one the finding was found on
            var tripped = Plants.Of(finding.AtLimit ?? finding.Gauge);
            var reached = finding.AtLimit != null ? finding.LimitReached : tripped.AlarmHigh ?? tripped.AlarmLow ?? finding.Now;
            plain = $"Line {line}: {tripped.Name} has reached its alarm limit of {Say(reached, tripped)} {tripped.UnitSpoken}.";
            Fact($"{Capital(tripped.Name)} has reached its alarm limit of {Say(reached, tripped)} {tripped.UnitSpoken}");
            facts.Add(line, tripped.Gauge, Role.Limit, Shown(reached, tripped), tripped.UnitSpoken);
            names = tripped.Gauge;
        }

        var causes = Causes.Of(finding.Method, finding.Gauge);
        var deeds = DeedsFor(finding);
        sheet.Append("Possible causes: ").Append(string.Join("; ", causes.Select((c, i) => $"{i.ToString(CultureInfo.InvariantCulture)} = {c}"))).Append('\n');
        sheet.Append("Buttons on the wall: ").Append(deeds.Count == 0 ? "none" : string.Join(", ", deeds.Select(DeedKey))).Append('\n');
        facts.Troubled.Add(line);

        return new Brief(finding.Id, line, finding.Stage, finding.Gauge, finding.Method, plain, sheet.ToString(), facts, causes, deeds, names);
    }

    private static double Shown(double value, Sensor sensor) => Shown(value, sensor.Decimals);

    private static double Shown(double value, int decimals) => Math.Round(value, decimals, MidpointRounding.AwayFromZero);

    private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>Why the shift lead's sentence about a finding may not be said, or null. The cause is shown from the list beside the sentence, so the sentence itself names none.</summary>
    public static string? WhyNotSay(string sentence, Brief brief) => Ground.WhyNot(sentence, brief.Facts, brief.Names);

    public const string Voice =
        """
        You are the voice of the shift lead on the wall screen of a factory. Code watches the sensors and has found something. You put that one finding into one calm sentence that is said aloud to the people on the floor.

        The sentence:
        - is one short sentence of at most 22 words, in plain spoken English, with no greeting and no alarm in its tone;
        - begins with the line, like "Line 2, spindle: ..." or "On line 2, ...", and names the sensor by the name the facts give;
        - says what the reading did, with one or two figures taken exactly from the facts, each with its unit as words ("percent", "degrees", "bar a minute") and each said as what the facts give it for: a reading as a reading, a limit as a limit, a time as that time;
        - may say what does not explain it, when the facts say so ("while line speed is steady");
        - says that a sensor moved only when the facts say so, and says nothing of the line's state that the facts do not say;
        - names no cause, gives no advice and no instruction of any kind ("stop", "check", "call"), and never says that anything is safe, fine or normal;
        - of two probes that disagree, says only how far apart they are, never which reads more or which is right.

        Then choose the likeliest cause by its number from the list in the facts, and one button from the list in the facts, or "none". Choose "stop" only when the reading is close to its alarm limit.

        The facts are measurements made by code. Use nothing that is not in them.
        """;

    public static string VoiceFor(Brief brief, string? refused) =>
        $"""
        Facts:
        {brief.Sheet}
        {(refused == null ? "" : $"Your last sentence was not used. {refused} Write it again.")}
        """;

    /// <summary>The sentence of one line of the log, without its time and line.</summary>
    /// <param name="who">The name to show for whoever did it. "An operator" where names are not given.</param>
    public static string Entry(Entry entry, string who)
    {
        var sensor = entry.Gauge is { } gauge ? Plants.Of(gauge) : null;
        var name = sensor == null ? "A reading" : char.ToUpperInvariant(sensor.Name[0]) + sensor.Name[1..];
        // Under half a percent is not "1%"
        var percent = Math.Round(Math.Abs(entry.Percent), MidpointRounding.AwayFromZero) >= 1 ? $"{Num(Math.Abs(entry.Percent))}%" : "by a fraction of a percent";
        var way = entry.Change >= 0 ? "up" : "down";
        var lasted = Said(Span(Math.Max(5, entry.Lasted)));

        return entry.What switch
        {
            Happened.Found => entry.Method switch
            {
                Method.FlatLine => $"{name} stands still at {sensor!.Show(entry.Now)} {sensor.Unit}",
                Method.Twin => $"Dryer probes A and B {Num(Math.Abs(entry.Now), 1)} °C apart",
                Method.Rate => $"{name} {(entry.Change >= 0 ? "rising" : "falling")}, {sensor!.Show(entry.Now)} {sensor.Unit}",
                Method.Limit => $"{name} past its alarm limit",
                Method.Relation => $"{name} {way} {percent} against line speed",
                _ => $"{name} {way} {percent}",
            },
            Happened.Rising => entry.Method == Method.Twin ? $"Dryer probes now {Num(Math.Abs(entry.Now), 1)} °C apart, half-way to the limit" : $"{name} half-way to its alarm limit at {sensor!.Show(entry.Now)} {sensor.Unit}",
            Happened.Alarm => $"{name} reached its alarm limit",
            Happened.Acknowledged => $"{who} took it",
            Happened.Looking => $"{who} is looking at it",
            Happened.SentToLook => $"{who} sent someone to look",
            Happened.Did => entry.Deed switch
            {
                Deed.Slow => $"{who} slowed the line",
                Deed.FullSpeed => $"{who} put the line back to full speed",
                _ => $"{who} stopped the line",
            },
            Happened.Plant => entry.Told switch
            {
                Told.Tripped => $"Line tripped: {sensor?.Name ?? "a reading"} at its alarm limit",
                Told.Restarted => "Line restarted",
                Told.Halted => "Line stopped",
                Told.BearingWorn => "Looked: a worn bearing, which needs a stop to change",
                Told.BearingReplaced => "Bearing changed during the stop",
                Told.FilterChanged => $"{How(entry)}: a clogged filter, changed",
                Told.FittingTightened => $"{How(entry)}: a leaking fitting, tightened",
                Told.ProbeReplaced => $"{How(entry)}: dryer probe A had drifted, changed",
                Told.SensorReplaced => $"{How(entry)}: the {sensor?.Name ?? "sensor"} sensor was dead, changed",
                _ => "Looked: nothing found",
            },
            _ => entry.Ending switch
            {
                Ending.Cleared when entry.Method == Method.FlatLine => $"Moves again by itself after {lasted}",
                Ending.Fixed when entry.Method == Method.FlatLine => $"Moves again after {lasted}",
                Ending.Stopped when entry.Method == Method.FlatLine => $"Moves again after {lasted}, during the stop",
                Ending.Cleared => $"Back to normal by itself after {lasted}",
                Ending.Fixed => $"Back to normal after {lasted}",
                Ending.Stopped => $"Ended after {lasted}: the line was stopped",
                Ending.Tripped => $"Ended at the alarm limit after {lasted}",
                _ => $"Still open at handover after {lasted}",
            },
        };
    }

    private static string How(Entry entry) => entry.DuringStop ? "During the stop" : "Looked";

    /// <summary>Units as they are spoken, in a line of the log that a model reads or a sentence is held to.</summary>
    public static string Spoken(string text) => text.Replace("%", " percent").Replace("°C", "degrees").Replace("mm/s", "millimetres a second").Replace("L/min", "litres a minute").Replace("kW", "kilowatts").Replace("/min", " parts a minute");

    /// <summary>A line of the log as the handover note's writer reads it: with its time and line, and without anybody's name.</summary>
    public static string LogLine(Entry entry) => $"{Clock(entry.Second)} Line {(entry.Line + 1).ToString(CultureInfo.InvariantCulture)}: {Entry(entry, "An operator")}";

    /// <summary>What a line of the log lets a sentence say about its line: its words, its time, and each figure in it with what it is a figure of.</summary>
    /// <param name="isShown">The line is before whoever writes the sentence, so its figures and its time may be stated. Its words count for the line either way.</param>
    public static void Hold(Ground.Facts facts, Entry entry, bool isShown = true)
    {
        var line = entry.Line + 1;
        facts.Tell(line, Spoken(Entry(entry, "An operator")));

        if (!isShown)
        {
            return;
        }

        facts.Clock(line, Clock(entry.Second));

        if (entry.What == Happened.Ended)
        {
            var lasted = Span(Math.Max(5, entry.Lasted));
            facts.Add(line, null, Role.Span, lasted.Count, TimeUnit(lasted.Unit));
        }

        // What was found on a look names parts by words that are also sensors' names
        if (entry.Told is Told.BearingWorn or Told.BearingReplaced)
        {
            facts.Name(line, Gauge.BearingFront, Gauge.BearingRear);
        }

        if (entry.Told == Told.FilterChanged)
        {
            facts.Name(line, Gauge.FilterDrop);
        }

        if (entry.Told == Told.ProbeReplaced)
        {
            facts.Name(line, Gauge.DryerA, Gauge.DryerB);
        }

        if (entry.Gauge is not { } gauge)
        {
            return;
        }

        var sensor = Plants.Of(gauge);
        var isFigured = entry.What is Happened.Found or Happened.Rising;
        facts.Name(line, gauge);

        // A figure of the log is of a moment that has passed, so it may be said as what was read then
        void Read(double value)
        {
            facts.Add(line, gauge, Role.Reading, Shown(value, sensor), sensor.UnitSpoken).Add(line, gauge, Role.Normal, Shown(value, sensor), sensor.UnitSpoken);
        }

        switch (entry.Method)
        {
            case Method.Twin when isFigured:
                facts.Add(line, Gauge.DryerA, Role.Gap, Shown(Math.Abs(entry.Now), 1), "degrees").Name(line, Gauge.DryerA, Gauge.DryerB);
                break;
            case Method.FlatLine when entry.What == Happened.Found:
                Read(entry.Now);
                facts.Move(line, gauge, Ground.Moved.Steady);
                break;
            case Method.Rate when isFigured:
                Read(entry.Now);
                facts.Move(line, gauge, entry.Change >= 0 ? Ground.Moved.Up : Ground.Moved.Down);
                break;
            case Method.Relation or Method.Baseline when entry.What == Happened.Found:
                if (Math.Round(Math.Abs(entry.Percent), MidpointRounding.AwayFromZero) >= 1)
                {
                    facts.Add(line, gauge, Role.Percent, Math.Round(Math.Abs(entry.Percent), MidpointRounding.AwayFromZero), "percent");
                }

                facts.Move(line, gauge, entry.Change >= 0 ? Ground.Moved.Up : Ground.Moved.Down);

                if (entry.Method == Method.Relation)
                {
                    facts.Name(line, Gauge.Speed);
                }

                break;
            case Method.Relation or Method.Baseline when entry.What == Happened.Rising:
                Read(entry.Now);
                break;
        }
    }
}
