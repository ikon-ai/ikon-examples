import type { IkonUiModuleLoader, IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createBonsaiViewResolver } from './bonsai-view';

export const loadBonsaiModule: IkonUiModuleLoader = () => [createBonsaiViewResolver()];

export function registerBonsaiModule(registry: IkonUiRegistry): void {
  registry.registerModule('bonsai-view', loadBonsaiModule);
}
