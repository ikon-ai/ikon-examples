import './minutes.css';

import type { IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createColleagueResolver } from './colleague';
import { createPointersResolver } from './pointers';
import { createSheetResolver } from './sheet';

export function registerMinutesModule(registry: IkonUiRegistry): void {
  registry.registerModule('minutes', () => [createColleagueResolver(), createSheetResolver(), createPointersResolver()]);
}
