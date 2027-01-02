import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createTrailerResolver } from './trailer-screen';

export function registerTrailerModule(registry: IkonUiRegistry): void {
  registry.registerModule('trailer', () => [createTrailerResolver()]);
}
