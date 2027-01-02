using Planet.Feeds;
namespace Planet.Voice;

public enum VoiceIntent
{
    // Nothing actionable was said — room noise, a half sentence, a name being read off the screen.
    None,
    ZoomIn,
    ZoomOut,
    Pan,
    GoToPlace,
    FocusBriefing,
    NextBriefing,
    PreviousBriefing,
    SetLayer,

    SetTime,
    SetFocus,
    Answer,

    // A question about the world the wall does not already have on screen. Distinct from Answer
    // because it is not allowed to be answered from memory: the wall goes and reads first.
    Research,
    ListWatchlist,
    HoldAmbient,
    ResumeAmbient,
    Quiet,
}

// A spoken instruction after it has been understood and checked. Everything the model was allowed to
// choose has been validated by the time a value reaches here — an unparseable intent is None, and a
// place the model invented coordinates for has been overridden by the gazetteer where we have one.
public sealed record VoiceCommand
{
    public required VoiceIntent Intent { get; init; }

    public VoiceMagnitude Magnitude { get; init; } = VoiceMagnitude.Normal;

    public PanDirection Direction { get; init; } = PanDirection.None;

    public string? Place { get; init; }

    public double? Latitude { get; init; }

    public double? Longitude { get; init; }

    public double? SpanKilometres { get; init; }

    public string? LayerQuery { get; init; }

    // The layer is to be taken away rather than shown.
    public bool Off { get; init; }

    public int? DaysBack { get; init; }

    public string? BriefingQuery { get; init; }

    // What the room asked the wall to watch, and optionally a named topic within it.
    public WatchFocus Focus { get; init; } = WatchFocus.Everything;

    public string? Topic { get; init; }

    // What to say out loud. Set for Answer, and for anything else the model wanted to acknowledge;
    // an empty reply means the camera move speaks for itself.
    public string? Reply { get; init; }

    public static VoiceCommand Nothing { get; } = new() { Intent = VoiceIntent.None };
}

// The shape the model fills in. Strings rather than enums throughout: a model that invents an enum
// member produces a schema violation and loses the whole turn, where an unrecognised string just
// falls through to None and the wall says it did not catch that.
public sealed class VoiceCommandDraft
{
    public string Intent { get; set; } = "";

    public string Magnitude { get; set; } = "";

    public string Direction { get; set; } = "";

    public string Place { get; set; } = "";

    public double Latitude { get; set; }

    public double Longitude { get; set; }

    public double SpanKilometres { get; set; }

    public string Layer { get; set; } = "";

    public bool Off { get; set; }

    public int DaysBack { get; set; }

    public string Briefing { get; set; } = "";

    public string Focus { get; set; } = "";

    public string Topic { get; set; } = "";

    public string Reply { get; set; } = "";
}
