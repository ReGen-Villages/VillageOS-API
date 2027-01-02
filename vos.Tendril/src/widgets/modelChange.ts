import type { AskedValue, StatedValue, ThingAddition, ThingChange, ValueWrittenTo } from '../types/dashboard';
import { IS_PREDICATE } from '../types/dashboard';
import { relationshipTypeOf, type ModelIndex } from '../api/dashboardApi';
import type { EndpointAnswer } from '../api/dashboardWrites';
import type { ModelChange, ModelReads, RelationshipsReliedOn, WrittenRelationship, WrittenValue } from '../api/modelReads';
import { BASE_LANGUAGE, primarySubtag } from '../i18n/languages';
import { wordingIn } from '../i18n/termWording';
import { tendrilWord } from '../i18n/words';
import { valueToSend, type Entered } from './writeRequest';

type Composed = { fragment: ModelChange } | { refusal: string };

interface Typed {
  asked: AskedValue[];
  entered: Entered;
  language: string;
  index: ModelIndex;
}

export function additionOf(
  { adds, asked, entered, scopeId, language, index, newId }:
  Typed & { adds: ThingAddition; scopeId: string | null; newId: string },
): Composed {
  const name = String(entered[adds.nameFrom] ?? '').trim();
  const typed = { asked, entered, language, index };
  const isId = index.predicateNameToId.get(IS_PREDICATE);
  if (!isId) return { refusal: tendrilWord('cannotRelate', { predicate: IS_PREDICATE }) };

  const relationships: WrittenRelationship[] = [{ Subject: newId, Predicate: isId, Target: adds.archetype }];
  for (const { predicate, target } of adds.relates ?? []) {
    const targetId = target === '$scope' ? scopeId : target;
    if (targetId === null || !relationshipTypeOf(predicate, index)) return { refusal: tendrilWord('cannotRelate', { predicate }) };
    relationships.push({ Subject: newId, Predicate: predicate, Target: targetId });
  }
  for (const { predicate, chosenId } of chosenThings(adds.fields, typed))
    relationships.push({ Subject: newId, Predicate: predicate, Target: chosenId });

  return {
    fragment: {
      Name: name,
      Things: [{ Id: newId, Name: name, Properties: valuesOf(adds.fields, typed, undefined) }],
      Relationships: relationships,
    },
  };
}

/** A field left empty changes nothing. */
export function correctionOf({ changes, thingId, ...typed }: Typed & { changes: ThingChange; thingId: string }): Composed {
  const { index } = typed;
  const held = index.byId.get(thingId);
  if (!held) return { refusal: tendrilWord('choiceNamesNothing', { thing: thingId }) };

  const relationships: WrittenRelationship[] = [];
  const retractions: { Id: string }[] = [];
  const reliedOn: RelationshipsReliedOn[] = [];
  for (const { predicate, chosenId } of chosenThings(changes.fields ?? {}, typed)) {
    const before = index.relationships.filter((edge) => edge.SubjectId === thingId && edge.PredicateId === predicate);
    reliedOn.push({ Subject: thingId, Predicate: predicate, Found: before.map((edge) => edge.TargetId) });
    if (!before.some((edge) => edge.TargetId === chosenId))
      relationships.push({ Subject: thingId, Predicate: predicate, Target: chosenId });
    retractions.push(...before.filter((edge) => edge.TargetId !== chosenId).map((edge) => ({ Id: edge.Id })));
  }

  const properties = {
    ...valuesOf(changes.fields ?? {}, typed, held.Properties),
    ...Object.fromEntries((changes.sets ?? []).map((stated) => [ownName(stated.property), written(stated)])),
  };
  if (Object.keys(properties).length === 0 && relationships.length === 0 && retractions.length === 0)
    return { refusal: tendrilWord('nothingToChange') };

  return {
    fragment: {
      Name: held.Name,
      Things: [{ Id: thingId, Name: held.Name, Properties: properties }],
      Relationships: relationships,
      Retractions: retractions,
      ...(reliedOn.length > 0 && { ReliedOn: { Relationships: reliedOn } }),
    },
  };
}

export async function sendChange(composed: Composed, reads: ModelReads): Promise<EndpointAnswer> {
  if ('refusal' in composed) return { error: composed.refusal };
  if (!reads.changeModel) return { error: tendrilWord('cannotPress') };
  try {
    const outcome = await reads.changeModel(composed.fragment);
    return outcome === 'changedMeanwhile' ? { error: tendrilWord('changedMeanwhile') } : {};
  } catch (refused) {
    return { error: refused instanceof Error ? refused.message : String(refused) };
  }
}

const written = ({ type, value }: StatedValue): WrittenValue => ({ typeInfo: type, value });

/** A page names a property by the full path of the kind that declares it, and a Thing is written by the name alone. */
const ownName = (path: string) => path.slice(path.lastIndexOf('.') + 1);

function chosenThings(fields: Record<string, ValueWrittenTo>, { asked, entered }: Typed) {
  return asked.flatMap((field) => {
    const writtenTo = fields[field.key];
    const chosenId = valueToSend(field, entered);
    return writtenTo && 'predicate' in writtenTo && typeof chosenId === 'string' ? [{ predicate: writtenTo.predicate, chosenId }] : [];
  });
}

function valuesOf(
  fields: Record<string, ValueWrittenTo>,
  { asked, entered, language }: Typed,
  held: Record<string, unknown> | undefined,
): Record<string, WrittenValue> {
  const values: Record<string, WrittenValue> = {};
  for (const field of asked) {
    const writtenTo = fields[field.key];
    const value = valueToSend(field, entered);
    if (!writtenTo || !('property' in writtenTo) || value === undefined) continue;
    const name = ownName(writtenTo.property);
    values[name] = {
      typeInfo: writtenTo.type,
      value: writtenTo.worded ? JSON.stringify(wordsWith(String(value), language, wordingIn(held?.[name]) ?? {})) : value,
    };
  }
  return values;
}

/** A reader whose language is missing is shown the English words, so they repeat the typed ones until someone states their own. */
function wordsWith(typed: string, language: string, held: Record<string, string>): Record<string, string> {
  const own = primarySubtag(language);
  const english = held[BASE_LANGUAGE];
  const onlyRepeats = english === undefined || english === held[own];
  return { ...held, [own]: typed, ...(onlyRepeats && { [BASE_LANGUAGE]: typed }) };
}
