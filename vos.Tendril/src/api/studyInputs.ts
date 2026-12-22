/**
 * What a person may set on a study: an input is a property the model names for the kind that holds it, and a choice is a
 * relationship to one of several Things. Limits, steps, words and who may set each come from the model.
 */
import type { VosThing } from '../types/vos';
import { effectiveProperties, effectivePropertyTypes, statedProperties } from '../utils/propertyMapper';
import { wordingIn } from '../i18n/termWording';
import { propertyNameOf, thingIdBoundBy, thingsRelatedTo, type ModelIndex } from './dashboardApi';
import { NAMED_PROPERTY, PROPERTY_NAME_WORDING } from './propertyNames';

export const ADJUSTABLE_BY_ROLE = '7c909c7b-521e-5266-a5da-e391d8b84543';
export const SUBMITTER_ROLE = '5059dc1b-9e15-57e7-872b-66426c15f266';
export const HIGHEST_HELD_BY_ROLE = '08a322e3-69d2-58aa-878d-a5640708515e';

const WORKED_OUT_TYPE = 'vos.Derived';

export interface StudyInput {
  thingId: string;
  /** The Thing naming the property, or undefined where the model names it nowhere. */
  inputId: string | undefined;
  words: Readonly<Record<string, string>> | undefined;
  explanation: Readonly<Record<string, string>> | undefined;
  lowest: number | undefined;
  highest: number | undefined;
  step: number | undefined;
  value: unknown;
  /** Whether the Thing holds a value of its own, which a person can withdraw for the model's. */
  isStated: boolean;
  isWhole: boolean;
  isYesOrNo: boolean;
  isEditable: boolean;
}

export interface StudyChoice {
  thingId: string;
  inputId: string;
  chosenId: string | undefined;
  isEditable: boolean;
}

export function inputOn(thing: VosThing, property: string, index: ModelIndex): StudyInput {
  const name = propertyNameOf(thing, property, index);
  const declared = name ? effectiveProperties(name, index) : {};
  const value = effectiveProperties(thing, index)[property] ?? null;
  const type = effectivePropertyTypes(thing, index)[property];
  return {
    thingId: thing.Id,
    inputId: name?.Id,
    words: wordingIn(declared[PROPERTY_NAME_WORDING]) ?? undefined,
    explanation: wordingIn(declared.explanation) ?? undefined,
    lowest: numberOrNone(declared.lowest),
    highest: name && highestFor(name, thing, value, numberOrNone(declared.highest), index),
    step: numberOrNone(declared.stepSize),
    value,
    isStated: statedProperties(thing)[property] != null && !type?.startsWith(WORKED_OUT_TYPE),
    isWhole: type === 'vos.LongInteger',
    isYesOrNo: type === 'vos.Boolean',
    isEditable: name !== undefined && maySubmitterSet(name.Id, index),
  };
}

export function choiceOn(thing: VosThing, predicateId: string, index: ModelIndex): StudyChoice {
  return {
    thingId: thing.Id,
    inputId: predicateId,
    chosenId: thingsRelatedTo(thing.Id, predicateId, index)[0]?.Id,
    isEditable: maySubmitterSet(predicateId, index),
  };
}

/** The room the others leave bounds a raise alone, so a value already above it stays within reach. */
function highestFor(
  name: VosThing, thing: VosThing, value: unknown, highest: number | undefined, index: ModelIndex,
): number | undefined {
  const heldBy = thingIdBoundBy(HIGHEST_HELD_BY_ROLE, index);
  const holding = heldBy ? thingsRelatedTo(name.Id, heldBy, index)[0] : undefined;
  const figure = holding && effectiveProperties(holding, index)[NAMED_PROPERTY];
  const room = typeof figure === 'string' ? numberOrNone(effectiveProperties(thing, index)[figure]) : undefined;
  if (room === undefined) return highest;
  return Math.min(highest ?? Infinity, Math.max(room, numberOrNone(value) ?? room));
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
