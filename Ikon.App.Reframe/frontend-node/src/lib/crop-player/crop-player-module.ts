import { type IkonUiModuleLoader, type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createCropPlayerResolver } from './components/crop-player';

export const loadCropPlayerModule: IkonUiModuleLoader = () => [createCropPlayerResolver()];

export function registerCropPlayerModule(registry: IkonUiRegistry): void {
  registry.registerModule('crop-player', loadCropPlayerModule);
}
