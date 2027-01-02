import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createMapResolver } from './map-view';
import { createRaceResolver } from './race-view';

export function registerSlipstreamModule(registry: IkonUiRegistry): void {
  registry.registerModule('slipstream', () => [createRaceResolver(), createMapResolver()]);
}
