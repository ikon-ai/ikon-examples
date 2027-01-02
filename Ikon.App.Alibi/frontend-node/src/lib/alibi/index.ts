import './alibi.css';

import { type IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { FaceView } from './face-view';
import { SuspectView } from './suspect-view';
import { ThingView } from './things';

export { enterRoom } from './room';

const VIEWS: Record<string, typeof SuspectView> = { suspect: SuspectView, face: FaceView, thing: ThingView };

export function registerAlibiModule(registry: IkonUiRegistry): void {
  registry.registerModule('alibi', () => [(node) => VIEWS[node.type]]);
}
