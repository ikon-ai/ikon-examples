import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createTableResolver } from './table-view';
import { createTimelineResolver } from './timeline-view';

export function registerDryRunModule(registry: IkonUiRegistry): void {
  registry.registerModule('dryrun', () => [createTableResolver(), createTimelineResolver()]);
}
