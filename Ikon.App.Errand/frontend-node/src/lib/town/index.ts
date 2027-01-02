import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createTownResolver } from './town-view';

export function registerTownModule(registry: IkonUiRegistry): void {
  registry.registerModule('errand-town', () => [createTownResolver()]);
}
