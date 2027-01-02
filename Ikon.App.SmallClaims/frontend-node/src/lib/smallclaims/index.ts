import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createCourtResolver } from './court-view';

export function registerSmallClaimsModule(registry: IkonUiRegistry): void {
  registry.registerModule('smallclaims', () => [createCourtResolver()]);
}
