import { type IkonUiModuleLoader, type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createGridlockCityResolver } from './gridlock-city';

export const loadGridlockModule: IkonUiModuleLoader = () => [createGridlockCityResolver()];

export function registerGridlockModule(registry: IkonUiRegistry): void {
  registry.registerModule('gridlock', loadGridlockModule);
}
