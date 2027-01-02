type Asks = typeof DeviceOrientationEvent & { requestPermission?: () => Promise<'granted' | 'denied'> };

/** Degrees of leaning that turn the wheel all the way. */
const FULL = 32;

/** Steering by turning the phone like a wheel. */
export class Tilt {
  isOn = false;
  /** -1 left to 1 right. */
  hand = 0;

  /** Must come from a press, because an iPhone asks the person first. Returns false when the phone tells nothing. */
  async start(): Promise<boolean> {
    const ask = (DeviceOrientationEvent as Asks).requestPermission;
    try {
      if (ask && (await ask.call(DeviceOrientationEvent)) !== 'granted') return false;
    } catch {
      // Refused without a question, so steering stays with the thumb
      return false;
    }
    window.addEventListener('deviceorientation', this.turn);
    this.isOn = true;
    const heard = await new Promise<boolean>((done) => {
      const timer = setTimeout(() => done(false), 700);
      window.addEventListener(
        'deviceorientation',
        (e) => {
          if (e.gamma === null) return;
          clearTimeout(timer);
          done(true);
        },
        { once: true },
      );
    });
    if (!heard) this.stop();
    return heard;
  }

  stop() {
    this.isOn = false;
    this.hand = 0;
    window.removeEventListener('deviceorientation', this.turn);
  }

  private readonly turn = (e: DeviceOrientationEvent) => {
    if (e.beta === null || e.gamma === null) return;
    const [b, g] = [(e.beta * Math.PI) / 180, (e.gamma * Math.PI) / 180];
    // Which way is up, seen along the short side and the long side of the phone
    const [x, y] = [-Math.cos(b) * Math.sin(g), Math.sin(b)];
    const angle = screen.orientation?.angle ?? 0;
    // ... and then along the screen as it is held now
    const right = angle === 90 ? -y : angle === 270 ? y : angle === 180 ? -x : x;
    const lean = (-Math.asin(Math.max(-1, Math.min(1, right))) * 180) / Math.PI;
    const to = Math.max(-1, Math.min(1, lean / FULL));
    this.hand = Math.abs(to) < 0.04 ? 0 : Math.sign(to) * Math.abs(to) ** 1.2;
  };
}
