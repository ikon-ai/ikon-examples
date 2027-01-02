import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createComicResolver } from './comic-view';

export { enterRoom } from './room';

export function registerComicModule(registry: IkonUiRegistry): void {
  registry.registerModule('comic', () => [createComicResolver()]);
}
