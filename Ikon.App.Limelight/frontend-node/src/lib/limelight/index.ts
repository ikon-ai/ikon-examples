import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createWallResolver } from './wall-view';

export function registerLimelightModule(registry: IkonUiRegistry): void {
  registry.registerModule('limelight', () => [createWallResolver()]);
}
