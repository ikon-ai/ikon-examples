namespace Ikon.App.Demake;

/// <summary>Emerge's structured answer: the complete cart source, nothing else.</summary>
public record ForgedSource(string CSharpSource);

/// <summary>
/// The Maker: prompt → cartridge. Emerge writes the C# against the chip
/// manual, the compiler enforces the fence, and a headless boot test plays the
/// cart for five simulated seconds before it is allowed near the shelf.
/// Compile and runtime failures go back to the model for up to two repairs.
/// </summary>
internal static class CartForge
{
    private const int Attempts = 3;
    private const int BootTestTicks = 300;
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(30);

    public static async Task<(CompiledCart Compiled, string Source)> ForgeAsync(
        string request, Action<string> status, LLMModel? model = null)
    {
        var writer = model ?? LLMModel.Claude55Sonnet;
        var source = "";
        var error = "";

        for (var attempt = 1; attempt <= Attempts; attempt++)
        {
            status(attempt == 1 ? "Writing the game" : $"Fixing a problem, try {attempt} of {Attempts}");

            ForgedSource result;

            try
            {
                // Generation can mid-stream stall; the timeout turns a wedge
                // into a retry instead of a forever-spinning forge. Ten minutes
                // is throughput headroom for a big cart, not patience for a hang.
                using var stallGuard = new CancellationTokenSource(TimeSpan.FromMinutes(10));

                result = await Emerge.Run<ForgedSource>(writer, pass =>
                {
                    pass.Command = BuildCommand(request, source, error);
                    // A whole game cart is far past the 4000-token default. The
                    // manual is complete enough that long deliberation mostly
                    // costs wall clock — keep thinking short, writing roomy.
                    // A lower ceiling cuts a big game off in the middle of its source.
                    pass.MaxOutputTokens = 60000;

                    // Ask on whichever dial the writer actually reads. A budget handed to an
                    // effort-reading model is not refused, it is simply never turned — the pass
                    // then writes a whole cart with none of the deliberation it asked for.
                    switch (Emerge.GetCapabilities(writer).AcceptedReasoningDial)
                    {
                        case ReasoningDial.TokenBudget:
                        {
                            pass.ReasoningTokenBudget = 3000;
                            break;
                        }

                        case ReasoningDial.Effort:
                        {
                            pass.ReasoningEffort = ReasoningEffort.Low;
                            break;
                        }
                    }
                }, stallGuard.Token);
            }
            catch (OperationCanceledException)
            {
                error = "generation stalled and was cut off after 10 minutes";
                continue;
            }

            source = StripFences(result.CSharpSource);

            try
            {
                status("Testing the game");

                var compiled = await Task.Run(() =>
                {
                    var built = CartCompiler.Compile(source);
                    BootTest(built);
                    return built;
                }).WaitAsync(TestTimeout);

                return (compiled, source);
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
        }

        throw new InvalidOperationException($"The forge gave up: {error}");
    }

    /// <summary>
    /// Five simulated seconds on a virtual pad: Init, then Update+Draw every
    /// tick with buttons mashed on a cycle. The cart must survive and must
    /// actually draw something.
    /// </summary>
    internal static void BootTest(CompiledCart compiled) => BootTest(compiled.Instantiate);

    /// <inheritdoc cref="BootTest(CompiledCart)"/>
    /// <param name="make">A factory for the ROM under test — the gate boots two
    /// fresh instances and compares them, so one instance is not enough.</param>
    /// <param name="shelf">
    /// The ROM directory, for a cart that reads one. A forged cart never does,
    /// but the kickstart IS the shelf browser and draws whatever slot the
    /// cursor is on — with no catalogue that is a null on its first frame,
    /// which says nothing about the ROM and everything about the harness.
    /// </param>
    internal static void BootTest(Func<Cart> make, IReadOnlyList<CartSlot>? shelf = null)
    {
        // Two identical runs must weave identical frames: the chip has no
        // clocks and no network, and its randomness flows from a seedable
        // Rnd, so any divergence is a cart reaching outside the chip — the
        // defect that would make a saved run play differently.
        var first = BootRun(make(), shelf);
        var second = BootRun(make(), shelf);

        for (var tick = 0; tick < first.Length; tick++)
        {
            if (first[tick] != second[tick])
            {
                throw new InvalidOperationException(
                    $"The cart is not deterministic — two seeded runs diverged at frame {tick}");
            }
        }
    }

    private static ulong[] BootRun(Cart cart, IReadOnlyList<CartSlot>? shelf)
    {
        var chip = new Chip();
        chip.Reseed(42);

        if (shelf is { Count: > 0 })
        {
            chip.LoadCatalogue(shelf, 0);
        }
        Pad[] mash = [Pad.None, Pad.Right, Pad.Right | Pad.A, Pad.Down, Pad.Left, Pad.B, Pad.Up, Pad.Start];
        var hashes = new ulong[BootTestTicks];

        try
        {
            for (var tick = 0; tick < BootTestTicks; tick++)
            {
                var buttons = new uint[Demake64.MaxPads];
                buttons[0] = (uint)mash[tick / 20 % mash.Length];
                chip.SetPads(buttons, [true, false, false, false]);
                chip.Frame = tick;
                chip.Iris.Reset();

                if (tick == 0)
                {
                    CartGuard.Run(() => cart.Init(chip));
                }

                CartGuard.Run(() =>
                {
                    cart.Update(chip);
                    cart.Draw(chip);
                });

                var stream = chip.Iris.ToArray();

                if (tick == 5 && stream.Length == 0)
                {
                    throw new InvalidOperationException("The cart draws nothing — Draw must emit at least a Cls");
                }

                var hash = 14695981039346656037ul;

                foreach (var b in stream)
                {
                    hash = (hash ^ b) * 1099511628211ul;
                }

                hashes[tick] = hash;
            }
        }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            throw new InvalidOperationException($"The cart crashed during the boot test: {ex.GetType().Name}: {ex.Message}");
        }

        return hashes;
    }

    private static string StripFences(string source)
    {
        var trimmed = source.Trim();

        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            var firstNewline = trimmed.IndexOf('\n');
            var lastFence = trimmed.LastIndexOf("```", StringComparison.Ordinal);

            if (firstNewline >= 0 && lastFence > firstNewline)
            {
                trimmed = trimmed[(firstNewline + 1)..lastFence].Trim();
            }
        }

        return trimmed;
    }

    private static string BuildCommand(string request, string previousSource, string previousError)
    {
        var repair = previousError.Length == 0
            ? ""
            : $"""

              YOUR PREVIOUS ATTEMPT:
              {previousSource}

              IT FAILED WITH:
              {previousError}

              Output the corrected COMPLETE source.
              """;

        return $$"""
            You are writing a cartridge for the DEMAKE 64 fantasy console. Output ONLY the complete C# source of one cart class (in CSharpSource).

            THE HARDWARE
            - 384x216 screen, 60 fps. Colors are byte indices into a fixed 64-color palette, and Demake64.Half(color) gives ANY of them at half brightness — 128 on screen, and every color has a shadow in its own hue, which is what shading costs nothing here. Named colors: Ink.White, Ink.Paper, Ink.Silver, Ink.Grey, Ink.Slate, Ink.Night (darkest), Ink.Sand, Ink.Tan, Ink.Brown, Ink.Rose, Ink.Coral, Ink.Red, Ink.DeepRed, Ink.Pink, Ink.Magenta, Ink.Gold, Ink.Amber, Ink.Sun, Ink.Cream, Ink.Lime, Ink.Green, Ink.Forest, Ink.Mint, Ink.Teal, Ink.Sky, Ink.Ice, Ink.Sea, Ink.Blue, Ink.Lavender, Ink.Purple.
            - Up to 4 pads. chip.Btn(pad, Pad.Up/Down/Left/Right/A/B/Start) = held; chip.BtnP(...) = pressed this tick; chip.IsConnected(pad); chip.ConnectedPads.

            THE CONTRACT
            public sealed class YourCart : Cart with overrides: string Id (lowercase slug), string Title (UPPERCASE), string Blurb (one short UPPERCASE line), void Init(Chip chip), void Update(Chip chip), void Draw(Chip chip). Update and Draw run every tick at 60 fps. All state lives in instance fields; a restart constructs a fresh instance. chip.Frame is the tick counter; chip.Rnd is your only Random.

            DRAWING — primitives, which need no assets at all
            chip.Cls(color); chip.Line(x1,y1,x2,y2,color); chip.Circ(x,y,r,color,fill:); chip.Rect(x,y,w,h,color,fill:); chip.Print("TEXT",x,y,color) (5x7 font, 6px per char); chip.PrintCentered("TEXT",y,color). The font is 7px tall and the raster ends at y=216: text with y > 208 gets CLIPPED — keep the last text row at y <= 206, and keep on-screen text SPARSE (one short legend line, not two).

            TILES AND SPRITES, all in the CONSTRUCTOR (override `int TileSize => 8;` for dense 8x8 tiles — 48x27 cells; default 16 = 24x13 (bottom row half-clipped: the raster is 216 = 13.5 tiles); sprites draw at tile size, big heroes = composites of several Spr calls):
            var bank = AddBank(".7p0n");  // slot chars: position = slot, '.' at position 0 = transparent; chars index the master palette charset "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz+/". Each char may appear ONCE per bank — a slot is named by its color. A cart gets 32 banks.
            var shaded = AddBank(".7p0n", ".abcd");  // optional SHADOW alphabet: a second character per slot meaning "that slot at half brightness". So '7' is the color and 'a' is its shadow — fifteen slots carry fifteen colors AND their fifteen shadows, costing no slot and no bank. Shading is free here; use it.
            var tile = AddTile(bank, /* exactly 16 strings of exactly 16 chars, only '.' or chars present in that bank */);
            Draw with chip.Spr(tile, x, y, flipX, flipY, bank: otherBank) — a bank override recolors the same tile. Tile maps: override MapWidth/MapHeight/MapLayers (ushort[][] of tile ids, row-major) and draw with chip.Layer(0). Map cells are USHORT, so every assignment into one needs an explicit cast — `map[i] = (ushort)tileId;` — and a tile id held in an int will not convert on its own (CS0266). 0xFFFF is the empty cell. chip.Pal(bank, sixteenMasterIndexBytes) rewrites a bank's colors any frame (palette cycling) — and those bytes are full 7-bit colors, so Demake64.Half(Ink.Red) is a legal register value. Banks are REGISTERS, not constants: rewriting one between sprite groups is how one character tile becomes six different characters, and how day becomes dusk without new art. The map is TILE RAM, mutable at runtime: chip.MapSet(layer, x, y, tileId) pokes one cell (64 pokes/frame budget — stage big loads over frames), chip.MapGet reads, chip.MapShift(layer, dx, dy) shifts a whole layer with wrap (line clears, conveyors, streaming worlds). Changes self-heal to every client.

            SOUND (VOX2 silicon, immediate-mode: assert every frame while it should sound; an unasserted voice releases)
            chip.Pulse(0 or 1, freqHz, vol 0-255, duty 0-3); chip.Triangle(freq, vol); chip.Saw(freq, vol); chip.Noise(vol, pitch 0-15). Optional named args on all four: env: Adsr.Pluck/Pad/Perc/Organ or new Adsr(a,d,s,r) (SID nibbles 0-15), retrig:true on the event frame. Pulse extras: width: 1-254 (continuous PWM, overrides duty), and sync:/ring: (modulated by the previous voice).
            Raw register form (any voice 0-4, any wave): chip.Vox(voice, VoxWave.Pulse/Tri/Saw/Noise, freqHz, vol, shape:, env:, retrig:, sync:, ring:). The frequency register drives every wave — for Noise it clocks the LFSR (2000 = dark rumble, 13000 = bright hiss); shape is pulse width only.
            THREE PROCESSORS, one call each, all immediate-mode (assert every frame): chip.Filter(cutoffHz, resonance 0-255, VoxFilter.Low/Band/High/Notch, wet: 0-255) — sweep cutoffHz per frame for the classic filter run; chip.Reverb(VoxReverb.Hall2, wet: 140); chip.Chorus(VoxChorus.Chorus2, wet: 120). Each is complete alone — one Reverb call is audible reverb across the console with nothing else written.
            PER-VOICE STRIP: chip.Mix(voice, level:, pan: -100..100, filter:, reverb:, chorus:) — every field optional and only what you name is written, so layers compose. level is the fader; the three trims are 0-255 and MULTIPLY against each processor's wet, defaulting to full, so a voice you never mention still sounds right. Trims tap ahead of the fader: chip.Mix(0, level: 0) with a processor running is that voice heard through the effect ALONE, which is the only way to reach fully wet. Voice Chip.SpeechVoice (5) is the narrator.
            A SONG PLACES ITSELF: tracker instruments take pan/reverb/chorus/filter alongside adsr/pw/vib, so put the arrangement in the [inst] block and let the cart ride only the faders. Reverb programs: Room1 Room2 Room3 Hall1 Hall2 Plate Delay PanningDelay. Chorus: Chorus1 Chorus2 Chorus3 Chorus4 Feedback Flanger ShortDelay ShortDelayFeedback.
            The programs are register blocks, not presets with knobs behind them: 28 bytes of reverb (four input diffusers, the tank's eight delay-line lengths, per-branch damping and feedback, bass multiplier, pre-delay, echo feedback, crossfeed, bandwidth, modulation, width, level) and 8 of chorus (Delay, LfoDepth, LfoFreq, Feedback with bit 7 inverting, DelayOffset, Voices, ToReverb, Level). Bend one — VoxReverb.Hall2 with { Line5 = 12, DampLeft = 0 } — or write your own block. Nothing is validated: every feedback path saturates, so an abusive register howls instead of breaking, and sweeping a length register per frame bends pitch like tape.
            EASY SFX: a field `private VoxFxSlot _fx;` — on the event `_fx.Fire(chip, VoxFxKind.Coin);` and EVERY Update `_fx.Play(chip);` (unconditional; an idle slot is silent and free). Kinds: Coin Laser Zap Explode Jump Hurt PowerUp Thud. Use several slots for overlapping effects. An effect briefly steals its voice from the music and hands it back — authentic ducking, no management needed.
            Music: a field `private readonly VoxTracker _music = VoxTracker.Parse("...");` and `_music.Play(chip);` every Update. Tracker text: `tempo = 112`, `order = "A"`, optional header instruments (`p1 = lead` — pulse presets: lead airy pluck hollow bass arpmajor arpminor; tri: organ softbass flute; saw: bass brass acid airy), then `[A]` with channel lines p1/p2/tri/saw/noi — tokens are notes C0-B7 (# for sharp), '-' sustain, '.' rest; the noi channel uses x (kick), h (hat), o (open hat), s (snare). All channel lines in a pattern need the same row count. Custom instrument: `[inst name]` section with `adsr = 0 4 9 5`, `pw = 96`, `pwm = 40 2`, `vib = 15 6`, `arp = 0 4 7`, `vol = 220`, `detune = 11` (cents between the voice's two oscillators — width out of one channel), `cutoff = 1800` + `res = 90` + `fmode = low` (that voice's OWN filter, off the console-wide one); assign with `p2 = name`. Write a slow attack when you want one: the tracker triggers a swelling instrument early by its own attack so it is HEARD on its row, and `anticipate = off` turns that off.
            Speech: chip.Say("SHORT UPPERCASE PHRASE") or chip.Say("...", Voice.Computer) — presets Narrator/Computer/Pilot/Gremlin/Giant/Whisper, tweak via `Voice.Giant with { PitchHz = 50 }`. A new Say cuts the last one off (one mouth). For GO / GAME OVER moments, not for spam.

            SAVES AND SCORES
            chip.Load(pad) returns this player's byte[256]; chip.Save(pad, bytes) writes it; chip.PostScore(pad, score) when a run ends.

            ASK (the query processor — a language coprocessor with bounded query and reply memory; poll it like the pads, never busy-wait)
            chip.Ask is the status register: Idle -> Query/Choose -> Busy -> Replying (chip.Reply fills over the reply bus at 128 bytes a second — render it filling) -> Done (Reply and Choice persist until the next query). AskStatus.Failed means no reply came back — ALWAYS draw something for that state. After Done or Failed the chip settles for 60 frames; earlier queries are silently dropped.
            chip.Persona("WHO THE REPLY SOUNDS LIKE") in Init (max 256 chars, latched; BLANK MEANS BLANK — ASK has no character of its own and will answer plainly). chip.Query("QUESTION") for prose — 256 chars reach the registers. chip.Choose("QUESTION", "OPTION A", "OPTION B") (2-8 options) makes it pick: chip.Choice is the index, chip.Reply the option's text. ASK KEEPS NOTHING BETWEEN QUERIES: anything it must know, the cart writes into the question. Query on real events (a death, a milestone, a shop visit), never every frame; chip.Say(chip.Reply, Voice.Computer) on Done is the classic combo.
            THE ASK LAW: it can answer, it cannot act. ASK cannot draw, press buttons, touch saves or change game state — it returns bytes into reply RAM and the cart decides what they mean.

            RULES
            - Playable within 3 seconds, no menus. When chip.ConnectedPads == 0, draw an attract screen that says PRESS ANY BUTTON TO GRAB A PAD and skip the simulation.
            - Support 1-4 pads where it makes sense (loop pads, check IsConnected). Pad colors by convention: teal, coral, amber, pink.
            - No using directives, no namespace declaration (System, System.Collections.Generic, System.Linq and the chip API are preloaded). Only plain C#, collections, LINQ, Math/MathF, string/StringBuilder and the chip API compile: no File, network, DateTime, Task, Thread, Console, Random, typeof or reflection, and no attributes ([...]), unsafe, stackalloc, async, lock, using statements, # directives or from...select queries. Exactly one class derives from Cart. Random numbers come from the chip.
            - Bright and readable (the daylight rule), fun within 60 seconds, sound effects on the beats that matter.

            A COMPLETE EXAMPLE CART:
            public sealed class BounceCart : Cart
            {
                private float _x = 160, _y = 90, _vx = 2.1f, _vy = 1.4f;
                private int _paddle = 140, _score;
                private bool _over;

                public override string Id => "bounce";
                public override string Title => "BOUNCE";
                public override string Blurb => "KEEP THE SPARK OFF THE FLOOR.";

                public override void Init(Chip chip) { }

                public override void Update(Chip chip)
                {
                    if (chip.ConnectedPads == 0) { return; }
                    if (_over)
                    {
                        if (chip.BtnP(0, Pad.Start)) { _x = 160; _y = 90; _vy = 1.4f; _score = 0; _over = false; }
                        return;
                    }
                    if (chip.Btn(0, Pad.Left)) { _paddle -= 4; }
                    if (chip.Btn(0, Pad.Right)) { _paddle += 4; }
                    _paddle = Math.Clamp(_paddle, 0, 280);
                    _x += _vx; _y += _vy;
                    if (_x < 4 || _x > 316) { _vx = -_vx; }
                    if (_y < 14) { _vy = -_vy; }
                    if (_y > 166 && _x > _paddle && _x < _paddle + 40)
                    {
                        _vy = -Math.Abs(_vy) - 0.05f;
                        _score++;
                        chip.Pulse(0, 700 + _score * 20, 110, 1);
                    }
                    if (_y > 216) { _over = true; chip.Say("GAME OVER"); chip.PostScore(0, _score); }
                }

                public override void Draw(Chip chip)
                {
                    chip.Cls(Ink.Night);
                    if (chip.ConnectedPads == 0) { chip.PrintCentered("PRESS ANY BUTTON TO GRAB A PAD", 86, Ink.Sky); return; }
                    chip.Circ((int)_x, (int)_y, 4, Ink.Amber, fill: true);
                    chip.Line(_paddle, 170, _paddle + 40, 170, Ink.Teal);
                    chip.Print($"SCORE {_score}", 8, 2, Ink.White);
                    if (_over) { chip.PrintCentered("GAME OVER - PRESS START", 86, Ink.Sun); }
                }
            }

            THE CART TO WRITE:
            {{request}}
            {{repair}}
            """;
    }
}
