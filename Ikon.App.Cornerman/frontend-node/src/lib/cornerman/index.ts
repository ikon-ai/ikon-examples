import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createRingResolver } from './ring-view';

export function registerCornermanModule(registry: IkonUiRegistry): void {
  registry.registerModule('cornerman', () => [createRingResolver()]);
}
