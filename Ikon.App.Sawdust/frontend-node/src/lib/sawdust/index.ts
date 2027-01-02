import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createFloorResolver } from './floor-view';

export function registerSawdustModule(registry: IkonUiRegistry): void {
  registry.registerModule('sawdust', () => [createFloorResolver()]);
}
