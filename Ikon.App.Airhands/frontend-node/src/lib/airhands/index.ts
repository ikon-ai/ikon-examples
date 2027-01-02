import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createWorkshopResolver } from './airhands-view';

export function registerAirhandsModule(registry: IkonUiRegistry): void {
  registry.registerModule('airhands', () => [createWorkshopResolver()]);
}
