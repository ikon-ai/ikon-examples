import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createHumResolver } from './hum-view';

export function registerHumModule(registry: IkonUiRegistry): void {
  registry.registerModule('hum', () => [createHumResolver()]);
}
