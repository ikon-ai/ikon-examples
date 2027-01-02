import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createPadResolver } from './pad-view';
import { createStageResolver } from './stage-view';

export function registerStampedeModule(registry: IkonUiRegistry): void {
  registry.registerModule('stampede', () => [createStageResolver(), createPadResolver()]);
}
