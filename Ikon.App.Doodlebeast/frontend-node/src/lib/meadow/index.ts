import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createCameraResolver } from './camera-view';
import { createMeadowResolver } from './meadow-view';
import { createPadResolver } from './pad-view';

export { enterRoom } from './room';

export function registerMeadowModule(registry: IkonUiRegistry): void {
  registry.registerModule('doodle-meadow', () => [createMeadowResolver(), createPadResolver(), createCameraResolver()]);
}
