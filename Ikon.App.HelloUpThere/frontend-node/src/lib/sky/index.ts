import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createSkyResolver } from './sky-view';

export function registerSkyModule(registry: IkonUiRegistry): void {
  registry.registerModule('sky', () => [createSkyResolver()]);
}
