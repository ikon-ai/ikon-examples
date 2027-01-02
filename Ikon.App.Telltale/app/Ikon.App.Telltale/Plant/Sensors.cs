/// <summary>What a sensor measures. Every line has one of each, in this order.</summary>
public enum Gauge
{
    Speed,
    Power,
    BearingFront,
    BearingRear,
    Vibration,
    Pressure,
    FilterDrop,
    CoolantFlow,
    CoolantTemp,
    DryerA,
    DryerB,
    Rejects,
}

/// <summary>The part of a line that a sensor sits on. One thing going wrong shows on the sensors of one part, so they are one finding.</summary>
public enum Part
{
    Spindle,
    Hydraulics,
    Coolant,
    Dryer,
    Quality,
}

/// <summary>How a sensor is watched before it reaches its alarm limit.</summary>
public enum Method
{
    /// <summary>Only for standing still: a sensor that has died reads the same value again and again.</summary>
    FlatLine,

    /// <summary>The reading against what line speed says it should be: they normally move together.</summary>
    Relation,

    /// <summary>How fast the reading moves, against how much it normally wanders.</summary>
    Rate,

    /// <summary>The reading against a second sensor that measures the same thing.</summary>
    Twin,

    /// <summary>The reading against its own recent level.</summary>
    Baseline,

    /// <summary>The reading is past its alarm limit. The other methods are there to find trouble before this one does.</summary>
    Limit,
}

/// <summary>One kind of sensor.</summary>
/// <param name="Name">What the shift lead calls it, in lower case: "spindle vibration".</param>
/// <param name="Short">What a tile on the wall is headed.</param>
/// <param name="Low">The bottom of its chart.</param>
/// <param name="High">The top of its chart.</param>
/// <param name="AlarmLow">The hard alarm limit below which the line trips, if it has one.</param>
/// <param name="AlarmHigh">The hard alarm limit above which the line trips, if it has one.</param>
/// <param name="Decimals">How many decimals a reading is shown and said with.</param>
/// <param name="Watch">How it is watched, besides standing still, which every sensor is watched for.</param>
/// <param name="Twin">The sensor that measures the same thing, for <see cref="Method.Twin"/>.</param>
public sealed record Sensor(Gauge Gauge, Part Part, string Name, string Short, string Unit, string UnitSpoken, float Low, float High, float? AlarmLow, float? AlarmHigh, int Decimals, Method Watch, Gauge? Twin = null)
{
    public string Show(double value) => value.ToString("F" + Decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}

/// <summary>The plant as the app knows it: how many lines, and which sensors each has. A real plant changes this file and <c>Feed.cs</c>. With other lines or sensors, it also changes how many of each <c>store.ts</c> counts on and the sensors' names in <c>Ground.cs</c>.</summary>
public static class Plants
{
    public const int Lines = 3;

    /// <summary>Readings come this many times a second.</summary>
    public const int TicksPerSecond = 4;

    public static readonly IReadOnlyList<Sensor> Sensors =
    [
        new(Gauge.Speed, Part.Spindle, "line speed", "Speed", "/min", "parts a minute", 0, 75, null, null, 1, Method.FlatLine),
        new(Gauge.Power, Part.Spindle, "motor power", "Power", "kW", "kilowatts", 0, 65, null, 60, 1, Method.Relation),
        new(Gauge.BearingFront, Part.Spindle, "front bearing temperature", "Bearing front", "°C", "degrees", 15, 100, null, 95, 1, Method.FlatLine),
        new(Gauge.BearingRear, Part.Spindle, "rear bearing temperature", "Bearing rear", "°C", "degrees", 15, 100, null, 95, 1, Method.FlatLine),
        new(Gauge.Vibration, Part.Spindle, "spindle vibration", "Vibration", "mm/s", "millimetres a second", 0, 8, null, 7.1f, 2, Method.Relation),
        new(Gauge.Pressure, Part.Hydraulics, "hydraulic pressure", "Hydraulics", "bar", "bar", 130, 170, 140, null, 1, Method.Rate),
        new(Gauge.FilterDrop, Part.Coolant, "filter pressure drop", "Filter drop", "bar", "bar", 0, 1.8f, null, 1.5f, 2, Method.Rate),
        new(Gauge.CoolantFlow, Part.Coolant, "coolant flow", "Coolant flow", "L/min", "litres a minute", 20, 46, 28, null, 1, Method.Baseline),
        new(Gauge.CoolantTemp, Part.Coolant, "coolant temperature", "Coolant temp", "°C", "degrees", 18, 38, null, 35, 1, Method.Baseline),
        new(Gauge.DryerA, Part.Dryer, "dryer probe A", "Dryer A", "°C", "degrees", 160, 200, 165, 195, 1, Method.Twin, Gauge.DryerB),
        new(Gauge.DryerB, Part.Dryer, "dryer probe B", "Dryer B", "°C", "degrees", 160, 200, 165, 195, 1, Method.Twin, Gauge.DryerA),
        new(Gauge.Rejects, Part.Quality, "reject rate", "Rejects", "%", "percent", 0, 6, null, 5, 2, Method.Baseline),
    ];

    public const int PerLine = 12;

    public static Sensor Of(Gauge gauge) => Sensors[(int)gauge];

    /// <summary>Where a sensor's reading is in the row of readings that a feed gives for one moment.</summary>
    public static int Index(int line, Gauge gauge) => line * PerLine + (int)gauge;

    public static string PartName(Part part) => part switch
    {
        Part.Spindle => "spindle",
        Part.Hydraulics => "hydraulics",
        Part.Coolant => "coolant",
        Part.Dryer => "dryer",
        _ => "quality",
    };
}
