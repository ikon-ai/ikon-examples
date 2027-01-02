/// <summary>
/// Decides when Ines answers on a call, from the clock alone: the customer has finished when the line has been quiet for a pause.
/// Ikon.Voice asks a model of another company for this unless it is given a judge (Jev, through OpenRouter), and that model would get
/// every word of the customer and may keep them. This judge runs here and sends nothing anywhere.
/// It cannot tell a pause in the middle of a thought from the end of one, pick a "one moment" to say while the answer is made, or
/// tell a voice in the room from the customer. An answer that began too early is dropped by Ikon.Voice when the customer goes on.
/// </summary>
public sealed class PauseJudge : IFloorJudge
{
    public string Name => "pause";

    public Task<FloorVerdict> JudgeAsync(FloorState state, VoiceLanguage language, CancellationToken ct)
    {
        var isOver = CallRules.IsTurnOver(state.Pending.Length > 0, state.VoiceOnLine, state.Quiet, state.RecognizerSaysDone);
        double turnOver = isOver ? 1 : 0;

        return Task.FromResult(new FloorVerdict(isOver ? FloorAct.Answer : FloorAct.Wait, turnOver, "", Belonging.Unclear, new Dictionary<string, double> { ["turn_over"] = turnOver }, state.Pending));
    }
}
