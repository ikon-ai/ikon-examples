import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createSetResolver } from './set-view';

export function registerNightLineModule(registry: IkonUiRegistry): void {
  registry.registerModule('nightline', () => [createSetResolver()]);
}
