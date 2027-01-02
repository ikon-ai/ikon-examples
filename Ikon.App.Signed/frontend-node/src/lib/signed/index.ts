import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createSignedResolver } from './resolver';

export function registerSignedModule(registry: IkonUiRegistry): void {
  registry.registerModule('signed', () => [createSignedResolver()]);
}
