/// <summary>The courtroom of cardboard and felt, drawn in the browser by frontend-node/src/lib/smallclaims.</summary>
public static class CourtNodes
{
    /// <param name="Sign">What hangs over the bench: the name of the case.</param>
    /// <param name="Speaker">The key of who has the floor: "judge", "puff", "sly", "sock", "mitten", "claim" or "defence".</param>
    /// <param name="Label">The name over the words.</param>
    /// <param name="Waiting">Whom the court waits for: "claim", "defence", "jury" or nothing.</param>
    /// <param name="Jury">One juror a line: the name, a tab, "p" for a puppet or "f" for a friend, a tab, and for the vote "c" or "d" once the verdict is in, "v" for a vote that is still secret, or "-" for none.</param>
    /// <param name="Left">Seconds left of the open step, or -1 when no clock runs.</param>
    /// <param name="Typed">How many lines the reporter has typed. One more makes her type.</param>
    /// <param name="Exhibit">A photo as a data address, or nothing.</param>
    public sealed record Court(
        string Phase, string Sign, string Speaker, string Label, string Words, bool IsSpeaking, string Waiting,
        string Claim, bool IsClaimPuppet, string Defence, bool IsDefencePuppet, string Jury,
        double Left, int Seconds, int Typed, string Stamp, bool IsGood, int Beat, string Exhibit, int ExhibitNumber, bool HasSound, int Winner);

    public static void Courtroom(this UIView view, Court court, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "courtroom",
            new Dictionary<string, object?>
            {
                ["phase"] = court.Phase,
                ["sign"] = court.Sign,
                ["speaker"] = court.Speaker,
                ["label"] = court.Label,
                ["words"] = court.Words,
                ["speaking"] = court.IsSpeaking,
                ["waiting"] = court.Waiting,
                ["claim"] = court.Claim,
                ["claimPuppet"] = court.IsClaimPuppet,
                ["defence"] = court.Defence,
                ["defencePuppet"] = court.IsDefencePuppet,
                ["jury"] = court.Jury,
                ["left"] = court.Left,
                ["seconds"] = court.Seconds,
                ["typed"] = court.Typed,
                ["stamp"] = court.Stamp,
                ["good"] = court.IsGood,
                ["beat"] = court.Beat,
                ["exhibit"] = court.Exhibit,
                ["exhibitNumber"] = court.ExhibitNumber,
                ["sound"] = court.HasSound,
                ["winner"] = court.Winner,
            },
            file: file,
            line: lineNumber);
}
