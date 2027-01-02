import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createDeskResolver } from './desk-view';
import { createDoorResolver } from './door-view';
import { createScriptResolver } from './script-view';

export function registerOnAirModule(registry: IkonUiRegistry): void {
  registry.registerModule('onair', () => [createDeskResolver(), createScriptResolver(), createDoorResolver()]);
}
