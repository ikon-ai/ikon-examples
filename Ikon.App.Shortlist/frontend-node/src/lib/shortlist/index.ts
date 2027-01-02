import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createBoardResolver } from './board';

export function registerShortlistModule(registry: IkonUiRegistry): void {
  registry.registerModule('shortlist', () => [createBoardResolver()]);
}
