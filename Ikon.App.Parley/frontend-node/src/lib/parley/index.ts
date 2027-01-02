import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createTableResolver } from './table-view';

export function registerParleyModule(registry: IkonUiRegistry): void {
  registry.registerModule('parley', () => [createTableResolver()]);
}
