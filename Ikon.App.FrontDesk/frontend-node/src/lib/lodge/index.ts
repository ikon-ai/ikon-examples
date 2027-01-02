import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createLodgeResolver } from './lodge';

export function registerLodgeModule(registry: IkonUiRegistry): void {
  registry.registerModule('lodge', () => [createLodgeResolver()]);
}
