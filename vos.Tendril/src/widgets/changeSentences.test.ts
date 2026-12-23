import i18next from 'i18next';
import { afterEach, describe, expect, it } from 'vitest';
import { TENDRIL_NAMESPACE, TENDRIL_WORDS } from '../i18n/words';
import type { InputChange, RecordChanges } from '../types/vos';
import { changeLine, changesHeading } from './changeSentences';

const compared = (comparedWith: RecordChanges['comparedWith'], changes: InputChange[] = []): RecordChanges => ({
  record: 's1', comparedWith, comparedAt: '2026-03-02T12:00:00Z', error: null, changes,
});

const flow: InputChange = {
  thing: 's1', thingName: 'North spring', property: 'flowM3PerDay', predicate: null, earlierKnown: true, earlier: 500, now: 1800,
};

describe('what changed in a record, in words', () => {
  afterEach(() => i18next.changeLanguage('en'));

  it.each([
    ['promotion', [flow], 'Changed since the promotion of Mar 2, 2026'],
    ['decision', [flow], 'Changed since the decision of Mar 2, 2026'],
    ['promotion', [], 'No input differs from the promotion of Mar 2, 2026'],
    ['decision', [], 'No input differs from the decision of Mar 2, 2026'],
  ] as const)('says whether it was compared with a promotion or a decision, and when: %s', (comparedWith, changes, expected) => {
    expect(changesHeading(compared(comparedWith, [...changes]), 'en')).toContain(expected);
  });

  it('says nothing of a record that was never decided', () => {
    expect(changesHeading({ ...compared(null), comparedAt: null }, 'en')).toBeNull();
  });

  it('writes the earlier figure before the figure now, in the reader’s language', () => {
    expect(changeLine(flow, 'en')).toBe('North spring · flowM3PerDay: 500 → 1,800');
    expect(changeLine(flow, 'de')).toBe('North spring · flowM3PerDay: 500 → 1.800');
  });

  it('points from the earlier figure to the figure now where the page is read from right to left', async () => {
    i18next.addResourceBundle('ar', TENDRIL_NAMESPACE, TENDRIL_WORDS.ar);
    await i18next.changeLanguage('ar');

    expect(changeLine(flow, 'en')).toContain('←');
  });

  it('names the Things of a choice', () => {
    const lining: InputChange = {
      ...flow, property: null, predicate: { id: 'p-lined', name: 'linedWith' }, earlier: { id: 'clay', name: 'Clay' }, now: { id: 'stone', name: 'Stone' },
    };

    expect(changeLine(lining, 'en')).toBe('North spring · linedWith: Clay → Stone');
  });

  it('tells an earlier figure the model did not keep from one that was empty', () => {
    expect(changeLine({ ...flow, earlierKnown: false, earlier: null }, 'en')).toBe('North spring · flowM3PerDay: earlier figure not known → 1,800');
    expect(changeLine({ ...flow, earlier: null }, 'en')).toBe('North spring · flowM3PerDay: none → 1,800');
  });
});
