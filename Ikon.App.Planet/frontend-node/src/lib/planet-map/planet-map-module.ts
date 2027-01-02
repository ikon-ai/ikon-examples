import { type IkonUiComponentResolver, type IkonUiModuleLoader, type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createPlanetMapResolver } from './components/planet-map';
import { createSoundButtonResolver } from './components/sound-button';

export const IKON_UI_PLANET_MAP_MODULE = 'planet-map';

export function createPlanetMapResolvers(): IkonUiComponentResolver[] {
  return [createPlanetMapResolver(), createSoundButtonResolver()];
}

export const loadPlanetMapModule: IkonUiModuleLoader = () => createPlanetMapResolvers();

export function registerPlanetMapModule(registry: IkonUiRegistry): void {
  registry.registerModule(IKON_UI_PLANET_MAP_MODULE, loadPlanetMapModule);
}
