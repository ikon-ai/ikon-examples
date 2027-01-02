public sealed class PartData
{
    [JsonPropertyName("part")]
    public string Part { get; set; } = "";
}

/// <summary>The machine and the agent's hand, drawn in the browser by frontend-node/src/lib/machine.</summary>
public static class MachineNode
{
    /// <param name="hand">Where the agent's hand is, or null when it isn't on the page.</param>
    /// <param name="ringing">The agent is ringing, so the page plays the ringing sound.</param>
    public static void CoffeeMachine(this UIView view, Machine machine, Happening happening, Hand? hand, bool ringing, Func<Part, Task> onPress, string[]? style = null, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "coffee-machine",
            new Dictionary<string, object?>
            {
                ["machine"] = JsonSerializer.Serialize(new
                {
                    display = machine.Display,
                    on = machine.IsOn,
                    heating = machine.IsHeating,
                    lid = machine.IsLidOpen,
                    stone = machine.HasStone,
                    tankOut = machine.IsTankOut,
                    tankCrooked = machine.IsTankCrooked,
                    steam = machine.IsSteamOpen,
                    handleOut = machine.IsHandleOut,
                    cup = machine.IsCupFull,
                }),
                ["effect"] = happening.Effect,
                ["effectBeat"] = happening.Beat,
                ["hand"] = hand?.Part.ToString().ToLowerInvariant() ?? "",
                ["handPresses"] = hand?.IsPressing ?? false,
                ["handBeat"] = hand?.Beat ?? 0,
                ["handName"] = Support.Name,
                ["ringing"] = ringing,
                ["label"] = $"An espresso machine. {machine.Look()}",
                ["pressId"] = view.CreateAction<PartData>(args => Enum.TryParse<Part>(args.Value.Part, ignoreCase: true, out var part) ? onPress(part) : Task.CompletedTask),
            },
            style: style,
            file: file,
            line: lineNumber);
}
