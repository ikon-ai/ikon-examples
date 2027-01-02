import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createDeskResolver } from './desk-view';

export function registerPaperTrailModule(registry: IkonUiRegistry): void {
  registry.registerModule('papertrail', () => [createDeskResolver()]);
}
