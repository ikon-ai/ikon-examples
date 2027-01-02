/// <summary>A calculated voice, as the frames that pitch.js makes, and the browser's own code that listens to it.</summary>
internal sealed class Voice
{
    private sealed class Frame
    {
        public double Pitch { get; set; }
        public double Clear { get; set; }
        public double Loud { get; set; } = -62;
    }

    private readonly List<Frame> _frames;

    private Voice(double seconds) => _frames = [.. Enumerable.Range(0, (int)(seconds * 100)).Select(_ => new Frame())];

    public static Voice Hum(Tune tune, double off, double wobble, double slide, double gap = 0.05)
    {
        var step = 60 / tune.Tempo / 4;
        var voice = new Voice(0.3 + tune.Notes.Max(n => n.At + n.Long) * step + 0.4);
        double? before = null;

        foreach (var note in tune.Notes)
        {
            var from = 0.3 + note.At * step;
            var to = from + note.Long * step - gap;

            for (var i = (int)Math.Round(from * 100); i < (int)Math.Round(to * 100); i++)
            {
                var into = i / 100.0 - from;
                var pitch = note.Pitch + off + (into > 0.15 ? wobble * Math.Sin(2 * Math.PI * 5.5 * into) : 0);

                if (into < slide)
                {
                    pitch += ((before ?? note.Pitch - 1) - note.Pitch) * (0.5 + 0.5 * Math.Cos(Math.PI * into / slide));
                }

                var edge = Math.Min(1, Math.Min(into + 0.01, to - i / 100.0) / 0.04);
                (voice._frames[i].Pitch, voice._frames[i].Clear, voice._frames[i].Loud) = (pitch, 0.95, -20 - 14 * (1 - edge));
            }

            before = note.Pitch;
        }

        return voice;
    }

    public static Voice Knock(double[] times)
    {
        var voice = new Voice(4);

        foreach (var time in times)
        {
            for (var i = 0; i < 6; i++)
            {
                voice._frames[(int)Math.Round((time + 0.3) * 100) + i].Loud = -18 - i * 7;
            }
        }

        return voice;
    }

    public void Breathe(double at)
    {
        for (var i = 0; i < 20; i++)
        {
            var frame = _frames[(int)(at * 100) + i];

            if (frame.Clear == 0)
            {
                (frame.Pitch, frame.Clear, frame.Loud) = (70 + i * 1.7 % 9, 0.3, -38);
            }
        }
    }

    public bool IsNothing() => Listen().IsNull();

    public Tune Hear()
    {
        var heard = Listen().AsObject();
        int Int(JsValue from, string name) => (int)from.Get(name).AsNumber();
        return new Tune(heard.Get("tempo").AsNumber(), Int(heard, "meter"), Int(heard, "tonic"), heard.Get("isMinor").AsBoolean(), Int(heard, "bars"), heard.Get("isSwung").AsBoolean(), heard.Get("isTapped").AsBoolean(),
            [.. heard.Get("notes").AsArray().Select(n => new Note(Int(n, "at"), Int(n, "long"), Int(n, "pitch"), n.Get("loud").AsNumber()))]);
    }

    /// <summary>The pitch that is found in a moment of real sound: a tone with a few overtones.</summary>
    public static double PitchOf(double hertz)
    {
        var engine = Load();
        engine.SetValue("hertz", hertz);
        var frames = engine.Evaluate("""
            const sound = new Float32Array(900);
            for (let i = 0; i < 900; i++) for (let k = 1; k <= 3 && k * hertz < 7000; k++) sound[i] += (0.2 / (k * k)) * Math.sin((2 * Math.PI * k * hertz * i) / 16000);
            pitch.makePitchFinder()(sound)
            """).AsArray();
        return frames.Get(0).Get("pitch").AsNumber();
    }

    private JsValue Listen()
    {
        var engine = Load();
        engine.SetValue("text", JsonSerializer.Serialize(_frames.Select(f => new { pitch = f.Pitch, clear = f.Clear, loud = f.Loud })));
        return engine.Evaluate("tune.hearTune(JSON.parse(text))");
    }

    private static Engine Load()
    {
        var engine = new Engine();

        foreach (var name in new[] { "pitch", "notes", "beat", "key", "tune" })
        {
            engine.Modules.Add($"./{name}.js", Read($"{name}.js"));
        }

        engine.SetValue("tune", engine.Modules.Import("./tune.js"));
        engine.SetValue("pitch", engine.Modules.Import("./pitch.js"));
        return engine;
    }

    public static string Read(string name)
    {
        using var reader = new StreamReader(typeof(Voice).Assembly.GetManifestResourceStream(name)!);
        return reader.ReadToEnd();
    }
}
