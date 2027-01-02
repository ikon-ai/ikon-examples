import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createWallResolver } from './wall-view';

export { enterRoom } from './room';

export function registerWallModule(registry: IkonUiRegistry): void {
  registry.registerModule('campaign-wall', () => [createWallResolver()]);
}
