import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createReachResolver } from './reach-map';

export function registerReachModule(registry: IkonUiRegistry): void {
  registry.registerModule('reach', () => [createReachResolver()]);
}
