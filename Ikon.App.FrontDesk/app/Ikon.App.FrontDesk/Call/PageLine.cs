/// <summary>
/// The page's side of a conversation. The caller may talk, type or do both, and the receptionist hears the two alike.
/// Speech recognition starts only when the microphone does, so a call that is only typed uses none.
/// The phone line of Ikon.Voice only listens here. Everything that is said goes through <see cref="PageVoice"/>.
/// </summary>
public sealed class PageLine(PageCall call, PhoneLine phone, PageVoice voice) : IVoiceLine
{
    private readonly Channel<Heard> _heard = Channel.CreateUnbounded<Heard>();

    public string CallId => phone.CallId;
    public string Peer => phone.Peer;
    public bool Outbound => false;
    public string LastAudio => "";
    public DateTime? LastVoiceUtc => phone.LastVoiceUtc;
    public string Ear => phone.Ear;

    public void Type(string text) => _heard.Writer.TryWrite(new Heard(text, IsFinal: true, EndOfTurn: true));

    public async IAsyncEnumerable<Heard> ListenAsync([EnumeratorCancellation] CancellationToken ct)
    {
        using var over = CancellationTokenSource.CreateLinkedTokenSource(ct, call.Ended);
        var hearing = HearAsync(over.Token);

        while (true)
        {
            try
            {
                await _heard.Reader.WaitToReadAsync(over.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // Hung up: the end of the call, not a failure
                break;
            }

            while (_heard.Reader.TryRead(out var heard))
            {
                yield return heard;
            }
        }

        await hearing;
    }

    private async Task HearAsync(CancellationToken over)
    {
        try
        {
            await call.Microphone.WaitAsync(over);

            await foreach (var heard in phone.ListenAsync(over))
            {
                _heard.Writer.TryWrite(heard);
            }
        }
        catch (OperationCanceledException)
        {
            // The call is over
        }
        catch (Exception e)
        {
            // The caller can still type, so the call goes on
            Log.Instance.Warning($"Hearing the caller failed on call {CallId}: {e.GetType().Name}");
        }
    }

    public void Retune(CallTuning tuning) => phone.Retune(tuning);
    public void Prepare(string text) => voice.Prepare(text);
    public bool IsPrepared(string text) => voice.IsPrepared(text);
    public Task<Rendered> RenderAsync(string text, CancellationToken ct) => voice.RenderAsync(text, ct);
    public Task SendAsync(Rendered rendered, CancellationToken ct) => voice.SendAsync(rendered, ct);
    public Task<TimeSpan> SpeakNowAsync(string text, CancellationToken ct) => voice.SpeakNowAsync(text, ct);
    public Task HangUpAsync() => phone.HangUpAsync();
}
