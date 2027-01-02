import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createRoomResolver } from './room-view';

export function registerBlackoutModule(registry: IkonUiRegistry): void {
  registry.registerModule('blackout', () => [createRoomResolver()]);
}
