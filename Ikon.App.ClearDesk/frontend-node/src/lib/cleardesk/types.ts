// The shapes that the server sends: ClearDeskApp.View.cs (BoardJson, ThreadJson) and Rules/Check.cs

/** A conversation as a card in a lane */
export interface CardView {
  id: string;
  /** 0 answer today, 1 this week, 2 waiting on them, 3 for information, 4 no reply needed */
  lane: number;
  who: string;
  subject: string;
  days: number;
  asked: boolean;
  flagged: boolean;
  done: boolean;
  /** "code", "waiting", "reading", "read" or "unread" */
  state: string;
  struck: number;
  /** Choices of the draft that the person has not picked yet */
  open: number;
  draft: boolean;
}

/** Words of the conversation, with where they stand. message is -1 for the person's own note */
export interface Support {
  message: number;
  start: number;
  end: number;
  words: string;
}

export interface Choice {
  kind: string;
  what: string;
  other: string;
  /** The person's note says it, so it is picked as "yes" until they pick otherwise */
  isYes: boolean;
}

export interface Line {
  text: string;
  /** Sent back with a pick, so that a press meant for an earlier draft's sentence is refused */
  mark: string;
  struck: string | null;
  support: Support[];
  choice: Choice | null;
  pick: string | null;
}

export interface Draft {
  greeting: string;
  signOff: string;
  to: string;
  lines: Line[];
  letter: string;
}

export interface MessageView {
  /** Its place in the conversation: two messages of one minute from one sender are still two */
  key: string;
  name: string;
  email: string;
  mine: boolean;
  to: string;
  cc: string;
  when: string;
  text: string;
  cut: boolean;
  /** Earlier mail that was quoted under it was left out */
  trimmed: boolean;
  files: { key: string; name: string; size: string }[];
  replyTo: string;
  flagged: boolean;
}

export interface Facts {
  waiting: string;
  days: number;
  asked: boolean;
  question: Support | null;
  onlyCopy: boolean;
  /** It names the person neither as a receiver nor in copy */
  unaddressed: boolean;
  bulk: boolean;
  robot: boolean;
  suspicion: string | null;
  stranger: boolean;
  dates: Support[];
  amounts: Support[];
  deadline: string | null;
  messages: number;
  attachments: number;
}

export interface ThreadView {
  id: string;
  subject: string;
  lane: number;
  /** "code", "ai", "moved" or "you" */
  by: string;
  why: string;
  whyByAi: boolean;
  state: string;
  done: boolean;
  drafting: boolean;
  unsaved: boolean;
  note: string;
  canDraft: boolean;
  /** The reason of a flag that the person lifted, or null */
  lifted: string | null;
  /** What is unusual about the conversation without being a reason to flag it */
  cautions: string[];
  facts: Facts;
  messages: MessageView[];
  draft: Draft | null;
}
