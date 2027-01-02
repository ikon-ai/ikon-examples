import type { IkonUiModuleLoader, IkonUiRegistry } from '@ikonai/sdk-react-ui';
import { createChessBoardResolver } from './components/chess-board';
import './chess-board.css';

export const IKON_UI_CHESS_BOARD_MODULE = 'chess-board';

export const loadChessBoardModule: IkonUiModuleLoader = () => [createChessBoardResolver()];

export function registerChessBoardModule(registry: IkonUiRegistry): void {
  registry.registerModule(IKON_UI_CHESS_BOARD_MODULE, loadChessBoardModule);
}
