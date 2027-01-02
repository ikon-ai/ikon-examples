import type { City, Shape } from './city';

const REACH = 330; // metres from the middle to the edge

export interface Area {
  x: number;
  y: number;
  radius: number;
  isExact: boolean;
}

/** The round map in the corner. It turns with the rider, who always goes up. */
export class SmallMap {
  private readonly picture = document.createElement('canvas');
  private readonly scale = 0.5;

  constructor(private readonly city: City, private readonly canvas: HTMLCanvasElement) {
    const { picture, scale } = this;
    picture.width = city.width * scale;
    picture.height = city.height * scale;
    const g = picture.getContext('2d')!;
    const fill = (color: string, shapes: Shape[]) => {
      g.fillStyle = color;
      for (const shape of shapes) {
        g.beginPath();
        city.trace(g, shape, scale);
        g.fill('evenodd');
      }
    };
    g.fillStyle = '#ead9c0';
    g.fillRect(0, 0, picture.width, picture.height);
    fill('#b9c98a', city.layer('green'));
    fill('#fffaf0', city.layer('road'));
    fill('#6fb0c2', city.layer('water'));
    fill('#cda98a', city.houses.map((h) => h.shape));
  }

  draw(me: { x: number; y: number; heading: number }, area: Area | null, riders: { x: number; y: number; hex: string }[], found: { x: number; y: number }[], myColor: string, time: number) {
    const size = Math.round(this.canvas.clientWidth * Math.min(2, devicePixelRatio));
    if (!size) return;
    if (this.canvas.width !== size) this.canvas.width = this.canvas.height = size;
    const g = this.canvas.getContext('2d')!;
    const px = size / this.canvas.clientWidth;
    const half = size / 2;
    const k = half / REACH;
    g.setTransform(1, 0, 0, 1, 0, 0);
    g.clearRect(0, 0, size, size);
    g.save();
    g.beginPath();
    g.arc(half, half, half, 0, 7);
    g.clip();
    g.fillStyle = '#6fb0c2';
    g.fillRect(0, 0, size, size);
    g.translate(half, half);
    g.rotate(-me.heading);
    g.scale(k, k);
    g.drawImage(this.picture, -me.x, me.y - this.city.height, this.city.width, this.city.height);
    if (area) {
      g.beginPath();
      g.arc(area.x - me.x, me.y - area.y, Math.max(area.radius, 26), 0, 7);
      g.fillStyle = 'rgba(240, 90, 40, 0.26)';
      g.fill();
      g.lineWidth = (2.5 * px) / k;
      g.strokeStyle = '#e4502a';
      g.stroke();
    }
    g.restore();

    const spot = (x: number, y: number): [number, number, number] => {
      const dx = (x - me.x) * k;
      const dy = (me.y - y) * k;
      const [s, c] = [Math.sin(-me.heading), Math.cos(-me.heading)];
      return [dx * c - dy * s, dx * s + dy * c, Math.hypot(dx, dy)];
    };
    const dot = (x: number, y: number, r: number, color: string) => {
      g.beginPath();
      g.arc(half + x, half + y, r * px, 0, 7);
      g.fillStyle = color;
      g.fill();
      g.lineWidth = 2 * px;
      g.strokeStyle = '#14304a';
      g.stroke();
    };
    for (const f of found) {
      const [x, y, d] = spot(f.x, f.y);
      if (d < half) dot(x, y, 4, '#ffffff');
    }
    for (const r of riders) {
      const [x, y, d] = spot(r.x, r.y);
      const pull = Math.min(1, (half - 7 * px) / (d || 1));
      dot(x * pull, y * pull, 5, r.hex);
    }
    // The place to look for is past the edge of the map: an arrow on the edge shows the way
    if (area) {
      const [x, y, d] = spot(area.x, area.y);
      if (d > half) {
        g.save();
        g.translate(half, half);
        g.rotate(Math.atan2(x, -y));
        g.translate(0, -half + (13 + Math.sin(time * 4) * 1.5) * px);
        g.beginPath();
        g.moveTo(0, -9 * px);
        g.lineTo(9 * px, 6 * px);
        g.lineTo(-9 * px, 6 * px);
        g.closePath();
        g.fillStyle = '#e4502a';
        g.strokeStyle = '#ffffff';
        g.lineWidth = 2 * px;
        g.fill();
        g.stroke();
        g.restore();
      }
    }
    g.save();
    g.translate(half, half);
    g.beginPath();
    g.moveTo(0, -10 * px);
    g.lineTo(7 * px, 8 * px);
    g.lineTo(0, 4 * px);
    g.lineTo(-7 * px, 8 * px);
    g.closePath();
    g.fillStyle = myColor;
    g.strokeStyle = '#14304a';
    g.lineWidth = 2 * px;
    g.fill();
    g.stroke();
    g.restore();
  }
}
