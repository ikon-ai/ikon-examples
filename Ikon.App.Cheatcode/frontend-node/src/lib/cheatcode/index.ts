import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createGameResolver } from './game-view';

export function registerCheatcodeModule(registry: IkonUiRegistry): void {
  registry.registerModule('cheatcode', () => [createGameResolver()]);
}
