import * as maplibregl from 'maplibre-gl';
import type { GeoJSONSource } from 'maplibre-gl';
import maplibreWorkerUrl from 'maplibre-gl/dist/maplibre-gl-worker.mjs?worker&url';
import 'maplibre-gl/dist/maplibre-gl.css';
import './reach.css';
import { City, type Network, mercator } from './city';
import { type Answer, Field } from './field';
import { ReachLayer, VehicleLayer } from './layers';
import { createStyle } from './map-style';

// maplibre looks for its worker beside its own module file, where the bundle does not put it
maplibregl.setWorkerUrl(maplibreWorkerUrl);

const WAVE_SECONDS = 6;
/** How much faster than real the vehicles move once the area is full. */
const AFTER = 20;
const DRAG_EVERY_MS = 70;
const PHONE = 768;

type OnPlace = (lat: number, lon: number, done: boolean) => void;

/** The map with its layers, and the clock that runs them. */
export class Stage {
  private answer: Answer | null = null;
  private clock = 0;
  private last = 0;
  private frame = 0;
  private dragging = false;
  private sent = 0;
  private readonly still = matchMedia('(prefers-reduced-motion: reduce)').matches;

  private constructor(
    private readonly map: maplibregl.Map,
    private readonly city: City,
    private readonly field: Field,
    private readonly reach: ReachLayer,
    private readonly vehicles: VehicleLayer,
    private readonly pin: maplibregl.Marker,
    private readonly tip: HTMLDivElement,
    onPlace: OnPlace,
  ) {
    map.on('click', (e) => {
      pin.setLngLat(e.lngLat);
      onPlace(e.lngLat.lat, e.lngLat.lng, true);
    });
    pin.on('dragstart', () => (this.dragging = true));
    pin.on('drag', () => {
      if (performance.now() - this.sent < DRAG_EVERY_MS) return;
      this.sent = performance.now();
      const at = pin.getLngLat();
      onPlace(at.lat, at.lng, false);
    });
    pin.on('dragend', () => {
      this.dragging = false;
      const at = pin.getLngLat();
      onPlace(at.lat, at.lng, true);
    });
    map.on('mousemove', (e) => this.hover(e));
    map.on('mouseout', () => (tip.hidden = true));
    this.frame = requestAnimationFrame(this.tick);
  }

  static async open(host: HTMLDivElement, onPlace: OnPlace): Promise<Stage> {
    const phone = host.clientWidth < PHONE && host.clientHeight > host.clientWidth;
    const map = new maplibregl.Map({
      container: host,
      style: createStyle(),
      center: [24.93, 60.21],
      zoom: phone ? 9.6 : 10.8,
      minZoom: 8,
      maxZoom: 16,
      attributionControl: false,
      dragRotate: false,
      pitchWithRotate: false,
      touchPitch: false,
    });
    map.touchZoomRotate.disableRotation();
    // The card covers the bottom of a phone and the left of a wider screen
    map.setPadding(phone ? { top: 0, bottom: 300, left: 0, right: 0 } : { top: 0, bottom: 0, left: Math.min(400, host.clientWidth * 0.45), right: 0 });

    const [city] = await Promise.all([City.load(), new Promise<void>((resolve) => map.once('style.load', () => resolve()))]);
    const field = new Field(city);
    const reach = new ReachLayer(field);
    const vehicles = new VehicleLayer(mercator(60.2, 24.93));
    map.addLayer(reach, 'water');
    map.addLayer(vehicles, 'places');

    const dot = document.createElement('div');
    dot.className = 'reach-pin';
    dot.setAttribute('aria-hidden', 'true');
    const pin = new maplibregl.Marker({ element: dot, draggable: true }).setLngLat([24.94, 60.17]).addTo(map);
    const tip = document.createElement('div');
    tip.className = 'reach-tip';
    tip.hidden = true;
    host.appendChild(tip);
    return new Stage(map, city, field, reach, vehicles, pin, tip, onPlace);
  }

  change(network: Network): void {
    this.city.change(network);
    const { added, closed } = this.city.drawn(network);
    const feature = (kind: string) => (coordinates: [number, number][]) => ({ type: 'Feature' as const, properties: { kind }, geometry: { type: 'LineString' as const, coordinates } });
    void this.map.getSource<GeoJSONSource>('lines')?.setData({ type: 'FeatureCollection', features: [...closed.map(feature('closed')), ...added.map(feature('added'))] });
  }

  show(answer: Answer): void {
    this.field.fill(answer);
    this.reach.limit = answer.limit;
    this.reach.refresh();
    this.clock = answer.moving || this.still ? answer.limit : 0;
    if (!this.answer) this.map.jumpTo({ center: [answer.lon, answer.lat] });
    this.answer = answer;
    if (!this.dragging) this.pin.setLngLat([answer.lon, answer.lat]);
    this.map.triggerRepaint();
  }

  close(): void {
    cancelAnimationFrame(this.frame);
    this.map.remove();
  }

  private readonly tick = (now: number): void => {
    this.frame = requestAnimationFrame(this.tick);
    const passed = Math.min(0.1, (now - this.last) / 1000);
    this.last = now;
    const { answer } = this;
    if (!answer) return;
    // The area grows with the clock the vehicles run by, so it grows as they travel
    this.clock += passed * (this.clock < answer.limit ? answer.limit / WAVE_SECONDS : this.still || answer.moving ? 0 : AFTER);
    this.reach.front = this.clock;
    this.vehicles.count = this.city.vehicles(answer.start + this.clock, this.vehicles.dots, this.vehicles.origin);
    this.map.triggerRepaint();
  };

  private hover(e: maplibregl.MapMouseEvent): void {
    const { answer, tip } = this;
    const seconds = this.field.at(e.lngLat.lat, e.lngLat.lng);
    tip.hidden = !answer || this.dragging || seconds > answer.limit || matchMedia('(hover: none)').matches;
    if (tip.hidden) return;
    tip.textContent = `${Math.max(1, Math.round(seconds / 60))} min`;
    tip.style.transform = `translate(${e.point.x + 14}px, ${e.point.y - 34}px)`;
  }
}
