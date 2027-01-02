import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createJobResolver } from './job-view';
import { createMapResolver } from './map-view';

export function registerJobModule(registry: IkonUiRegistry): void {
  registry.registerModule('inside-job', () => [createJobResolver(), createMapResolver()]);
}
