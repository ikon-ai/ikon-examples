import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createDeskResolver } from './desk';

export function registerClearDeskModule(registry: IkonUiRegistry): void {
  registry.registerModule('cleardesk', () => [createDeskResolver()]);
}
