import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createBoardResolver } from './board-view';

export function registerRotaModule(registry: IkonUiRegistry): void {
  registry.registerModule('rota', () => [createBoardResolver()]);
}
