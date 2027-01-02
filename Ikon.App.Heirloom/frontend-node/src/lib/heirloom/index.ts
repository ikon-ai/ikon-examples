import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createMurmurResolver, createPrintResolver } from './nodes';

export function registerHeirloomModule(registry: IkonUiRegistry): void {
  registry.registerModule('heirloom', () => [createPrintResolver(), createMurmurResolver()]);
}
