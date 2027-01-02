import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createBoardResolver } from './board-view';
import { createPavementResolver } from './pavement-view';

export function registerChalkModule(registry: IkonUiRegistry): void {
  registry.registerModule('chalk', () => [createPavementResolver(), createBoardResolver()]);
}
