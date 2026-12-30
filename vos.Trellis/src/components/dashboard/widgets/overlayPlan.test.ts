import { describe, it, expect } from 'vitest';

import type { Binding, BindingResult, BindingState, OverlayDrawing, OverlayMapWidget } from '@tendril-ui/tendril';
import type { DrawnClass } from '@tendril-ui/tendril';
import { overlayPlan, overlayYear, type OverlayYear } from './overlayPlan';

const classes: DrawnClass[] = [
  { label: 'Low', colour: '#111111', from: null, to: 25 },
  { label: 'Middle', colour: '#222222', from: 25, to: 32 },
  { label: 'High', colour: '#333333', from: 32, to: null },
];

const year: OverlayYear = {
  classTint: { values: [20, 22, 26, 30, 34, 38, 40, 39, 36, 31, 26, 21], classes },
  bearingLines: {
    speeds: [10, 12, 15, 20, 30, 40, 35, 25, 18, 14, 11, 9],
    bearings: [315, 315, 300, 290, 270, 225, 225, 240, 270, 300, 315, 330],
    straightAt: 30,
  },
  leaningDrops: { values: [12, 20, 8, 4, 1, 0, 0, 0, 0, 2, 6, 30], fullLeanAt: 25 },
  arcDisc: {
    values: [8, 8.5, 9, 10, 11, 11.5, 10.5, 10, 9.5, 9, 8.5, 7.5],
    startBearings: [115, 107, 94, 80, 68, 62, 65, 75, 89, 102, 112, 117],
    endBearings: [245, 253, 266, 280, 292, 298, 295, 285, 271, 258, 248, 243],
    topHeights: [43, 51, 62, 74, 83, 87, 85, 78, 66, 55, 45, 41],
  },
};

const everyDrawing: OverlayDrawing[] = ['classTint', 'bearingLines', 'leaningDrops', 'arcDisc'];

const months = Array.from({ length: 12 }, (_, at) => at + 1);

describe('the drawing plan of the overlay map for the month shown', () => {
  it('tints in the colour of the first class holding the month\'s value', () => {
    expect(overlayPlan(['classTint'], year, 1).classTint?.colour).toBe('#111111');
    expect(overlayPlan(['classTint'], year, 3).classTint?.colour).toBe('#222222');
    expect(overlayPlan(['classTint'], year, 7).classTint?.colour).toBe('#333333');
  });

  it('tints a month whose value no class holds in the first series colour', () => {
    const onlyHigh = { classTint: { ...year.classTint!, classes: [classes[2]] } };

    expect(overlayPlan(['classTint'], onlyHigh, 1).classTint?.colour).toBe('var(--series-1)');
  });

  it('draws no drops and the smallest disc in a year whose every figure is nought', () => {
    const nought = Array<number>(12).fill(0);
    const plan = overlayPlan(['leaningDrops', 'arcDisc'], { leaningDrops: { values: nought, fullLeanAt: 25 }, arcDisc: { ...year.arcDisc!, values: nought } }, 1);
    const smallest = overlayPlan(['arcDisc'], { arcDisc: { ...year.arcDisc!, values: [0, ...Array<number>(11).fill(10)] } }, 1).arcDisc!.radius;

    expect(plan.leaningDrops?.count).toBe(0);
    expect(plan.arcDisc?.radius).toBe(smallest);
  });

  it('tints least in the month with the lowest value and most in the month with the highest', () => {
    const opacities = months.map((month) => overlayPlan(['classTint'], year, month).classTint!.opacity);

    expect(opacities[0]).toBe(Math.min(...opacities));
    expect(opacities[6]).toBe(Math.max(...opacities));
    expect(opacities[0]).toBeLessThan(opacities[6]);
    expect(opacities[2]).toBeGreaterThan(opacities[0]);
    expect(opacities[2]).toBeLessThan(opacities[6]);
  });

  it('tints every month at the least strength where every month has the same value', () => {
    const flat: OverlayYear = { classTint: { values: Array(12).fill(28), classes } };
    const opacities = months.map((month) => overlayPlan(['classTint'], flat, month).classTint!.opacity);

    expect(new Set(opacities).size).toBe(1);
    expect(opacities[0]).toBe(overlayPlan(['classTint'], year, 1).classTint!.opacity);
  });

  it('draws lines along the month\'s bearing at the month\'s speed', () => {
    expect(overlayPlan(['bearingLines'], year, 6).bearingLines).toMatchObject({ bearing: 225, speed: 40 });
  });

  it('draws the lines straight at and above the declared straight speed, and wavy below it', () => {
    const at = (month: number) => overlayPlan(['bearingLines'], year, month).bearingLines!.waviness;

    expect(at(5)).toBe(0);
    expect(at(6)).toBe(0);
    expect(at(4)).toBeGreaterThan(0);
    expect(at(12)).toBeGreaterThan(at(4));
  });

  it('draws more drops in a month with a higher value, the most in the month with the highest', () => {
    const count = (month: number) => overlayPlan(['leaningDrops'], year, month).leaningDrops!.count;

    expect(count(12)).toBeGreaterThan(count(1));
    expect(count(1)).toBeGreaterThan(count(3));
    expect(count(12)).toBe(Math.max(...months.map(count)));
    expect(count(12)).toBeGreaterThan(0);
  });

  it('leans the drops with the month\'s bearing, fully at and above the declared full-lean speed', () => {
    expect(overlayPlan(['leaningDrops'], year, 5).leaningDrops).toMatchObject({ lean: 1, bearing: 270 });
    expect(overlayPlan(['leaningDrops'], year, 8).leaningDrops!.lean).toBe(1);
    expect(overlayPlan(['leaningDrops'], year, 4).leaningDrops!.lean).toBeCloseTo(20 / 25);
    expect(overlayPlan(['leaningDrops'], year, 1).leaningDrops!.lean).toBeCloseTo(10 / 25);
    expect(overlayPlan(['leaningDrops'], year, 1).leaningDrops!.bearing).toBe(315);
  });

  it.each([
    ['no bearing', { ...year.bearingLines!, bearings: Array(12).fill(null) }],
    ['no speed', { ...year.bearingLines!, speeds: Array(12).fill(null) }],
  ])('lets the drops fall straight in a month with %s', (_, bearingLines) => {
    const drops = overlayPlan(['leaningDrops'], { ...year, bearingLines }, 1).leaningDrops;

    expect(drops).toMatchObject({ lean: 0, bearing: null });
    expect(drops!.count).toBeGreaterThan(0);
  });

  it('lets the drops fall straight where the overlay map declares no lines', () => {
    expect(overlayPlan(['leaningDrops'], { leaningDrops: year.leaningDrops }, 1).leaningDrops).toMatchObject({ lean: 0, bearing: null });
  });

  it('draws the largest disc in the month with the highest value, larger with a larger value', () => {
    const radius = (month: number) => overlayPlan(['arcDisc'], year, month).arcDisc!.radius;

    expect(radius(6)).toBe(Math.max(...months.map(radius)));
    expect(radius(6)).toBeGreaterThan(radius(4));
    expect(radius(4)).toBeGreaterThan(radius(12));
  });

  it('draws the arc of the month shown, between its bearings and as high as its top', () => {
    expect(overlayPlan(['arcDisc'], year, 1).arcDisc).toMatchObject({ startBearing: 115, endBearing: 245, topHeight: 43 });
    expect(overlayPlan(['arcDisc'], year, 6).arcDisc).toMatchObject({ startBearing: 62, endBearing: 298, topHeight: 87 });
  });

  it.each([
    ['classTint', { ...year, classTint: { ...year.classTint!, values: [null, ...year.classTint!.values.slice(1)] } }],
    ['bearingLines', { ...year, bearingLines: { ...year.bearingLines!, speeds: [null, ...year.bearingLines!.speeds.slice(1)] } }],
    ['bearingLines', { ...year, bearingLines: { ...year.bearingLines!, bearings: [null, ...year.bearingLines!.bearings.slice(1)] } }],
    ['leaningDrops', { ...year, leaningDrops: { ...year.leaningDrops!, values: [null, ...year.leaningDrops!.values.slice(1)] } }],
    ['arcDisc', { ...year, arcDisc: { ...year.arcDisc!, values: [null, ...year.arcDisc!.values.slice(1)] } }],
    ['arcDisc', { ...year, arcDisc: { ...year.arcDisc!, startBearings: [null, ...year.arcDisc!.startBearings.slice(1)] } }],
    ['arcDisc', { ...year, arcDisc: { ...year.arcDisc!, endBearings: [null, ...year.arcDisc!.endBearings.slice(1)] } }],
    ['arcDisc', { ...year, arcDisc: { ...year.arcDisc!, topHeights: [null, ...year.arcDisc!.topHeights.slice(1)] } }],
  ] as [OverlayDrawing, OverlayYear][])('leaves %s out of a month with no figure for it, never drawing it as nought', (drawing, withAGap) => {
    expect(overlayPlan(everyDrawing, withAGap, 1)[drawing]).toBeUndefined();
    expect(overlayPlan(everyDrawing, withAGap, 2)[drawing]).toBeDefined();
  });

  it('draws only what the page lists', () => {
    expect(Object.keys(overlayPlan(['arcDisc'], year, 1))).toEqual(['arcDisc']);
    expect(overlayPlan([], year, 1)).toEqual({});
  });

  it('draws nothing for a listed drawing the overlay map declares no figures for', () => {
    expect(overlayPlan(everyDrawing, { arcDisc: year.arcDisc }, 1)).toEqual({ arcDisc: expect.any(Object) });
  });
});

describe('the year an overlay map reads from its answers', () => {
  const byMonth: Binding = { kind: 'history', property: 'reading', steps: [{ fold: 'monthOfYear', function: 'Average' }] };
  const answered = (value: BindingResult): BindingState => ({ loading: false, error: false, value });
  const unanswered = answered(null);
  const lowBand = { label: 'Low', colour: '#111111', to: byMonth };
  const widget: OverlayMapWidget = {
    type: 'overlayMap',
    classTint: { value: byMonth, scale: 2, classes: [lowBand] },
    bearingLines: { speed: byMonth, bearing: { rows: byMonth, monthKey: 'month', bearingKey: 'toward', wordingKey: 'wording' }, straightAt: 30 },
    leaningDrops: { value: byMonth, fullLeanAt: 25 },
  };

  it('reads each figure by month, January first, scaled where the drawing says, with a month that has no figure left empty', () => {
    const year = overlayYear(
      widget,
      {
        tint: answered([{ key: '1', value: 10 }, { key: '3', value: 20 }]),
        speed: answered([{ key: '2', value: 14 }]),
        bearing: answered([{ month: 1, toward: 315 }, { month: 2, toward: null }]),
        drops: answered([{ key: '12', value: 7 }]),
        disc: unanswered,
        arc: unanswered,
      },
      [unanswered, answered(25)],
    );

    const empty = (from: number) => Array(12 - from).fill(null);
    expect(year).toEqual({
      classTint: { values: [20, null, 40, ...empty(3)], classes: [{ label: 'Low', colour: '#111111', from: null, to: 25 }] },
      bearingLines: { speeds: [null, 14, ...empty(2)], bearings: [315, ...empty(1)], straightAt: 30 },
      leaningDrops: { values: [...empty(1), 7], fullLeanAt: 25 },
      arcDisc: undefined,
    });
  });

  it('reads the disc\'s figures by month at the disc\'s scale, and the arc\'s bearings and top height from its rows', () => {
    const arc = { rows: byMonth, monthKey: 'month', startBearingKey: 'rises', endBearingKey: 'sets', topHeightKey: 'noon' };
    const year = overlayYear(
      { type: 'overlayMap', arcDisc: { value: byMonth, scale: 3, arc } },
      {
        tint: unanswered, speed: unanswered, bearing: unanswered, drops: unanswered,
        disc: answered([{ key: '2', value: 5 }]),
        arc: answered([{ month: 2, rises: 107, sets: 253, noon: 51 }, { month: 1, rises: 115, sets: 245, noon: 43 }]),
      },
      [],
    );

    const laterMonths = Array(10).fill(null);
    expect(year.arcDisc).toEqual({
      values: [null, 15, ...laterMonths],
      startBearings: [115, 107, ...laterMonths],
      endBearings: [245, 253, ...laterMonths],
      topHeights: [43, 51, ...laterMonths],
    });
  });
});
