# Momentum tracker app spec

What `Ikon.App.Examples.Momentum` does today: a consumer movement tracker — run, ride, horse, drive —
recorded from real background GPS. Read this before changing the app, the detectors or the simulator.

## Why it exists

`docs/specs/strategic-positioning-spec.md` states the category line: **conventional apps wait
to be asked; Live Apps are already running.** Momentum is the most literal demonstration of it the
repo has. The phone sits in a pocket with the screen off and the browser tab closed, and the app keeps
recording, keeps coaching out loud, and keeps finding highlights — because the app is not on the
phone. Verified on the iOS simulator: with the app backgrounded behind Safari, CoreLocation delivered
89 fixes in 90 seconds and the server-side recording advanced from 0.13 km to 0.36 km.

It also lives in `Ikon.App.Examples.*` rather than `Ikon.App.Showcase.*`: the Showcase six share
`ShowcaseKit.cs`, a fixed paper-light theme and an operator-and-approval narrative that a consumer
tracker does not fit. It is the first IKON app with a real map on Flutter.

## Brand

IKON's own identity, per `brand/ikon-brand.md`, in dark. Monochrome charcoal with one electric magenta
accent; colour comes from the content — here the route line and the medals. `Momentum.Brand.cs` is the
implementation.

| Token | Value | Use |
|---|---|---|
| Page | `#0b0b0d` | background |
| Surface | `#161618` | the map's ground |
| Card | `#1c1c1f` | cards, sheets |
| Active | `#242427` | hover, selected — **neutral, never a brand wash** |
| Border | `#2f2f33` | hairline |
| Brand | `#db176e` | fills, the route line, primary buttons |
| Brand text | `#e62e7d` under 18px on dark; `#ff5ba0` bright | contrast per the guide's §2.6 |
| Reward | `#f2da00` | gold medals, personal bests, the recording indicator — **spark, never a CTA** |
| Success | `#38d3bd` | the elevation trace |
| Display / Body / Mono | Poppins / Inter / JetBrains Mono | |

Display type is tight and heavy, micro-type wide and tracked; radius base `0.25rem`; `ring-1` hairline
cards; flat shadows; `tabular-nums` on everything that updates in place. The recording indicator is
the brand's pixel-wave motif, not a spinner.

## Activity kinds

`ActivityKind` is `Foot`, `Bike`, `Horse`, `Car`. Walking and running are one kind on the wire — the
phone cannot tell them apart when you press start — and the label is resolved afterwards from the pace
actually held: under 7 km/h it is a Walk, above it a Run. The per-kind constants the recorder needs
live in one `KindProfile` in `Momentum.Models.cs`; the speeds each kind's top-speed highlight is
scored against are `Detectors.TopSpeedReference`.

## Screens

1. **Move** — one huge display number, the live map, a mono metric grid, the auto-pause chip, the
   coach's last cue, the highlights found so far, and start/pause/finish. When an outing is waiting to
   be published this screen becomes the publish gate instead, and a new outing waits until the rider
   has published or discarded the waiting one.
2. **Feed** — the log: route silhouette, kind, title, distance, moving time, climbing, momentum score.
3. **Activity** — full map, splits, speed and elevation charts, and the highlight reel. Selecting a
   highlight lights its span on the map in the reward yellow and overlays it on both charts.
4. **You** — totals, distance by week, a per-kind breakdown, and the coach toggle.

## Recording pipeline

```
phone (Flutter, backgrounded) --ikon.client.startLocationUpdates--> app.Locations.OnUpdate
simulator (server-side)       -------------------------------------->         |
                                                                     TrackRecorder (per rider)
                                        accuracy gate · smoothing · auto-pause · running totals
                                                                              |
                                                 Reactive frame ---> UI + coach (TTS) + lock screen
                                                                              |
                                                                  on finish: detectors
                                                                              |
                                                              AI curation -> publish gate -> feed
```

- **Every device, one recorder.** Start is pressed on whichever device is to hand, and
  `StartDeviceTrackingAsync` asks *all* of the rider's connected sessions to stream. The first session
  to deliver a fix owns the outing, and every other session's fixes are ignored while that session holds the lock; the
  lock is released when its client leaves and passes on after 30 s without an accepted fix (see "A
  reconnecting phone is a new session"). Pressing start on
  a laptop and having the phone record is the behaviour riders expect, and the lock is what stops two
  devices braiding two tracks into one.
- **Accuracy gate** — fixes over 50 m accuracy are discarded; fixes over 25 m are recorded but may not
  start a pause.
- **Smoothing** — a scalar Kalman update per axis, weighted by the accuracy the device claims.
  Elevation is filtered far harder and against a plausible climb rate, and gain accumulates only past a
  4 m hysteresis band sampled every 25 m of travel — without all three, a flat lakeside loop reports
  two hundred metres of climbing.
- **Auto-pause** — a per-kind state machine. A car's dwell is 20 s so a red light is not a pause; a
  runner's is 8 s. **A pause never drops a fix.** It stops the clock and the distance, nothing else,
  because the stop itself is what the traffic-light detector measures from.
- **A minimum step of 0.4 m, not more.** A floor above 1.4 m silently discards every step a walker
  takes; distance then reports barely half of what they covered.

## Surviving a restart

An outing is written to Postgres **as it happens**, not when it ends. The `activities` row is created
on the first second with `in_progress` set, the track flushes every five seconds, and the running
totals go with it — so the row and its points are always at most five seconds behind the rider.

On the next client join, `ResumeInProgressAsync` looks for an unfinished outing for that rider and
rebuilds the recorder from what was stored. The stored points are replayed as **state, not re-pushed
fixes**: they have already been through the accuracy gate and the filters, and running them through a
second time would smooth an already-smoothed line and inflate every total. Tracking is restarted on
the rider's devices and the coach picks up where it left off.

A simulated outing is not resumed — its simulator is gone — and neither is one with fewer than five
stored points; either is deleted instead, unless it was finished.

Finishing an outing sets `finished` on its row. The row stays `in_progress` until the outing is
published. While an outing waits at the publish gate, or one join is already restoring it,
`ResumeInProgressAsync` does nothing, so a client that joins then does not start recording it again.
After a restart, a `finished` row, simulated or not, goes back to the publish gate instead of resuming
as a recording. Its highlights are found again from the stored track, and the write-up is made again.
When an outing is too short to keep, its row is deleted when the rider finishes it.

An outing at the publish gate leaves it only when the rider publishes it or discards it, and
discarding deletes its row (`PublishGate`). If the rider starts a new outing while one waits, a
dialog asks them first. It has the same Publish to my feed and Discard buttons as the publish gate,
and the new outing starts once the rider has chosen one. Closing the dialog keeps the waiting outing and starts nothing.

This is what makes the app deployable while someone is out on it: a deploy stops the running session,
the phone reconnects, and the ride continues. Verified by killing the server mid-outing with the
iOS simulator streaming real GPS: the log recorded `Resumed interrupted outing … at 303 m` and the
screen came back still recording, at 0.66 km.

What the live recording still loses is the outage window itself. Fixes produced while the client
cannot reach the server never arrive — a few seconds for a deploy, longer for a tunnel — and only the
device archive (see "Device-held recording") brings them back, when the outing ends.

## A reconnecting phone is a new session

A phone that reconnects — a dropped socket, a restarted app, a redeploy — arrives as a new session,
and `ResumeInProgressAsync` returns early when an outing is already recording. Without the two steps below, the
recording would keep running but receive no fixes: the track stops where the connection dropped, and the auto-pause
never lifts because no fix arrives to contradict it. So every client join (`ResumeAndTrackAsync`)
does two things, and both are needed:

- **`EnsureTrackingForClientAsync`.** If an outing is running and this client is not already
  streaming, arm location, motion and the device archive for it.
- **The fix lock heals.** `_recordingSessionId` names the one device whose fixes count, so that
  two devices cannot braid two tracks into one. Held by a session that has gone away, it would discard
  every fix from the phone that comes back in its place. It is released when that client leaves, and
  it lapses on its own after thirty seconds of silence — because a phone can stop delivering without
  ever leaving cleanly.

Verified by restarting the phone app mid-outing against real GPS: `Re-armed location tracking for
reconnected session 6`, `Location ownership passed from session 4 to 6 after a lapse`, and the
distance carried on from 3.07 km to 3.24 km.

The auto-pause state machine is asymmetric, because being stuck paused costs the rest of the outing
while pausing late costs seconds: a vague fix may not *start* a pause but cannot *hold* one, and the
resume displacement is measured from the raw fix rather than the
filtered position, whose gain collapses when the speeds it is fed are near zero.

## Reconnecting

The Flutter shell's retry loop covers the first connect. After it, whenever the connection reports
`offline` or `offlineError`, `_scheduleReconnect` redials with exponential backoff (1 s, doubling, at
most 32 s), and the server-side resume above means the ride is still there when it lands. Without it a
session that goes away later — a redeploy, a server cycling, a long tunnel — would leave the phone
holding a dead socket behind a UI that still draws and answers nothing.

## Highlights

Detection is deterministic geometry and physics over the recorded track (`Momentum.Detectors.cs`), so
it is reproducible and testable, and the same stretch of road always produces the same highlight —
which is what makes a personal best mean anything. The AI ranks and narrates; it never decides whether
a highlight exists.

Every kind: **climb** and **descent** (scored on cycling's length × grade index and categorised
HC/1/2/3/4, best two of each), **top speed** (fastest 3 s window), and **fastest 1/5/10 km**.

| Kind | Also |
|---|---|
| Foot | **surge** (a stretch 10 % above the median rolling pace), **negative split**, **metronome** (longest stretch inside 4 % of average) |
| Bike | **flyer** (longest stretch above the kind's fast threshold) |
| Horse | **gaits** — walk/trot/canter/gallop segmented from the speed profile with hysteresis, best example of each; **trail** (sinuosity against the straight line) |
| Car | **clean straight** (heading drift under 4° for 500 m or more), **traffic-light launch** (a stop of 3 s or more, then 0–50, 0–100 where reached, and peak longitudinal g), **best corner** (lateral load from yaw rate), **smooth hands** (RMS jerk) |

Two measurement notes that are easy to get wrong again:

- **Corner load comes from yaw rate, not from fitting a circle to three fixes.** At 100 km/h
  consecutive fixes are 30 m apart and carry several metres of error each; a circle through them
  reports 20 m radii and lateral loads no road car could survive. `a = v · ω` from the reported heading
  is smooth and correct.
- **Surge and metronome run on a 30 s rolling pace, and surge measures it against its median.**
  Per-sample thresholds measure the wobble rather than the effort, and a mean threshold is dragged up
  by the surge it is meant to find. Metronome compares the rolling pace with the mean speed of the
  moving points.

Each highlight carries a 0–100 score and a medal tier compared against the rider's own history for that
kind and detector, so gold means "better than you have ever done". The activity's **Momentum score** is
the weighted roll-up, and is what the app is named after.

## The AI

- **Live coach** — from 20 s in, every 45 s while moving, `Emerge.Run<CoachCue>` produces one short
  cue and, while the coach toggle on the You screen is on, `Audio.Speak` speaks it. It is a separate loop from the recorder on purpose: a slow model call, a
  speech generation or a dropped network must never delay a fix or a pause decision, and a missed cue
  costs nothing.
- **Curator** — on finish it names the outing, writes two sentences, and orders the reel. Publishing
  **holds for the rider**: they can accept, edit the title, or put a dropped highlight back. Nothing
  reaches the feed unseen: the row stays `in_progress`, which the feed leaves out, until they agree.

## The lock screen

At every whole kilometre — and whenever the outing pauses or picks up again — a notification tagged
`momentum-live` carries distance and moving time on the first line and pace and climbing on the
second, replacing the previous one rather than stacking under it. A closing notification says what the
outing came to.

**Why milestones and not a ticking readout.** A notification updated every twenty seconds at
`NotificationPriority.Low` never appears at all: Low maps to iOS's `passive` interruption level,
and a passive notification goes straight to Notification Centre without ever lighting the lock screen.
At any level that does show, every update alerts — iOS has no "update quietly" for an ordinary
notification — so a twenty-second tick would buzz a wrist two hundred times on a long ride. A
kilometre is a milestone worth feeling and the number a runner wants anyway.

It is addressed to the **user**, not to a session id captured when the outing started: a phone that
reconnects comes back under a new id, and a readout sent to the old one is one nobody ever sees.

**A Live Activity beside it on iOS.** `app.LiveActivity` keeps distance, moving time and average pace
on the lock screen and in the Dynamic Island, updated in place at most every three seconds and never
alerting; the finish path ends it. The widget extension it needs is native Swift in the app's own
Flutter shell (`frontend-flutter/ios/IkonLiveActivity`, `Runner/IkonLiveActivityBridge.swift`).
Android has no equivalent — every `app.LiveActivity` call answers `false` there — so on Android the
milestone notification is the only lock-screen readout.

## Cadence

`app.Motion` streams the phone's accelerometer in batches and `CadenceTracker` turns it into beats per
minute — steps, strides or hoofbeats. It is the one measurement here that GPS cannot reach: a speed
trace cannot separate a collected canter from a fast trot, or a shuffling jog from an easy run,
because each pair covers ground at the same rate. The difference is in the rhythm.

Fifty hertz resolves a footfall comfortably and half-second batches keep it to two calls a second. The
peak threshold rides on an exponential baseline and envelope rather than sitting at a fixed number of
m/s², because a walker's footfall is an order of magnitude softer than a runner's and one fixed
threshold cannot find both. Only the device that owns the outing is listened to, for the same reason
its fixes are: two phones would interleave two rhythms into one meaningless average.

Verified against synthetic footfall traces — sharp impulses on drift with noise, not clean sines — at
160, 110 and 78 per minute, recovered inside 12 %. Stillness and a gyroscope stream both correctly
produce nothing.

**Gaits are not detected from it.** The live cadence feeds the screen only; `GaitAnalysis` (see
"Gaits") classifies a horse outing from the full-rate motion in the uploaded device archive.

## Device-held recording

Every real outing is recorded twice, by two paths that want opposite things.

The **live stream** feeds the screen, auto-pause, the coach and the lock-screen banner. It is
decimated — twelve motion samples a second over the wire out of the fifty the phone reads — and gaps
in it are expected. The **device archive** is the record: the phone writes every fix and every motion
sample to its own storage as they happen, and uploads the file when the outing stops.

This is what makes it a tracker rather than a demo that needs a good connection. The server-side
recording survives a server restart but never survived a *network* one: a fix that failed to send in
a tunnel, a dead spot or on a flat cell was simply gone, because it never arrived. A phone that keeps
its own fixes loses nothing to the network at all.

**The archive repairs rather than replaces.** Everything the rider looks at mid-outing is computed
here from fixes as they arrive, and restart survival depends on the server's own progressive flush;
inverting authority mid-ride would risk all of that to fix something that only shows at the end. So
the live recording stays exactly as it is, holes and all, and `Momentum.Archive.cs` re-runs
`TrackRecorder` over the uploaded raw fixes at the end and swaps the result in. Every failure of the
new path — a failed upload, a dead phone, a client too old to record — degrades to precisely the
track the live stream already built.

Raw fixes, not processed points, for the same reason: the recorder is the processor, it is
deterministic, and re-running it over a complete set beats a track assembled from whatever arrived. A
repair that would *shorten* the outing is refused — the live stream cannot invent distance, so a
shorter archive is the incomplete one.

The phone keeps each file until the server acknowledges it and deletes it after, so an upload that
fails is retried on the next connection rather than lost, and the device holds at most the outings
that have not made it home. Every client that joins is asked for anything pending. One archive id is
one file, so starting and stopping repeatedly gives one archive per outing and never a blend of two,
and starting an outing again on a phone that reconnected or restarted adds to the file the phone
already has for it.

Because the archive costs no cellular data, it is recorded for **every** kind including a drive, and
with the gyroscope on for all of them. A car earns it as much as a horse: braking, launches and
cornering load are all in the accelerometer and none of them are in a speed trace. The live stream
carries about 2 MB an hour where the undecimated one carried 21.

The uploaded file is kept as an asset, so it is also the gait corpus —
`platform-dotnet/apps/examples/Ikon.App.Examples.Momentum/horse-gait-from-rider-phone-research.md` explains why one is needed and what
would be trained on it. **The labels are still missing**, and they remain the real obstacle rather
than the classifier: nothing in the app yet asks the rider what gait they were in.

Platform side: `app.Recordings` (`RecordingArchiveService`), `app.Uploads` (`UploadService`) for the
headless upload registration, and `IkonRecordingArchive` in the Dart SDK. The format is written in
Dart and decoded in C#, so the byte layout is pinned by tests on both sides.

## Motion analysis

`Momentum.Analysis.cs` reads the recorded motion once the outing is over. It runs only on an uploaded
archive, because the live stream is decimated to what a screen needs and full-rate motion never
reaches the server any other way.

**The axes come first, and without them nothing else means anything.** A phone in a pocket or a cup
holder sits at whatever angle it landed at, so its x, y and z are arbitrary. But the outing has a
second, independent account of itself — speed and heading from GPS — and differentiating those gives
longitudinal acceleration and yaw rate in the world's frame at one hertz. The device axis that best
explains each is a least-squares projection with a closed form: the correlation vector, normalised.
Forward comes from acceleration against speed change, up from the gyroscope against heading change,
and lateral is their cross product. No search, nothing to converge.

When nothing turned, the gyroscope carries no signal and the fit correctly reports *no* lateral axis
and a halved confidence, rather than inventing a direction that every cornering number would then be
measured along.

From that: peak braking, peak acceleration, peak lateral g, and the combined figure — turning and
stopping spend one budget of grip, so what they reach together says more about how close the outing
came to the limit than either alone. Plus jerk, which is the difference between a squeeze and a stamp.

The rhythm is found by autocorrelation of the acceleration magnitude, not a Fourier transform: a
footfall is a sharp impulse whose energy spreads across many harmonics, so a spectrum shows the
harmonics where the autocorrelation shows the beat. Two details matter. It takes the **first** strong
peak rather than the strongest, because a periodic signal correlates just as well at twice its period
and taking the maximum reports half the true rate about as often as not. And it reports the **beat**,
not the stride: a trot is two identical half-strides, so its signal repeats twice per stride and no
autocorrelation can say which period is "the" stride — they are equally good answers.

`RhythmStrength` says how much of the signal the beat explains, which separates a steady rhythm from
a phone rattling in a door pocket. It does **not** separate a trot from a canter; that is what the
gait segmentation below is for.

### Reading real data

Three choices make the fit work on a real drive. Synthetic traces do not show the need for any of them:

- **The fit and the peaks run on a one-second boxcar**, taken per sensor. Vehicle dynamics live below
  about half a hertz; road, engine and a phone shifting in a cup holder live far above and are much
  larger. The boxcar is zero-phase, because a lag against the GPS being fitted to is the exact error
  the step exists to avoid. `Rhythm` uses the raw signal, where the high frequencies *are* the
  measurement.
- **Confidence is the correlation of the signal *along* the fitted axis against the reference**, not
  a share of the sensor's full three-axis energy, so motion across the axis, drift and residual
  vibration do not count against a correct fit.
- **Confidence is measured only where the vehicle changed speed**: on samples whose reference exceeds
  max(0.4, the 80th percentile of |reference − mean|). Most of a drive holds a steady speed, where the
  reference is ~0 while the accelerometer still carries vibration and steering, so those samples would
  drag the correlation down however right the axis is.

The frame's confidence is min(forward, max(up, 0.35)), and peaks and motion highlights are produced
only above 0.3.

## The operator view

`?section=admin` — not a tab, reached by URL, and behind no role check. **Reload** lists the 40 most
recent outings across all riders with the counts that say whether they worked: track points,
highlights, whether a device archive is stored and how big, and whether the outing has a motion or
gait highlight. **Re-run analysis** re-derives everything from stored data, so a detector can be
improved and applied to rides already recorded rather than only to the next one, and it reports the
figures it got rather than a count — a run that finds nothing is the interesting case, and "0
highlights" does not say whether the axes failed or the driving was gentle.

It exists because the questions that matter after a real outing were only answerable by opening a
psql session against the space, which is a bad place to keep the truth about whether a feature works.

## Gaits

`Momentum.Gaits.cs` splits a horse outing into stretches of *käynti*, *ravi*, *laukka* and
*neliravi*. Speed cannot do this — a collected canter and an extended trot cover ground at the same
rate, and that is precisely the boundary a rider cares about.

What separates them is how a stride divides. Find the footfalls, take the intervals between them, and
look for the period those intervals repeat with: even intervals mean a symmetric gait, intervals
repeating every third mean a canter, every fourth and unevenly a gallop.

That settles canter and gallop but not walk against trot, which are both perfectly even. Those two
separate on **ground covered per footfall** — stride length over beats per stride — about 0.45 m
walking and 1.3 m trotting. Beat rate cannot do it, and this is the trap worth naming: a walk puts
down four feet a stride against a trot's two, so a walk beats *faster* than a trot while travelling a
third of the speed, and the two rates overlap outright.

Per-window scores then go through a Viterbi pass rather than being taken one at a time. Gaits do not
change arbitrarily — walk to trot to canter and back, rarely walk straight to canter — and a horse
holds one for seconds. Scoring whole paths lets confident neighbours outvote a single ambiguous
window, which no per-window decision can do however good its features are.

**The thresholds come from what the gaits are, not from fitted data.** No labelled riding was
available to tune them against, so this is a well-founded reading rather than a measured fact, and
the boundaries should be expected to move once real rides can be checked against it —
`platform-dotnet/apps/examples/Ikon.App.Examples.Momentum/horse-gait-from-rider-phone-research.md` is what that would take. It is
verified against synthetic traces built from each gait's actual beat structure, including the case
that matters: a collected canter and an extended trot at an identical 5 m/s, which every speed-band
classifier calls the same thing and this one does not.

The measured highlights sit alongside the GPS ones rather than replacing them: a speed trace can
infer that a corner happened and roughly how hard, the accelerometer measured it, and the inferred
ones still cover every outing recorded by a client with no motion stream at all.

## The simulator

Real GPS cannot be exercised from a desk, so a seeded simulator feeds the identical recorder behind the
same `RawFix` (`Momentum.Simulation.cs`). It has to be realistic enough that the detectors are actually
tested:

- **Routes** (`Momentum.Routes.cs`) — control points following real geography, resampled through a
  Catmull-Rom spline every 10 m with an elevation profile; car routes carry a speed limit per segment
  and traffic-light positions. The one exception is the Siuntio back road, which is generated: it is a
  sine laid along a heading, and it exists because the fast road out to Porkkala is genuinely
  arrow-straight and gives the corner detector nothing to find.
- **Physics per kind** — foot: grade-adjusted pace with fatigue, breathing wobble, road crossings and
  occasional effort blocks. Bike: speed solved from rider power against rolling resistance, drag and
  gravity. Horse: a gait state machine with real transition durations. Car: traction- and
  power-limited acceleration, a lateral-g ceiling through corners, and stops at red lights.
- **A GPS realism layer** — correlated positional error with a 30 s memory rather than white noise,
  plausible accuracy values, dropouts, and 1 Hz quantisation. Altitude is modelled as a barometric fuse:
  metres out in absolute terms and drifting slowly, but steady second to second, which is how a modern
  phone actually behaves and the reason ascent is computable at all.
- **Speed-multiplied, and deterministic for a given seed.** The UI runs it at 30×, so a 45-minute
  outing replays in about a minute and a half while the physics still steps one simulated second at a
  time. The UI seeds each run from the clock, so only seeded runs (the seed log, the tests) replay
  identically.

Two bugs the simulator surfaced that are worth not reintroducing: solving the bike's speed equation
with Newton's method from a flat-road seed lands on the wrong side of zero on every descent (bisection
is used instead), and a look-ahead heading clamped at the end of a route reports a bearing between a
point and itself, which the corner detector reads as a hard turn nobody took.

## Persistence

The built-in `app` Postgres database — `activities`, `activity_points`, `activity_highlights` — created
idempotently on boot. A rider with an empty log is seeded with six outings — a run and a walk, two
rides, a hack and a drive — generated by running the simulator through the same recorder, so the seeds
are outings rather than mock-ups and their highlights were detected the same way a real one's are, on
the full track. Every third point is stored.

## Frontends

- `frontend-node` — Leaflet, registered as the `momentum-map` node.
- `frontend-flutter` — `flutter_map` with OSM tiles, registered as the *same* node type through
  `IkonComponentRegistry`, so one `view.MomentumMap(...)` call in C# drives both. First IKON app to add
  a Flutter dependency of its own.
- `ios/Runner/Info.plist` carries `NSLocationWhenInUseUsageDescription`,
  `NSLocationAlwaysAndWhenInUseUsageDescription`, `NSMotionUsageDescription` and the `location`
  background mode; without them iOS refuses the permission request outright. **The scaffold's
  Info.plist does not include them.** The IKON tool's Flutter build (`ikon bundle`, `distribute`,
  `device install`) adds default location purpose strings, and the `location` background mode for an
  app whose C# calls `StartTrackingAsync` or `StartLocationUpdatesAsync`, but not
  `NSMotionUsageDescription`, and a hand-run `flutter run` gets none of it. Android's scaffold declares
  the foreground-service permissions, and the build adds background location to an app that starts
  tracking.

## Platform changes this app required

- **`LocationUpdate` carries altitude and device time.** Altitude is what the climb detectors run on,
  and without a device timestamp a batch of fixes delivered after a network stall all take the same
  arrival time and corrupt every derived speed. Both arrive as trailing optional arguments on
  `ikon.server.locationUpdate`, so clients published before them keep working. A null altitude means
  "unknown" — JSON carries no NaN, and a sentinel would read as sea level.
- **The Dart SDK sends the timestamp as a double.** A Dart `int` is inferred as `System.Int32` on the
  wire and a millisecond epoch does not fit in one; sent as an `int` it fails the whole call, and the
  Dart client swallows that failure silently, so every fix disappears with no error anywhere.
- **`AxisConfig.Hidden`.** An unset axis draws the default axis, and `AxisConfig.Hidden` draws none,
  which a chart used as a shape rather than as a reading needs; the feed's route silhouette uses it.

## Running it on a real phone

`ikon run --flutter-ios` boots a **simulator** only. A phone connected by cable takes
`ikon device install ios` (macOS only; `--device` picks the phone when several are connected), which
builds a release against the deployed app with its dart-defines and signs it the way Xcode signs
Runner. Two prerequisites, both at the Xcode GUI and neither scriptable:
pair the phone in Xcode's Devices window, and sign in with an Apple ID so a signing certificate
exists (`security find-identity -p codesigning` must report more than zero). A free Apple ID is
enough — it gives 7-day installs. Then set the Runner target's team in Xcode once.

The bundle id is the one the tool derives from the space, `app.ikon.s<space id>` with `.dev` on
development, because `[Flutter] IOSBundleId` is empty; a personal Apple team refuses an id another
developer has already registered. Only the Android Kotlin namespace is `com.ikonai.momentum`.

By hand, against the **deployed** app — the only way to test what the app is for, because a local dev
server means staying inside wifi range:

```
flutter run --release -d <device-id> \
  --dart-define=IKON_DEPLOYED=true \
  --dart-define=IKON_SPACE_ID=<SpaceId from ikon-config.development.toml> \
  --dart-define=IKON_SERVER_HOST=<domain>.dev.ikonai.app \
  --dart-define=IKON_AUTH_URL=https://auth.dev.ikonai.com
```

Those are the same defines `ikon bundle --flutter-ios` and `ikon device install` inject
(`FlutterFrontendBuilder.BuildFlutterDefines`); `flutter run` installs straight onto the phone
without an export-options plist or a distribution profile, but without the tool's Info.plist and
bundle-id patches.

On the phone, iOS asks for location twice. The first prompt only offers **While Using**, which stops
recording the moment the screen locks; **Always** arrives as a second prompt after a while, or from
Settings → Momentum → Location. Pocket recording needs Always.

## Tests

`Ikon.App.Examples.Momentum.Test` — 40 tests, over seeded simulated outings and, for the analysis,
gait and cadence code, synthetic motion traces. The outing tests each encode a failure that actually
happened while building the app, which is the only reason they are worth running: a walker's distance halved by a step floor set above a walking pace, a flat lakeside loop
reporting two hundred metres of climbing, a bike stalled at 0.9 m/s on every descent by a Newton
solver that lands on the wrong side of zero once gravity outweighs resistance, a car that never left
the first junction because its traffic light was never retired, a phantom 0.83 g corner from fitting a
circle to three noisy fixes, and a hard left at the end of every route from a look-ahead clamped onto
the point it started from.

Two conventions worth keeping:

- **Assert ranges a physicist would accept, not the number the code returns today.** A test pinned to
  the current value is a change detector, not a check that the measurement is right.
- **The run is pinned to the invariant culture** (`TestCulture`). The detectors format their
  measurements with the ambient culture, so a corner reads `0,41 g` on a Finnish machine and `0.41 g`
  elsewhere; without pinning, tests that read those strings pass in one place and fail in another.
  Worth noting the underlying oddity: those numbers are formatted with the *server's* locale, not the
  reader's.

## The start sheet

The start sheet is a `view.Dialog`, which owns the overlay, the dismissal and the stacking, so none of
it is hand-rolled and the dismissing backdrop is never the sheet's parent: a click handler there would
dismiss the sheet on every tap inside it.

The Flutter scaffold's `main.dart` ships `scaffoldBackgroundColor: Color(0xFF0F172A)`, a slate blue.
The Parallax view sits inside a `SafeArea`, so that colour shows as bars above the status bar and
below the home indicator in every generated Flutter app whose theme is not slate. Momentum sets its
own, `0xFF0B0B0D`; the template arguably should not pick a colour at all.

## Not built

A social graph beyond the log, segments and leaderboards, GPX import and export, HR or power-meter
pairing, route planning, and an ongoing lock-screen readout on Android, where only the milestone
notification shows.
