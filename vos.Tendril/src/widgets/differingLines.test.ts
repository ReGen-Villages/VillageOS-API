import { describe, expect, it } from 'vitest';
import type { DifferingLine } from '../api/dashboardWrites';
import type { PressWrite } from './writeRequest';
import { choicesToSend, subjectOf, valueText, withChoices, type Picked } from './differingLines';

const depth: DifferingLine = {
  thing: 'p1', thingName: 'North pond', property: 'depthMetres', predicate: null, lastCopied: 3, project: 4, submission: 5,
};
const lining: DifferingLine = {
  thing: 'p1', thingName: 'North pond', property: null, predicate: { id: 'p-lined', name: 'linedWith' },
  lastCopied: null, project: { id: 'clay', name: 'Clay' }, submission: null,
};

describe('the lines a route puts to the person pressing', () => {
  it('names the Thing and the property or the predicate that differs', () => {
    expect([depth, lining].map(subjectOf)).toEqual(['North pond · depthMetres', 'North pond · linedWith']);
  });

  it('sends the figure of the side chosen, and the identifier of a Thing chosen along a predicate', () => {
    const picked: Picked = new Map([[depth, 'submission'], [lining, 'project']]);

    expect(choicesToSend([], picked)).toEqual([
      { thing: 'p1', property: 'depthMetres', predicate: null, chosen: 5 },
      { thing: 'p1', property: null, predicate: 'p-lined', chosen: 'clay' },
    ]);
  });

  it('sends nothing as the value where the side chosen holds none', () => {
    expect(choicesToSend([], new Map([[lining, 'submission']]))).toEqual([{ thing: 'p1', property: null, predicate: 'p-lined', chosen: null }]);
  });

  it('keeps the choices already sent, and replaces the one put again', () => {
    const sentBefore = choicesToSend([], new Map([[depth, 'submission'], [lining, 'project']]));
    const depthChangedAgain = { ...depth, submission: 6 };

    expect(choicesToSend(sentBefore, new Map([[depthChangedAgain, 'submission']]))).toEqual([
      { thing: 'p1', property: null, predicate: 'p-lined', chosen: 'clay' },
      { thing: 'p1', property: 'depthMetres', predicate: null, chosen: 6 },
    ]);
  });

  it('adds the choices to the post and leaves every other write as it was', () => {
    const relate: PressWrite = { write: 'relate', predicate: 'found', subjectId: 's1', predicateId: 'p-found', targetId: 'c2' };
    const post: PressWrite = { write: 'post', via: '/api/model/promote', body: { record: 'SPRING-1' } };
    const choices = choicesToSend([], new Map([[depth, 'project']]));

    expect(withChoices([post, relate], choices)).toEqual([{ ...post, body: { record: 'SPRING-1', choices } }, relate]);
    expect(withChoices([post], [])).toEqual([post]);
  });

  it('writes a figure whole in the reader’s language, a Thing by its name, and says where there is no value', () => {
    expect(valueText(1234.56789, 'de')).toBe('1.234,56789');
    expect(valueText({ id: 'clay', name: 'Clay' }, 'en')).toBe('Clay');
    expect(valueText('gravel', 'en')).toBe('gravel');
    expect(valueText(false, 'en')).toBe('false');
    expect(valueText(null, 'en')).toBe('none');
  });
});
