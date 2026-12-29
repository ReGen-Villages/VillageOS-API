import { describe, it, expect } from 'vitest';
import type { Binding, Widget } from '../types/dashboard';
import { unboundSlots } from './unboundSlots';

const bound: Binding = { kind: 'const', value: 1 };
const widget = (type: string, slots: string[] = []) =>
  ({ type, title: 't', ...Object.fromEntries(slots.map((slot) => [slot, bound])) }) as unknown as Widget;

const slotsByType: [string, string[]][] = [
  ['kpi', ['value']],
  ['heatmap', ['value']],
  ['table', ['rows']],
  ['listDetail', ['rows']],
  ['gantt', ['rows']],
  ['action', ['rows']],
  ['depthProfile', ['rows']],
  ['leaderboard', ['entities']],
  ['densityGrid', ['cells']],
  ['gridMap', ['grid']],
  ['placesMap', ['outline']],
  ['profileLine', ['profile']],
  ['raisedSurface', ['surface']],
  ['monthStrip', ['value']],
  ['polarShares', ['counts', 'cells']],
  ['pie', ['rows']],
  ['checkList', ['rows']],
  ['criteriaList', ['rows', 'judged']],
  ['rangeBar', ['months']],
  ['boxPlot', ['months']],
  ['divergingBar', ['up', 'down']],
  ['smallMultiples', ['bars', 'line']],
];

describe('the slots a widget still waits for', () => {
  it.each(slotsByType)('are every slot of a %s given none', (type, slots) => {
    expect(unboundSlots(widget(type))).toEqual(slots);
  });

  it.each(slotsByType)('are none for a %s given each', (type, slots) => {
    expect(unboundSlots(widget(type, slots))).toEqual([]);
  });

  it.each(slotsByType.filter(([, slots]) => slots.length > 1))('are only the second for a %s given the first', (type, slots) => {
    expect(unboundSlots(widget(type, slots.slice(0, 1)))).toEqual(slots.slice(1));
  });

  it('are only the rows of a rose whose rows hold the shares, because it counts nothing', () => {
    const rose = { type: 'polarShares', shareKey: 'percent' } as unknown as Widget;

    expect(unboundSlots(rose)).toEqual(['cells']);
    expect(unboundSlots({ ...rose, cells: bound } as unknown as Widget)).toEqual([]);
  });

  describe.each(['columns', 'historyTable'] as const)('of a %s widget', (type) => {
    it.each([
      ['no parts', []],
      ['a part bound to nothing', [{ label: 'Rain', value: bound }, { label: 'Snow' }]],
    ])('are its series with %s', (_, series) => {
      expect(unboundSlots({ type, series } as unknown as Widget)).toEqual(['series']);
    });

    it('are none with every part bound', () => {
      expect(unboundSlots({ type, series: [{ label: 'Rain', value: bound }] })).toEqual([]);
    });
  });

  it('are none for a form, which is given no slot', () => {
    expect(unboundSlots(widget('form'))).toEqual([]);
  });
});
