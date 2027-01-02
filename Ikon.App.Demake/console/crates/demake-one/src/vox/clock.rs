//! The frame clock: when a register frame is allowed to take effect.
//!
//! Frames are produced sixty times a second by a machine somewhere else and
//! arrive over an unreliable channel. Applying one the moment it lands puts the
//! network's jitter straight onto the note it carries, which is not heard as
//! lateness — it is heard as unsteady playing. So frames queue here and are
//! applied on the audio clock instead, a couple of frames behind. The cushion
//! is the price, and it is the right trade: latency that is constant, which the
//! ear does not hear, in place of timing that is not, which it does.
//!
//! The part the prototype got wrong is what happens when a frame is **lost**.
//! Its queue was a plain FIFO stepped one slot per pop, so a dropped frame let
//! the next one take the empty slot and the whole stream crept a tick early —
//! measurably, and always in the same direction. Every frame here carries the
//! console's own frame counter and is placed at the slot that counter names, so
//! a lost frame leaves a hole and everything after it still lands where it was
//! written to land.

use crate::vox::regs::Frame;

/// Frames of cushion between arrival and playback.
const TARGET_DEPTH: f64 = 2.0;

/// The deepest the queue is allowed to get. Registers are immediate mode, so
/// the newest frame is the truth and a backlog is worth dropping rather than
/// playing out late.
const QUEUE_CAPACITY: usize = 16;

/// How far a frame's slot may sit from where it should before this is treated
/// as a stall or a restart rather than as jitter.
const RESYNC_SECONDS: f64 = 0.5;

/// How hard the clock-recovery servo pulls, per frame.
const SERVO_GAIN: f64 = 0.02;

/// The most the servo may stretch or shrink a frame, as a fraction. Real drift
/// between an audio clock and a remote tick is well under a tenth of this;
/// anything larger would be the servo chasing jitter rather than drift.
const MAX_TRIM: f64 = 0.005;

/// How quickly the measured depth is averaged. Depth is averaged over seconds
/// before it steers anything: steer on it per frame and the grid inherits
/// precisely the jitter this queue exists to remove.
const DEPTH_SMOOTHING: f64 = 0.01;

/// What the clock did with a frame, for tests and for the diagnostics overlay.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct ClockStats {
    /// Frames accepted into the queue.
    pub queued: u32,
    /// Frames applied on their slot.
    pub applied: u32,
    /// Frames dropped because the queue was already full.
    pub overflowed: u32,
    /// Frames that arrived after their slot had passed and were applied late.
    pub late: u32,
    /// Times the grid was re-established from scratch.
    pub resyncs: u32,
    /// Slots that passed with no frame to put in them — the holes a lost frame
    /// leaves. The registers simply hold, which is what a dropped frame has
    /// always meant.
    pub holes: u32,
}

/// The scheduler in front of the sound chip.
pub struct FrameClock {
    queue: [Option<Frame>; QUEUE_CAPACITY],
    head: usize,
    len: usize,
    sample_rate: f64,
    nominal_step: f64,
    step: f64,
    sample_clock: f64,
    anchor_seq: u32,
    anchor_at: f64,
    armed: bool,
    depth_avg: f64,
    stats: ClockStats,
}

impl FrameClock {
    /// A clock waiting for its first frame.
    pub fn new(sample_rate: f32) -> Self {
        let sample_rate = sample_rate as f64;
        let step = sample_rate / crate::spec::TICKS_PER_SECOND as f64;

        Self {
            queue: [None; QUEUE_CAPACITY],
            head: 0,
            len: 0,
            sample_rate,
            nominal_step: step,
            step,
            sample_clock: 0.0,
            anchor_seq: 0,
            anchor_at: 0.0,
            armed: false,
            depth_avg: TARGET_DEPTH,
            stats: ClockStats::default(),
        }
    }

    /// Counters for tests and diagnostics.
    pub fn stats(&self) -> ClockStats {
        self.stats
    }

    /// The averaged lead a frame has when it arrives, in frames — the cushion
    /// as the producer is actually filling it.
    pub fn depth(&self) -> f64 {
        self.depth_avg
    }

    /// How many frames are waiting.
    pub fn queued(&self) -> usize {
        self.len
    }

    /// Accept a frame as it arrives off the wire.
    pub fn push(&mut self, frame: Frame) {
        self.stats.queued += 1;

        if self.len == QUEUE_CAPACITY {
            // Drop the oldest: the newest frame is the truth.
            self.head = (self.head + 1) % QUEUE_CAPACITY;
            self.len -= 1;
            self.stats.overflowed += 1;
        }

        let slot = (self.head + self.len) % QUEUE_CAPACITY;
        self.queue[slot] = Some(frame);
        self.len += 1;

        // Measured on ARRIVAL, which is the only moment that carries
        // information about the producer's rate. See `observe_lead`.
        if self.armed {
            self.observe_lead(frame.seq);
        }
    }

    /// Move the audio clock on by one block. Call once per render quantum,
    /// before draining.
    pub fn advance(&mut self, block_size: usize) {
        self.sample_clock += block_size as f64;
    }

    /// The next frame whose slot has come round, if any. Drain in a loop.
    pub fn take_due(&mut self) -> Option<Frame> {
        loop {
            let frame = *self.queue[self.head].as_ref()?;

            if !self.armed {
                self.arm(frame.seq);
                self.stats.resyncs += 1;
            }

            let slot = self.slot_of(frame.seq);
            let ideal = self.sample_clock + TARGET_DEPTH * self.step;

            // A slot this far from where it belongs is not jitter. Either the
            // producer restarted its counter, or the stream stalled long enough
            // that the grid it was written against no longer exists.
            if (slot - ideal).abs() > RESYNC_SECONDS * self.sample_rate {
                self.arm(frame.seq);
                self.stats.resyncs += 1;
                continue;
            }

            if self.sample_clock < slot {
                return None;
            }

            if self.sample_clock > slot + self.step {
                self.stats.late += 1;
            }

            self.pop();
            self.holes_before(frame.seq);
            self.anchor_seq = frame.seq;
            self.anchor_at = slot;
            self.stats.applied += 1;
            self.servo();
            return Some(frame);
        }
    }

    /// Establish the grid so that `seq` plays a full cushion from now.
    fn arm(&mut self, seq: u32) {
        self.anchor_seq = seq;
        self.anchor_at = self.sample_clock + TARGET_DEPTH * self.step;
        self.armed = true;
        self.depth_avg = TARGET_DEPTH;
        self.step = self.nominal_step;
    }

    /// Where on the sample clock the given frame belongs.
    fn slot_of(&self, seq: u32) -> f64 {
        // Signed: a frame may legitimately be behind the anchor when it arrived
        // out of order, and wrapping subtraction here would place it days away.
        let delta = seq as i64 - self.anchor_seq as i64;
        self.anchor_at + delta as f64 * self.step
    }

    /// Count the slots skipped between the last applied frame and this one.
    fn holes_before(&mut self, seq: u32) {
        let skipped = seq as i64 - self.anchor_seq as i64 - 1;

        if skipped > 0 {
            self.stats.holes += skipped as u32;
        }
    }

    fn pop(&mut self) {
        self.queue[self.head] = None;
        self.head = (self.head + 1) % QUEUE_CAPACITY;
        self.len -= 1;
    }

    /// How far in the future a frame's slot is at the moment it arrives.
    ///
    /// This is the servo's whole input, and it must be measured on arrival
    /// rather than on the queue. Reading the queue looks equivalent and is not:
    /// an empty queue is **no information**, not a cushion of zero, and a lossy
    /// stream empties the queue constantly. Averaging those false zeroes drags
    /// the estimate down, the servo stretches every frame to compensate, and the
    /// stream walks late for as long as the loss continues — drift proportional
    /// to packet loss, which is precisely the fault this module exists to
    /// prevent. Arrival lead is blind to loss: a frame that never arrives is
    /// never measured.
    fn observe_lead(&mut self, seq: u32) {
        let lead = (self.slot_of(seq) - self.sample_clock) / self.step;
        self.depth_avg += (lead - self.depth_avg) * DEPTH_SMOOTHING;
    }

    /// Clock recovery. The audio clock and the producer's tick are two crystals
    /// and will drift; the cushion is what absorbs it, and this is what keeps
    /// the cushion from being spent. Sequence numbers are what make the
    /// measurement honest — the prototype could not tell a slow producer from a
    /// dropped frame, so it steered on the sum of both.
    fn servo(&mut self) {
        let trim = ((TARGET_DEPTH - self.depth_avg) * SERVO_GAIN).clamp(-MAX_TRIM, MAX_TRIM);
        self.step = self.nominal_step * (1.0 + trim);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    const SR: f32 = 48_000.0;
    const BLOCK: usize = 128;

    /// Run the clock for `blocks` render quanta, feeding it whatever `arrive`
    /// hands back, and return the sample time each applied frame took effect at
    /// keyed by its sequence number.
    fn run(
        clock: &mut FrameClock,
        blocks: usize,
        mut arrive: impl FnMut(usize) -> Vec<u32>,
    ) -> Vec<(u32, f64)> {
        let mut applied = Vec::new();
        let mut clock_samples = 0.0;

        for block in 0..blocks {
            for seq in arrive(block) {
                clock.push(Frame::silent(seq));
            }

            clock.advance(BLOCK);
            clock_samples += BLOCK as f64;

            while let Some(frame) = clock.take_due() {
                applied.push((frame.seq, clock_samples));
            }
        }

        applied
    }

    /// Blocks per frame at 60Hz, 48kHz, 128-sample quanta: 6.25.
    fn blocks_per_frame() -> f64 {
        (SR as f64 / 60.0) / BLOCK as f64
    }

    #[test]
    fn a_steady_stream_plays_on_an_even_grid() {
        let mut clock = FrameClock::new(SR);
        let per = blocks_per_frame();

        let applied = run(&mut clock, 2000, |block| {
            let want = (block as f64 / per).floor() as u32;
            let had = ((block as f64 - 1.0) / per).floor() as i64;

            if block > 0 && want as i64 > had {
                vec![want]
            } else {
                Vec::new()
            }
        });

        assert!(applied.len() > 250, "only {} frames played", applied.len());

        // Every applied frame must sit one frame step from the previous one,
        // within the granularity of a render quantum.
        let step = SR as f64 / 60.0;
        let mut worst = 0.0f64;

        for pair in applied.windows(2) {
            let gap = pair[1].1 - pair[0].1;
            let seqs = (pair[1].0 - pair[0].0) as f64;
            worst = worst.max((gap - seqs * step).abs());
        }

        assert!(worst <= BLOCK as f64, "grid wandered by {worst} samples");
    }

    #[test]
    fn a_lost_frame_leaves_a_hole_and_does_not_shift_the_stream() {
        // The bug this whole module exists for. Frame 100 never arrives; frame
        // 101 must still play one step after where 100 would have, not in
        // 100's slot.
        let mut clock = FrameClock::new(SR);
        let per = blocks_per_frame();

        let applied = run(&mut clock, 1500, |block| {
            let want = (block as f64 / per).floor() as u32;
            let had = ((block as f64 - 1.0) / per).floor() as i64;

            if block > 0 && want as i64 > had && want != 100 {
                vec![want]
            } else {
                Vec::new()
            }
        });

        assert!(!applied.iter().any(|(seq, _)| *seq == 100));
        assert_eq!(clock.stats().holes, 1, "the lost frame left no hole");

        let step = SR as f64 / 60.0;
        let before = applied
            .iter()
            .find(|(s, _)| *s == 99)
            .expect("99 missing")
            .1;
        let after = applied
            .iter()
            .find(|(s, _)| *s == 101)
            .expect("101 missing")
            .1;

        // Two steps apart, because one frame is genuinely missing.
        let gap = after - before;
        assert!(
            (gap - 2.0 * step).abs() <= BLOCK as f64,
            "101 landed {gap} samples after 99, wanted {}",
            2.0 * step
        );
    }

    #[test]
    fn jittered_arrival_still_plays_evenly() {
        // Arrival is deliberately lumpy — some blocks deliver two frames, some
        // none. Playback must not inherit any of it.
        let mut clock = FrameClock::new(SR);
        let per = blocks_per_frame();
        let mut sent = 0u32;

        let applied = run(&mut clock, 2000, |block| {
            let due = (block as f64 / per).floor() as u32;

            // Deliver in bursts of two every other frame time.
            if block > 0 && due >= sent + 2 {
                let batch = vec![sent, sent + 1];
                sent += 2;
                return batch;
            }

            Vec::new()
        });

        assert!(applied.len() > 200, "only {} frames played", applied.len());

        let step = SR as f64 / 60.0;
        let mut worst = 0.0f64;

        for pair in applied.windows(2) {
            let gap = pair[1].1 - pair[0].1;
            let seqs = (pair[1].0 - pair[0].0) as f64;
            worst = worst.max((gap - seqs * step).abs());
        }

        assert!(
            worst <= BLOCK as f64,
            "arrival jitter reached the output: {worst} samples"
        );
    }

    #[test]
    fn frames_are_never_applied_out_of_order() {
        let mut clock = FrameClock::new(SR);
        let per = blocks_per_frame();

        let applied = run(&mut clock, 1200, |block| {
            let want = (block as f64 / per).floor() as u32;
            let had = ((block as f64 - 1.0) / per).floor() as i64;

            if block > 0 && want as i64 > had {
                vec![want]
            } else {
                Vec::new()
            }
        });

        for pair in applied.windows(2) {
            assert!(
                pair[1].0 > pair[0].0,
                "applied {} after {}",
                pair[1].0,
                pair[0].0
            );
        }
    }

    #[test]
    fn a_restarted_counter_resyncs_instead_of_stalling() {
        // A cart change restarts the frame counter. Without the resync the new
        // stream's slots would compute as days in the past and every frame
        // would be applied at once.
        let mut clock = FrameClock::new(SR);
        let per = blocks_per_frame();

        let applied = run(&mut clock, 1500, |block| {
            let want = (block as f64 / per).floor() as u32;
            let had = ((block as f64 - 1.0) / per).floor() as i64;

            if block > 0 && want as i64 > had {
                // Counter restarts from zero half way through.
                vec![if want < 100 { want + 5000 } else { want - 100 }]
            } else {
                Vec::new()
            }
        });

        assert!(clock.stats().resyncs >= 2, "never resynced");

        // After the restart the grid must be even again.
        let tail: Vec<_> = applied.iter().rev().take(50).rev().cloned().collect();
        let step = SR as f64 / 60.0;

        for pair in tail.windows(2) {
            let gap = pair[1].1 - pair[0].1;
            let seqs = (pair[1].0 as i64 - pair[0].0 as i64) as f64;
            assert!(
                (gap - seqs * step).abs() <= BLOCK as f64,
                "grid was still broken after the restart"
            );
        }
    }

    #[test]
    fn a_backlog_is_dropped_rather_than_played_out_late() {
        let mut clock = FrameClock::new(SR);

        for seq in 0..100 {
            clock.push(Frame::silent(seq));
        }

        assert!(clock.queued() <= QUEUE_CAPACITY);
        assert!(clock.stats().overflowed > 0);
    }

    #[test]
    fn nothing_plays_before_the_cushion_is_filled() {
        // The first frame must wait its two frames, or the queue starts empty
        // and the very first note is already late.
        let mut clock = FrameClock::new(SR);
        clock.push(Frame::silent(0));

        clock.advance(BLOCK);
        assert!(clock.take_due().is_none(), "played immediately on arrival");

        for _ in 0..20 {
            clock.advance(BLOCK);
        }

        assert!(clock.take_due().is_some(), "never played at all");
    }

    #[test]
    fn a_silent_stream_does_not_accumulate_debt() {
        // Nothing arrives for a second, then the producer resumes where its own
        // counter got to. The resumed stream must play evenly rather than
        // firing its backlog into one block.
        let mut clock = FrameClock::new(SR);
        let per = blocks_per_frame();

        let applied = run(&mut clock, 3000, |block| {
            let want = (block as f64 / per).floor() as u32;
            let had = ((block as f64 - 1.0) / per).floor() as i64;

            if block > 0 && want as i64 > had && !(100..160).contains(&want) {
                vec![want]
            } else {
                Vec::new()
            }
        });

        let resumed: Vec<_> = applied
            .iter()
            .filter(|(s, _)| *s >= 160 && *s < 200)
            .collect();
        assert!(resumed.len() > 30, "stream did not resume");

        let step = SR as f64 / 60.0;

        for pair in resumed.windows(2) {
            let gap = pair[1].1 - pair[0].1;
            let seqs = (pair[1].0 - pair[0].0) as f64;
            assert!(
                (gap - seqs * step).abs() <= BLOCK as f64,
                "resumed stream was uneven: {gap} for {seqs} frames"
            );
        }
    }

    #[test]
    fn a_lossy_stream_does_not_walk_late() {
        // Found by the offline bench and fixed here. Measuring the cushion off
        // the QUEUE reads an empty queue as a cushion of zero; a lossy stream
        // empties the queue constantly, so the servo saw a starving buffer that
        // was not starving, stretched every frame to compensate, and the whole
        // stream walked late in proportion to the packet loss. Arrival lead is
        // blind to loss, which is why the servo reads that instead.
        let mut clock = FrameClock::new(SR);
        let per = blocks_per_frame();

        let applied = run(&mut clock, 12_000, |block| {
            let want = (block as f64 / per).floor() as u32;
            let had = ((block as f64 - 1.0) / per).floor() as i64;

            // A fifth of the stream never arrives, deterministically.
            if block > 0 && want as i64 > had && (want * 7919) % 100 >= 20 {
                vec![want]
            } else {
                Vec::new()
            }
        });

        assert!(applied.len() > 400, "only {} frames played", applied.len());
        assert!(clock.stats().holes > 100, "the loss was not simulated");

        // Every frame must sit at its own sequence number's distance from the
        // first one, at the NOMINAL rate — no accumulated stretch.
        let step = SR as f64 / 60.0;
        let (first_seq, first_at) = applied[0];
        let mut worst = 0.0f64;

        for &(seq, at) in &applied {
            let expected = first_at + (seq - first_seq) as f64 * step;
            worst = worst.max((at - expected).abs());
        }

        assert!(
            worst <= BLOCK as f64 * 2.0,
            "a lossy stream drifted by {worst} samples ({:.1} ms)",
            worst / SR as f64 * 1000.0
        );
    }

    #[test]
    fn the_servo_stays_within_its_authority() {
        // A producer running measurably slow must be tracked, but the servo may
        // never stretch a frame far enough to be heard as tempo.
        let mut clock = FrameClock::new(SR);
        let per = blocks_per_frame() * 1.01;

        run(&mut clock, 6000, |block| {
            let want = (block as f64 / per).floor() as u32;
            let had = ((block as f64 - 1.0) / per).floor() as i64;

            if block > 0 && want as i64 > had {
                vec![want]
            } else {
                Vec::new()
            }
        });

        let nominal = SR as f64 / 60.0;
        let drift = (clock.step - nominal).abs() / nominal;
        assert!(drift <= MAX_TRIM + 1.0e-9, "servo ran away to {drift}");
    }
}
