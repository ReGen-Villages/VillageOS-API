import { describe, expect, it } from 'vitest';
import { buildModelIndex } from '../api/dashboardApi';
import type { ModelReads } from '../api/modelReads';
import { tendrilWord } from '../i18n/words';
import type { AskedValue, ThingAddition, ThingChange } from '../types/dashboard';
import type { VosRelationship, VosThing } from '../types/vos';
import { additionOf, correctionOf, sendChange } from './modelChange';

const thing = (Id: string, Name: string, IsArchetype = false) => ({ Id, Name, IsArchetype, Properties: {} }) as unknown as VosThing;
const related = (Id: string, SubjectId: string, PredicateId: string, TargetId: string) =>
  ({ Id, SubjectId, PredicateId, TargetId, Properties: {} }) as unknown as VosRelationship;

const index = buildModelIndex(
  [
    thing('is', 'is'), thing('at', 'at'), thing('sampledBy', 'sampledBy'),
    thing('well', 'Well', true), thing('valley', 'Valley'), thing('hill', 'Hill'),
    thing('ada', 'Same name'), thing('ben', 'Same name'), thing('well-1', 'Well 1'),
  ],
  [
    related('r1', 'well-1', 'is', 'well'),
    related('r2', 'well-1', 'sampledBy', 'ada'),
    related('r3', 'well-1', 'at', 'valley'),
  ],
);

const TITLE: AskedValue = { key: 'title', label: 'Title' };
const DEPTH: AskedValue = { key: 'depth', label: 'Depth', kind: 'number', optional: true };
const SAMPLER: AskedValue = { key: 'sampler', label: 'Sampled by', kind: 'choice', optional: true };
const ASKED = [TITLE, DEPTH, SAMPLER];

const FIELDS: ThingAddition['fields'] = {
  title: { property: '{well}.wording', type: 'vos.String', worded: true },
  depth: { property: '{well}.depthMetres', type: 'vos.Double' },
  sampler: { predicate: 'sampledBy' },
};

const ADDS: ThingAddition = {
  archetype: 'well', nameFrom: 'title', fields: FIELDS, relates: [{ predicate: 'at', target: '$scope' }],
};

const adding = (entered: Record<string, string>, scopeId: string | null = 'valley', language = 'de') =>
  additionOf({ adds: ADDS, asked: ASKED, entered, scopeId, language, index, newId: 'new-well' });

describe('adding a Thing from a form', () => {
  it('makes the Thing, what it is and what it is related to in one write', () => {
    expect(adding({ title: 'Brunnen 2', depth: '12.5', sampler: 'ben' })).toEqual({
      fragment: {
        Name: 'Brunnen 2',
        Things: [{
          Id: 'new-well',
          Name: 'Brunnen 2',
          Properties: {
            wording: { typeInfo: 'vos.String', value: '{"de":"Brunnen 2","en":"Brunnen 2"}' },
            depthMetres: { typeInfo: 'vos.Double', value: 12.5 },
          },
        }],
        Relationships: [
          { Subject: 'new-well', Predicate: 'is', Target: 'well' },
          { Subject: 'new-well', Predicate: 'at', Target: 'valley' },
          { Subject: 'new-well', Predicate: 'sampledBy', Target: 'ben' },
        ],
      },
    });
  });

  it('leaves out what was left empty, so the value stays unknown and is not nought', () => {
    const { fragment } = adding({ title: 'Brunnen 2', depth: ' ' }) as { fragment: { Things: { Properties: object }[] } };
    expect(Object.keys(fragment.Things[0].Properties)).toEqual(['wording']);
  });

  it('keeps words under the language without its region, and under English, which every reader falls back to', () => {
    const { fragment } = adding({ title: 'Brunnen 2' }, 'valley', 'de-AT') as { fragment: { Things: { Properties: { wording: { value: string } } }[] } };
    expect(fragment.Things[0].Properties.wording.value).toBe('{"de":"Brunnen 2","en":"Brunnen 2"}');
  });

  it('is refused while the Thing it has to be related to is not chosen', () => {
    expect(adding({ title: 'Brunnen 2' }, null)).toHaveProperty('refusal');
  });
});

const CHANGES: ThingChange = { fields: FIELDS };
const correcting = (entered: Record<string, string>, changes: ThingChange = CHANGES) =>
  correctionOf({ changes, asked: ASKED, entered, thingId: 'well-1', language: 'en', index });

describe('correcting a Thing from a row', () => {
  it('sets only what was filled in', () => {
    expect(correcting({ depth: '14' })).toEqual({
      fragment: {
        Name: 'Well 1',
        Things: [{ Id: 'well-1', Name: 'Well 1', Properties: { depthMetres: { typeInfo: 'vos.Double', value: 14 } } }],
        Relationships: [],
        Retractions: [],
      },
    });
  });

  it('withdraws the Thing chosen before in the write that relates the new one', () => {
    expect(correcting({ sampler: 'ben' })).toMatchObject({
      fragment: {
        Relationships: [{ Subject: 'well-1', Predicate: 'sampledBy', Target: 'ben' }],
        Retractions: [{ Id: 'r2' }],
      },
    });
  });

  it.each([
    ['the Thing that is replaced', 'well-1', ['ada']],
    ['no Thing where none was chosen before', 'well-2', []],
  ])('states that it found %s, so the write is refused once somebody else has chosen another', (_, thingId, found) => {
    const wells = buildModelIndex(
      [thing('well-1', 'Well 1'), thing('well-2', 'Well 2')], [related('r2', 'well-1', 'sampledBy', 'ada')],
    );
    expect(correctionOf({ changes: CHANGES, asked: ASKED, entered: { sampler: 'ben' }, thingId, language: 'en', index: wells })).toMatchObject({
      fragment: { ReliedOn: { Relationships: [{ Subject: thingId, Predicate: 'sampledBy', Found: found }] } },
    });
  });

  it('withdraws nothing where the Thing held already is chosen again', () => {
    expect(correcting({ depth: '14', sampler: 'ada' })).toMatchObject({ fragment: { Relationships: [], Retractions: [] } });
  });

  it('sets the values the press itself states', () => {
    const ends: ThingChange = { sets: [{ property: '{well}.inUse', type: 'vos.Boolean', value: false }] };
    expect(correcting({}, ends)).toMatchObject({
      fragment: { Things: [{ Id: 'well-1', Properties: { inUse: { typeInfo: 'vos.Boolean', value: false } } }] },
    });
  });

  it.each([
    ['keeps the words of the other languages', 'en', 'First well', { de: 'Brunnen 1', en: 'Well 1' }, { de: 'Brunnen 1', en: 'First well' }],
    ['keeps English words of their own', 'de', 'Erster Brunnen', { de: 'Brunnen 1', en: 'Well 1' }, { de: 'Erster Brunnen', en: 'Well 1' }],
    ['corrects the English words that only repeat the corrected ones', 'de', 'Erster Brunnen', { de: 'Brunnen 1', en: 'Brunnen 1' }, { de: 'Erster Brunnen', en: 'Erster Brunnen' }],
  ])('%s', (_, language, title, held, expected) => {
    const worded = buildModelIndex(
      [{ ...thing('well-1', 'Well 1'), Properties: { wording: JSON.stringify(held) } } as unknown as VosThing], [],
    );
    const corrected = correctionOf({ changes: CHANGES, asked: ASKED, entered: { title }, thingId: 'well-1', language, index: worded });
    expect(corrected).toMatchObject({
      fragment: { Things: [{ Properties: { wording: { value: JSON.stringify(expected) } } }] },
    });
  });

  it.each([
    ['nothing was filled in', {}],
    ['the Thing held already was chosen again', { sampler: 'ada' }],
  ])('is refused where %s, so no empty change is recorded', (_, entered) => {
    expect(correcting(entered)).toHaveProperty('refusal');
  });

  it('says so in the words of the page where somebody else has changed it in the meantime', async () => {
    const reads = { changeModel: async () => 'changedMeanwhile' } as unknown as ModelReads;
    expect(await sendChange(correcting({ sampler: 'ben' }), reads)).toEqual({ error: tendrilWord('changedMeanwhile') });
  });
});
