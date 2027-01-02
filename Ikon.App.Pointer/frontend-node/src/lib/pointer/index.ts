import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createHandResolver } from './hand';
import { createStageResolver } from './stage-view';

export function registerPointerModule(registry: IkonUiRegistry): void {
  registry.registerModule('pointer', () => [createHandResolver(), createStageResolver()]);
}
