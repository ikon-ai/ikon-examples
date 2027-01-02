import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createStudioResolver } from './studio-view';

export function registerGoodFormModule(registry: IkonUiRegistry): void {
  registry.registerModule('goodform', () => [createStudioResolver()]);
}
