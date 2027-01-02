import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createMachineResolver } from './machine-view';

export function registerMachineModule(registry: IkonUiRegistry): void {
  registry.registerModule('coffee-machine', () => [createMachineResolver()]);
}
