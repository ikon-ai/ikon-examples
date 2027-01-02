import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createBenchResolver } from './bench-view';

export function registerLooseScrewModule(registry: IkonUiRegistry): void {
  registry.registerModule('loosescrew', () => [createBenchResolver()]);
}
