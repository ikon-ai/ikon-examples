import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createTableResolver } from './table-view';

export function registerRoundTableModule(registry: IkonUiRegistry): void {
  registry.registerModule('roundtable', () => [createTableResolver()]);
}
