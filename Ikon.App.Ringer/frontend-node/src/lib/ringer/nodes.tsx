import './ringer.css';

import { type IkonUiComponentResolver } from '@ikonai/sdk-react-ui';
import { InkView } from './ink-view';
import { PadView } from './pad-view';
import { StageView } from './stage-view';

export function createRingerResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'ringer-stage' ? StageView : node.type === 'ringer-ink' ? InkView : node.type === 'ringer-pad' ? PadView : undefined);
}
