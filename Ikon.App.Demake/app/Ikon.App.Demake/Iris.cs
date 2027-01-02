namespace Ikon.App.Demake;

/// <summary>
/// Chip wire opcodes. Each frame is a self-contained display+audio list: opcode
/// byte followed by little-endian arguments. The browser-side chips execute the
/// list verbatim; a dropped frame self-heals because the next one re-asserts
/// everything.
/// </summary>
internal static class IrisOp
{
    public const byte Cls = 0x01;
    public const byte Copper = 0x02;
    public const byte Layer = 0x04;
    public const byte Pal = 0x05;
    public const byte CopperPal = 0x06;
    public const byte CopperScroll = 0x07;
    public const byte Spr = 0x10;
    public const byte SprS = 0x11;
    public const byte Rect = 0x20;
    public const byte Line = 0x21;
    public const byte Circ = 0x22;
    public const byte MapSet = 0x08;
    public const byte MapRow = 0x09;
    public const byte MapShift = 0x0A;
    public const byte LayerBlend = 0x80;
    public const byte LayerMeta = 0x81;
    public const byte LayerTrim = 0x82;
    public const byte Bend = 0x83;
    public const byte Form = 0x84;
    public const byte Print = 0x30;
    public const byte PrintSmall = 0x31;
    public const byte Vox = 0x50;
    public const byte Vox2 = 0x51;
    public const byte VoxFilt = 0x52;
    public const byte VoxSend = 0x53;
    public const byte VoxRev = 0x54;
    public const byte VoxCho = 0x55;
    public const byte VoxVFilt = 0x56;
}

/// <summary>
/// Wire-level constants shared with the client silicon.
/// </summary>
internal static class Iris
{
    /// <summary>The reverb tank's register block — one byte per control, no padding.</summary>
    public const int ReverbProgramBytes = 28;

    /// <summary>The chorus block: the EMU8000's five words plus this board's three.</summary>
    public const int ChorusProgramBytes = 8;
}

/// <summary>
/// Builds one frame's chip command buffer. The hardware limits are enforced
/// HERE, at the encoder — a cart cannot express an off-palette color (color
/// bytes are masked to seven bits: the 64-entry master palette and the
/// half-brite bit) and sprites past the per-frame budget are dropped exactly
/// like real silicon dropped them.
/// </summary>
internal sealed class IrisFrame
{
    /// <summary>Sprites per frame — beyond this IRIS drops them, like the real chips did.</summary>
    public const int MaxSpritesPerFrame = 128;

    /// <summary>
    /// Copper list RAM, in entries. The copper runs down the frame once; when
    /// the list is full the remaining writes never execute, exactly as a real
    /// copper list that ran off its end.
    /// </summary>
    public const int MaxCopperWritesPerFrame = 256;

    /// <summary>
    /// Sound register writes per frame. Five voices only need five; the
    /// headroom is for effects layered over music. Past it, writes drop like
    /// over-budget sprites — a runaway loop cannot flood the wire.
    /// </summary>
    public const int MaxVoxWritesPerFrame = 40;

    /// <summary>
    /// Effects board writes per frame — its own budget, so a cart that leans
    /// on the board cannot starve its own voices out of the sound budget.
    /// </summary>
    public const int MaxEfxWritesPerFrame = 8;

    /// <summary>
    /// Tile RAM pokes per frame — the vblank window. A level's worth of cells
    /// stages over a few frames behind a fade, exactly like writing nametables
    /// in 1985; past the budget, pokes drop.
    /// </summary>
    public const int MaxMapWritesPerFrame = 64;

    private byte[] _buffer = new byte[4096];
    private int _length;
    private int _spriteCount;
    private int _copperWrites;
    private int _voxWrites;
    private int _mapWrites;
    private int _efxWrites;

    public void Reset()
    {
        _length = 0;
        _spriteCount = 0;
        _copperWrites = 0;
        _voxWrites = 0;
        _mapWrites = 0;
        _efxWrites = 0;
    }

    public byte[] ToArray()
    {
        var result = new byte[_length];
        Array.Copy(_buffer, result, _length);
        return result;
    }

    public void Cls(byte color)
    {
        WriteByte(IrisOp.Cls);
        WriteColor(color);
    }

    public void Copper(IReadOnlyList<(byte Height, byte Color)> bands)
    {
        WriteByte(IrisOp.Copper);
        WriteByte((byte)Math.Min(bands.Count, 255));

        foreach (var (height, color) in bands)
        {
            WriteByte(height);
            WriteColor(color);
        }
    }

    public void Layer(byte layer, int scrollX, int scrollY)
    {
        WriteByte(IrisOp.Layer);
        WriteByte(layer);
        WriteInt16(scrollX);
        WriteInt16(scrollY);
    }

    /// <summary>
    /// How a layer combines with what is under it, for this frame.
    ///
    /// A register write of its own rather than a wider Layer command: the
    /// extended range carries a length byte, so a client that predates colour
    /// math skips it and draws the layer opaque instead of desyncing on a
    /// command it decoded one byte short.
    /// </summary>
    public void LayerBlend(byte layer, byte blend)
    {
        WriteByte(IrisOp.LayerBlend);
        WriteByte(2);
        WriteByte(layer);
        WriteByte(blend);
    }

    /// <summary>
    /// Rewire what a layer IS — kind, fill and mask — mid-session. A scene
    /// change swaps materials by rewriting these registers, the way a scroll
    /// register rewrites where a layer looks. Extended, so an older client
    /// skips it.
    /// </summary>
    public void LayerMeta(byte layer, byte kind, ushort fill, int maskLayer, ushort maskSet, byte bend)
    {
        WriteByte(IrisOp.LayerMeta);
        WriteByte(8);
        WriteByte(layer);
        WriteByte(kind);
        WriteUInt16(fill);
        WriteByte(maskLayer < 0 ? (byte)0xFF : (byte)maskLayer);
        WriteUInt16(maskSet);
        WriteByte(bend);
    }

    /// <summary>
    /// A FORM: a transient shape CSG'd into layers' coverage. Shape and op in
    /// flags, world points and radius in Q12.4 pixels, and the layer set it
    /// touches.
    /// </summary>
    public void Form(byte index, byte flags, short ax, short ay, short bx, short by, ushort r, ushort layers)
    {
        WriteByte(IrisOp.Form);
        WriteByte(14);
        WriteByte(index);
        WriteByte(flags);
        WriteInt16(ax);
        WriteInt16(ay);
        WriteInt16(bx);
        WriteInt16(by);
        WriteUInt16(r);
        WriteUInt16(layers);
    }

    /// <summary>
    /// A BEND: where a draw is seen from. Offset in Q12.4 pixels, INVERSE
    /// scale in Q4.12, angle in turns Q0.16; a derived bend adds bend 0's
    /// offset through its ratio — one camera register, seven depths.
    /// </summary>
    public void Bend(byte index, bool derived, short ox, short oy, ushort invScale, ushort angle, ushort ratio)
    {
        WriteByte(IrisOp.Bend);
        WriteByte(12);
        WriteByte(index);
        WriteByte((byte)(derived ? 1 : 0));
        WriteInt16(ox);
        WriteInt16(oy);
        WriteUInt16(invScale);
        WriteUInt16(angle);
        WriteUInt16(ratio);
    }

    /// <summary>
    /// TRIM: dress a masked layer's edge with an ink band of `width` coverage
    /// units, its threshold modulated by an ornament wave. Width 0 undresses.
    /// </summary>
    public void LayerTrim(byte layer, byte width, byte ink, byte orn, byte period)
    {
        WriteByte(IrisOp.LayerTrim);
        WriteByte(5);
        WriteByte(layer);
        WriteByte(width);
        WriteByte(ink);
        WriteByte(orn);
        WriteByte(period);
    }

    /// <summary>bank 0xFF = the tile's own bank; anything else overrides (hardware recoloring).</summary>
    public void Spr(int tile, int x, int y, bool flipX, bool flipY, byte bank, byte blend)
    {
        if (_spriteCount >= MaxSpritesPerFrame)
        {
            return;
        }

        _spriteCount++;
        WriteByte(IrisOp.Spr);
        WriteUInt16(tile);
        WriteInt16(x);
        WriteInt16(y);
        // Blend rides bits two and three, which were spare — so colour math
        // needed no new opcode, and a client older than it draws the sprite
        // opaque instead of skipping it.
        WriteByte((byte)((flipX ? 1 : 0) | (flipY ? 2 : 0) | ((blend & 3) << 2)));
        WriteByte(bank == 0xFF ? (byte)0xFF : (byte)(bank & 0x1F));
    }

    /// <summary>Rewrite one palette bank's 16 master-color registers.</summary>
    public void Pal(int bank, ReadOnlySpan<byte> colors)
    {
        WriteByte(IrisOp.Pal);
        WriteByte((byte)(bank & 0x1F));

        for (var slot = 0; slot < 16; slot++)
        {
            WriteColor(slot < colors.Length ? colors[slot] : (byte)0);
        }
    }

    /// <summary>
    /// Schedule a bank rewrite for the moment the beam reaches a scanline.
    /// Everything drawn from that line down sees the new registers, so one tile
    /// sheet can wear a different colorway in every horizontal band.
    /// </summary>
    public void CopperPal(int scanline, int bank, ReadOnlySpan<byte> colors)
    {
        if (_copperWrites >= MaxCopperWritesPerFrame)
        {
            return;
        }

        _copperWrites++;
        WriteByte(IrisOp.CopperPal);
        WriteByte((byte)Math.Clamp(scanline, 0, 255));
        WriteByte((byte)(bank & 0x1F));

        for (var slot = 0; slot < 16; slot++)
        {
            WriteColor(slot < colors.Length ? colors[slot] : (byte)0);
        }
    }

    /// <summary>
    /// Schedule a layer scroll change at a scanline — per-line parallax, the
    /// trick the whole copper exists for.
    /// </summary>
    public void CopperScroll(int scanline, int layer, int scrollX, int scrollY)
    {
        if (_copperWrites >= MaxCopperWritesPerFrame)
        {
            return;
        }

        _copperWrites++;
        WriteByte(IrisOp.CopperScroll);
        WriteByte((byte)Math.Clamp(scanline, 0, 255));
        WriteByte((byte)(layer & 0x03));
        WriteInt16(scrollX);
        WriteInt16(scrollY);
    }

    public void Rect(int x, int y, int w, int h, byte color, bool fill)
    {
        WriteByte(IrisOp.Rect);
        WriteInt16(x);
        WriteInt16(y);
        WriteUInt16(w);
        WriteUInt16(h);
        WriteColor(color);
        WriteByte((byte)(fill ? 1 : 0));
    }

    public void Line(int x1, int y1, int x2, int y2, byte color)
    {
        WriteByte(IrisOp.Line);
        WriteInt16(x1);
        WriteInt16(y1);
        WriteInt16(x2);
        WriteInt16(y2);
        WriteColor(color);
    }

    public void Circ(int x, int y, int r, byte color, bool fill)
    {
        WriteByte(IrisOp.Circ);
        WriteInt16(x);
        WriteInt16(y);
        WriteUInt16(r);
        WriteColor(color);
        WriteByte((byte)(fill ? 1 : 0));
    }

    public void Print(string text, int x, int y, byte color)
    {
        var bytes = Encoding.ASCII.GetBytes(text.Length <= 255 ? text : text[..255]);
        WriteByte(IrisOp.Print);
        WriteInt16(x);
        WriteInt16(y);
        WriteColor(color);
        WriteByte((byte)bytes.Length);

        foreach (var b in bytes)
        {
            WriteByte(b);
        }
    }

    /// <summary>
    /// One legacy VOX register write: channel role is fixed in hardware (0-1
    /// pulse, 2 triangle, 3 saw, 4 noise); param is duty for pulse, pitch for
    /// noise. The decoder normalizes this into the VOX2 register file with the
    /// instant-attack/short-release envelope, so old streams sound unchanged.
    /// </summary>
    public void Vox(int channel, int param, int freqHz, int volume)
    {
        if (_voxWrites++ >= MaxVoxWritesPerFrame)
        {
            return;
        }

        WriteByte(IrisOp.Vox);
        WriteByte((byte)Math.Clamp(channel, 0, 4));
        WriteByte((byte)Math.Clamp(param, 0, 15));
        WriteUInt16(freqHz);
        WriteByte((byte)Math.Clamp(volume, 0, 255));
    }

    /// <summary>
    /// One VOX2 register write — the full voice state, atomically: any voice
    /// can select any waveform; frequency rides in quarter-Hz so vibrato works
    /// at bass pitches (for noise it clocks the LFSR); shape is pulse width
    /// (1-254); flags are RETRIG/SYNC/RING (sync and ring modulate by the
    /// PREVIOUS voice, circular); AD and SR are SID-style envelope rate
    /// nibbles.
    /// </summary>
    public void Vox2(int voice, int wave, double freqHz, int volume, int shape, int flags, byte ad, byte sr, byte detune)
    {
        if (_voxWrites++ >= MaxVoxWritesPerFrame)
        {
            return;
        }

        WriteByte(IrisOp.Vox2);
        WriteByte((byte)Math.Clamp(voice, 0, 4));
        WriteByte((byte)Math.Clamp(volume, 0, 255));
        WriteUInt16((int)Math.Round(Math.Clamp(freqHz, 0, 16383.75) * 4));
        WriteByte((byte)(wave & 0x0F));
        WriteByte((byte)Math.Clamp(shape, 0, 254));
        WriteByte((byte)(flags & 0x07));
        WriteByte(ad);
        WriteByte(sr);
        WriteByte(detune);
    }

    /// <summary>
    /// One voice's own filter setting. Immediate-mode like everything else:
    /// stop asserting it and the voice falls back to the console-wide filter.
    /// A voice with its own filter is filtered outright — the send trim and
    /// the processor wet govern the voices reading the broadcast, which is the
    /// console filter they were written for.
    /// </summary>
    public void VoxVFilt(int voice, int cutoffHz, int resonance, int mode)
    {
        if (_voxWrites++ >= MaxVoxWritesPerFrame)
        {
            return;
        }

        WriteByte(IrisOp.VoxVFilt);
        WriteByte((byte)Math.Clamp(voice, 0, 4));
        WriteUInt16((int)Math.Round(Math.Clamp(cutoffHz, 1, 16383.75) * 4));
        WriteByte((byte)Math.Clamp(resonance, 0, 255));
        WriteByte((byte)(mode & 0x07));
    }

    /// <summary>
    /// Small text. The glyphs are 3x5 — below what a hard raster can hold —
    /// and the chip renders them with a dim halo and warm/cool edges so the
    /// tube's phosphor triad carries what the pixels cannot. The cart only
    /// asks; the font ROM does the trick.
    /// </summary>
    public void PrintSmall(string text, int x, int y, byte color)
    {
        var bytes = Encoding.ASCII.GetBytes(text.Length <= 255 ? text : text[..255]);
        WriteByte(IrisOp.PrintSmall);
        WriteInt16(x);
        WriteInt16(y);
        WriteColor(color);
        WriteByte((byte)bytes.Length);

        foreach (var b in bytes)
        {
            WriteByte(b);
        }
    }

    /// <summary>
    /// One voice's channel strip: where it sits, how loud it is, and how much
    /// of it each of the three processors gets. Level is the fader and the
    /// three trims multiply against each processor's global wet, so an
    /// unasserted voice runs full and centered through whatever the globals
    /// are doing. The trims tap AHEAD of the fader, which is why level 0 with
    /// a trim up is that voice heard through the effect alone. Voice 5 is
    /// speech.
    /// </summary>
    public void VoxSend(int voice, int pan, int level, int filter, int reverb, int chorus)
    {
        if (_efxWrites++ >= MaxEfxWritesPerFrame)
        {
            return;
        }

        WriteByte(IrisOp.VoxSend);
        WriteByte((byte)Math.Clamp(voice, 0, 5));
        WriteByte((byte)Math.Clamp(pan, 0, 255));
        WriteByte((byte)Math.Clamp(level, 0, 255));
        WriteByte((byte)Math.Clamp(filter, 0, 255));
        WriteByte((byte)Math.Clamp(reverb, 0, 255));
        WriteByte((byte)Math.Clamp(chorus, 0, 255));
    }

    /// <summary>
    /// The reverb tank's twenty-eight registers, written whole. Asserting the
    /// block is what opens the reverb's send; a frame that omits it closes the
    /// send and lets the tail ring out, but the tank KEEPS these values. On an
    /// unreliable wire, re-tuning twenty-eight coefficients because one
    /// datagram went missing would warble every tail — so the gate is
    /// immediate-mode and the coefficient RAM holds, which is how a real
    /// effects board behaved too.
    /// </summary>
    public void VoxReverb(in VoxReverbProgram program, int wet)
    {
        if (_efxWrites++ >= MaxEfxWritesPerFrame)
        {
            return;
        }

        Span<byte> block = stackalloc byte[Iris.ReverbProgramBytes];
        program.Pack(block);
        WriteByte(IrisOp.VoxRev);
        WriteByte((byte)Math.Clamp(wet, 0, 255));

        foreach (var register in block)
        {
            WriteByte(register);
        }
    }

    /// <summary>The chorus block, on the same terms as the reverb's.</summary>
    public void VoxChorus(in VoxChorusProgram program, int wet)
    {
        if (_efxWrites++ >= MaxEfxWritesPerFrame)
        {
            return;
        }

        Span<byte> block = stackalloc byte[Iris.ChorusProgramBytes];
        program.Pack(block);
        WriteByte(IrisOp.VoxCho);
        WriteByte((byte)Math.Clamp(wet, 0, 255));

        foreach (var register in block)
        {
            WriteByte(register);
        }
    }

    /// <summary>
    /// The global filter registers. Immediate-mode like every voice: a frame
    /// that does not assert them collapses the routing to bypass.
    /// </summary>
    public void VoxFilt(int cutoffHz, int resonance, int mode, int wet)
    {
        if (_voxWrites++ >= MaxVoxWritesPerFrame)
        {
            return;
        }

        WriteByte(IrisOp.VoxFilt);
        WriteUInt16(Math.Clamp(cutoffHz, 0, 16000));
        WriteByte((byte)Math.Clamp(resonance, 0, 255));
        WriteByte((byte)(mode & 0x07));
        WriteByte((byte)Math.Clamp(wet, 0, 255));
    }


    /// <summary>
    /// A COMPUTED sprite: a surface evaluated in the sprite's own frame, at
    /// its own moment. Nothing is stored; every instance is its own picture.
    /// </summary>
    public void SprS(ushort fill, int x, int y, int size, int phase, byte blend, byte bend = 0)
    {
        WriteByte(IrisOp.SprS);
        WriteUInt16(fill);
        WriteInt16(x);
        WriteInt16(y);
        WriteByte((byte)Math.Clamp(size, 4, 64));
        WriteUInt16(phase);
        WriteByte((byte)(blend & 3));
    }

    /// <summary>One tile RAM poke — the world changes mid-play, like real VRAM.</summary>
    public void MapSet(int layer, int x, int y, int tile)
    {
        if (_mapWrites++ >= MaxMapWritesPerFrame)
        {
            return;
        }

        WriteByte(IrisOp.MapSet);
        WriteByte((byte)Math.Clamp(layer, 0, 7));
        WriteByte((byte)Math.Clamp(x, 0, 255));
        WriteByte((byte)Math.Clamp(y, 0, 255));
        WriteUInt16(tile);
    }

    /// <summary>
    /// One row of tile RAM, verbatim — the self-heal stream. The server sends
    /// one row per layer per frame in rotation, so a dropped MAPSET always
    /// heals within a couple of seconds. Not budgeted: the chip emits it, not
    /// the cart.
    /// </summary>
    public void MapRow(int layer, int y, ReadOnlySpan<ushort> cells)
    {
        WriteByte(IrisOp.MapRow);
        WriteByte((byte)Math.Clamp(layer, 0, 7));
        WriteByte((byte)Math.Clamp(y, 0, 255));
        WriteByte((byte)Math.Min(255, cells.Length));

        for (var i = 0; i < Math.Min(255, cells.Length); i++)
        {
            WriteUInt16(cells[i]);
        }
    }

    /// <summary>
    /// Shift a whole layer's cells, wrapping — line clears, conveyors, and
    /// streaming worlds in one register write.
    /// </summary>
    public void MapShift(int layer, int dx, int dy)
    {
        if (_mapWrites++ >= MaxMapWritesPerFrame)
        {
            return;
        }

        WriteByte(IrisOp.MapShift);
        WriteByte((byte)Math.Clamp(layer, 0, 7));
        WriteByte(unchecked((byte)(sbyte)Math.Clamp(dx, -128, 127)));
        WriteByte(unchecked((byte)(sbyte)Math.Clamp(dy, -128, 127)));
    }

    private void WriteColor(byte color)
    {
        // The palette IS the color space: 7 bits, nothing else exists. Six of
        // them choose the color and the seventh halves its brightness.
        WriteByte((byte)(color & 0x7F));
    }

    private void WriteByte(byte value)
    {
        if (_length >= _buffer.Length)
        {
            Array.Resize(ref _buffer, _buffer.Length * 2);
        }

        _buffer[_length++] = value;
    }

    private void WriteInt16(int value)
    {
        var clamped = (short)Math.Clamp(value, short.MinValue, short.MaxValue);
        WriteByte((byte)(clamped & 0xFF));
        WriteByte((byte)((clamped >> 8) & 0xFF));
    }

    private void WriteUInt16(int value)
    {
        var clamped = (ushort)Math.Clamp(value, 0, ushort.MaxValue);
        WriteByte((byte)(clamped & 0xFF));
        WriteByte((byte)((clamped >> 8) & 0xFF));
    }
}
