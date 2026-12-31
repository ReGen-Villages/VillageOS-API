import { describe, it, expect } from 'vitest';
import { propertiesNamedIn, verdictSentence } from './verdictSentence';

describe('verdictSentence', () => {
  it('puts the judged figure and its target into the wording the model supplied', () => {
    const sentence = verdictSentence(
      '{value} of assumed consumption — short of the {target} target',
      { value: 73, target: 100 }, 'en',
      'percentOutOf100',
    );

    expect(sentence).toBe('73% of assumed consumption — short of the 100% target');
  });

  it('formats the figure and the target the same way, so a sentence cannot mix units', () => {
    const sentence = verdictSentence('{value} against {target}', { value: 19.9, target: 14 }, 'en', 'decimal1', 'days');

    expect(sentence).toBe('19.9 days against 14.0 days');
  });

  // One wording serves a balance that was assessed and one that never was.
  it('drops a placeholder the verdict has no figure for, and the space beside it', () => {
    const sentence = verdictSentence('not assessed — no {value} was computed', { value: null, target: null }, 'en');

    expect(sentence).toBe('not assessed — no was computed');
  });

  it('leaves wording that names no figure exactly as the model wrote it', () => {
    expect(verdictSentence('not assessed', { value: null, target: null }, 'en')).toBe('not assessed');
  });

  // A missing figure must never read as a measurement of zero, and `formatNumber` would render one
  // as the dash it uses for an absent number if it were handed one.
  it('never substitutes a zero or a dash for a figure the verdict does not have', () => {
    expect(verdictSentence('{value} of consumption', { value: null, target: 100 }, 'en', 'percentOutOf100'))
      .toBe('of consumption');
  });

  it('shows a real zero as a zero', () => {
    expect(verdictSentence('{value} of consumption', { value: 0, target: 100 }, 'en', 'percentOutOf100')).toBe('0% of consumption');
  });

  it('puts each figure the wording names by its property into the sentence, in the format it names there', () => {
    const sentence = verdictSentence(
      '{panelHectares:integer} hectares of panels, {panelSharePercent} % of the array.',
      { value: null, target: null, named: { panelHectares: 10.2, panelSharePercent: 17.34 } }, 'de', 'decimal1',
    );

    expect(sentence).toBe('10 hectares of panels, 17,3 % of the array.');
  });

  it('does not give a figure named by its property the unit of the judged figure', () => {
    const sentence = verdictSentence('{value} from {springs}', { value: 9, target: null, named: { springs: 3 } }, 'en', 'integer', 'days');

    expect(sentence).toBe('9 days from 3');
  });

  it('shows a dash for a named property whose value is not known yet', () => {
    expect(verdictSentence('{springs} springs', { value: null, target: null, named: { springs: null } }, 'en')).toBe('— springs');
  });

  it('shows a named property that holds a translated wording in the reader\'s language, and in English where it has no words in it', () => {
    const named = { basin: '{"en": "the northern basin", "de": "das nördliche Becken"}' };
    const inLanguage = (language: string) => verdictSentence('No reading for {basin} yet.', { value: null, target: null, named }, language);

    expect(inLanguage('de')).toBe('No reading for das nördliche Becken yet.');
    expect(inLanguage('fr')).toBe('No reading for the northern basin yet.');
  });

  it('shows a named property that holds a plain text as it stands, whatever number format is asked', () => {
    expect(verdictSentence('Fed by {spring:integer}.', { value: null, target: null, named: { spring: 'Upper spring' } }, 'de', 'decimal1'))
      .toBe('Fed by Upper spring.');
  });

  it('leaves a name that no property has as the model wrote it, so the mistake is seen', () => {
    expect(verdictSentence('{sprngs:integer} springs', { value: null, target: null, named: {} }, 'en')).toBe('{sprngs:integer} springs');
    expect(verdictSentence('{constructor} springs', { value: null, target: null, named: {} }, 'en')).toBe('{constructor} springs');
  });
});

describe('propertiesNamedIn', () => {
  it('lists each property a wording names once, without the judged figure and its target', () => {
    expect(propertiesNamedIn('{value} of {target}: {springs:integer} springs, {litres} litres, {springs}')).toEqual(['springs', 'litres']);
  });
});
