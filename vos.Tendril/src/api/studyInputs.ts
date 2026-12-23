/**
 * What a person may set on a study: an input is a property the model names for the kind that holds it, and a choice is a
 * relationship to one of several Things. Limits, steps, words and who may set each come from the model.
 */
import type { VosThing } from '../types/vos';
import { effectiveDerivedDefinitions, effectiveProperties, effectivePropertyTypes, statedProperties } from '../utils/propertyMapper';
import { wordingIn } from '../i18n/termWording';
import { propertyNameOf, thingIdBoundBy, thingsAlongPath, thingsRelatedTo, type ModelIndex } from './dashboardApi';
import { NAMED_PROPERTY, PROPERTY_NAME_WORDING } from './propertyNames';

export const ADJUSTABLE_BY_ROLE = '7c909c7b-521e-5266-a5da-e391d8b84543';
export const SUBMITTER_ROLE = '5059dc1b-9e15-57e7-872b-66426c15f266';
export const HIGHEST_HELD_BY_ROLE = '08a322e3-69d2-58aa-878d-a5640708515e';
export const FALLS_BACK_TO_ROLE = 'a5439b98-8724-5431-99ef-9c193026e40e';
export const SOURCE_STATUS_ROLE = '009cda2a-15f9-5d17-b541-88b56e25f64b';
export const UNSOURCED_ROLE = '242541f5-035a-5c0f-8620-18d2597d2053';
export const RESTS_ON_ROLE = 'd3eedb90-75cf-56af-9c79-f83b700fc0fa';
export const MEASURED_IN_ROLE = '1e9303d9-d947-58ad-8ca1-ad7344f0b352';
export const NUMBER_WITHOUT_UNIT_ROLE = '48ce909e-7d61-5d0e-8dc3-dc79e4d5df0d';
export const YES_OR_NO_ROLE = '78f18b00-3e29-5b28-84d3-4db9462369dc';

export const FOLLOWED_FROM_AN_INPUT: readonly string[] =
  [ADJUSTABLE_BY_ROLE, HIGHEST_HELD_BY_ROLE, FALLS_BACK_TO_ROLE, SOURCE_STATUS_ROLE, RESTS_ON_ROLE, MEASURED_IN_ROLE];
export const RECOGNISED_BESIDE_AN_INPUT: readonly string[] = [SUBMITTER_ROLE, UNSOURCED_ROLE, NUMBER_WITHOUT_UNIT_ROLE, YES_OR_NO_ROLE];

const WORKED_OUT_TYPE = 'vos.Derived';

export interface InputSource {
  title: string;
  address: string | undefined;
}

export interface StudyInput {
  thingId: string;
  /** The Thing naming the property, or undefined where the model names it nowhere. */
  inputId: string | undefined;
  words: Readonly<Record<string, string>> | undefined;
  explanation: Readonly<Record<string, string>> | undefined;
  /** Undefined for a plain number and for an answer of yes or no as well. */
  unit: Readonly<Record<string, string>> | undefined;
  sourceStatus: Readonly<Record<string, string>> | undefined;
  isUnsourced: boolean;
  sources: readonly InputSource[];
  lowest: number | undefined;
  highest: number | undefined;
  step: number | undefined;
  value: unknown;
  /** The value, or the figure the model uses until a person sets one. */
  inForce: unknown;
  /** Whether the Thing holds a value of its own, which a person can withdraw for the model's. */
  isStated: boolean;
  isWhole: boolean;
  isYesOrNo: boolean;
  isEditable: boolean;
}

export interface StudyChoice {
  thingId: string;
  inputId: string;
  /** The Thing the study relates to, or the one the model uses until a person chooses. */
  chosenId: string | undefined;
  isStated: boolean;
  isEditable: boolean;
}

export function inputOn(thing: VosThing, property: string, index: ModelIndex): StudyInput {
  const name = propertyNameOf(thing, property, index);
  const declared = name ? effectiveProperties(name, index) : {};
  const value = effectiveProperties(thing, index)[property] ?? null;
  const type = effectivePropertyTypes(thing, index)[property];
  const along = (roleId: string) => (name ? thingsAlong(roleId, name, index) : []);
  const status = along(SOURCE_STATUS_ROLE)[0];
  const inForce = value ?? figureNamedBy(along(FALLS_BACK_TO_ROLE)[0], thing, index);
  return {
    thingId: thing.Id,
    inputId: name?.Id,
    words: wordingIn(declared[PROPERTY_NAME_WORDING]) ?? undefined,
    explanation: wordingIn(declared.explanation) ?? undefined,
    unit: unitWords(along(MEASURED_IN_ROLE)[0], index),
    sourceStatus: status && wordsOf(status, index),
    isUnsourced: status !== undefined && status.Id === thingIdBoundBy(UNSOURCED_ROLE, index),
    sources: along(RESTS_ON_ROLE).map((source) => sourceNamed(source, index)),
    lowest: numberOrNone(declared.lowest),
    highest: highestFor(numberOrNone(figureNamedBy(along(HIGHEST_HELD_BY_ROLE)[0], thing, index)), inForce, numberOrNone(declared.highest)),
    step: numberOrNone(declared.stepSize),
    value,
    inForce,
    isStated: statedProperties(thing)[property] != null && !type?.startsWith(WORKED_OUT_TYPE),
    isWhole: type === 'vos.LongInteger',
    isYesOrNo: type === 'vos.Boolean',
    isEditable: name !== undefined && maySubmitterSet(name.Id, index),
  };
}

/** A row often holds a figure worked out from an input of the study, so what a person sets there is the one input its formula reads. */
export function inputBehind(thing: VosThing, property: string, index: ModelIndex): StudyInput {
  const own = inputOn(thing, property, index);
  if (own.isEditable) return own;
  const readAlong = effectiveDerivedDefinitions(thing, index)[property]?.ReadsAlong ?? [];
  const settable = readAlong
    .flatMap(({ Path, Term }) => thingsAlongPath(thing, Path, index).map((holder) => inputOn(holder, Term, index)))
    .filter((input) => input.isEditable);
  return settable.length === 1 ? settable[0] : own;
}

export function choiceOn(thing: VosThing, predicateId: string, index: ModelIndex): StudyChoice {
  const chosenBy = (holderId: string) => thingsRelatedTo(holderId, predicateId, index)[0]?.Id;
  const holders = [thing.Id, ...kindsNearestFirst(thing.Id, index)];
  const holder = holders.find((holderId) => chosenBy(holderId) !== undefined);
  return {
    thingId: thing.Id,
    inputId: predicateId,
    chosenId: holder && chosenBy(holder),
    isStated: holder === thing.Id,
    isEditable: maySubmitterSet(predicateId, index),
  };
}

function kindsNearestFirst(thingId: string, index: ModelIndex): string[] {
  const reached = new Set([thingId]);
  // A Set also visits what is added to it while it is walked, in the order added.
  for (const id of reached) index.isParents.get(id)?.forEach((kindId) => reached.add(kindId));
  return [...reached].slice(1);
}

/** The room the others leave bounds a raise alone, so a value already above it stays within reach. */
function highestFor(room: number | undefined, inForce: unknown, highest: number | undefined): number | undefined {
  if (room === undefined) return highest;
  return Math.min(highest ?? Infinity, Math.max(room, numberOrNone(inForce) ?? room));
}

function figureNamedBy(name: VosThing | undefined, thing: VosThing, index: ModelIndex): unknown {
  const property = name && effectiveProperties(name, index)[NAMED_PROPERTY];
  return typeof property === 'string' ? effectiveProperties(thing, index)[property] ?? null : null;
}

function thingsAlong(roleId: string, from: VosThing, index: ModelIndex): VosThing[] {
  const predicateId = thingIdBoundBy(roleId, index);
  return predicateId ? thingsRelatedTo(from.Id, predicateId, index) : [];
}

function wordsOf(thing: VosThing, index: ModelIndex): Record<string, string> | undefined {
  return wordingIn(effectiveProperties(thing, index)[PROPERTY_NAME_WORDING]) ?? undefined;
}

function unitWords(unit: VosThing | undefined, index: ModelIndex): Record<string, string> | undefined {
  const drawnAsNone = [NUMBER_WITHOUT_UNIT_ROLE, YES_OR_NO_ROLE].some((roleId) => thingIdBoundBy(roleId, index) === unit?.Id);
  return unit && !drawnAsNone ? wordsOf(unit, index) : undefined;
}

function sourceNamed(source: VosThing, index: ModelIndex): InputSource {
  const { title, address } = effectiveProperties(source, index);
  return {
    title: typeof title === 'string' ? title : source.Name,
    address: typeof address === 'string' ? address : undefined,
  };
}

function maySubmitterSet(inputId: string, index: ModelIndex): boolean {
  const adjustableBy = thingIdBoundBy(ADJUSTABLE_BY_ROLE, index);
  const submitter = thingIdBoundBy(SUBMITTER_ROLE, index);
  return adjustableBy !== undefined && submitter !== undefined
    && thingsRelatedTo(inputId, adjustableBy, index).some((allowed) => allowed.Id === submitter);
}

function numberOrNone(value: unknown): number | undefined {
  return typeof value === 'number' && Number.isFinite(value) ? value : undefined;
}
