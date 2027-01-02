/// <summary>The parts of the machine that a hand can reach.</summary>
public enum Part
{
    Power,
    Lid,
    Stone,
    Tank,
    Handle,
    Steam,
    Brew,
    Cup,
}

/// <summary>The faults that the machine can come with.</summary>
public enum Trouble
{
    Stone,
    Dry,
    Cold,
    Pump,
}

/// <summary>A step of a repair: which part it moves, when there is nothing left to do, and how the conversation describes it afterwards.</summary>
public sealed record Step(string Name, Part Part, Func<Machine, bool> IsDone, string Told);

/// <summary>What a press did. The effect names what is seen and heard.</summary>
public sealed record Pressed(Machine Machine, string What, string Effect);

/// <summary>
/// The coffee machine: what is wrong with it, what its display says and what every press does. It knows nothing of people or AI,
/// so whoever presses, the person or the support agent, gets the same result.
/// </summary>
public sealed record Machine
{
    public bool IsOn { get; init; } = true;
    public bool IsHeating { get; init; }
    public bool IsLidOpen { get; init; }
    public bool HasStone { get; init; }
    public bool IsTankOut { get; init; }
    public bool IsTankCrooked { get; init; }
    public bool HasAir { get; init; }
    public bool IsSteamOpen { get; init; }
    public bool IsPumpBroken { get; init; }
    public bool IsHandleOut { get; init; }
    public bool IsCupFull { get; init; }

    /// <summary>The machine has made a good coffee since it broke, which shows that it is repaired.</summary>
    public bool IsWell { get; init; }

    public static Machine With(Trouble trouble) => trouble switch
    {
        Trouble.Stone => new Machine { HasStone = true },
        Trouble.Dry => new Machine { IsTankCrooked = true, HasAir = true },
        Trouble.Cold => new Machine { IsSteamOpen = true },
        _ => new Machine { IsPumpBroken = true },
    };

    public string Display =>
        !IsOn ? "" :
        IsTankOut || IsTankCrooked ? "E1" :
        HasStone ? "E4" :
        IsPumpBroken ? "E7" :
        IsHeating ? "HEAT" :
        IsSteamOpen && !HasAir ? "LO" :
        HasAir ? "E2" :
        "READY";

    /// <summary>The machine when it has had time to get hot.</summary>
    public Machine Warm() => this with { IsHeating = false };

    public Pressed Press(Part part) => part switch
    {
        Part.Power when IsOn => new(this with { IsOn = false, IsHeating = false }, "It switched off.", "off"),
        Part.Power => new(this with { IsOn = true, IsHeating = true }, "It switched on and is warming up.", "on"),
        Part.Lid when IsOn => new(this, "The lid of the beans is locked while the machine is on.", "locked"),
        Part.Lid when IsLidOpen => new(this with { IsLidOpen = false }, "The lid of the beans closed.", "clunk"),
        Part.Lid => new(this with { IsLidOpen = true }, HasStone ? "The lid of the beans opened. There is a small grey stone among the beans." : "The lid of the beans opened. There is nothing but beans.", "clunk"),
        Part.Stone when !HasStone => new(this, "There is no stone.", "nothing"),
        Part.Stone when !IsLidOpen => new(this, "The lid is in the way.", "locked"),
        Part.Stone => new(this with { HasStone = false }, "The stone came out.", "stone"),
        Part.Tank when IsTankOut => new(this with { IsTankOut = false, IsTankCrooked = false }, "The water tank went down and clicked into place.", "click"),
        Part.Tank => new(this with { IsTankOut = true }, "The water tank lifted out.", "lift"),
        Part.Handle when IsHandleOut => new(this with { IsHandleOut = false }, "The coffee handle locked in.", "click"),
        Part.Handle => new(this with { IsHandleOut = true }, "The coffee handle came out.", "clunk"),
        Part.Steam => TurnSteam(),
        Part.Cup when IsCupFull => new(this with { IsCupFull = false }, "The coffee was drunk. It was good.", "drink"),
        Part.Cup => new(this, "The cup is empty.", "nothing"),
        _ => MakeCoffee(),
    };

    /// <summary>
    /// The steps as the agent asks for them. The same press switches a part one way and then back, and an AI that has lost its place would switch the machine
    /// off again. A step names what should be true, so asking for the same step again does nothing.
    /// </summary>
    public static readonly IReadOnlyList<Step> Steps =
    [
        new("switch_off", Part.Power, m => !m.IsOn, "switched it off"),
        new("switch_on", Part.Power, m => m.IsOn, "switched it on"),
        new("open_lid", Part.Lid, m => m.IsLidOpen, "opened the lid"),
        new("take_stone_out", Part.Stone, m => !m.HasStone, "took the stone out"),
        new("close_lid", Part.Lid, m => !m.IsLidOpen, "closed the lid"),
        new("lift_tank_out", Part.Tank, m => m.IsTankOut, "lifted the tank out"),
        new("put_tank_back", Part.Tank, m => m is { IsTankOut: false, IsTankCrooked: false }, "put the tank back"),
        new("open_steam", Part.Steam, m => m.IsSteamOpen, "opened the steam knob"),
        new("close_steam", Part.Steam, m => !m.IsSteamOpen, "closed the steam knob"),
        new("put_handle_in", Part.Handle, m => !m.IsHandleOut, "put the handle in"),
        new("empty_cup", Part.Cup, m => !m.IsCupFull, "emptied the cup"),
    ];

    private Pressed TurnSteam()
    {
        if (IsSteamOpen)
        {
            return new(this with { IsSteamOpen = false, IsHeating = IsOn }, IsOn ? "The steam knob closed and the machine is getting hot again." : "The steam knob closed.", "click");
        }

        var open = this with { IsSteamOpen = true };

        // Air in the pipes goes out through the steam pipe, but only when the pump has water to push it with
        return IsOn && HasAir && !IsTankOut && !IsTankCrooked && !IsPumpBroken
            ? new(open with { HasAir = false }, "The steam knob opened. It spat out air, and now steam comes evenly.", "spit")
            : new(open, IsOn ? "The steam knob opened and steam comes out." : "The steam knob opened. Nothing comes, because the machine is off.", IsOn ? "hiss" : "click");
    }

    private Pressed MakeCoffee() => Display switch
    {
        "" => new(this, "Nothing happened. The machine is off.", "nothing"),
        "E4" => new(this, "The grinder screamed and stopped. The display shows E4.", "scream"),
        "E7" => new(this, "It hummed, and no water came. The display shows E7.", "hum"),
        "E2" => new(this, "It coughed out a few drops. The display shows E2.", "cough"),
        "READY" when IsHandleOut => new(this, "Hot water ran into the tray, because the coffee handle is out.", "water"),
        "READY" when IsCupFull => new(this, "The cup is full already.", "locked"),
        "READY" when IsLidOpen => new(this, "It won't grind while the lid is open.", "locked"),
        "READY" => new(this with { IsCupFull = true, IsWell = true }, "It made a hot espresso.", "brew"),
        "LO" => new(this with { IsCupFull = true }, "It made a coffee, but a cold one. The display shows LO.", "brew"),
        "HEAT" => new(this, "It is still warming up.", "locked"),
        var code => new(this, $"It only beeped. The display shows {code}.", "locked"),
    };

    /// <summary>What someone sees who looks at the machine.</summary>
    public string Look() => string.Join(" ", new[]
    {
        IsOn ? $"The machine is on and its display shows {Display}." : "The machine is off and its display is dark.",
        IsLidOpen ? HasStone ? "The lid of the beans is open, and a grey stone lies among the beans." : "The lid of the beans is open." : "The lid of the beans is closed.",
        IsTankOut ? "The water tank is out." : IsTankCrooked ? "The water tank sits crooked." : "The water tank sits straight.",
        IsSteamOpen ? "The steam knob is open." : "The steam knob is closed.",
        IsHandleOut ? "The coffee handle is out." : "The coffee handle is in.",
        IsCupFull ? "There is coffee in the cup." : "The cup is empty.",
        IsWell ? "It has made a good coffee since it broke." : "It has not made a good coffee since it broke.",
    });

    public static string NameOf(Part part) => part switch
    {
        Part.Power => "power button",
        Part.Lid => "bean lid",
        Part.Stone => "stone",
        Part.Tank => "water tank",
        Part.Handle => "coffee handle",
        Part.Steam => "steam knob",
        Part.Brew => "coffee button",
        _ => "cup",
    };
}
