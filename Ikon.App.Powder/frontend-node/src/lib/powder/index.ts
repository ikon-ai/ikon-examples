import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createSlopeResolver } from './powder-view';

export function registerPowderModule(registry: IkonUiRegistry): void {
  registry.registerModule('powder', () => [createSlopeResolver()]);
}
