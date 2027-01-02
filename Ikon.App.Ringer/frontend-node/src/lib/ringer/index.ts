import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createRingerResolver } from './nodes';

export { enterRoom } from './room';

export function registerRingerModule(registry: IkonUiRegistry): void {
  registry.registerModule('ringer', () => [createRingerResolver()]);
}
