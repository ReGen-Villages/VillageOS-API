export interface StudyInputChange {
  thingId: string;
  thingName: string;
  inputId: string;
  before: unknown;
  after: unknown;
}

/** What was written together. */
export interface StudyChangeStep {
  at: string;
  changes: StudyInputChange[];
}

export interface InputHeld {
  thingId: string;
  thingName: string;
  inputId: string;
  value: unknown;
}

export interface StepWithState extends StudyChangeStep {
  state: InputHeld[];
}

export type LogHeadings = Record<'at' | 'thing' | 'input' | 'before' | 'after', string>;

export function changesAsCsv(steps: readonly StudyChangeStep[], inputInWords: (inputId: string) => string, headings: LogHeadings): string {
  const rows = oldestFirst(steps).flatMap(({ at, changes }) =>
    changes.map((change) => [at, change.thingName, inputInWords(change.inputId), change.before, change.after]),
  );
  return [[headings.at, headings.thing, headings.input, headings.before, headings.after], ...rows]
    .map((row) => `${row.map(cell).join(',')}\r\n`)
    .join('');
}

export function changesWithTheirState(steps: readonly StudyChangeStep[]): StepWithState[] {
  const held = new Map<string, InputHeld>();
  return oldestFirst(steps).map((step) => {
    for (const { thingId, thingName, inputId, after } of step.changes)
      held.set(`${thingId} ${inputId}`, { thingId, thingName, inputId, value: after });
    return { ...step, state: [...held.values()] };
  });
}

const oldestFirst = (steps: readonly StudyChangeStep[]) => [...steps].sort((one, other) => Date.parse(one.at) - Date.parse(other.at));

function cell(value: unknown): string {
  const text = textOf(value);
  // A spreadsheet runs a cell that begins with one of these as a formula, and a name can be anybody's words.
  const safe = typeof value === 'string' && /^[=+\-@\t\r]/.test(text) ? `'${text}` : text;
  return /[",\r\n]/.test(safe) ? `"${safe.replaceAll('"', '""')}"` : safe;
}

function textOf(value: unknown): string {
  if (value === null || value === undefined) return '';
  if (typeof value !== 'object') return String(value);
  return 'name' in value && typeof value.name === 'string' ? value.name : JSON.stringify(value);
}
