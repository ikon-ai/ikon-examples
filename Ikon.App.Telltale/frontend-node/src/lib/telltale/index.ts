import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createDoorResolver } from './door-view';
import { createToolResolvers } from './tools-view';
import { createWallResolver } from './wall-view';

export function registerTelltaleModule(registry: IkonUiRegistry): void {
  registry.registerModule('telltale', () => [createWallResolver(), createDoorResolver(), ...createToolResolvers()]);
}
