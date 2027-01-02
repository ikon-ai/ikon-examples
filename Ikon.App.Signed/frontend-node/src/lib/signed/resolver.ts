import type { IkonUiComponentResolver } from '@ikonai/sdk-react-ui';
import { CardStage } from './card-stage';
import { ExampleStage } from './example-stage';

export function createSignedResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'signed-example' ? ExampleStage : node.type === 'signed-card' ? CardStage : undefined);
}
