import { describe, expect, it } from 'vitest';
import type { VosRelationship, VosThing } from '../types/vos';
import { buildModelIndex, type ModelIndex } from './dashboardApi';
import { PROPERTY_NAME_ROLE } from './propertyNames';
import {
  ADJUSTABLE_BY_ROLE, FALLS_BACK_TO_ROLE, HIGHEST_HELD_BY_ROLE, MEASURED_IN_ROLE, NUMBER_WITHOUT_UNIT_ROLE, RESTS_ON_ROLE, SOURCE_STATUS_ROLE,
  SUBMITTER_ROLE, UNSOURCED_ROLE, YES_OR_NO_ROLE, choiceOn, inputBehind, inputOn, type StudyChoice,
} from './studyInputs';

const WORDS = { en: 'share for food', de: 'Anteil für Nahrung' };
const HINT = { en: 'What the parcel gives to food.', de: 'Was die Fläche für Nahrung gibt.' };

const edge = (SubjectId: string, PredicateId: string, TargetId: string): VosRelationship =>
  ({ Id: `${SubjectId}-${PredicateId}-${TargetId}`, Name: `${SubjectId} ${PredicateId} ${TargetId}`, SubjectId, PredicateId, TargetId, Properties: {} });

const thing = (Id: string, Properties: Record<string, unknown> = {}, more: Partial<VosThing> = {}): VosThing =>
  ({ Id, Name: Id, Properties, ...more });

interface Declared {
  property?: Record<string, unknown>;
  study?: Partial<VosThing>;
  kind?: Partial<VosThing>;
  without?: string[];
  more?: { things?: VosThing[]; relationships?: VosRelationship[] };
}

function model({ property = {}, study = {}, kind = {}, without = [], more = {} }: Declared = {}): ModelIndex {
  return buildModelIndex(
    [
      ...['is', 'binds', 'mayBeSetBy', 'heldIn', 'chosenAs'].map((id) => thing(id)),
      thing('names', {}, { Name: 'namesPropertyOf' }),
      thing(PROPERTY_NAME_ROLE), thing(ADJUSTABLE_BY_ROLE), thing(HIGHEST_HELD_BY_ROLE), thing(SUBMITTER_ROLE),
      thing('Label', {}, { IsArchetype: true }),
      thing('Applicant'),
      thing('Plan', { foodShare: 40 }, { IsArchetype: true, PropertyTypes: { foodShare: 'vos.Double' }, ...kind }),
      thing('plan', {}, study),
      thing('food name', {
        namedProperty: 'foodShare', wording: JSON.stringify(WORDS), explanation: JSON.stringify(HINT),
        lowest: 10, highest: 80, stepSize: 5, ...property,
      }),
      ...(more.things ?? []),
    ],
    [
      edge(PROPERTY_NAME_ROLE, 'binds', 'Label'),
      edge(ADJUSTABLE_BY_ROLE, 'binds', 'mayBeSetBy'),
      edge(HIGHEST_HELD_BY_ROLE, 'binds', 'heldIn'),
      edge(SUBMITTER_ROLE, 'binds', 'Applicant'),
      edge('plan', 'is', 'Plan'),
      edge('food name', 'is', 'Label'),
      edge('food name', 'names', 'Plan'),
      edge('food name', 'mayBeSetBy', 'Applicant'),
      edge('chosenAs', 'mayBeSetBy', 'Applicant'),
      ...(more.relationships ?? []),
    ].filter((relationship) => !without.includes(relationship.Id)),
  );
}

const foodShareIn = (index: ModelIndex) => inputOn(index.byId.get('plan')!, 'foodShare', index);

const roomHeldAs = (room: number | null) => ({
  things: [thing('room name', { namedProperty: 'mostForFood', wording: JSON.stringify({ en: 'room' }) })],
  relationships: [edge('room name', 'is', 'Label'), edge('room name', 'names', 'Plan'), edge('food name', 'heldIn', 'room name')],
  study: room === null ? {} : { Properties: { mostForFood: room, foodShare: 40 } },
});

const worded = (id: string, en: string) => thing(id, { wording: JSON.stringify({ en }) });

const described = (...facts: [string, string, string][]) => model({
  more: {
    things: [
      ...['ratedAs', 'takenFrom', 'in'].map((id) => thing(id)),
      ...[SOURCE_STATUS_ROLE, RESTS_ON_ROLE, UNSOURCED_ROLE, MEASURED_IN_ROLE, NUMBER_WITHOUT_UNIT_ROLE, YES_OR_NO_ROLE].map((id) => thing(id)),
      worded('none yet', 'No source yet'), worded('found', 'Sourced'),
      worded('percent', '%'), worded('plain number', 'no unit'), worded('yes or no', 'yes or no'),
      thing('handbook', { title: 'Farm Handbook', address: 'https://example.org/handbook' }),
      thing('letter', { title: 'A letter' }),
    ],
    relationships: [
      edge(SOURCE_STATUS_ROLE, 'binds', 'ratedAs'),
      edge(RESTS_ON_ROLE, 'binds', 'takenFrom'),
      edge(UNSOURCED_ROLE, 'binds', 'none yet'),
      edge(MEASURED_IN_ROLE, 'binds', 'in'),
      edge(NUMBER_WITHOUT_UNIT_ROLE, 'binds', 'plain number'),
      edge(YES_OR_NO_ROLE, 'binds', 'yes or no'),
      ...facts.map(([subject, predicate, target]) => edge(subject, predicate, target)),
    ],
  },
});

describe('an input of a study', () => {
  it('carries its limits, step, name and hint as the model declares them for the kind that holds it', () => {
    expect(foodShareIn(model())).toMatchObject({
      thingId: 'plan', inputId: 'food name', words: WORDS, explanation: HINT,
      lowest: 10, highest: 80, step: 5, value: 40, isStated: false, isEditable: true,
    });
  });

  it('is shown and not offered where the model lets nobody submitting set it', () => {
    const index = model({ without: ['food name-mayBeSetBy-Applicant'] });

    expect(foodShareIn(index)).toMatchObject({ value: 40, isEditable: false });
  });

  it('is shown and not offered where the model declares no name for it', () => {
    const index = model({ without: ['food name-names-Plan'] });

    expect(foodShareIn(index)).toMatchObject({ value: 40, isEditable: false });
    expect(foodShareIn(index).inputId).toBeUndefined();
  });

  it('has no limit the model does not state', () => {
    const input = foodShareIn(model({ property: { lowest: undefined, highest: undefined, stepSize: undefined } }));

    expect([input.lowest, input.highest, input.step]).toEqual([undefined, undefined, undefined]);
  });

  it.each([
    ['the room the others leave, where that is less than its own highest', 60, 80, 60],
    ['its own highest, where the room is more', 95, 80, 80],
    ['the room, where it states no highest', 60, undefined, 60],
    ['what it already holds, where the room is less than that', 25, 80, 40],
    ['its own highest, where the room is not worked out yet', null, 80, 80],
  ])('goes up to %s', (_, room, highest, expected) => {
    const { study, ...more } = roomHeldAs(room);

    expect(foodShareIn(model({ property: { highest }, study, more })).highest).toBe(expected);
  });

  it('is stated where the study holds its own value, and not where the model worked it out there', () => {
    const own = { Properties: { foodShare: 55 } };

    expect(foodShareIn(model({ study: own }))).toMatchObject({ value: 55, isStated: true });
    expect(foodShareIn(model({ study: { ...own, PropertyTypes: { foodShare: 'vos.DerivedDecimal' } } })))
      .toMatchObject({ value: 55, isStated: false });
  });

  it.each([['vos.Double', false, false], ['vos.LongInteger', true, false], ['vos.Boolean', false, true]])(
    'of type %s takes what the platform takes for that type', (type, isWhole, isYesOrNo) => {
      expect(foodShareIn(model({ kind: { PropertyTypes: { foodShare: type } } }))).toMatchObject({ isWhole, isYesOrNo });
    });

  it('says how well it is sourced in the words of the model, and that no source is found yet', () => {
    expect(foodShareIn(described(['food name', 'ratedAs', 'none yet'])))
      .toMatchObject({ sourceStatus: { en: 'No source yet' }, isUnsourced: true });
    expect(foodShareIn(described(['food name', 'ratedAs', 'found'])))
      .toMatchObject({ sourceStatus: { en: 'Sourced' }, isUnsourced: false });
    expect(foodShareIn(described())).toMatchObject({ sourceStatus: undefined, isUnsourced: false });
  });

  it('names each publication it rests on, with its address where the model holds one', () => {
    const index = described(['food name', 'takenFrom', 'handbook'], ['food name', 'takenFrom', 'letter']);

    expect(foodShareIn(index).sources).toEqual([
      { title: 'Farm Handbook', address: 'https://example.org/handbook' }, { title: 'A letter', address: undefined },
    ]);
    expect(foodShareIn(described()).sources).toEqual([]);
  });

  it.each([
    ['the words of its unit', 'percent', { en: '%' }],
    ['no unit for a number without one', 'plain number', undefined],
    ['no unit for an answer of yes or no', 'yes or no', undefined],
  ])('carries %s', (_, unit, expected) => {
    expect(foodShareIn(described(['food name', 'in', unit])).unit).toEqual(expected);
  });

  it('keeps no value where nobody states one', () => {
    expect(foodShareIn(model({ kind: { Properties: {} } })).value).toBeNull();
  });
});

describe('an input the model has a figure for until a person sets it', () => {
  const suggested = (stated: Record<string, unknown>) => foodShareIn(model({
    kind: { Properties: {} },
    study: { Properties: { suggestedForFood: 45, mostForFood: 30, ...stated } },
    more: {
      things: [
        thing(FALLS_BACK_TO_ROLE), thing('otherwise'),
        thing('suggested name', { namedProperty: 'suggestedForFood' }), thing('room name', { namedProperty: 'mostForFood' }),
      ],
      relationships: [
        edge(FALLS_BACK_TO_ROLE, 'binds', 'otherwise'), edge('food name', 'otherwise', 'suggested name'), edge('food name', 'heldIn', 'room name'),
        ...['suggested name', 'room name'].flatMap((name) => [edge(name, 'is', 'Label'), edge(name, 'names', 'Plan')]),
      ],
    },
  }));

  it('carries that figure apart from its value, and it is the value to go on from', () => {
    expect(suggested({})).toMatchObject({ value: null, isStated: false, inForce: 45 });
    expect(suggested({ foodShare: 20 })).toMatchObject({ value: 20, isStated: true, inForce: 20 });
  });

  it('stays within reach of that figure where the room is less', () => {
    expect(suggested({}).highest).toBe(45);
  });

  it('has nothing in force where neither is known', () => {
    expect(suggested({ suggestedForFood: null }).inForce).toBeNull();
  });
});

describe('the input behind a figure of a row', () => {
  const alongPlan = (Term: string) => ({ Path: [{ Predicate: 'holds', Direction: 'Incoming' as const, Kind: 'Plan' }], Term });
  const rowReading = (...terms: string[]) => model({
    kind: { Properties: { foodShare: 40, waterShare: 20, soilDepth: 3 } },
    more: {
      things: [
        thing('holds'),
        thing('Use', {}, { IsArchetype: true, DerivedProperties: { part: { Expression: 'worked out', ReadsAlong: terms.map(alongPlan) } } }),
        thing('use', { part: 39.5 }),
        ...['waterShare', 'soilDepth'].map((namedProperty) => thing(`${namedProperty} name`, { namedProperty, wording: JSON.stringify(WORDS) })),
      ],
      relationships: [
        edge('use', 'is', 'Use'), edge('plan', 'holds', 'use'),
        ...['waterShare', 'soilDepth'].flatMap((property) => [edge(`${property} name`, 'is', 'Label'), edge(`${property} name`, 'names', 'Plan')]),
        edge('waterShare name', 'mayBeSetBy', 'Applicant'),
      ],
    },
  });
  const behindThePart = (index: ModelIndex) => inputBehind(index.byId.get('use')!, 'part', index);

  it('is the one its formula reads that a submitter may set, on the Thing the formula reaches', () => {
    expect(behindThePart(rowReading('foodShare', 'soilDepth')))
      .toMatchObject({ thingId: 'plan', inputId: 'food name', value: 40, isEditable: true });
  });

  it.each([['none', ['soilDepth']], ['several', ['foodShare', 'waterShare']]])(
    'is not offered where the formula reads %s a submitter may set', (_, terms) => {
      expect(behindThePart(rowReading(...terms))).toMatchObject({ thingId: 'use', value: 39.5, isEditable: false });
    });

  it('is the property of the row itself where a submitter may set that', () => {
    const index = model();

    expect(inputBehind(index.byId.get('plan')!, 'foodShare', index)).toMatchObject({ thingId: 'plan', value: 40, isEditable: true });
  });
});

describe('a choice of a study', () => {
  const chosen = { things: [thing('grid')], relationships: [edge('plan', 'chosenAs', 'grid')] };

  it('names the Thing chosen, and may be changed where the model lets a submitter relate along it', () => {
    const index = model({ more: chosen });

    expect(choiceOn(index.byId.get('plan')!, 'chosenAs', index))
      .toEqual({ thingId: 'plan', inputId: 'chosenAs', chosenId: 'grid', isStated: true, isEditable: true });
  });

  it.each<[string, [string, string][], Pick<StudyChoice, 'chosenId' | 'isStated'>]>([
    ['its own before the one its kind states', [['Plan', 'rows'], ['plan', 'grid']], { chosenId: 'grid', isStated: true }],
    ['the one its kind states while it has none', [['Plan', 'rows']], { chosenId: 'rows', isStated: false }],
    ['the one of the nearest kind that states any', [['Scheme', 'grid'], ['Plan', 'rows']], { chosenId: 'rows', isStated: false }],
    ['the one of a further kind while no nearer one states any', [['Scheme', 'grid']], { chosenId: 'grid', isStated: false }],
    ['none where no kind of it states any', [['Label', 'grid']], { chosenId: undefined, isStated: false }],
  ])('is %s', (_, stated, expected) => {
    const index = model({
      more: {
        things: [thing('grid'), thing('rows'), thing('Scheme', {}, { IsArchetype: true })],
        relationships: [edge('Plan', 'is', 'Scheme'), ...stated.map(([holder, chosenThing]) => edge(holder, 'chosenAs', chosenThing))],
      },
    });

    expect(choiceOn(index.byId.get('plan')!, 'chosenAs', index)).toMatchObject(expected);
  });

  it('is shown and not offered where the model does not', () => {
    const index = model({ more: chosen, without: ['chosenAs-mayBeSetBy-Applicant'] });

    expect(choiceOn(index.byId.get('plan')!, 'chosenAs', index)).toMatchObject({ chosenId: 'grid', isEditable: false });
  });
});
