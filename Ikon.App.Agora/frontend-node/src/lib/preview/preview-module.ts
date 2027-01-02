import { type IkonUiModuleLoader, type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createPreviewResolver } from './preview-frame';

export const IKON_UI_PREVIEW_MODULE = 'agora-preview';

export const loadPreviewModule: IkonUiModuleLoader = () => [createPreviewResolver()];

export function registerPreviewModule(registry: IkonUiRegistry): void {
  registry.registerModule(IKON_UI_PREVIEW_MODULE, loadPreviewModule);
}
