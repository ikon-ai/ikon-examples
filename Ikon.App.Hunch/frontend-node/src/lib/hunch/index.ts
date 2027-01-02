import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createHunchResolver } from './hunch-chart';

export function registerHunchModule(registry: IkonUiRegistry): void {
  registry.registerModule('hunch', () => [createHunchResolver()]);
}
