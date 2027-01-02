import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createSkyResolver } from './sky-view';

export function registerContrailModule(registry: IkonUiRegistry): void {
  registry.registerModule('contrail', () => [createSkyResolver()]);
}
