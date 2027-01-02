import type { IkonUiModuleLoader, IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { IsletView } from './islet-view';
import { PaintingView } from './painting-view';

const loadIsletModule: IkonUiModuleLoader = () => [
  (node) => (node.type === 'islet-view' ? IsletView : undefined),
  (node) => (node.type === 'islet-painting' ? PaintingView : undefined),
];

export function registerIsletModule(registry: IkonUiRegistry): void {
  registry.registerModule('islet', loadIsletModule);
}
