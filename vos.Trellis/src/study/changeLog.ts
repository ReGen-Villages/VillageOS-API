import { wordsInLanguage } from '@tendril-ui/tendril';

interface InputOfAThing {
  thingId: string;
  thingName: string;
  inputId: string;
}

interface BeforeAndAfter {
  before: unknown;
  after: unknown;
}

export interface StudyInputChange extends InputOfAThing, BeforeAndAfter {
  inputWording?: Record<string, string> | null;
}

/** What was written together. */
export interface StudyChangeStep {
  at: string;
  /** Absent where the submitter made the changes. */
  changedBy?: Record<string, string> | null;
  changes: StudyInputChange[];
}

interface NamedInput extends InputOfAThing {
  input: string;
}

export interface StepInWords {
  at: string;
  changedBy?: string;
  changes: (NamedInput & BeforeAndAfter)[];
}

export interface StepWithState extends StepInWords {
  state: (NamedInput & { value: unknown })[];
}

export type LogHeadings = Record<'at' | 'thing' | 'input' | 'before' | 'after' | 'changedBy', string>;

/** `nameOf` answers what a Thing chosen is called in that language. */
export function stepsInWords(
  steps: readonly StudyChangeStep[],
  language: string,
  nameOf: (id: string, name: string) => string,
): StepInWords[] {
  const named = (value: unknown) => (isAThing(value) ? { id: value.id, name: nameOf(value.id, value.name) } : value);
  return steps.map(({ at, changedBy, changes }) => ({
    at,
    changedBy: wordsInLanguage(changedBy ?? undefined, language),
    changes: changes.map(({ thingId, thingName, inputId, inputWording, before, after }) => ({
      thingId,
      thingName,
      inputId,
      input: wordsInLanguage(inputWording ?? undefined, language) ?? inputId,
      before: named(before),
      after: named(after),
    })),
  }));
}

export function changesAsCsv(steps: readonly StepInWords[], headings: LogHeadings): string {
  const rows = oldestFirst(steps).flatMap(({ at, changedBy, changes }) =>
    changes.map((change) => [at, change.thingName, change.input, change.before, change.after, changedBy]),
  );
  return [[headings.at, headings.thing, headings.input, headings.before, headings.after, headings.changedBy], ...rows]
    .map((row) => `${row.map(cell).join(',')}\r\n`)
    .join('');
}

export function changesWithTheirState(steps: readonly StepInWords[]): StepWithState[] {
  const held = new Map<string, StepWithState['state'][number]>();
  return oldestFirst(steps).map((step) => {
    for (const { thingId, thingName, inputId, input, after } of step.changes)
      held.set(`${thingId} ${inputId}`, { thingId, thingName, inputId, input, value: after });
    return { ...step, state: [...held.values()] };
  });
}

export function isAThing(value: unknown): value is { id: string; name: string } {
  return typeof value === 'object' && value !== null && 'id' in value && 'name' in value;
}

const oldestFirst = (steps: readonly StepInWords[]) => [...steps].sort((one, other) => Date.parse(one.at) - Date.parse(other.at));

function cell(value: unknown): string {
  const text = textOf(value);
  // A spreadsheet runs a cell that begins with one of these as a formula, and a name can be anybody's words.
  const safe = typeof value === 'string' && /^[=+\-@\t\r]/.test(text) ? `'${text}` : text;
  return /[",\r\n]/.test(safe) ? `"${safe.replaceAll('"', '""')}"` : safe;
}

function textOf(value: unknown): string {
  if (value === null || value === undefined) return '';
  if (typeof value !== 'object') return String(value);
  return isAThing(value) ? value.name : JSON.stringify(value);
}
