/// <summary>The parts of the page that the browser draws itself, in frontend-node/src/lib/telltale.</summary>
public static class WallNodes
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }, NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };

    private sealed record SensorMeta(string Key, string Name, string Short, string Unit, float Low, float High, float? AlarmLow, float? AlarmHigh, int Decimals, string Part);

    private sealed record FindingMeta(int Id, int Line, int Gauge, IReadOnlyList<int> Also, string Stage, string Method, int FromTick, int AtTick, double? Expected, double Band, bool IsTaken);

    private sealed record LineMeta(bool IsSlowed, bool IsStopped, bool IsTripped, int StopLeft, int LookLeft, bool IsLearning);

    private static readonly string Sensors = JsonSerializer.Serialize(
        Plants.Sensors.Select(s => new SensorMeta(Answers.Key(s.Gauge), s.Name, s.Short, s.Unit, s.Low, s.High, s.AlarmLow, s.AlarmHigh, s.Decimals, Plants.PartName(s.Part))), Json);

    /// <summary>The wall: every sensor of every line as a trace that runs with the readings, with the sensor of an open finding drawn large.</summary>
    /// <param name="line">The line a narrow page shows, 0 to 2. A wide page shows all of them.</param>
    /// <param name="answer">The chart that the shift lead's answer to this page points at.</param>
    /// <param name="onOpen">Called when the page can receive readings, and again when it was away.</param>
    /// <param name="onPick">A line was pressed.</param>
    public static void Wall(this UIView view, WallView wall, int line, AnswerView? answer, Func<Task> onOpen, Func<int, Task> onPick, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "telltale-wall",
            new Dictionary<string, object?>
            {
                ["sensors"] = Sensors,
                ["shift"] = wall.Shift,
                ["preRoll"] = Schedule.PreRollTicks,
                ["isRecording"] = wall.IsRecording,
                ["line"] = line,
                ["speaking"] = wall.Speaking,
                ["lines"] = JsonSerializer.Serialize(wall.Lines.Select(l => new LineMeta(l.IsSlowed, l.IsStopped, l.IsTripped, l.StopLeft, l.LookLeft, l.IsLearning)), Json),
                ["findings"] = JsonSerializer.Serialize(wall.Findings.Select(f => new FindingMeta(f.Id, f.Line, (int)f.Gauge, [.. f.Also.Select(a => (int)a)], f.Stage.ToString().ToLowerInvariant(), f.Method.ToString().ToLowerInvariant(),
                    f.FromTick, f.AtTick, f.Expected, f.Band, f.TakenBy != null)), Json),
                ["litLine"] = answer is { Text: not null, Line: >= 0 } ? answer.Line : -1,
                ["litGauge"] = answer is { Text: not null, Line: >= 0, Gauge: { } gauge } ? (int)gauge : -1,
                ["openId"] = view.CreateAction<string>(_ => onOpen(), unattended: true),
                ["pickId"] = view.CreateAction<int>(args => onPick(args.Value)),
                ["content"] = Told(wall),
            },
            file: file,
            line: lineNumber);

    /// <summary>The wall in words, for whoever can't see it.</summary>
    private static string Told(WallView wall)
    {
        var text = new StringBuilder(wall.IsRecording ? "A recording of a plant. " : wall.Kind == "Simulation" ? "A simulated plant. " : "A plant. ");

        for (var l = 0; l < wall.Lines.Count; l++)
        {
            var line = wall.Lines[l];
            var open = wall.Findings.Where(f => f.Line == l).ToList();
            text.Append(CultureInfo.InvariantCulture, $"Line {l + 1} {(line.IsTripped ? "tripped" : line.IsStopped ? "stopped" : line.IsSlowed ? "slowed" : "running")}");
            text.Append(open.Count == 0 ? ". " : $": {string.Join(", ", open.Select(f => $"{Plants.Of(f.Gauge).Name} {f.Stage.ToString().ToLowerInvariant()}"))}. ");
        }

        return text.ToString().TrimEnd();
    }

    /// <summary>
    /// A link to a plant, made by the page from its own address, so that a visitor stays on the site they came by. With <paramref name="opensByItself"/> the page also goes there at once,
    /// in place of the address it is at.
    /// </summary>
    /// <param name="room">The plant's id, or empty for the address without a room, which leads to the visitor's own plant.</param>
    public static void Door(this UIView view, string room, string label, bool opensByItself, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "telltale-door",
            new Dictionary<string, object?>
            {
                ["room"] = room,
                ["label"] = label,
                ["auto"] = opensByItself,
                ["content"] = label,
            },
            file: file,
            line: lineNumber);

    /// <summary>Buttons that print the handover note and save it as a text file, and the note as the printer gets it.</summary>
    /// <param name="isRecorded">The shift's readings were played from a recording, and not simulated. The paper and the file say which.</param>
    public static void Export(this UIView view, string title, string note, IReadOnlyList<LogView> rows, bool isRecorded, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "telltale-export",
            new Dictionary<string, object?>
            {
                ["title"] = title,
                ["note"] = note,
                ["source"] = isRecorded
                    ? "This note was written from the log below. The readings were played from a recording that the plant's owner uploaded."
                    : "This note was written from the log below. The readings were simulated: no real plant is behind this note.",
                ["rows"] = string.Join('\n', rows.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.Clock}  Line {r.Line + 1}  {r.Text}"))),
                ["content"] = "Print or save the handover note",
            },
            file: file,
            line: lineNumber);

    /// <summary>A button that saves the readings this page has on its wall as a CSV file, which the upload takes back.</summary>
    public static void SaveReadings(this UIView view, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode("telltale-csv", new Dictionary<string, object?> { ["content"] = "Save the wall's readings as CSV" }, file: file, line: lineNumber);

    /// <summary>The link to this plant, which the page builds from its own address, with a button that copies it.</summary>
    public static void Invite(this UIView view, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode("telltale-invite", new Dictionary<string, object?> { ["content"] = "Copy the link to this wall" }, file: file, line: lineNumber);
}
