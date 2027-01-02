import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createViaductResolver } from './viaduct-view';

export function registerViaductModule(registry: IkonUiRegistry): void {
  registry.registerModule('viaduct', () => [createViaductResolver()]);
}
