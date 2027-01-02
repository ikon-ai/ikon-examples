import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createGrudgeResolver } from './grudge-view';

export function registerGrudgeModule(registry: IkonUiRegistry): void {
  registry.registerModule('grudge', () => [createGrudgeResolver()]);
}
