//! The VOX2 sound chip: five voices, the console-wide filter, the frame clock
//! and the watchdog.
//!
//! Everything here is a state machine over registers with no I/O of any kind,
//! which is what lets the whole audio path be exercised from `cargo test`. The
//! prototype's chip could only be heard, never measured, and every fault it had
//! was found by ear.

use alloc::vec;
use alloc::vec::Vec;

use crate::math;
use crate::spec::VOICES;
use crate::vox::clock::{ClockStats, FrameClock};
use crate::vox::efx::EfxBoard;
use crate::vox::osc::Neighbour;
use crate::vox::regs::{Frame, VoiceRegs};
use crate::vox::speech::{SpeechChip, SpeechVoice};
use crate::vox::voice::{Smoothing, Voice};

/// How long the register stream may stall before the chip gates everything off.
/// A stalled stream must not drone the last note forever — a backgrounded tab
/// is the common case, and it is the one that gets reported as a hang.
const WATCHDOG_SECONDS: f32 = 0.15;

/// Cutoff bounds for the console-wide filter, in hertz.
const CUTOFF_MIN: f32 = 30.0;
const CUTOFF_MAX: f32 = 12_000.0;

/// The sound chip.
pub struct VoxChip {
    sample_rate: f32,
    voices: [Voice; VOICES],
    clock: FrameClock,
    smoothing: Smoothing,
    block_size: usize,

    target_cutoff: f32,
    resonance: f32,
    mode: u8,
    filter_wet: f32,

    efx: EfxBoard,

    speech_chip: SpeechChip,
    speech_dry: Vec<f32>,
    speech_reverb: f32,
    speech_chorus: f32,
    speech_pan_l: f32,
    speech_pan_r: f32,
    speech_level: f32,

    samples_since_frame: f32,
    /// Scratch: last sample's phase per voice, which sync and ring read.
    prev_phase: [f32; VOICES],
    prev_wrapped: [bool; VOICES],
}

impl VoxChip {
    /// A powered-on chip: silent, nothing gated, waiting for its first frame.
    pub fn new(sample_rate: f32) -> Self {
        Self {
            sample_rate,
            voices: core::array::from_fn(|i| Voice::new(i, sample_rate)),
            clock: FrameClock::new(sample_rate),
            smoothing: Smoothing::new(sample_rate, 128),
            block_size: 128,
            target_cutoff: 1000.0,
            resonance: 0.0,
            mode: 0,
            filter_wet: 0.0,
            efx: EfxBoard::new(sample_rate),
            speech_chip: SpeechChip::new(sample_rate),
            speech_dry: vec![0.0; crate::spec::MAX_BLOCK],
            speech_reverb: 0.0,
            speech_chorus: 0.0,
            speech_pan_l: 1.0,
            speech_pan_r: 1.0,
            speech_level: 1.0,
            samples_since_frame: 0.0,
            prev_phase: [0.0; VOICES],
            prev_wrapped: [false; VOICES],
        }
    }

    /// Hand the chip a frame as it arrives off the wire. It is queued, not
    /// applied — see [`crate::vox::clock`] for why that distinction is the
    /// difference between steady playing and unsteady playing.
    pub fn push_frame(&mut self, frame: Frame) {
        // Arrival, not application: the watchdog watches the stream, so a frame
        // sitting in the cushion still counts as the stream being alive.
        self.samples_since_frame = 0.0;
        self.clock.push(frame);
    }

    /// Frame clock counters, for tests and the diagnostics overlay.
    pub fn clock_stats(&self) -> ClockStats {
        self.clock.stats()
    }

    /// The averaged playback cushion, in frames. Drifting away from the target
    /// is what a producer running at the wrong rate looks like from here.
    pub fn clock_depth(&self) -> f64 {
        self.clock.depth()
    }

    /// The envelope level times volume for each voice, as the meters read it.
    pub fn meters(&self) -> [u8; VOICES] {
        core::array::from_fn(|i| self.voices[i].meter())
    }

    /// The speech channel's current sends, which the effects board reads.
    pub fn speech_sends(&self) -> (f32, f32) {
        (self.speech_reverb, self.speech_chorus)
    }

    /// Say something. See [`SpeechChip::speak`] for the one-mouth rule.
    pub fn speak(&mut self, pairs: &[(u8, u8)], voice: SpeechVoice, interrupt: bool) {
        self.speech_chip.speak(pairs, voice, interrupt);
    }

    /// Whether the speech channel is mid-utterance.
    pub fn is_speaking(&self) -> bool {
        self.speech_chip.is_speaking()
    }

    /// Render one block.
    ///
    /// The two send buffers are filled with the mono aux buses for the effects
    /// board to consume; they are tapped ahead of every voice's filter and
    /// fader, as a 1985 desk's aux sends were.
    ///
    /// The speech channel is generated here too. It has no oscillator among the
    /// five voices — it is its own chip — but it shares the send matrix as
    /// voice 5, and its dry path joins the mix before the amplifier, because on
    /// a real board it shared that amplifier too.
    pub fn render(
        &mut self,
        left: &mut [f32],
        right: &mut [f32],
        reverb_send: &mut [f32],
        chorus_send: &mut [f32],
    ) {
        let n = left
            .len()
            .min(right.len())
            .min(reverb_send.len())
            .min(chorus_send.len());

        if n == 0 {
            return;
        }

        self.apply_due_frames(n);
        self.run_watchdog(n);
        self.prepare_block(n);
        self.speech_chip.render(&mut self.speech_dry[..n]);

        let sample_rate = self.sample_rate;
        let filter_wet = self.filter_wet;
        let smoothing = self.smoothing;

        for s in 0..n {
            let mut dry_l = 0.0;
            let mut dry_r = 0.0;
            let mut send_r = 0.0;
            let mut send_c = 0.0;

            for i in 0..VOICES {
                // Sync and ring read the neighbouring voice as it was on the
                // previous sample. The prototype read it mid-update, so what a
                // voice saw depended on its index; one uniform sample of delay
                // is both inaudible and the same for everyone.
                let prev = (i + VOICES - 1) % VOICES;
                let out = self.voices[i].tick(
                    &smoothing,
                    filter_wet,
                    sample_rate,
                    Neighbour {
                        phase: self.prev_phase[prev],
                        wrapped: self.prev_wrapped[prev],
                    },
                );

                dry_l += out.left;
                dry_r += out.right;
                send_r += out.reverb;
                send_c += out.chorus;
            }

            for i in 0..VOICES {
                self.prev_phase[i] = self.voices[i].phase();
                self.prev_wrapped[i] = self.voices[i].wrapped();
            }

            // The sends tap ahead of the fader, like every other channel, so
            // pulling the narrator down in the mix does not also pull them out
            // of the reverb.
            let speech = self.speech_dry[s];
            send_r += speech * self.speech_reverb;
            send_c += speech * self.speech_chorus;

            let speech = speech * self.speech_level;
            left[s] = dry_l + speech * self.speech_pan_l;
            right[s] = dry_r + speech * self.speech_pan_r;
            reverb_send[s] = send_r;
            chorus_send[s] = send_c;
        }

        // The board runs after the voices, over the block, adding its return
        // into the dry stereo the voices just wrote.
        self.efx.prepare(n);
        self.efx.render(
            &reverb_send[..n],
            &chorus_send[..n],
            &mut left[..n],
            &mut right[..n],
        );

        self.recover_from_faults(left, right, reverb_send, chorus_send, n);
    }

    /// Drain every frame whose slot has come round.
    fn apply_due_frames(&mut self, block_size: usize) {
        self.clock.advance(block_size);

        while let Some(frame) = self.clock.take_due() {
            self.apply(&frame);
        }
    }

    /// Load one frame's registers into the chip.
    fn apply(&mut self, frame: &Frame) {
        for i in 0..VOICES {
            self.voices[i].apply(&frame.voices[i], self.sample_rate);
        }

        self.speech_reverb = frame.speech.reverb_send as f32 / 255.0;
        self.speech_chorus = frame.speech.chorus_send as f32 / 255.0;
        let (pan_l, pan_r) = crate::vox::voice::pan_gains(frame.speech.pan);
        self.speech_pan_l = pan_l;
        self.speech_pan_r = pan_r;
        self.speech_level = frame.speech.level as f32 / 255.0;

        // Programs hold, gates move — the board's documented exception to
        // immediate mode. A frame that asserts no board closes the sends and
        // lets the tails ring out; it does not re-tune the tank.
        self.efx.set_programs(
            frame.efx.reverb.as_ref().map(|p| p.as_slice()),
            frame.efx.chorus.as_ref().map(|p| p.as_slice()),
        );
        self.efx.set_wet(frame.efx.reverb_wet, frame.efx.chorus_wet);
        self.efx
            .set_gates(frame.efx.reverb.is_some(), frame.efx.chorus.is_some());

        match frame.filter {
            Some(filter) => {
                self.target_cutoff = (filter.cutoff_hz as f32).clamp(CUTOFF_MIN, CUTOFF_MAX);
                self.resonance = filter.resonance as f32 / 255.0;
                self.mode = filter.mode;
                self.filter_wet = filter.wet as f32 / 255.0;
            }
            // Immediate mode: a frame that asserts no filter collapses it to
            // bypass rather than holding the last setting.
            None => self.filter_wet = 0.0,
        }
    }

    /// Gate everything off if the stream has stopped.
    fn run_watchdog(&mut self, block_size: usize) {
        self.samples_since_frame += block_size as f32;

        if self.samples_since_frame <= WATCHDOG_SECONDS * self.sample_rate {
            return;
        }

        for voice in &mut self.voices {
            voice.apply(&VoiceRegs::default(), self.sample_rate);
        }

        self.filter_wet = 0.0;
        // Closing the sends is what stops a backgrounded tab ringing: the
        // effect lines stop being fed and decay to nothing on their own.
        self.efx.set_gates(false, false);
        self.speech_reverb = 0.0;
        self.speech_chorus = 0.0;
        self.speech_pan_l = 1.0;
        self.speech_pan_r = 1.0;
        self.speech_level = 1.0;
    }

    /// Solve everything that changes at frame rate rather than sample rate.
    fn prepare_block(&mut self, block_size: usize) {
        if self.block_size != block_size {
            self.block_size = block_size;
            self.smoothing = Smoothing::new(self.sample_rate, block_size);
        }

        for voice in &mut self.voices {
            voice.prepare(
                self.target_cutoff,
                self.resonance,
                self.mode,
                &self.smoothing,
                self.sample_rate,
            );
        }
    }

    /// One non-finite sample anywhere would propagate through every send and
    /// delay line on the board and silence the console until reload. The
    /// prototype had no way back from that at all: its analog biquads kept the
    /// NaN forever, and the faulted block had already been written to the
    /// output. Owning the state means the chip can simply reset and carry on.
    fn recover_from_faults(
        &mut self,
        left: &mut [f32],
        right: &mut [f32],
        reverb_send: &mut [f32],
        chorus_send: &mut [f32],
        n: usize,
    ) {
        let clean = left[..n].iter().all(|s| s.is_finite())
            && right[..n].iter().all(|s| s.is_finite())
            && !self.voices.iter().any(Voice::is_faulted)
            && !self.efx.is_faulted();

        if clean {
            return;
        }

        for voice in &mut self.voices {
            voice.silence();
        }

        self.efx.silence();

        for buffer in [
            &mut left[..n],
            &mut right[..n],
            &mut reverb_send[..n],
            &mut chorus_send[..n],
        ] {
            buffer.fill(0.0);
        }
    }
}

/// The peak absolute value in a block — the meters and the tests both want it.
pub fn peak(samples: &[f32]) -> f32 {
    samples.iter().fold(0.0f32, |a, &b| a.max(math::abs(b)))
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::vox::regs::SpeechRegs;
    use crate::vox::regs::{wave, FilterRegs};

    const SR: f32 = 48_000.0;
    const BLOCK: usize = 128;

    struct Bench {
        chip: VoxChip,
        left: Vec<f32>,
        right: Vec<f32>,
        reverb: Vec<f32>,
        chorus: Vec<f32>,
        /// One counter for the whole bench. Restarting it between runs would
        /// look like the producer restarting and force a clock resync.
        seq: u32,
        carry: f64,
    }

    impl Bench {
        fn new() -> Self {
            Self {
                chip: VoxChip::new(SR),
                left: vec![0.0; BLOCK],
                right: vec![0.0; BLOCK],
                reverb: vec![0.0; BLOCK],
                chorus: vec![0.0; BLOCK],
                seq: 0,
                carry: 0.0,
            }
        }

        /// Run for `blocks` quanta, re-sending `frame` at 60Hz so the watchdog
        /// stays fed, and return the loudest the left channel ever got.
        ///
        /// That is a running peak over the whole run, so it answers "was this
        /// ever audible", not "is it audible now". For the second question read
        /// [`peak`] of the final block instead — the two differ wherever a slew
        /// or a release is involved, which is most places.
        fn run(&mut self, frame: Option<Frame>, blocks: usize) -> f32 {
            let mut peak_seen = 0.0f32;

            for _ in 0..blocks {
                self.carry += BLOCK as f64 / (SR as f64 / 60.0);

                while self.carry >= 1.0 {
                    self.carry -= 1.0;

                    if let Some(mut f) = frame {
                        f.seq = self.seq;
                        self.chip.push_frame(f);
                    }

                    // Advances whether or not a frame was sent: a frame the
                    // producer skips is a hole, not a renumbering.
                    self.seq += 1;
                }

                self.chip.render(
                    &mut self.left,
                    &mut self.right,
                    &mut self.reverb,
                    &mut self.chorus,
                );

                peak_seen = peak_seen.max(peak(&self.left));
                assert!(
                    self.left.iter().all(|s| s.is_finite()),
                    "chip went non-finite"
                );
            }

            peak_seen
        }
    }

    fn tone(seq: u32, voice_index: usize) -> Frame {
        let mut frame = Frame::silent(seq);
        frame.voices[voice_index] = VoiceRegs {
            gate: true,
            vol: 255,
            freq_q: 1760,
            wave: wave::SAW,
            ad: 0x00,
            sr: 0xF0,
            ..Default::default()
        };
        frame
    }

    #[test]
    fn a_chip_with_no_frames_is_silent() {
        let mut bench = Bench::new();
        let peak_seen = bench.run(None, 100);
        assert_eq!(peak_seen, 0.0, "silent chip produced {peak_seen}");
    }

    #[test]
    fn a_gated_voice_is_audible() {
        let mut bench = Bench::new();
        let peak_seen = bench.run(Some(tone(0, 0)), 400);
        assert!(peak_seen > 0.05, "gated voice peaked at only {peak_seen}");
    }

    #[test]
    fn every_voice_reaches_the_output() {
        // Five voices, five scale factors, and an off-by-one in the mixer would
        // silence exactly one of them.
        for index in 0..VOICES {
            let mut bench = Bench::new();
            let peak_seen = bench.run(Some(tone(0, index)), 400);
            assert!(peak_seen > 0.02, "voice {index} peaked at only {peak_seen}");
        }
    }

    #[test]
    fn a_centred_voice_sums_equally_to_both_channels() {
        let mut bench = Bench::new();
        bench.run(Some(tone(0, 0)), 400);

        let left = peak(&bench.left);
        let right = peak(&bench.right);
        assert!(
            (left - right).abs() < left * 0.01 + 1.0e-6,
            "centre was not centred: {left} vs {right}"
        );
    }

    #[test]
    fn the_watchdog_silences_a_stalled_stream() {
        let mut bench = Bench::new();
        bench.run(Some(tone(0, 0)), 400);
        assert!(peak(&bench.left) > 0.02);

        // Stop feeding it. The watchdog fires at 150ms, about 56 blocks, and the
        // release runs after that — so the question is where the chip ENDED,
        // not whether it made a sound on the way there.
        bench.run(None, 400);
        let after = peak(&bench.left);
        assert!(after < 0.01, "stalled stream kept droning at {after}");
    }

    #[test]
    fn the_watchdog_does_not_fire_on_a_healthy_stream() {
        // The stream is nominally 60Hz and the watchdog 150ms, so a stream that
        // is merely a little late must never be cut off mid-note.
        let mut bench = Bench::new();
        let peak_seen = bench.run(Some(tone(0, 0)), 2000);
        assert!(peak_seen > 0.05);
        assert!(peak(&bench.left) > 0.02, "watchdog fired on a live stream");
    }

    #[test]
    fn dropping_the_gate_releases_rather_than_cuts() {
        let mut bench = Bench::new();

        let mut held = tone(0, 0);
        held.voices[0].sr = 0xF9;
        bench.run(Some(held), 400);
        let sounding = peak(&bench.left);

        // Keep the stream alive but un-assert the voice.
        let released = bench.run(Some(Frame::silent(0)), 6);
        assert!(
            released > sounding * 0.2,
            "gate off cut the voice dead: {sounding} -> {released}"
        );
    }

    #[test]
    fn the_console_filter_bypasses_when_no_frame_asserts_it() {
        let mut bench = Bench::new();

        let mut filtered = tone(0, 0);
        filtered.voices[0].freq_q = 32_000;
        filtered.filter = Some(FilterRegs {
            cutoff_hz: 200,
            resonance: 0,
            mode: crate::vox::regs::filter_mode::LOW,
            wet: 255,
        });

        let quiet = bench.run(Some(filtered), 800);

        let mut open = filtered;
        open.filter = None;
        let mut bench = Bench::new();
        let loud = bench.run(Some(open), 800);

        assert!(
            loud > quiet * 1.5,
            "filter did not bypass when un-asserted: {quiet} filtered vs {loud} open"
        );
    }

    #[test]
    fn the_send_buses_carry_the_voices() {
        let mut bench = Bench::new();
        bench.run(Some(tone(0, 0)), 400);

        assert!(peak(&bench.reverb) > 0.02, "reverb send was empty");
        assert!(peak(&bench.chorus) > 0.02, "chorus send was empty");
    }

    #[test]
    fn a_closed_send_leaves_the_bus_empty_but_the_voice_audible() {
        let mut bench = Bench::new();
        let mut frame = tone(0, 0);
        frame.voices[0].reverb_send = 0;
        bench.run(Some(frame), 400);

        assert!(peak(&bench.reverb) < 0.001, "closed send still fed the bus");
        assert!(
            peak(&bench.left) > 0.02,
            "closing a send silenced the voice"
        );
    }

    #[test]
    fn the_speech_channel_reaches_both_the_mix_and_the_sends() {
        let mut bench = Bench::new();
        let mut frame = Frame::silent(0);
        frame.speech = SpeechRegs::default();

        bench.chip.speak(
            &[(crate::vox::speech::phoneme::AA, 40)],
            SpeechVoice::default(),
            true,
        );
        assert!(bench.chip.is_speaking());

        bench.run(Some(frame), 200);

        assert!(peak(&bench.reverb) > 0.001, "speech never reached the send bus");
        assert!(peak(&bench.left) > 0.001, "speech never reached the mix");
    }

    /// Say one vowel through a given speech channel strip.
    fn narrate(speech: SpeechRegs) -> Bench {
        let mut bench = Bench::new();
        let mut frame = Frame::silent(0);
        frame.speech = speech;
        bench
            .chip
            .speak(&[(crate::vox::speech::phoneme::AA, 40)], SpeechVoice::default(), true);
        bench.run(Some(frame), 200);
        bench
    }

    #[test]
    fn the_narrator_pans_like_any_other_channel() {
        let bench = narrate(SpeechRegs { pan: 0, ..SpeechRegs::default() });
        let (left, right) = (peak(&bench.left), peak(&bench.right));

        assert!(left > 0.001, "the narrator went missing");
        assert!(left > right * 4.0, "hard left did not stay left: {left} vs {right}");
    }

    #[test]
    fn the_narrators_fader_is_post_send() {
        // Only the fader differs between these two, so the pan law's root-two
        // compensation is common to both and cancels.
        let full = narrate(SpeechRegs::default());
        let half = narrate(SpeechRegs { level: 128, ..SpeechRegs::default() });

        let ratio = peak(&full.left) / peak(&half.left);
        assert!(
            (1.8..2.2).contains(&ratio),
            "half the fader was not half the level: ratio {ratio}"
        );

        // Pulling the narrator down in the mix must not pull them out of the
        // reverb — the send taps ahead of the fader, like every other channel.
        let sends = peak(&full.reverb) / peak(&half.reverb);
        assert!((0.9..1.1).contains(&sends), "the fader moved the send too: ratio {sends}");
    }

    #[test]
    fn a_silent_speech_channel_costs_nothing() {
        let mut bench = Bench::new();
        bench.run(Some(Frame::silent(0)), 100);
        assert_eq!(peak(&bench.left), 0.0, "the speech channel leaked");
    }

    #[test]
    fn a_variable_block_size_does_not_change_the_chip() {
        // WebAudio promises 128, but nothing else does. The chip must not be
        // tuned to a quantum.
        let mut chip = VoxChip::new(SR);
        let frame = tone(0, 0);

        for size in [64usize, 128, 256, 512, 128] {
            let mut left = vec![0.0; size];
            let mut right = vec![0.0; size];
            let mut reverb = vec![0.0; size];
            let mut chorus = vec![0.0; size];

            for seq in 0..40u32 {
                let mut f = frame;
                f.seq = seq;
                chip.push_frame(f);
                chip.render(&mut left, &mut right, &mut reverb, &mut chorus);
                assert!(
                    left.iter().all(|s| s.is_finite()),
                    "block size {size} broke the chip"
                );
            }
        }
    }

    #[test]
    fn an_empty_block_is_not_a_crash() {
        let mut chip = VoxChip::new(SR);
        chip.render(&mut [], &mut [], &mut [], &mut []);
    }

    #[test]
    fn every_voice_screaming_at_once_stays_bounded() {
        // Five voices at full volume with resonance up. The output may clip the
        // analog stage; it may not go non-finite or reach an absurd level.
        let mut bench = Bench::new();
        let mut frame = Frame::silent(0);

        for i in 0..VOICES {
            frame.voices[i] = VoiceRegs {
                gate: true,
                vol: 255,
                freq_q: 220 + i as u16 * 37,
                wave: wave::SAW,
                ad: 0x00,
                sr: 0xF0,
                own_cutoff_q: 4000,
                own_resonance: 255,
                own_mode: crate::vox::regs::filter_mode::BAND,
                ..Default::default()
            };
        }

        let peak_seen = bench.run(Some(frame), 2000);
        assert!(peak_seen.is_finite(), "chip went non-finite under load");
        assert!(peak_seen < 20.0, "chip reached {peak_seen}");
    }
}
