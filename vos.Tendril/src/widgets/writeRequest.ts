import type { ActionChoice, ActionWidget, AskedValue, Binding, FormWidget } from '../types/dashboard';
import { thingsRelatedTo, type ModelIndex, type Row } from '../api/dashboardApi';
import { rowKindOf } from '../design/rowKind';
import { isPlatformRoute, postToEndpoint, type EndpointAnswer } from '../api/dashboardWrites';
import type { ModelReads } from '../api/modelReads';
import { PROPERTY_NAME_WORDING } from '../api/propertyNames';
import { wordingIn, wordsInLanguage } from '../i18n/termWording';
import { tendrilWord } from '../i18n/words';

/** What a person has entered so far, by the key each value is sent under. A field taking several
 *  names at once holds them as a list; every other field holds what was typed or chosen. */
export type Entered = Record<string, string | string[]>;

function chosen(entered: Entered, field: AskedValue): string[] {
  const value = entered[field.key];
  if (Array.isArray(value)) return value.filter((name) => name.trim() !== '');
  if (field.kind === 'lines') return (value ?? '').split('\n').map((line) => line.trim()).filter((line) => line !== '');
  return (value ?? '').trim() === '' ? [] : [String(value).trim()];
}

/** The name a row is read by — what a person sees they are deciding about, and what the endpoint
 *  resolves the row from. Names travel on the wire; the endpoint holds the ids. */
export function nameOf(widget: ActionWidget, row: Row): string {
  return String(row[widget.label ?? 'name'] ?? row.id ?? '');
}

/** Whether every value a person must supply has been. Blank space counts as nothing, and so does
 *  a field where nothing was chosen. */
export function complete(fields: AskedValue[] | undefined, entered: Entered): boolean {
  return (fields ?? []).every((field) => field.optional || chosen(entered, field).length > 0);
}

/** A value as the endpoint receives it: the names chosen where the field takes several, the lines
 *  typed where it takes lines, a number where it asks for one, text otherwise, and nothing where an
 *  optional field was left empty. */
export function valueToSend(field: AskedValue, entered: Entered): number | string | string[] | undefined {
  const chosenNames = chosen(entered, field);
  if (chosenNames.length === 0) return undefined;
  if (field.kind === 'multichoice' || field.kind === 'lines') return chosenNames;
  return field.kind === 'number' ? Number(chosenNames[0]) : chosenNames[0];
}

function withValues(body: Record<string, unknown>, fields: AskedValue[] | undefined, entered: Entered): Record<string, unknown> {
  for (const field of fields ?? []) {
    const value = valueToSend(field, entered);
    if (value !== undefined) body[field.key] = value;
  }
  return body;
}

/** The request a press on a row makes: the row by name, the choice as the reason it names or the
 *  act it is, and what was asked for the row. No actor of any kind: the session the request travels
 *  under is the only answer to who is asking, and the platform is what holds it.
 *
 *  A route on the platform is also sent the row's id, and the reason by identifier, because names are
 *  not unique; an endpoint forwarded to a project's own service is sent names only, since such a
 *  service may refuse a field it does not know. */
function actionRequest(
  widget: ActionWidget, row: Row, choice: ActionChoice, entered: Entered, route: string, reason: string | undefined,
): Record<string, unknown> {
  const body: Record<string, unknown> = {};
  if (choice.act) body.view = choice.act;
  body.record = nameOf(widget, row);
  if (isPlatformRoute(route) && row.id !== undefined) body.recordId = String(row.id);
  if (reason) body.reason = reason;
  return withValues(body, asksOf(widget, choice), entered);
}

export function asksOf(widget: ActionWidget, choice: ActionChoice): AskedValue[] {
  return choice.asks ?? (choice.changes ? [] : widget.asks ?? []);
}

/** One button on a row: the choice it makes, and the Thing a press relates the row to where the
 *  model offered it, also where a listed choice takes that Thing's place.
 *
 *  `key` names the choice to a caller that lists the choices in one call and presses one in another:
 *  the Thing a choice the model offered stands for, otherwise the place of a listed choice in the
 *  page description. A place holds only while the description is unchanged, so such a caller has to
 *  notice a description edited in between. */
export interface OfferedChoice {
  key: string;
  choice: ActionChoice;
  drawnId?: string;
}

/** The model's choices in the order the binding returned them, each replaced by a listed choice
 *  naming it, then the listed choices naming none of them. */
export function offeredChoices(widget: ActionWidget, drawn: Row[], wordsOf: (row: Row) => string): OfferedChoice[] {
  const listed = widget.writes.choices;
  const drawnIds = new Set(drawn.map((row) => String(row.id ?? '')));
  const asListed = (choice: ActionChoice): OfferedChoice => ({ key: `listed:${listed.indexOf(choice)}`, choice });
  const fromTheModel = drawn.map((row): OfferedChoice => {
    const drawnId = String(row.id ?? '');
    const replacing = listed.find((choice) => choice.target !== undefined && choice.target === drawnId);
    return replacing ? { ...asListed(replacing), drawnId } : { key: drawnId, choice: { label: wordsOf(row) }, drawnId };
  });
  const listedOnly = listed
    .filter((choice) => choice.target === undefined || !drawnIds.has(choice.target))
    .map(asListed);
  return [...fromTheModel, ...listedOnly];
}

export interface StateAChoiceIsOfferedIn {
  drawnId: string;
  state: string;
  members: Extract<Binding, { kind: 'stateList' }>;
}

export function statesOfferedIn(widget: ActionWidget, drawn: Row[], index: ModelIndex): StateAChoiceIsOfferedIn[] {
  const offeredIn = widget.writes.choicesFrom?.offeredIn;
  if (!offeredIn) return [];
  const archetype = rowKindOf(widget.rows, undefined);
  return drawn.flatMap((row) => {
    const drawnId = String(row.id ?? '');
    return thingsRelatedTo(drawnId, offeredIn, index).map(({ Name: state }) => ({ drawnId, state, members: { kind: 'stateList' as const, state, archetype } }));
  });
}

/** `members` holds the rows of each state in `states`, in the same order. */
export function isOfferedOn(rowId: string, offered: OfferedChoice, states: StateAChoiceIsOfferedIn[], members: Row[][]): boolean {
  const own = members.filter((_, position) => states[position].drawnId === offered.drawnId);
  return own.length === 0 || own.some((rows) => rows.some((row) => String(row.id ?? '') === rowId));
}

/** What a choice the model offers is called in a language: the drawn Thing's own wording, or its name. */
export function choiceLabelOf(drawn: Row, language: string): string {
  return wordsInLanguage(wordingIn(drawn[PROPERTY_NAME_WORDING]) ?? undefined, language) ?? String(drawn.name ?? '');
}

/** Where a press is posted, or nothing where it relates the row to a drawn Thing instead. */
export function routeFor(widget: ActionWidget, offered: OfferedChoice): string | undefined {
  if (offered.choice.via) return offered.choice.via;
  return offered.drawnId === undefined ? widget.writes.via : undefined;
}

/** The property a press stamps after its write, or nothing. A route on the platform records the time itself. */
export function stampOf(widget: ActionWidget, offered: OfferedChoice): string | undefined {
  const route = routeFor(widget, offered);
  return route && isPlatformRoute(route) ? undefined : widget.writes.stamps;
}

/** One write a press makes. A post names its route as the page description does. */
export type PressWrite =
  | { write: 'post'; via: string; body: Record<string, unknown> }
  | { write: 'relate'; predicate: string; subjectId: string; predicateId: string; targetId: string }
  | { write: 'stamp'; thingId: string; property: string };

/**
 * The writes a press on a row makes, in the order they are made, and nothing sent: a post to the
 * route the choice or the widget names, or the row related to the Thing a choice the model offered
 * stands for, and then a stamp on the row where the widget stamps. Refused in words where the model
 * holds no predicate to relate along, or no Thing a choice names to an endpoint sent names only.
 */
export function pressOf(
  widget: ActionWidget,
  row: Row,
  offered: OfferedChoice,
  entered: Entered,
  relationshipTypeOf: (predicate: string) => { id: string; name: string } | undefined,
  thingNameOf: (id: string) => string | undefined,
): { writes: PressWrite[] } | { refusal: string } {
  const rowId = String(row.id ?? '');
  const writes: PressWrite[] = [];
  const route = routeFor(widget, offered);
  if (route) {
    const { target } = offered.choice;
    const reason = target && !isPlatformRoute(route) ? thingNameOf(target) : target;
    if (target && !reason) return { refusal: tendrilWord('choiceNamesNothing', { thing: target }) };
    writes.push({ write: 'post', via: route, body: actionRequest(widget, row, offered.choice, entered, route, reason) });
  } else {
    const predicate = widget.writes.choicesFrom?.predicate ?? '';
    const relationshipType = relationshipTypeOf(predicate);
    if (!relationshipType) return { refusal: tendrilWord('cannotRelate', { predicate }) };
    writes.push({ write: 'relate', predicate: relationshipType.name, subjectId: rowId, predicateId: relationshipType.id, targetId: offered.drawnId! });
  }
  const stamped = stampOf(widget, offered);
  if (stamped) writes.push({ write: 'stamp', thingId: rowId, property: stamped });
  return { writes };
}

/** Sends the writes a press composed, in order, and stops at the first one refused, so a refused
 *  press is never stamped. Answers what the endpoint said on taking a post, or the refusal. A page
 *  that cannot stamp leaves the stamp out. */
export async function sendPress(
  writes: PressWrite[],
  reads: ModelReads,
  wordRefusal?: (answer: Record<string, unknown>) => string | undefined,
): Promise<EndpointAnswer> {
  let answer: EndpointAnswer = {};
  try {
    for (const write of writes) {
      if (write.write === 'post') {
        answer = await postToEndpoint(reads, write.via, write.body, wordRefusal);
        if (answer.error) return answer;
      } else if (write.write === 'relate') {
        if (!reads.relate) return { error: tendrilWord('cannotRelate', { predicate: write.predicate }) };
        await reads.relate(write.subjectId, write.predicateId, write.targetId);
      } else if (reads.stampTime) {
        await reads.stampTime(write.thingId, write.property, new Date());
      }
    }
  } catch (refused) {
    return { error: refused instanceof Error ? refused.message : String(refused) };
  }
  return answer;
}

/** The request a form makes: the act by name and every field a person filled. `act` names which
 *  of the form's two acts is being made — the press it writes under, or the read its preview
 *  offers, which asks the same fields the same way. */
export function formRequest(widget: Pick<FormWidget, 'fields'>, entered: Entered, act: string): Record<string, unknown> {
  return withValues({ view: act }, widget.fields, entered);
}
