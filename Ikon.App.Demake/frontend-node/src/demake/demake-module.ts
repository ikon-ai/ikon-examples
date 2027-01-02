import { type IkonUiModuleLoader, type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createDemakeConsoleResolver } from './demake-console';

export const loadDemakeModule: IkonUiModuleLoader = () => [createDemakeConsoleResolver()];

export function registerDemakeModule(registry: IkonUiRegistry): void {
  registry.registerModule('demake-console', loadDemakeModule);
}
