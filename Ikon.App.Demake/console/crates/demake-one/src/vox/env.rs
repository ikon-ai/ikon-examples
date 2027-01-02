//! The hardware envelope: four SID-style rate nibbles.
//!
//! Attack climbs linearly to peak, decay falls exponentially to the sustain
//! level, release falls exponentially to silence once the gate drops. The rate
//! tables are the SID's own, and the server holds the same two arrays so its VU
//! meters agree with what the chip is actually doing.

use crate::math;

/// Milliseconds to peak for each attack nibble.
pub const ATTACK_MS: [f32; 16] = [
    2.0, 8.0, 16.0, 24.0, 38.0, 56.0, 68.0, 80.0, 100.0, 250.0, 500.0, 800.0, 1000.0, 3000.0,
    5000.0, 8000.0,
];

/// Milliseconds to -60 dB for each decay or release nibble.
pub const DECAY_MS: [f32; 16] = [
    6.0, 24.0, 48.0, 72.0, 114.0, 168.0, 204.0, 240.0, 300.0, 750.0, 1500.0, 2400.0, 3000.0,
    9000.0, 15000.0, 24000.0,
];

/// Which segment the envelope is running.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Stage {
    /// Silent and not asserted.
    Idle,
    /// Climbing to peak.
    Attack,
    /// Falling to the sustain level.
    Decay,
    /// Holding at the sustain level while the gate stays asserted.
    Sustain,
    /// Falling to silence after the gate dropped.
    Release,
}

/// One voice's envelope generator.
#[derive(Clone, Copy, Debug)]
pub struct Envelope {
    stage: Stage,
    level: f32,
    attack_step: f32,
    decay_k: f32,
    sustain: f32,
    release_k: f32,
}

impl Envelope {
    /// A powered-on envelope: idle, silent, and configured for the fastest rates.
    pub fn new(sample_rate: f32) -> Self {
        let mut env = Self {
            stage: Stage::Idle,
            level: 0.0,
            attack_step: 1.0,
            decay_k: 1.0,
            sustain: 1.0,
            release_k: 1.0,
        };
        env.configure(0, 0, 15, 0, sample_rate);
        env
    }

    /// Load the four rate nibbles. Called once per frame, not per sample.
    pub fn configure(
        &mut self,
        attack: usize,
        decay: usize,
        sustain: usize,
        release: usize,
        sample_rate: f32,
    ) {
        let attack_ms = ATTACK_MS[attack.min(15)];
        self.attack_step = 1000.0 / (attack_ms * sample_rate);
        self.decay_k = math::envelope_k(DECAY_MS[decay.min(15)], sample_rate);
        self.sustain = sustain.min(15) as f32 / 15.0;
        self.release_k = math::envelope_k(DECAY_MS[release.min(15)], sample_rate);
    }

    /// Assert the gate. The attack restarts from the level the envelope has
    /// reached rather than from zero, which is the SID's behaviour and the
    /// reason a retriggered voice does not click.
    pub fn gate_on(&mut self) {
        self.stage = Stage::Attack;
    }

    /// Drop the gate, starting the release from wherever the level is.
    pub fn gate_off(&mut self) {
        if self.stage != Stage::Idle {
            self.stage = Stage::Release;
        }
    }

    /// The current stage.
    #[inline]
    pub fn stage(&self) -> Stage {
        self.stage
    }

    /// The current level, 0 to 1.
    #[inline]
    pub fn level(&self) -> f32 {
        self.level
    }

    /// Whether the envelope is producing anything at all. A voice whose
    /// envelope is idle can be skipped entirely.
    #[inline]
    pub fn is_active(&self) -> bool {
        self.stage != Stage::Idle
    }

    /// Advance one sample and return the new level.
    #[inline]
    pub fn tick(&mut self) -> f32 {
        match self.stage {
            Stage::Idle => {}
            Stage::Attack => {
                self.level += self.attack_step;

                if self.level >= 1.0 {
                    self.level = 1.0;
                    self.stage = Stage::Decay;
                }
            }
            Stage::Decay => {
                self.level += (self.sustain - self.level) * self.decay_k;

                if math::abs(self.level - self.sustain) < 0.001 {
                    self.stage = Stage::Sustain;
                }
            }
            Stage::Sustain => self.level = self.sustain,
            Stage::Release => {
                self.level += (0.0 - self.level) * self.release_k;

                // Below this the voice is inaudible under any master volume, and
                // letting it idle is what allows the chip to skip dead voices.
                if self.level < 0.0005 {
                    self.level = 0.0;
                    self.stage = Stage::Idle;
                }
            }
        }

        self.level
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    const SR: f32 = 48_000.0;

    fn run(env: &mut Envelope, samples: usize) -> f32 {
        let mut level = env.level();

        for _ in 0..samples {
            level = env.tick();
        }

        level
    }

    #[test]
    fn attack_reaches_peak_on_schedule() {
        // Nibble 8 is 100ms. At 90ms it must be close to but under peak; by
        // 110ms it must be at peak and into decay.
        let mut env = Envelope::new(SR);
        env.configure(8, 0, 15, 0, SR);
        env.gate_on();

        let at_90 = run(&mut env, (0.090 * SR) as usize);
        assert!((0.85..0.95).contains(&at_90), "level at 90ms was {at_90}");

        let at_110 = run(&mut env, (0.020 * SR) as usize);
        assert!((at_110 - 1.0).abs() < 1.0e-3, "level at 110ms was {at_110}");
    }

    #[test]
    fn decay_falls_to_sustain_and_holds() {
        let mut env = Envelope::new(SR);
        // Instant attack, 300ms decay, sustain 8/15.
        env.configure(0, 8, 8, 0, SR);
        env.gate_on();
        run(&mut env, (0.5 * SR) as usize);

        let expected = 8.0 / 15.0;
        assert!(
            (env.level() - expected).abs() < 0.01,
            "settled at {}",
            env.level()
        );
        assert_eq!(env.stage(), Stage::Sustain);

        // A held gate must not drift.
        run(&mut env, (2.0 * SR) as usize);
        assert!((env.level() - expected).abs() < 0.01);
    }

    #[test]
    fn release_returns_to_idle() {
        let mut env = Envelope::new(SR);
        env.configure(0, 0, 15, 4, SR);
        env.gate_on();
        run(&mut env, 100);
        assert!(env.is_active());

        env.gate_off();
        run(&mut env, (1.0 * SR) as usize);

        assert_eq!(env.stage(), Stage::Idle);
        assert_eq!(env.level(), 0.0);
        assert!(!env.is_active());
    }

    #[test]
    fn retrigger_climbs_from_the_current_level_not_from_zero() {
        // The anti-click rule. A voice retriggered mid-release must not jump to
        // silence first, or every repeated note ticks.
        let mut env = Envelope::new(SR);
        env.configure(6, 0, 15, 8, SR);
        env.gate_on();
        run(&mut env, (0.5 * SR) as usize);
        env.gate_off();
        run(&mut env, (0.05 * SR) as usize);

        let before = env.level();
        assert!(
            before > 0.1,
            "release left too little to test with: {before}"
        );

        env.gate_on();
        let after = env.tick();
        assert!(
            after >= before,
            "retrigger dropped the level from {before} to {after}"
        );
    }

    #[test]
    fn gate_off_from_idle_stays_idle() {
        // A frame that un-asserts a voice which was never asserted must not
        // start a release from zero and keep the voice nominally alive.
        let mut env = Envelope::new(SR);
        env.gate_off();
        assert_eq!(env.stage(), Stage::Idle);
    }

    #[test]
    fn sustain_zero_falls_silent_while_still_gated() {
        // Percussion: sustain 0 means the note dies under a held gate.
        let mut env = Envelope::new(SR);
        env.configure(0, 5, 0, 5, SR);
        env.gate_on();
        run(&mut env, (1.0 * SR) as usize);
        assert!(
            env.level() < 0.01,
            "percussive voice held at {}",
            env.level()
        );
    }
}
