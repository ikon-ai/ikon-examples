import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createRoomResolver } from './room';

export function registerFootnoteModule(registry: IkonUiRegistry): void {
  registry.registerModule('footnote', () => [createRoomResolver()]);
}
