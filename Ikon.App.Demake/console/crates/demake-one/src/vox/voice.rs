//! One VOX2 voice: oscillator, envelope, filter and channel strip.
//!
//! Every register that a listener could hear step is slewed rather than
//! written. That is not politeness — a stepped volume clicks, a stepped cutoff
//! zippers, and a stepped pan makes a note jump across the room. The time
//! constants are short enough that a frame boundary is not a smear and long
//! enough that a frame boundary is not an edge.

use crate::math;
use crate::vox::env::Envelope;
use crate::vox::filter::Filter;
use crate::vox::osc::{Neighbour, Oscillator};
use crate::vox::regs::{flag, wave, VoiceRegs};

/// Per-voice mix scale. The voices are not equal: the chip was voiced by ear on
/// the prototype and these are the ratios that came out of it.
pub const VOICE_SCALE: [f32; crate::spec::VOICES] = [0.5, 0.5, 0.65, 0.4, 0.32];

/// Equal power, compensated by root two so that dead centre returns exactly
/// unity in both channels. Without the compensation every centred voice would
/// drop 3 dB against a mono chip and the whole analog stage — drive, sag
/// threshold, converter — would be silently retuned.
const PAN_COMPENSATION: f32 = core::f32::consts::SQRT_2;

/// The smoothing coefficients every voice shares, solved once at power-on.
#[derive(Clone, Copy, Debug)]
pub struct Smoothing {
    /// Volume.
    pub vol: f32,
    /// Pitch. Fast, because a slow one bends every note into the next.
    pub freq: f32,
    /// Pulse width.
    pub pulse_width: f32,
    /// The channel strip: sends, fader, filter trim.
    pub route: f32,
    /// Pan.
    pub pan: f32,
    /// Cutoff, applied once per block rather than per sample.
    pub cutoff_block: f32,
}

impl Smoothing {
    /// Solve for a sample rate and block size.
    pub fn new(sample_rate: f32, block_size: usize) -> Self {
        Self {
            vol: math::smoothing_k(0.012, sample_rate),
            freq: math::smoothing_k(0.004, sample_rate),
            pulse_width: math::smoothing_k(0.004, sample_rate),
            route: math::smoothing_k(0.010, sample_rate),
            pan: math::smoothing_k(0.010, sample_rate),
            cutoff_block: 1.0 - math::exp(-(block_size as f32) / (0.008 * sample_rate)),
        }
    }
}

/// What one voice contributed to one sample.
#[derive(Clone, Copy, Debug, Default)]
pub struct VoiceOut {
    /// Post-filter, post-fader, panned left.
    pub left: f32,
    /// Post-filter, post-fader, panned right.
    pub right: f32,
    /// The reverb aux send, tapped ahead of the filter and the fader.
    pub reverb: f32,
    /// The chorus aux send, tapped at the same point.
    pub chorus: f32,
}

/// The equal-power pan gains for a register value.
#[inline]
pub fn pan_gains(reg: u8) -> (f32, f32) {
    let theta = (reg as f32 / 256.0) * core::f32::consts::FRAC_PI_2;
    (
        math::cos(theta) * PAN_COMPENSATION,
        math::sin(theta) * PAN_COMPENSATION,
    )
}

/// One voice.
pub struct Voice {
    index: usize,
    osc: Oscillator,
    env: Envelope,
    filter: Filter,

    gated: bool,
    wave_bits: u8,
    flags: u8,

    vol: f32,
    target_vol: f32,
    freq: f32,
    target_freq: f32,
    pulse_width: f32,
    target_pulse_width: f32,
    pan_l: f32,
    pan_r: f32,
    target_pan_l: f32,
    target_pan_r: f32,
    reverb: f32,
    target_reverb: f32,
    chorus: f32,
    target_chorus: f32,
    level: f32,
    target_level: f32,
    filter_trim: f32,
    target_filter_trim: f32,

    own_cutoff: f32,
    own_resonance: f32,
    own_mode: u8,
}

impl Voice {
    /// A powered-on voice: silent, centred, everything downstream open.
    pub fn new(index: usize, sample_rate: f32) -> Self {
        Self {
            index,
            osc: Oscillator::new(index),
            env: Envelope::new(sample_rate),
            filter: Filter::new(),
            gated: false,
            wave_bits: 0,
            flags: 0,
            vol: 0.0,
            target_vol: 0.0,
            freq: 0.0,
            target_freq: 0.0,
            pulse_width: 0.5,
            target_pulse_width: 0.5,
            pan_l: 1.0,
            pan_r: 1.0,
            target_pan_l: 1.0,
            target_pan_r: 1.0,
            reverb: 1.0,
            target_reverb: 1.0,
            chorus: 1.0,
            target_chorus: 1.0,
            level: 1.0,
            target_level: 1.0,
            filter_trim: 1.0,
            target_filter_trim: 1.0,
            own_cutoff: 0.0,
            own_resonance: 0.0,
            own_mode: 0,
        }
    }

    /// Load one frame's registers.
    pub fn apply(&mut self, regs: &VoiceRegs, sample_rate: f32) {
        if regs.gate {
            self.target_vol = regs.vol as f32 / 255.0;
            self.target_freq = regs.freq_q as f32 / 4.0;
            self.wave_bits = regs.wave;
            self.flags = regs.flags;
            self.osc.set_detune(regs.detune);

            self.own_cutoff = regs.own_cutoff_q as f32 / 4.0;
            self.own_resonance = regs.own_resonance as f32 / 255.0;
            self.own_mode = regs.own_mode;

            if regs.wave & wave::NOISE != 0 {
                self.osc.set_noise_clock(regs.freq_q);
            } else if regs.wave & wave::PULSE != 0 {
                let shape = if regs.shape == 0 { 128 } else { regs.shape };
                self.target_pulse_width = shape.clamp(1, 254) as f32 / 256.0;
            }

            self.env.configure(
                regs.attack(),
                regs.decay(),
                regs.sustain(),
                regs.release(),
                sample_rate,
            );

            if !self.gated || regs.flags & flag::RETRIG != 0 {
                self.env.gate_on();
            }

            self.gated = true;
        } else if self.gated {
            self.gated = false;
            self.env.gate_off();
        }

        // Pan and the channel strip are asserted whether or not the voice gates,
        // so a releasing tail stays where it was placed instead of snapping to
        // centre half way through its own decay.
        let (left, right) = pan_gains(regs.pan);
        self.target_pan_l = left;
        self.target_pan_r = right;
        self.target_filter_trim = regs.filter_send as f32 / 255.0;
        self.target_reverb = regs.reverb_send as f32 / 255.0;
        self.target_chorus = regs.chorus_send as f32 / 255.0;
        self.target_level = regs.level as f32 / 255.0;
    }

    /// Solve the per-block coefficients. `broadcast` is the console-wide filter
    /// setting, which this voice reads when it has none of its own.
    pub fn prepare(
        &mut self,
        broadcast_cutoff: f32,
        broadcast_resonance: f32,
        broadcast_mode: u8,
        smoothing: &Smoothing,
        sample_rate: f32,
    ) {
        let own = self.own_cutoff > 0.0;
        let cutoff = if own {
            self.own_cutoff
        } else {
            broadcast_cutoff
        };
        let resonance = if own {
            self.own_resonance
        } else {
            broadcast_resonance
        };
        let mode = if own { self.own_mode } else { broadcast_mode };

        self.filter
            .set_target(cutoff, resonance, mode, smoothing.cutoff_block, sample_rate);
    }

    /// Whether the voice is making any sound. An idle voice is skipped whole.
    #[inline]
    pub fn is_active(&self) -> bool {
        self.env.is_active()
    }

    /// The envelope level times volume, as the meters read it.
    #[inline]
    pub fn meter(&self) -> u8 {
        (self.env.level() * self.vol * 255.0).clamp(0.0, 255.0) as u8
    }

    /// The oscillator phase, which the next voice's ring modulator reads.
    #[inline]
    pub fn phase(&self) -> f32 {
        self.osc.phase()
    }

    /// Whether the oscillator wrapped, which the next voice's sync reads.
    #[inline]
    pub fn wrapped(&self) -> bool {
        self.osc.wrapped()
    }

    /// Zero the filter and reset the sound state after a fault.
    pub fn silence(&mut self) {
        self.filter.reset();
    }

    /// Whether this voice's filter has gone non-finite.
    #[inline]
    pub fn is_faulted(&self) -> bool {
        self.filter.is_faulted()
    }

    /// Render one sample.
    ///
    /// `filter_wet` is how much of the console-wide filter the mix wants.
    #[inline]
    pub fn tick(
        &mut self,
        smoothing: &Smoothing,
        filter_wet: f32,
        sample_rate: f32,
        neighbour: Neighbour,
    ) -> VoiceOut {
        self.vol += (self.target_vol - self.vol) * smoothing.vol;
        self.freq += (self.target_freq - self.freq) * smoothing.freq;
        self.pulse_width += (self.target_pulse_width - self.pulse_width) * smoothing.pulse_width;
        self.pan_l += (self.target_pan_l - self.pan_l) * smoothing.pan;
        self.pan_r += (self.target_pan_r - self.pan_r) * smoothing.pan;
        self.reverb += (self.target_reverb - self.reverb) * smoothing.route;
        self.chorus += (self.target_chorus - self.chorus) * smoothing.route;
        self.level += (self.target_level - self.level) * smoothing.route;
        self.filter_trim += (self.target_filter_trim - self.filter_trim) * smoothing.route;

        let envelope = self.env.tick();

        let wave_out = self.osc.tick(
            self.freq,
            self.wave_bits,
            self.flags,
            self.pulse_width,
            sample_rate,
            neighbour,
        );

        let sample = wave_out * envelope * self.vol * VOICE_SCALE[self.index];

        let filtered = if self.filter.is_active() {
            let picked = self.filter.process(sample);
            // A voice with its own filter is filtered outright; the trim and the
            // console's wet only govern the voices reading the broadcast, which
            // is the setting they were written for.
            let routed = if self.own_cutoff > 0.0 {
                1.0
            } else {
                self.filter_trim * filter_wet
            };
            sample + (picked - sample) * routed
        } else {
            sample
        };

        let direct = filtered * self.level;

        VoiceOut {
            left: direct * self.pan_l,
            right: direct * self.pan_r,
            // The sends stay pre-filter and pre-fader, as a 1985 desk's aux
            // sends were: pulling a voice's fader down while a processor runs
            // leaves that voice audible through the effect alone.
            reverb: sample * self.reverb,
            chorus: sample * self.chorus,
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::vox::regs::filter_mode;

    const SR: f32 = 48_000.0;

    #[test]
    fn centre_pan_is_unity_in_both_channels() {
        // The load-bearing constant. If this drifts, every number in the analog
        // stage is silently retuned and nobody finds out by reading the diff.
        let (left, right) = pan_gains(crate::vox::regs::PAN_CENTRE);
        assert!((left - 1.0).abs() < 1.0e-5, "left was {left}");
        assert!((right - 1.0).abs() < 1.0e-5, "right was {right}");
    }

    #[test]
    fn pan_law_is_equal_power() {
        for reg in [0u8, 40, 128, 200, 255] {
            let (left, right) = pan_gains(reg);
            let power = left * left + right * right;
            assert!(
                (power - 2.0).abs() < 1.0e-4,
                "pan {reg} had power {power}, wanted 2"
            );
        }
    }

    #[test]
    fn pan_extremes_reach_one_side() {
        let (left, right) = pan_gains(0);
        assert!(left > 1.4 && right.abs() < 1.0e-5);

        let (left, right) = pan_gains(255);
        assert!(right > 1.4 && left.abs() < 0.01);
    }

    fn gated(freq_q: u16) -> VoiceRegs {
        VoiceRegs {
            gate: true,
            vol: 255,
            freq_q,
            wave: wave::SAW,
            ad: 0x00,
            sr: 0xF0,
            ..Default::default()
        }
    }

    fn render(voice: &mut Voice, n: usize) -> Vec<VoiceOut> {
        let smoothing = Smoothing::new(SR, 128);
        (0..n)
            .map(|_| voice.tick(&smoothing, 0.0, SR, Neighbour::default()))
            .collect()
    }

    #[test]
    fn a_gated_voice_makes_sound_and_an_ungated_one_stops() {
        let mut voice = Voice::new(0, SR);
        voice.apply(&gated(1760), SR);
        let out = render(&mut voice, 4800);
        let peak = out.iter().fold(0.0f32, |a, o| a.max(math::abs(o.left)));
        assert!(peak > 0.05, "gated voice was silent: {peak}");

        voice.apply(&VoiceRegs::default(), SR);
        render(&mut voice, (SR as usize) / 2);
        assert!(!voice.is_active(), "ungated voice never released");
    }

    #[test]
    fn an_unmentioned_channel_strip_passes_the_voice_whole() {
        // Default registers must not attenuate: a cart that writes only pitch
        // and volume has to be audible.
        let mut voice = Voice::new(0, SR);
        voice.apply(&gated(1760), SR);
        let out = render(&mut voice, 9600);

        let peak = out.iter().fold(0.0f32, |a, o| a.max(math::abs(o.left)));
        let send = out.iter().fold(0.0f32, |a, o| a.max(math::abs(o.reverb)));

        assert!(peak > 0.2, "default strip attenuated the voice to {peak}");
        assert!(send > 0.2, "default strip closed the sends to {send}");
    }

    #[test]
    fn the_fader_does_not_close_the_sends() {
        // Pre-fader aux. Pulling the fader to nothing must leave the send up,
        // because that is how a voice is heard through the effect alone.
        let mut voice = Voice::new(0, SR);
        voice.apply(
            &VoiceRegs {
                level: 0,
                ..gated(1760)
            },
            SR,
        );
        // Measure the tail only: the fader is slewed, so the head of the render
        // is the voice on its way down and says nothing about where it landed.
        let out = render(&mut voice, 9600);
        let settled = &out[4800..];

        let dry = settled.iter().fold(0.0f32, |a, o| a.max(math::abs(o.left)));
        let send = settled
            .iter()
            .fold(0.0f32, |a, o| a.max(math::abs(o.reverb)));

        assert!(dry < 0.01, "fader did not close the dry path: {dry}");
        assert!(send > 0.2, "fader closed the send too: {send}");
    }

    #[test]
    fn a_voice_with_its_own_filter_ignores_the_broadcast_wet() {
        // Own-filter voices are filtered outright. With the console filter fully
        // dry, a voice claiming a low cutoff must still be filtered.
        let mut voice = Voice::new(0, SR);
        voice.apply(
            &VoiceRegs {
                own_cutoff_q: 1200,
                own_resonance: 0,
                own_mode: filter_mode::LOW,
                ..gated(8000)
            },
            SR,
        );

        let smoothing = Smoothing::new(SR, 128);

        for _ in 0..200 {
            voice.prepare(1000.0, 0.0, 0, &smoothing, SR);
        }

        let filtered = (0..9600)
            .map(|_| voice.tick(&smoothing, 0.0, SR, Neighbour::default()))
            .fold(0.0f32, |a, o| a.max(math::abs(o.left)));

        let mut plain = Voice::new(0, SR);
        plain.apply(&gated(8000), SR);
        plain.prepare(1000.0, 0.0, 0, &smoothing, SR);

        let unfiltered = (0..9600)
            .map(|_| plain.tick(&smoothing, 0.0, SR, Neighbour::default()))
            .fold(0.0f32, |a, o| a.max(math::abs(o.left)));

        assert!(
            filtered < unfiltered * 0.7,
            "own filter did nothing: {filtered} vs {unfiltered}"
        );
    }

    #[test]
    fn volume_is_slewed_not_stepped() {
        // A stepped volume clicks. The first sample after a jump from silence to
        // full must be a small fraction of full scale.
        let mut voice = Voice::new(0, SR);
        voice.apply(&gated(1760), SR);
        let smoothing = Smoothing::new(SR, 128);
        let first = voice.tick(&smoothing, 0.0, SR, Neighbour::default());

        assert!(
            math::abs(first.left) < 0.05,
            "volume stepped: first sample was {}",
            first.left
        );
    }
}
