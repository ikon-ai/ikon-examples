import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createClockResolver } from './hunt-clock';
import { createRideResolver } from './ride-view';

export function registerDetourModule(registry: IkonUiRegistry): void {
  registry.registerModule('detour', () => [createRideResolver(), createClockResolver()]);
}
