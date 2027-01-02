import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createDollhouseResolver } from './dollhouse-view';

export function registerDollhouseModule(registry: IkonUiRegistry): void {
  registry.registerModule('dollhouse', () => [createDollhouseResolver()]);
}
