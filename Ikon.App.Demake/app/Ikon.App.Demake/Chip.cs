namespace Ikon.App.Demake;

/// <summary>
/// The surface a cart programs against — draw calls that append to the current
/// IRIS display list, plus pad input. Carts are pure against this API: no files,
/// no network, no clocks. Randomness comes from <see cref="Rnd"/> so a cart run
/// stays self-contained.
/// </summary>
public sealed class Chip
{
    /// <summary>The speech channel's slot on the effects board's send matrix.</summary>
    public const int SpeechVoice = 5;

    /// <summary>
    /// The bank-select register: which ROM is mapped. Reading it tells a cart
    /// which bank it is; WRITING it remaps the slot, and the cart that wrote it
    /// stops existing at the end of the frame — a cartridge mapper doing
    /// exactly what mappers did.
    ///
    /// Unlike the sound and video registers this one LATCHES. Immediate mode
    /// cannot apply to it: a frame that does not re-assert the slot obviously
    /// does not mean "eject the cart". It holds because it is storage, like
    /// tile RAM and the effects board's program blocks.
    /// </summary>
    public int Slot
    {
        get => _slot;
        set
        {
            if (value >= 0 && value < _catalogue.Count && value != _slot)
            {
                _slotRequest = value;
            }
        }
    }

    /// <summary>How many ROMs the console can see.</summary>
    public int SlotCount => _catalogue.Count;

    /// <summary>
    /// The handoff: sixty-four characters of RAM that survive a bank switch
    /// and nothing else does. Write it before you remap the slot and the next
    /// cart reads what you left — which is what makes a game that spans
    /// several cartridges possible at all.
    ///
    /// It is deliberately small and deliberately text: a cart can print it,
    /// which means a player can copy it down and type it back later. A save
    /// password and a multi-cart handoff are the same sixty-four bytes.
    /// </summary>
    public string Handoff
    {
        get => _handoff;
        set => _handoff = (value ?? "").Length <= HandoffBytes ? value ?? "" : value![..HandoffBytes];
    }

    /// <summary>The handoff RAM's size — the whole budget for crossing a bank switch.</summary>
    public const int HandoffBytes = 64;

    /// <summary>
    /// Read a slot's header without mapping it — title, mode, blurb and best
    /// score. This is how the kickstart draws a shelf it is not running.
    /// </summary>
    public CartSlot SlotAt(int slot) =>
        slot >= 0 && slot < _catalogue.Count ? _catalogue[slot] : default;

    public int Frame { get; internal set; }

    /// <summary>Whether someone clicked or tapped the picture this tick, and where, in screen pixels.</summary>
    public bool Tapped(out int x, out int y)
    {
        (x, y) = _tap ?? (0, 0);
        return _tap != null;
    }

    private (int X, int Y)? _tap;

    internal void SetTap((int X, int Y)? tap) => _tap = tap;

    public Random Rnd { get; private set; } = new();

    internal IrisFrame Iris { get; } = new();

    // The four legacy duties as pulse widths out of 256 — must match the
    // decoder's normalization table exactly.
    private static readonly int[] DutyWidths = [32, 64, 128, 192];

    internal ushort[][] MapRam { get; private set; } = [];

    internal int MapW { get; private set; }

    internal int MapH { get; private set; }

    private int _mapSyncRow;
    private readonly uint[] _buttons = new uint[Demake64.MaxPads];
    private readonly uint[] _previousButtons = new uint[Demake64.MaxPads];
    private readonly bool[] _connected = new bool[Demake64.MaxPads];

    /// <summary>Five voices plus the speech channel.</summary>
    private const int SendSlots = 6;

    private IReadOnlyList<CartSlot> _catalogue = [];
    private int _slot;
    private int _slotRequest = -1;
    private string _handoff = "";

    private readonly ConcurrentQueue<(string Text, Voice Voice)> _speech = new();
    private readonly IrisFrame _iris;

    // The effects board is buffered and flushed once, at the end of the frame,
    // rather than written as the cart calls it: the fold happens here instead
    // of on the wire, the per-frame budget stays predictable, and the board's
    // registers land after the display list rather than in front of it.
    private readonly Strip[] _strips = new Strip[SendSlots];
    private VoxReverbProgram? _reverb;
    private VoxChorusProgram? _chorus;
    private int _reverbWet;
    private int _chorusWet;

    // ASK register state. Everything here mutates only on the console thread
    // (query + tick); the lock guards the single hand-off written by the
    // background delivery task.
    private const int AskPageBytes = 256;
    /// <summary>
    /// The reply bus. Bytes land in reply RAM at this rate, which is what makes
    /// a reply arrive visibly rather than all at once — a cart renders the fill
    /// as it happens.
    /// </summary>
    private const int ReplyBytesPerSecond = 128;
    private const int AskSettleTicks = 60;
    private const int AskLoopbackTicks = 30;
    private const int AskTimeoutTicks = 600;
    private const string AskLoopbackReply = "ASK IS NOT CONNECTED";

    private readonly object _askLock = new();
    private string _askPersona = "";
    private string[]? _askOptions;
    private AskResult? _askDelivery;
    private string _replyFull = "";
    private string _reply = "";
    private int _askChoice = -1;
    private AskStatus _askStatus = AskStatus.Idle;
    private bool _askLoopbackPending;
    private int _askSeq;
    private int _askTicks;
    private int _askStartedTick;
    private int _askSettleTick;
    private int _replyStartedTick;

    internal Chip()
    {
        _iris = Iris;
        Array.Fill(_strips, Strip.Default);
    }

    /// <summary>One voice's place in the mix — see <see cref="Mix"/>.</summary>
    private readonly record struct Strip(int Pan, int Level, int Filter, int Reverb, int Chorus)
    {
        /// <summary>Centered, full, and running through every processor at whatever its wet says.</summary>
        public static readonly Strip Default = new(128, 255, 255, 255, 255);
    }

    public int ConnectedPads
    {
        get
        {
            var count = 0;

            for (var pad = 0; pad < Demake64.MaxPads; pad++)
            {
                if (_connected[pad])
                {
                    count++;
                }
            }

            return count;
        }
    }

    public bool IsConnected(int pad) => pad is >= 0 and < Demake64.MaxPads && _connected[pad];

    /// <summary>
    /// Restart the random stream from a known seed. The determinism gate
    /// seeds both of its runs with the same value, and lockstep peers will
    /// seed from the match-start message — a cart never calls this.
    /// </summary>
    public void Reseed(int seed) => Rnd = new Random(seed);

    /// <summary>True while the button is held.</summary>
    public bool Btn(int pad, Pad button) =>
        pad is >= 0 and < Demake64.MaxPads && (_buttons[pad] & (uint)button) != 0;

    /// <summary>True only on the tick the button went down.</summary>
    public bool BtnP(int pad, Pad button) =>
        pad is >= 0 and < Demake64.MaxPads &&
        (_buttons[pad] & (uint)button) != 0 &&
        (_previousButtons[pad] & (uint)button) == 0;

    public void Cls(byte color) => _iris.Cls(color);

    /// <summary>Per-scanline background bands, top to bottom — the copperline sky.</summary>
    public void Copper(params (byte Height, byte Color)[] bands) => _iris.Copper(bands);

    /// <summary>Draw a whole tile map layer from the cart data, with pixel scroll.</summary>
    public void Layer(int layer, int scrollX = 0, int scrollY = 0) =>
        _iris.Layer((byte)layer, scrollX, scrollY);

    /// <summary>
    /// A computed sprite: a <see cref="Cart.Material"/> evaluated in the
    /// sprite's own frame — its program spans the sprite, `rad` is a disc at
    /// its centre, and `phase` (in frames) offsets its clock, so an explosion
    /// born later burns later. Every instance is unique; none was ever drawn.
    /// </summary>
    public void SprS(ushort fill, int x, int y, int size, int phase = 0, Blend blend = Blend.Opaque, int bend = 0) =>
        _iris.SprS(fill, x, y, size, phase, (byte)blend, (byte)bend);

    /// <summary>bank overrides the tile's palette bank — one tile, many colorways.</summary>
    public void Spr(int tile, int x, int y, bool flipX = false, bool flipY = false, int bank = -1, Blend blend = Blend.Opaque) =>
        _iris.Spr(tile, x, y, flipX, flipY, bank < 0 ? (byte)0xFF : (byte)bank, (byte)blend);

    /// <summary>
    /// Rewrite a palette bank's registers for this frame onward — THE palette
    /// cycling primitive. Like all chip state, re-assert it every frame.
    /// </summary>
    public void Pal(int bank, ReadOnlySpan<byte> colors) => _iris.Pal(bank, colors);

    /// <summary>
    /// How a tile layer combines with what is under it. Immediate mode like
    /// every other chip register: a layer you do not name this frame draws
    /// opaque.
    /// </summary>
    public void LayerBlend(int layer, Blend blend) => _iris.LayerBlend((byte)layer, (byte)blend);

    /// <summary>
    /// Rewire what a layer IS — kind, fill and mask — mid-session. A scene
    /// change swaps a layer's material the way a scroll register moves it.
    /// Cells ride the map RAM, not this call.
    /// </summary>
    public void LayerMeta(int layer, LayerSpec spec) =>
        _iris.LayerMeta((byte)layer, spec.Kind, spec.Fill, spec.MaskLayer, spec.MaskSet, spec.Bend);

    /// <summary>
    /// Set a FORM: a transient shape carved into (or intersected with, or
    /// added to) the coverage of every layer in <paramref name="layers"/>.
    /// A disc uses a as centre and r; a box spans a..b. Coordinates are
    /// world pixels. Re-assert every frame; a form not restated is gone.
    /// TRIM and the boundary coordinates dress a form's rim like any mask's.
    /// </summary>
    public void Form(int index, FormShape shape, FormOp op, double ax, double ay, double bx = 0, double by = 0, double r = 0, int layers = 0) =>
        _iris.Form(
            (byte)index,
            (byte)((int)shape | ((int)op << 2)),
            (short)Math.Clamp(Math.Round(ax * 16), short.MinValue, short.MaxValue),
            (short)Math.Clamp(Math.Round(ay * 16), short.MinValue, short.MaxValue),
            (short)Math.Clamp(Math.Round(bx * 16), short.MinValue, short.MaxValue),
            (short)Math.Clamp(Math.Round(by * 16), short.MinValue, short.MaxValue),
            (ushort)Math.Clamp(Math.Round(r * 16), 0, ushort.MaxValue),
            (ushort)layers);

    /// <summary>
    /// Set a BEND — where draws that name it are seen from. Offsets in
    /// pixels (1/16 steps), scale 1 = none (stored as its inverse), angle in
    /// turns; a derived bend follows bend 0's offset through `ratio`, which
    /// is how one camera drives every parallax depth.
    /// </summary>
    public void Bend(int index, double ox, double oy, double scale = 1, double angle = 0, double ratio = 0, bool derived = false) =>
        _iris.Bend(
            (byte)index,
            derived,
            (short)Math.Clamp(Math.Round(ox * 16), short.MinValue, short.MaxValue),
            (short)Math.Clamp(Math.Round(oy * 16), short.MinValue, short.MaxValue),
            (ushort)Math.Clamp(Math.Round(4096 / Math.Max(scale, 0.001)), 1, ushort.MaxValue),
            (ushort)((int)Math.Round(angle * 65536) & 0xFFFF),
            (ushort)Math.Clamp(Math.Round(ratio * 4096), 0, ushort.MaxValue));

    /// <summary>
    /// TRIM registers: an ink band along this layer's mask edge, width in
    /// coverage units (0..64 spans the soft edge; 0 = off), ink as a bank
    /// slot, ornament amplitude and wavelength in tiles.
    /// </summary>
    public void LayerTrim(int layer, int width, int ink, int orn = 0, int period = 1) =>
        _iris.LayerTrim((byte)layer, (byte)width, (byte)ink, (byte)orn, (byte)period);

    /// <summary>Read a cell of the tile RAM. Out of bounds reads as empty.</summary>
    public int MapGet(int layer, int x, int y) =>
        layer >= 0 && layer < MapRam.Length && MapRam[layer].Length > 0 && x >= 0 && x < MapW && y >= 0 && y < MapH
            ? MapRam[layer][y * MapW + x]
            : Demake64.EmptyTile;

    /// <summary>
    /// Poke the tile RAM — the world changes mid-play, like writing VRAM in
    /// 1985. Budgeted per frame (the vblank window): stage level-sized loads
    /// over a few frames behind a fade. Self-heals to every client.
    /// </summary>
    public void MapSet(int layer, int x, int y, int tile)
    {
        if (layer < 0 || layer >= MapRam.Length || MapRam[layer].Length == 0 || x < 0 || x >= MapW || y < 0 || y >= MapH)
        {
            return;
        }

        MapRam[layer][y * MapW + x] = (ushort)tile;
        _iris.MapSet(layer, x, y, tile);
    }

    /// <summary>
    /// Shift a whole layer's cells by (dx, dy), wrapping — a Tetris line
    /// clear, a conveyor world, or a streaming scroller in one register write.
    /// </summary>
    public void MapShift(int layer, int dx, int dy)
    {
        if (layer < 0 || layer >= MapRam.Length || MapRam[layer].Length == 0 || MapW == 0 || MapH == 0)
        {
            return;
        }

        var src = MapRam[layer];
        var dst = new ushort[src.Length];

        for (var y = 0; y < MapH; y++)
        {
            var sy = ((y - dy) % MapH + MapH) % MapH;

            for (var x = 0; x < MapW; x++)
            {
                var sx = ((x - dx) % MapW + MapW) % MapW;
                dst[y * MapW + x] = src[sy * MapW + sx];
            }
        }

        MapRam[layer] = dst;
        _iris.MapShift(layer, dx, dy);
    }

    /// <summary>
    /// Rewrite a bank's registers when the beam reaches a scanline. Below that
    /// line the same tiles wear different colors — a full-screen colorway
    /// change costs one copper entry, not a second sheet.
    /// </summary>
    public void CopperPal(int scanline, int bank, ReadOnlySpan<byte> colors) =>
        _iris.CopperPal(scanline, bank, colors);

    /// <summary>
    /// Change a layer's scroll when the beam reaches a scanline. One entry per
    /// line turns a single layer into a parallax field.
    /// </summary>
    public void CopperScroll(int scanline, int layer, int scrollX = 0, int scrollY = 0) =>
        _iris.CopperScroll(scanline, layer, scrollX, scrollY);

    public void Rect(int x, int y, int w, int h, byte color, bool fill = true) =>
        _iris.Rect(x, y, w, h, color, fill);

    public void Line(int x1, int y1, int x2, int y2, byte color) =>
        _iris.Line(x1, y1, x2, y2, color);

    public void Circ(int x, int y, int r, byte color, bool fill = false) =>
        _iris.Circ(x, y, r, color, fill);

    /// <summary>Text in the built-in 5×7 font. Uppercase reads best.</summary>
    public void Print(string text, int x, int y, byte color) => _iris.Print(text, x, y, color);

    /// <summary>
    /// One raw VOX2 register write — the whole voice state, every frame, any
    /// voice with any waveform. This IS the sound hardware; everything else
    /// (Pulse/Triangle/Saw/Noise, the tracker, VoxFx) is sugar over it.
    /// Immediate-mode: an unasserted voice enters its envelope release. The
    /// frequency register drives every wave — for noise it clocks the LFSR
    /// (higher = brighter hiss). Shape is pulse width only. Sync and ring
    /// modulate by the PREVIOUS voice (circular chain), and retrig restarts
    /// the attack from the current level on the frame it is set.
    ///
    /// <paramref name="detuneCents"/> switches on the voice's second
    /// oscillator, running the same waveform that many cents away and averaged
    /// in. Zero leaves it off, which is what one oscillator has always sounded
    /// like. Small values (5-20) are the beat that makes a lead wide; a whole
    /// semitone is a chord out of one voice, and nothing stops you.
    /// </summary>
    public void Vox(int voice, VoxWave wave, double freqHz, int volume, int shape = 0,
        Adsr? env = null, bool retrig = false, bool sync = false, bool ring = false, int detuneCents = 0)
    {
        var (ad, sr) = (env ?? Adsr.Flat).Pack();
        var flags = (retrig ? 1 : 0) | (sync ? 2 : 0) | (ring ? 4 : 0);

        // 0 is the register's off state, so zero cents has to land elsewhere:
        // 128 is unison, and the two oscillators beat against their own phase
        // offset rather than cancelling into one.
        var detune = detuneCents == 0 ? (byte)0 : (byte)Math.Clamp(128 + detuneCents, 1, 255);
        _iris.Vox2(voice, (int)wave, freqHz, volume, shape, flags, ad, sr, detune);
    }

    /// <summary>
    /// The global multimode resonant filter — the first of the three
    /// processors. Immediate-mode: assert it every frame or it collapses to
    /// bypass. Cutoff is register-sweepable per frame, which is what makes a
    /// filter run a copper-style trick. <paramref name="wet"/> is how much of
    /// the console goes through it; a voice can trim its own share with
    /// <see cref="Mix"/>.
    /// </summary>
    public void Filter(int cutoffHz, int resonance = 0, VoxFilter mode = VoxFilter.Low, int wet = 255) =>
        _iris.VoxFilt(cutoffHz, resonance, (int)mode, wet);

    /// <summary>
    /// One voice's own filter, instead of the console's. Every voice has had
    /// its own filter block since the silicon stopped sharing one; this is how
    /// a voice gets its own SETTING as well, so an instrument can carry a
    /// cutoff the way it carries an envelope.
    ///
    /// Immediate-mode: stop asserting it and the voice falls back to whatever
    /// <see cref="Filter"/> is broadcasting. A voice with its own filter is
    /// filtered outright — the <see cref="Mix"/> filter trim governs the voices
    /// reading the broadcast, which is the console-wide filter it was written
    /// for.
    /// </summary>
    public void VoiceFilter(int voice, int cutoffHz, int resonance = 0, VoxFilter mode = VoxFilter.Low) =>
        _iris.VoxVFilt(voice, cutoffHz, resonance, (int)mode);

    /// <summary>
    /// The reverb tank. One call is a working reverb across the whole console:
    /// <paramref name="wet"/> is the return level and every voice runs into it
    /// at full unless it trims itself with <see cref="Mix"/>. Assert it every
    /// frame it should be live — stop and the sends close while the tail rings
    /// out, exactly like pulling a return fader down. Pass a factory program,
    /// bend one (<c>VoxReverb.Hall2 with { Line5 = 12 }</c>), or hand it
    /// twenty-eight bytes of your own.
    /// </summary>
    public void Reverb(VoxReverbProgram program, int wet = 140)
    {
        _reverb = program;
        _reverbWet = Math.Clamp(wet, 0, 255);
    }

    /// <summary>The chorus, on exactly the same terms as <see cref="Reverb"/>.</summary>
    public void Chorus(VoxChorusProgram program, int wet = 120)
    {
        _chorus = program;
        _chorusWet = Math.Clamp(wet, 0, 255);
    }

    /// <summary>
    /// One voice's channel strip. Everything is optional and everything
    /// defaults to "full and centered", so a voice you never mention still
    /// runs correctly through whatever the processors are doing —
    /// <c>chip.Reverb(VoxReverb.Hall2)</c> on its own is audible reverb with
    /// no strip calls at all.
    ///
    /// Only the arguments you pass are written, so the layers compose: a song
    /// places its channels through its instruments, and the cart rides the
    /// faders over the top without clearing that placement.
    ///
    /// <paramref name="level"/> is the fader; <paramref name="pan"/> runs -100
    /// (hard left) to 100 (hard right); the three trims multiply against each
    /// processor's own wet level, so 0 takes this voice out and 255 gives it
    /// everything. The trims tap AHEAD of the fader, which is why
    /// <c>chip.Mix(0, level: 0)</c> with a processor running is that voice
    /// heard through the effect alone. Voice <see cref="SpeechVoice"/> is
    /// speech.
    /// </summary>
    public void Mix(int voice, int? level = null, int? pan = null, int? filter = null, int? reverb = null, int? chorus = null)
    {
        var slot = Math.Clamp(voice, 0, SendSlots - 1);
        var strip = _strips[slot];

        // Only what you name is written. A song can place its own channels and
        // the cart can still ride the faders over the top without either one
        // silently clearing the other's registers.
        _strips[slot] = strip with
        {
            Pan = pan is { } p ? 128 + Math.Clamp(p, -100, 100) * 127 / 100 : strip.Pan,
            Level = level is { } l ? Math.Clamp(l, 0, 255) : strip.Level,
            Filter = filter is { } f ? Math.Clamp(f, 0, 255) : strip.Filter,
            Reverb = reverb is { } r ? Math.Clamp(r, 0, 255) : strip.Reverb,
            Chorus = chorus is { } c ? Math.Clamp(c, 0, 255) : strip.Chorus,
        };
    }

    /// <summary>
    /// Pulse on voices 0-1 by default. Immediate-mode audio: assert every frame
    /// the note should sound; an unasserted voice releases. Duty 0-3 =
    /// 12.5/25/50/75%; width 1-254 is continuous PWM and overrides duty.
    /// </summary>
    public void Pulse(int voice, double freqHz, int volume, int duty = 2,
        Adsr? env = null, int width = -1, bool retrig = false, bool sync = false, bool ring = false) =>
        Vox(voice, VoxWave.Pulse, freqHz, volume,
            width >= 1 ? Math.Clamp(width, 1, 254) : DutyWidths[Math.Clamp(duty, 0, 3)],
            env, retrig, sync, ring);

    /// <summary>VOX triangle (voice 2 by convention) — the soft bass/flute wave.</summary>
    public void Triangle(double freqHz, int volume, Adsr? env = null, bool retrig = false) =>
        Vox(2, VoxWave.Tri, freqHz, volume, 0, env, retrig);

    /// <summary>VOX saw (voice 3 by convention) — the lead/bass buzz wave.</summary>
    public void Saw(double freqHz, int volume, Adsr? env = null, bool retrig = false) =>
        Vox(3, VoxWave.Saw, freqHz, volume, 0, env, retrig);

    /// <summary>
    /// VOX noise (voice 4 by convention). Pitch 0-15 selects the LFSR rate —
    /// under the hood it is just the frequency register, like every wave.
    /// </summary>
    public void Noise(int volume, int pitch = 8, Adsr? env = null, bool retrig = false) =>
        Vox(4, VoxWave.Noise, 6500 * Math.Pow(2, (pitch - 8) / 3.0), volume, 0, env, retrig);

    /// <summary>
    /// Speak through the VOX speech channel — rule-based phonemes into a
    /// formant synthesizer, robotic by design. An utterance is an event, not
    /// chip state: say it once, it plays to the end (unless a newer Say
    /// interrupts it — one mouth). Pass a <see cref="Voice"/> to pick the
    /// robot: <c>chip.Say("HALT", Voice.Giant with { PitchHz = 50 })</c>.
    /// </summary>
    public void Say(string text, int pitchHz = 110) =>
        _speech.Enqueue((text, pitchHz == 110 ? Voice.Narrator : Voice.Narrator with { PitchHz = pitchHz }));

    /// <summary>Speak with a voice — presets on <see cref="Voice"/>, tweak via `with`.</summary>
    public void Say(string text, Voice voice) => _speech.Enqueue((text, voice));

    /// <summary>
    /// The ASK status register — poll it every frame like the pads. Results on
    /// <see cref="Reply"/> and <see cref="Choice"/> persist through Done until
    /// the next accepted query.
    /// </summary>
    public AskStatus Ask => _askStatus;

    /// <summary>
    /// Reply RAM: what has arrived over the reply bus so far. It fills at
    /// <see cref="ReplyBytesPerSecond"/>, so a cart renders it filling.
    /// </summary>
    public string Reply => _reply;

    /// <summary>The option index a Choose came back with; -1 until it does.</summary>
    public int Choice => _askChoice;

    /// <summary>
    /// Write the 256-byte PERSONA page — who the reply should sound like on
    /// this cart, latched until rewritten. Blank means BLANK: ASK has no
    /// character of its own to fall back to, and answers plainly. Persona is
    /// authored data, so an oversize write throws instead of clamping.
    /// </summary>
    public void Persona(string text)
    {
        if (text.Length > AskPageBytes)
        {
            throw new ArgumentException($"The persona ROM holds {AskPageBytes} bytes, got {text.Length}");
        }

        _askPersona = text;
    }

    /// <summary>
    /// Start a free query. One query at a time: it is dropped unless the chip
    /// is idle and settled, and the status register says which. The QUESTION
    /// page is 256 bytes; like save memory, data past that does not exist.
    /// ASK keeps nothing between queries — anything it must know goes into the
    /// question, written there by the cart.
    /// </summary>
    public void Query(string question) => Start(question, null);

    /// <summary>
    /// Start a structured query: one of 2-8 options comes back.
    /// <see cref="Choice"/> lands the index and <see cref="Reply"/> the
    /// option's own text.
    /// </summary>
    public void Choose(string question, params string[] options)
    {
        if (options.Length is < 2 or > 8)
        {
            throw new ArgumentException($"Choose needs 2-8 options, got {options.Length}");
        }

        if (Array.Exists(options, string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("Choose options must not be blank");
        }

        Start(question, options);
    }

    /// <summary>
    /// This player's 256 bytes of save memory for the running cart — always
    /// exactly <see cref="Demake64.SaveBytes"/> long, zeros when blank. The
    /// SRAM rule: enough for high scores and an unlock bitfield, structurally
    /// too small for bloat.
    /// </summary>
    public byte[] Load(int pad) => LoadHandler?.Invoke(pad) ?? new byte[Demake64.SaveBytes];

    /// <summary>Write this player's save memory. Data past 256 bytes does not exist.</summary>
    public void Save(int pad, ReadOnlySpan<byte> data)
    {
        var bytes = new byte[Demake64.SaveBytes];
        data[..Math.Min(data.Length, Demake64.SaveBytes)].CopyTo(bytes);
        SaveHandler?.Invoke(pad, bytes);
    }

    /// <summary>Post a finished run's score to the console's per-cart high-score table.</summary>
    public void PostScore(int pad, int score) => ScoreHandler?.Invoke(pad, score);

    internal Func<int, byte[]>? LoadHandler { get; set; }

    internal Action<int, byte[]>? SaveHandler { get; set; }

    internal Action<int, int>? ScoreHandler { get; set; }

    /// <summary>
    /// The live end of ASK. Null (the headless boot test) engages
    /// the loopback plug: a canned answer after half a second, Choose picks
    /// option 0 — fully deterministic, no I/O.
    /// </summary>
    internal Func<AskCall, Task<AskResult>>? AskHandler { get; set; }

    internal bool TryDequeueSpeech(out (string Text, Voice Voice) utterance) => _speech.TryDequeue(out utterance);

    /// <summary>Cart insertion: the ROM's maps load into tile RAM.</summary>
    internal void LoadMaps(Cart cart)
    {
        MapW = cart.MapWidth;
        MapH = cart.MapHeight;
        MapRam = cart.Layers.Select(l => (ushort[])(l.Cells?.Clone() ?? new ushort[0])).ToArray();
        _mapSyncRow = 0;
    }

    /// <summary>The console hands the chip its ROM directory as the shelf changes.</summary>
    internal void LoadCatalogue(IReadOnlyList<CartSlot> catalogue, int activeSlot)
    {
        _catalogue = catalogue;
        _slot = activeSlot;
    }

    /// <summary>Carry the handoff across a bank switch — the one thing a new cart inherits.</summary>
    internal void CarryHandoff(string handoff) => _handoff = handoff;

    /// <summary>
    /// Take the pending bank switch, if a cart wrote one. Reading clears it, so
    /// a cart cannot queue two swaps in a frame.
    /// </summary>
    internal bool TryTakeSlotRequest(out int slot)
    {
        slot = _slotRequest;
        _slotRequest = -1;
        return slot >= 0;
    }

    /// <summary>
    /// Flush the effects board's registers at the end of the frame, and clear
    /// them so the next frame starts from silence — the send matrix is
    /// immediate-mode, so a cart that stops asserting a send stops sending.
    /// Only voices actually placed on the board cost wire.
    /// </summary>
    internal void EmitAudioBoard()
    {
        for (var voice = 0; voice < SendSlots; voice++)
        {
            var strip = _strips[voice];

            // Only a voice that asked to differ costs wire; the rest ride the
            // silicon's own defaults.
            if (strip != Strip.Default)
            {
                _iris.VoxSend(voice, strip.Pan, strip.Level, strip.Filter, strip.Reverb, strip.Chorus);
            }

            _strips[voice] = Strip.Default;
        }

        if (_reverb is { } reverbProgram)
        {
            _iris.VoxReverb(reverbProgram, _reverbWet);
        }

        if (_chorus is { } chorusProgram)
        {
            _iris.VoxChorus(chorusProgram, _chorusWet);
        }

        _reverb = null;
        _chorus = null;
    }

    /// <summary>
    /// The self-heal stream: one tile RAM row per layer per frame, rotating,
    /// so a client that missed a MAPSET converges within seconds.
    /// </summary>
    internal void EmitMapSync()
    {
        if (MapRam.Length == 0 || MapH == 0 || MapW == 0)
        {
            return;
        }

        // Three rows per layer per frame: a network-lost MAPSHIFT scrambles
        // the checker phase until the stream heals it, so healing has to be
        // faster than the eye — a 22-row map converges in ~8 frames.
        for (var i = 0; i < 3; i++)
        {
            var y = _mapSyncRow % MapH;
            _mapSyncRow++;

            for (var layer = 0; layer < MapRam.Length; layer++)
            {
                // A surface layer has no RAM to heal.
                if (MapRam[layer].Length > 0)
                {
                    _iris.MapRow(layer, y, MapRam[layer].AsSpan(y * MapW, MapW));
                }
            }
        }
    }

    /// <summary>
    /// Small text: a 3x5 font in 4px cells, for HUDs and dense panels. Too
    /// small to resolve on the raster alone — the chip adds a halo and tints
    /// the vertical edges so the tube's phosphor triad places each stroke
    /// finer than a whole pixel. Costs no extra wire: it is one opcode.
    /// </summary>
    public void PrintSmall(string text, int x, int y, byte color) => _iris.PrintSmall(text, x, y, color);

    /// <summary>Centred small text — 4 px per character cell.</summary>
    public void PrintSmallCentered(string text, int y, byte color) =>
        _iris.PrintSmall(text, (Demake64.Width - text.Length * 4) / 2, y, color);

    /// <summary>Centered text helper: 6 px per character cell.</summary>
    public void PrintCentered(string text, int y, byte color) =>
        _iris.Print(text, (Demake64.Width - text.Length * 6) / 2, y, color);

    internal void SetPads(uint[] buttons, bool[] connected)
    {
        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            _previousButtons[pad] = _buttons[pad];
            _buttons[pad] = buttons[pad];
            _connected[pad] = connected[pad];
        }

        TickAsk();
    }

    private void Start(string question, string[]? options)
    {
        var lineFree = _askStatus == AskStatus.Idle ||
            ((_askStatus is AskStatus.Done or AskStatus.Failed) && _askTicks >= _askSettleTick);

        if (!lineFree)
        {
            // The busy signal: one line, and it settles between calls.
            return;
        }

        if (question.Length > AskPageBytes)
        {
            question = question[..AskPageBytes];
        }

        _askStatus = AskStatus.Busy;
        _askStartedTick = _askTicks;
        _replyFull = "";
        _reply = "";
        _askChoice = -1;
        _askOptions = options;
        _askLoopbackPending = false;

        var handler = AskHandler;
        int seq;

        lock (_askLock)
        {
            seq = ++_askSeq;
            _askDelivery = null;
        }

        if (handler == null)
        {
            _askLoopbackPending = true;
            return;
        }

        var call = new AskCall(_askPersona, question, options);

        _ = Task.Run(async () =>
        {
            AskResult result;

            try
            {
                result = await handler(call);
            }
            catch (Exception)
            {
                // Swallowed: a fault on the line must surface as NoCarrier on
                // the status register, never as an unobserved task exception.
                result = new AskResult("", -1, true);
            }

            lock (_askLock)
            {
                // A stale delivery — the line was redialed or timed out while
                // this one was in flight — is dropped on the floor.
                if (_askSeq == seq)
                {
                    _askDelivery = result;
                }
            }
        });
    }

    /// <summary>
    /// One tick of ASK, clocked by <see cref="SetPads"/> so the live
    /// console and the headless boot test drive it identically. The chip keeps
    /// its own tick counter — <see cref="Frame"/> is assigned by the host and
    /// cannot be trusted for durations.
    /// </summary>
    private void TickAsk()
    {
        _askTicks++;

        if (_askStatus == AskStatus.Busy)
        {
            AskResult? delivery;

            lock (_askLock)
            {
                delivery = _askDelivery;
                _askDelivery = null;
            }

            if (delivery == null && _askLoopbackPending && _askTicks - _askStartedTick >= AskLoopbackTicks)
            {
                // The loopback plug: no line is attached, so the chip answers
                // for itself — deterministically, for the headless boot test.
                delivery = _askOptions == null
                    ? new AskResult(AskLoopbackReply, -1, false)
                    : new AskResult(_askOptions[0], 0, false);
                _askLoopbackPending = false;
            }

            if (delivery != null)
            {
                if (delivery.Failed)
                {
                    EnterAskFailed();
                }
                else
                {
                    _replyFull = delivery.Text;
                    _askChoice = delivery.Choice;
                    _askStatus = AskStatus.Replying;
                    _replyStartedTick = _askTicks;
                }
            }
            else if (_askTicks - _askStartedTick >= AskTimeoutTicks)
            {
                EnterAskFailed();
            }
        }

        if (_askStatus == AskStatus.Replying)
        {
            var elapsed = _askTicks - _replyStartedTick;
            var delivered = elapsed * ReplyBytesPerSecond / Demake64.TicksPerSecond;
            var visible = Math.Min(_replyFull.Length, delivered);
            _reply = _replyFull[..visible];

            if (visible == _replyFull.Length)
            {
                _askStatus = AskStatus.Done;
                _askSettleTick = _askTicks + AskSettleTicks;
            }
        }
    }

    private void EnterAskFailed()
    {
        _askStatus = AskStatus.Failed;
        _replyFull = "";
        _reply = "";
        _askChoice = -1;
        _askLoopbackPending = false;
        _askSettleTick = _askTicks + AskSettleTicks;
    }
}
