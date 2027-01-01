import type { DifferingLine } from '../api/dashboardWrites';
import { tendrilWord } from '../i18n/words';
import { numberIn } from '../wording/formatNumber';
import type { PressWrite } from './writeRequest';

export type Side = 'project' | 'submission';
export type Picked = ReadonlyMap<DifferingLine, Side>;

export interface ChoiceOfALine {
  thing: string;
  property: string | null;
  predicate: string | null;
  chosen: unknown;
}

const isAThing = (value: unknown): value is { id: string; name: string | null } =>
  typeof value === 'object' && value !== null && 'id' in value;

const sameLine = (one: ChoiceOfALine, other: ChoiceOfALine): boolean =>
  one.thing === other.thing && one.property === other.property && one.predicate === other.predicate;

export function subjectOf(line: Pick<DifferingLine, 'thing' | 'thingName' | 'property' | 'predicate'>): string {
  return `${line.thingName ?? line.thing} · ${line.property ?? line.predicate?.name ?? ''}`;
}

/** Two Things may bear one name, so the words of a line do not tell it from every other. */
export function keyOf(line: Parameters<typeof subjectOf>[0]): string {
  return `${line.thing} ${subjectOf(line)}`;
}

/** The choices already sent stay beside the new ones, because the route lists only the lines it still needs answered. */
export function choicesToSend(alreadySent: ChoiceOfALine[], picked: Picked): ChoiceOfALine[] {
  const now = [...picked].map(([line, side]): ChoiceOfALine => {
    const value = line[side] ?? null;
    return { thing: line.thing, property: line.property, predicate: line.predicate?.id ?? null, chosen: isAThing(value) ? value.id : value };
  });
  return [...alreadySent.filter((sent) => !now.some((choice) => sameLine(choice, sent))), ...now];
}

export function withChoices(writes: PressWrite[], choices: ChoiceOfALine[]): PressWrite[] {
  if (choices.length === 0) return writes;
  return writes.map((write) => (write.write === 'post' ? { ...write, body: { ...write.body, choices } } : write));
}

/** A number is written whole, because two figures that differ only after rounding are still two figures to choose between. */
export function valueText(value: unknown, language: string): string {
  if (value === null || value === undefined) return tendrilWord('noValue');
  if (typeof value === 'number') return numberIn(value, language, { maximumFractionDigits: 20 });
  if (isAThing(value)) return value.name ?? value.id;
  return typeof value === 'object' ? JSON.stringify(value) : String(value);
}

export function sideText(line: DifferingLine, side: Side, language: string): string {
  return `${tendrilWord(side === 'project' ? 'sideProject' : 'sideSubmission')}: ${valueText(line[side], language)}`;
}
