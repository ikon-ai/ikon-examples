import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createBoatResolver } from './boat-view';
import { createProfileResolver } from './profile-view';

export function registerDeepSixModule(registry: IkonUiRegistry): void {
  registry.registerModule('deepsix', () => [createBoatResolver(), createProfileResolver()]);
}
