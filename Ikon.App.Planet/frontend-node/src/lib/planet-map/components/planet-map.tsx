import 'maplibre-gl/dist/maplibre-gl.css';
import type { FeatureCollection } from 'geojson';
import { memo, useEffect, useRef } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { combineClassNames, toActionId, toNumberValue, toStringValue } from '@ikonai/sdk-react-ui-standard';
import { addProtocol, type GeoJSONSource, type LngLatLike, Map as MapLibreMap, setWorkerUrl } from 'maplibre-gl';
import workerUrl from 'maplibre-gl/dist/maplibre-gl-worker.mjs?worker&url';

// MapLibre cannot find its worker inside a bundle, so Vite emits it as a file of its own.
setWorkerUrl(workerUrl);

// NASA paints what a satellite could not see black: gaps between orbits, and the polar winter, where the
// sun never rises. Here black becomes clear, so the cloudless Earth underneath shows instead.
const CLEAR_BLACK = 'clear-black';
const DARKEST_VISIBLE = 14;

addProtocol(CLEAR_BLACK, async (request, abort) => {
  const response = await fetch(request.url.slice(CLEAR_BLACK.length + 3), { signal: abort.signal });

  if (!response.ok) {
    throw new Error(`Tile answered ${response.status}`);
  }

  const picture = await createImageBitmap(await response.blob());
  const canvas = new OffscreenCanvas(picture.width, picture.height);
  const context = canvas.getContext('2d', { willReadFrequently: true });

  if (!context) {
    return { data: picture };
  }

  context.drawImage(picture, 0, 0);
  picture.close();
  const image = context.getImageData(0, 0, canvas.width, canvas.height);
  const { data } = image;

  for (let i = 0; i < data.length; i += 4) {
    if (data[i] + data[i + 1] + data[i + 2] < DARKEST_VISIBLE) {
      data[i + 3] = 0;
    }
  }

  context.putImageData(image, 0, 0);
  return { data: canvas.transferToImageBitmap() };
});

interface TileLayerSpec {
  id: string;
  urlTemplate: string;
  maxZoom: number;
  opacity: number;
  hasGaps: boolean;
}

interface MarkerSpec {
  id: string;
  latitude: number;
  longitude: number;
  kind: 'story' | 'shown' | 'place';
  label: string;
}

interface CameraSpec {
  latitude: number;
  longitude: number;
  zoom: number;
  key: string;
  durationSeconds: number;
}

// The server counts zoom in 256-pixel tiles, as NASA's tile grid does; MapLibre counts in 512.
const ZOOM_OFFSET = 1;
// Camera.MinZoom on the server: show all of it.
const WHOLE_GLOBE = 2;
const MARKERS = 'markers';
const FIRST_MARKER_LAYER = 'markers-halo';

function parse<T>(value: string | undefined, fallback: T): T {
  if (!value) {
    return fallback;
  }

  try {
    return JSON.parse(value) as T;
  } catch {
    // A prop can arrive cut short; the next update repairs it.
    return fallback;
  }
}

function markerData(markers: MarkerSpec[]): FeatureCollection {
  return {
    type: 'FeatureCollection',
    features: markers.map((marker) => ({
      type: 'Feature',
      geometry: { type: 'Point', coordinates: [marker.longitude, marker.latitude] },
      properties: { id: marker.id, kind: marker.kind, label: marker.label },
    })),
  };
}

// Where the globe sits: right of the text on a wide screen, above it on a phone.
function globeRoom(container: HTMLElement) {
  const { clientWidth: width, clientHeight: height } = container;
  const wide = width >= 1024;

  return {
    diameter: wide ? Math.min(height * 1.05, width * 0.62) : Math.min(height * 0.46, width * 0.94),
    padding: { top: 0, right: 0, left: wide ? width * 0.32 : 0, bottom: wide ? 0 : height * 0.44 },
  };
}

// The zoom that shows the whole globe. MapLibre draws a globe larger the further its centre is from the
// equator, which the latitude takes back out.
function wholeGlobeZoom(container: HTMLElement, latitude: number): number {
  const equator = Math.log2((Math.max(globeRoom(container).diameter, 160) * Math.PI) / 512);
  return equator + Math.log2(Math.cos((latitude * Math.PI) / 180));
}

function addTiles(map: MapLibreMap, layerId: string, spec: TileLayerSpec, before: string, fade: number) {
  map.addSource(layerId, { type: 'raster', tiles: [spec.hasGaps ? `${CLEAR_BLACK}://${spec.urlTemplate}` : spec.urlTemplate], tileSize: 256, maxzoom: spec.maxZoom });
  map.addLayer({ id: layerId, type: 'raster', source: layerId, paint: { 'raster-opacity': spec.opacity, 'raster-fade-duration': fade } }, before);
}

function removeTiles(map: MapLibreMap, layerId: string) {
  if (map.getLayer(layerId)) {
    map.removeLayer(layerId);
    map.removeSource(layerId);
  }
}

type PlanetMapProps = {
  backdrop?: string;
  baseLayer?: string;
  overlays?: string;
  markers?: string;
  initialLatitude?: number;
  initialLongitude?: number;
  camera?: string;
  onViewportId?: string;
  onMarkerClickId?: string;
  className?: string;
  dispatchAction?: (actionId: string, payload: unknown) => void;
};

// Everything the server decides, applied to a map that is ready. Kept apart from React so the first
// application, on load, and every later one run the same code.
class Globe {
  private readonly overlays = new Map<string, string>();
  private baseKey = '';
  private baseLayerId = '';
  private sequence = 0;
  private cameraKey = '';

  constructor(private readonly map: MapLibreMap) {}

  apply(props: PlanetMapProps) {
    this.applyBase(props);
    this.applyOverlays(parse<TileLayerSpec[]>(props.overlays, []));
    void this.map.getSource<GeoJSONSource>(MARKERS)?.setData(markerData(parse<MarkerSpec[]>(props.markers, [])));
    this.applyCamera(parse<CameraSpec | null>(props.camera, null));
  }

  private applyBase(props: PlanetMapProps) {
    const spec = parse<TileLayerSpec | null>(props.baseLayer, null);
    const backdrop = parse<TileLayerSpec | null>(props.backdrop, null);

    if (backdrop && !this.map.getLayer('backdrop')) {
      addTiles(this.map, 'backdrop', backdrop, this.firstOverlay(), 300);
    }

    if (!spec || spec.urlTemplate === this.baseKey) {
      return;
    }

    const previous = this.baseLayerId;
    this.baseKey = spec.urlTemplate;
    this.baseLayerId = `base-${++this.sequence}`;
    addTiles(this.map, this.baseLayerId, spec, this.firstOverlay(), 600);
    this.map.setMaxZoom(spec.maxZoom - ZOOM_OFFSET + 0.5);

    // The old imagery stays until the new one has arrived, or the globe blinks between the two.
    if (previous) {
      let removed = false;
      const drop = () => {
        if (!removed) {
          removed = true;
          clearTimeout(timer);
          removeTiles(this.map, previous);
        }
      };
      const timer = setTimeout(drop, 6000);
      this.map.once('idle', drop);
      this.map.once('remove', () => {
        removed = true;
        clearTimeout(timer);
      });
    }
  }

  private applyOverlays(specs: TileLayerSpec[]) {
    const wanted = new Set(specs.map((spec) => spec.urlTemplate));

    for (const [key, layerId] of this.overlays) {
      if (!wanted.has(key)) {
        removeTiles(this.map, layerId);
        this.overlays.delete(key);
      }
    }

    for (const spec of specs) {
      if (!this.overlays.has(spec.urlTemplate)) {
        const layerId = `overlay-${++this.sequence}`;
        addTiles(this.map, layerId, spec, FIRST_MARKER_LAYER, 300);
        this.overlays.set(spec.urlTemplate, layerId);
      }
    }
  }

  private applyCamera(camera: CameraSpec | null) {
    if (!camera?.key || camera.key === this.cameraKey) {
      return;
    }

    this.cameraKey = camera.key;
    this.map.flyTo({
      center: [camera.longitude, camera.latitude],
      zoom: camera.zoom <= WHOLE_GLOBE ? wholeGlobeZoom(this.map.getContainer(), camera.latitude) : camera.zoom - ZOOM_OFFSET,
      duration: camera.durationSeconds * 1000,
    });
  }

  private firstOverlay(): string {
    return this.overlays.values().next().value ?? FIRST_MARKER_LAYER;
  }
}

const PlanetMapInner = memo(function PlanetMapInner(props: PlanetMapProps) {
  const containerRef = useRef<HTMLDivElement | null>(null);
  const globeRef = useRef<Globe | null>(null);
  // The handlers are bound once, so they read the current props through this.
  const propsRef = useRef(props);

  useEffect(() => {
    propsRef.current = props;
    globeRef.current?.apply(props);
  });

  useEffect(() => {
    const container = containerRef.current;

    if (!container) {
      return;
    }

    const latitude = propsRef.current.initialLatitude ?? 20;
    const center: LngLatLike = [propsRef.current.initialLongitude ?? 10, latitude];
    const map = new MapLibreMap({
      container,
      center,
      zoom: wholeGlobeZoom(container, latitude),
      minZoom: wholeGlobeZoom(container, 0),
      attributionControl: false,
      dragRotate: false,
      pitchWithRotate: false,
      style: {
        version: 8,
        projection: { type: 'globe' },
        sky: { 'atmosphere-blend': ['interpolate', ['linear'], ['zoom'], 0, 1, 5, 1, 7, 0] },
        sources: { [MARKERS]: { type: 'geojson', data: markerData([]) } },
        layers: [
          {
            id: FIRST_MARKER_LAYER,
            type: 'circle',
            source: MARKERS,
            filter: ['==', ['get', 'kind'], 'shown'],
            paint: { 'circle-radius': 22, 'circle-color': '#F1E6D8', 'circle-opacity': 0.18, 'circle-stroke-width': 1.5, 'circle-stroke-color': '#F1E6D8' },
          },
          {
            id: 'markers-dot',
            type: 'circle',
            source: MARKERS,
            paint: {
              'circle-radius': ['match', ['get', 'kind'], 'shown', 5, 'place', 4, 5],
              'circle-color': '#F1E6D8',
              'circle-opacity': ['match', ['get', 'kind'], 'place', 0.7, 1],
              'circle-stroke-width': 3,
              'circle-stroke-color': 'rgba(10,9,8,0.45)',
            },
          },
        ],
      },
    });

    map.touchZoomRotate.disableRotation();

    const fit = () => {
      map.setMinZoom(wholeGlobeZoom(container, 0));
      map.setPadding(globeRoom(container).padding);
    };

    const report = () => {
      const { dispatchAction, onViewportId } = propsRef.current;

      if (dispatchAction && onViewportId) {
        const centre = map.getCenter();
        const bounds = map.getBounds();
        dispatchAction(onViewportId, {
          latitude: centre.lat,
          longitude: centre.lng,
          zoom: map.getZoom() + ZOOM_OFFSET,
          southLatitude: bounds.getSouth(),
          westLongitude: bounds.getWest(),
          northLatitude: bounds.getNorth(),
          eastLongitude: bounds.getEast(),
        });
      }
    };

    map.on('load', () => {
      fit();
      globeRef.current = new Globe(map);
      globeRef.current.apply(propsRef.current);
      report();
    });
    map.on('resize', fit);
    map.on('moveend', report);

    map.on('click', 'markers-dot', (event) => {
      const id = event.features?.[0]?.properties?.['id'] as string | undefined;
      const { dispatchAction, onMarkerClickId } = propsRef.current;

      if (id && dispatchAction && onMarkerClickId) {
        dispatchAction(onMarkerClickId, { id });
      }
    });
    map.on('mouseenter', 'markers-dot', () => {
      map.getCanvas().style.cursor = 'pointer';
    });
    map.on('mouseleave', 'markers-dot', () => {
      map.getCanvas().style.cursor = '';
    });

    map.on('error', (event) => {
      // NASA answers 404 for a tile it has no data for, which is normal and shows the backdrop.
      if (!('tile' in event)) {
        console.warn('Globe:', event.error);
      }
    });

    return () => {
      globeRef.current = null;
      map.remove();
    };
  }, []);

  return (
    <div className={props.className}>
      <div ref={containerRef} style={{ width: '100%', height: '100%' }} />
    </div>
  );
});

const PlanetMapRenderer = memo(function PlanetMapRenderer({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);

  if (!node) {
    return null;
  }

  const props = node.props ?? {};

  return (
    <PlanetMapInner
      backdrop={toStringValue(props['backdrop'])}
      baseLayer={toStringValue(props['baseLayer'])}
      overlays={toStringValue(props['overlays'])}
      markers={toStringValue(props['markers'])}
      initialLatitude={toNumberValue(props['initialLatitude'])}
      initialLongitude={toNumberValue(props['initialLongitude'])}
      camera={toStringValue(props['camera'])}
      onViewportId={toActionId(props['onViewportId'])}
      onMarkerClickId={toActionId(props['onMarkerClickId'])}
      className={combineClassNames('planet-map', className, toStringValue(props['className']))}
      dispatchAction={context.dispatchAction}
    />
  );
});

export function createPlanetMapResolver(): IkonUiComponentResolver {
  return (initialNode) => (initialNode.type === 'planet-map' ? PlanetMapRenderer : undefined);
}
