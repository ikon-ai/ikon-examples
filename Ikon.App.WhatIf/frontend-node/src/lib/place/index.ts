import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createPlaceResolver } from './place-view';
import { createRangeResolver } from './range-view';
import { createSeasonResolver } from './season-view';

export { enterRoom } from './room';

export function registerPlaceModule(registry: IkonUiRegistry): void {
  registry.registerModule('place', () => [createPlaceResolver(), createSeasonResolver(), createRangeResolver()]);
}
