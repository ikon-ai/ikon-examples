/// <summary>Makes a clean voice sound like a radio: a click when it opens and a soft hiss while it talks.</summary>
public sealed class RadioSound(float hiss) : IAudioEffect
{
    /// <summary>The controller's radio, and that of the aeroplanes, which is worse.</summary>
    public static IReadOnlyList<IAudioEffect> Tower { get; } = [new TelephoneAudioEffect(260, 3600, 1, 0.22f), new RadioSound(0.007f)];

    public static IReadOnlyList<IAudioEffect> Aeroplane { get; } = [new TelephoneAudioEffect(420, 2700, 1, 0.42f), new RadioSound(0.018f)];

    public IAudioEffectInstance Create(int sampleRate, int channelCount) => new Instance(hiss, sampleRate, channelCount);

    private sealed class Instance(float hiss, int rate, int channels) : IAudioEffectInstance
    {
        private readonly Random _random = new(7);
        private int _at;
        private float _soft;

        public void Process(Span<float> buffer)
        {
            for (var i = 0; i + channels <= buffer.Length; i += channels)
            {
                _soft += ((float)_random.NextDouble() * 2 - 1 - _soft) * 0.45f;
                var click = MathF.Exp(-_at / (rate * 0.012f)) * 0.22f;
                var noise = _soft * (hiss + click);
                _at++;

                for (var c = 0; c < channels; c++)
                {
                    buffer[i + c] += noise;
                }
            }
        }

        public void Reset() => _at = 0;
    }
}
