/// <summary>Sends the time along with the sound, so that the hand on each screen follows the voice as it is heard there, however late the sound arrives.</summary>
public sealed class VoiceClock : IAudioAnalyzer
{
    private const uint Id = 77;

    // The browser reads it by this name, in lib/chalk/board-view.tsx
    public AudioShapeSetDeclaration ShapeSetDeclaration { get; } = new(Id, "Clock", ["Seconds"]);

    public IAudioAnalyzerInstance Create(int sampleRate, int channelCount) => new Counter(sampleRate * channelCount);

    private sealed class Counter(double samplesPerSecond) : IAudioAnalyzerInstance
    {
        private readonly float[] _seconds = new float[1];
        private long _samples;

        public AudioAnalysisResult Analyze(ReadOnlySpan<float> buffer)
        {
            _seconds[0] = (float)(_samples / samplesPerSecond);
            _samples += buffer.Length;
            return new AudioAnalysisResult(Id, _seconds);
        }

        public void Reset() => _samples = 0;
    }
}
