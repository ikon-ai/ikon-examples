import type { StyleSpecification } from 'maplibre-gl';

// A pale map with no colour of its own, so the area within reach is the only thing with one. The area is drawn under the water,
// because nobody walks on it.

const FONT = ['Noto Sans Regular'];

export function createStyle(): StyleSpecification {
  return {
    version: 8,
    glyphs: 'https://tiles.openfreemap.org/fonts/{fontstack}/{range}.pbf',
    sources: {
      omt: { type: 'vector', url: 'https://tiles.openfreemap.org/planet' },
      lines: { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
    },
    layers: [
      { id: 'background', type: 'background', paint: { 'background-color': '#F3F2F8' } },
      { id: 'water', type: 'fill', source: 'omt', 'source-layer': 'water', paint: { 'fill-color': '#D5D9EA' } },
      {
        id: 'roads', type: 'line', source: 'omt', 'source-layer': 'transportation',
        filter: ['in', ['get', 'class'], ['literal', ['motorway', 'trunk', 'primary', 'secondary', 'tertiary', 'minor']]],
        paint: { 'line-color': '#FFFFFF', 'line-width': ['interpolate', ['linear'], ['zoom'], 9, 0.3, 14, 2.5, 17, 8], 'line-opacity': ['interpolate', ['linear'], ['zoom'], 9, 0.25, 13, 0.55] },
      },
      {
        id: 'rails', type: 'line', source: 'omt', 'source-layer': 'transportation',
        filter: ['in', ['get', 'class'], ['literal', ['rail', 'transit']]],
        paint: { 'line-color': '#1B1340', 'line-width': ['interpolate', ['linear'], ['zoom'], 9, 0.5, 15, 1.5], 'line-opacity': 0.3 },
      },
      { id: 'closed', type: 'line', source: 'lines', filter: ['==', ['get', 'kind'], 'closed'], paint: { 'line-color': '#C93A22', 'line-width': 2.5, 'line-dasharray': [1.5, 1.5] } },
      { id: 'added-edge', type: 'line', source: 'lines', filter: ['==', ['get', 'kind'], 'added'], layout: { 'line-join': 'round', 'line-cap': 'round' }, paint: { 'line-color': '#1B1340', 'line-width': 7 } },
      { id: 'added', type: 'line', source: 'lines', filter: ['==', ['get', 'kind'], 'added'], layout: { 'line-join': 'round', 'line-cap': 'round' }, paint: { 'line-color': '#B2EC2E', 'line-width': 4 } },
      {
        id: 'places', type: 'symbol', source: 'omt', 'source-layer': 'place',
        filter: ['in', ['get', 'class'], ['literal', ['city', 'town', 'suburb', 'neighbourhood']]],
        layout: { 'text-field': ['get', 'name'], 'text-font': FONT, 'text-size': ['interpolate', ['linear'], ['zoom'], 9, 11, 14, 14] },
        paint: { 'text-color': '#1B1340', 'text-halo-color': 'rgba(255,255,255,0.85)', 'text-halo-width': 1.5 },
      },
    ],
  };
}
