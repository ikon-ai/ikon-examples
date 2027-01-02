import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createGolemResolver } from './golem-view';

export function registerGolemModule(registry: IkonUiRegistry): void {
  registry.registerModule('golem', () => [createGolemResolver()]);
}
