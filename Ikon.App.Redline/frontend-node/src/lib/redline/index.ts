import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createRoomResolver } from './room';

export function registerRedlineModule(registry: IkonUiRegistry): void {
  registry.registerModule('redline', () => [createRoomResolver()]);
}
