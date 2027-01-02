/** A press on "Use my camera" that has not become a set yet. */
export interface CameraStart {
  movement: string;
  /** The number of the state the page was in when the button was pressed. The press carries this number and no later one. */
  no: number;
  /** The server has been asked to start the set. */
  isSent: boolean;
  /** What the page said was wrong when the button was pressed. Only something new is about this start. */
  problem: string;
}

/** What the page shows that matters for a camera start. */
export interface StartPage {
  no: number;
  hasAgreed: boolean;
  /** A set by camera is running. */
  isLive: boolean;
  /** Something the server refused, in words for the person. */
  problem: string;
}

/**
 * What to do about a camera start now.
 * - `begun`: the set runs, and the start is over.
 * - `drop`: turn the camera off and ask for nothing. The page has moved on since the press, so the press was not made for
 *   the screen it shows now; or the server has refused something, and says why itself.
 * - `send`: ask the server for the set, with the number of the press.
 * - `wait`: the camera is not ready, "I understand" is not saved yet, or the server has not answered.
 */
export function cameraStep(start: CameraStart, page: StartPage, isCameraOn: boolean): 'begun' | 'drop' | 'send' | 'wait' {
  if (page.isLive) return 'begun';
  if (page.problem && page.problem !== start.problem) return 'drop';
  if (start.isSent) return 'wait';
  if (page.no !== start.no) return 'drop';
  return isCameraOn && page.hasAgreed ? 'send' : 'wait';
}

/** The camera is on this long at most without a set running. After it the camera is turned off and the page says so. */
export const START_WITHIN_MS = 6000;
