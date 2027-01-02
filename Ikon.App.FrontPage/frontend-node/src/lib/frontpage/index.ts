import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createStoryResolver } from './story';
import { createWaitResolver } from './wait';

export function registerFrontPageModule(registry: IkonUiRegistry): void {
  registry.registerModule('frontpage', () => [createStoryResolver(), createWaitResolver()]);
}
