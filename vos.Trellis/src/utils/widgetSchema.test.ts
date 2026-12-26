import { describe, it, expect } from 'vitest';
import { en } from '../i18n/locales/en';
import { BINDING_KINDS } from '@tendril-ui/tendril';
import { WIDGET_KINDS } from './gridLayout';
import {
  BINDING_FIELD_KEYS,
  BINDING_SCHEMAS,
  COLUMN_FIELDS,
  WIDGET_FIELD_KEYS,
  WIDGET_SCHEMAS,
  kindsForShape,
  type FieldSpecification,
} from './widgetSchema';

function keysOf(fields: FieldSpecification[]): string[] {
  return fields.map((field) => field.key);
}

describe('the widget schemas', () => {
  it('cover every kind the palette offers, each starting with its title', () => {
    for (const kind of WIDGET_KINDS) {
      expect(WIDGET_SCHEMAS[kind], kind).toBeDefined();
      expect(keysOf(WIDGET_SCHEMAS[kind])[0], kind).toBe('title');
    }
  });

  it('name a binding slot for what each widget draws', () => {
    const slot = (kind: keyof typeof WIDGET_SCHEMAS, key: string) => WIDGET_SCHEMAS[kind].find((field) => field.key === key);
    expect(slot('kpi', 'value')).toMatchObject({ kind: 'binding', shape: 'number' });
    expect(slot('table', 'rows')).toMatchObject({ kind: 'binding', shape: 'rows' });
    expect(slot('leaderboard', 'entities')).toMatchObject({ kind: 'binding', shape: 'rows' });
    expect(slot('rangeBar', 'months')).toMatchObject({ kind: 'group' });
    expect(slot('divergingBar', 'up')).toMatchObject({ kind: 'group' });
  });

  it('let an action list cap its rows the way a table does', () => {
    expect(WIDGET_SCHEMAS.action.find((field) => field.key === 'visibleRows')).toMatchObject({ kind: 'number' });
  });

  it('have English words for every key at every depth', () => {
    for (const key of WIDGET_FIELD_KEYS) expect(en.design.widgetField, key).toHaveProperty(key);
    for (const key of BINDING_FIELD_KEYS) expect(en.design.bindingField, key).toHaveProperty(key);
  });
});

describe('a history binding step', () => {
  it('offers the count at or above a threshold', () => {
    const steps = BINDING_SCHEMAS.history.find((field) => field.key === 'steps');
    const fn = steps?.kind === 'list' ? steps.of.find((field) => field.key === 'function') : undefined;

    expect(fn?.kind === 'choice' ? fn.options : []).toEqual(expect.arrayContaining(['CountAbove', 'CountAtOrAbove']));
  });
});

describe('the binding schemas', () => {
  it('cover every kind the resolver answers, with words for the kind and what it costs', () => {
    expect(BINDING_KINDS.length).toBeGreaterThan(10);
    for (const kind of BINDING_KINDS) {
      expect(BINDING_SCHEMAS[kind], kind).toBeDefined();
      expect(en.design.bindingKind, kind).toHaveProperty(kind);
      expect(en.design.bindingCost, kind).toHaveProperty(kind);
    }
  });

  it('offer the kinds that fit a slot first and keep every kind reachable', () => {
    const forNumber = kindsForShape('number');
    expect(forNumber.slice(0, 2)).toEqual(['const', 'stateCount']);
    expect(forNumber).toHaveLength(BINDING_KINDS.length);
    expect(kindsForShape('rows')[0]).toBe('stateList');
    expect(kindsForShape('series')).toContain('history');
  });
});

describe('what the designer offers for a chart over calendar years, a scaled line, bands and columns', () => {
  const keysIn = (field: FieldSpecification | undefined) => (field?.kind === 'list' ? keysOf(field.of) : []);

  it('offers a thing list the walk from the page\'s scope that related offers', () => {
    expect(BINDING_SCHEMAS.thingList.find((field) => field.key === 'via')).toEqual(BINDING_SCHEMAS.related.find((field) => field.key === 'via'));
    expect(keysOf(BINDING_SCHEMAS.thingList)).toContain('via');
  });

  it('offers a history binding its calendar window beside its trailing one', () => {
    expect(keysOf(BINDING_SCHEMAS.history)).toEqual(expect.arrayContaining(['windowSeconds', 'calendarYears', 'minimumDaysPerYear']));
    expect(BINDING_SCHEMAS.history.find((field) => field.key === 'calendarYears')).toMatchObject({ kind: 'number' });
    expect(BINDING_SCHEMAS.history.find((field) => field.key === 'minimumDaysPerYear')).toMatchObject({ kind: 'number' });
  });

  it('offers each step of a history binding the fewest readings a group needs', () => {
    const steps = BINDING_SCHEMAS.history.find((field) => field.key === 'steps');

    expect(steps?.kind === 'list' && steps.of.find((field) => field.key === 'minimumCount')).toMatchObject({ kind: 'number' });
  });

  it('offers a table of history questions its columns, each with a format and a unit of its own', () => {
    expect(keysOf(WIDGET_SCHEMAS.historyTable)).toEqual(['title', 'hint', 'series']);
    expect(keysIn(WIDGET_SCHEMAS.historyTable.find((field) => field.key === 'series'))).toEqual(['label', 'value', 'format', 'unit']);
  });

  it('offers each line of a line chart a scale, and the chart its bands', () => {
    const series = WIDGET_SCHEMAS.lineSeries.find((field) => field.key === 'series');
    const bands = WIDGET_SCHEMAS.lineSeries.find((field) => field.key === 'bands');

    expect(keysIn(series)).toEqual(['label', 'value', 'scale']);
    expect(keysIn(bands)).toEqual(keysIn(WIDGET_SCHEMAS.rangeBar.find((field) => field.key === 'bands')));
    expect(keysIn(bands).length).toBeGreaterThan(0);
  });

  it('offers a columns chart its list of parts, its format and its unit, and no axis ends', () => {
    expect(keysOf(WIDGET_SCHEMAS.columns)).toEqual(['title', 'hint', 'series', 'format', 'unit']);
    expect(keysIn(WIDGET_SCHEMAS.columns.find((field) => field.key === 'series'))).toEqual(['label', 'value', 'colour']);
  });

  const groupKeys = (fields: FieldSpecification[], key: string) => {
    const group = fields.find((field) => field.key === key);
    return group?.kind === 'group' ? keysOf(group.of) : [];
  };

  it('offers a grid map a second grid over the first and a marked point', () => {
    expect(groupKeys(WIDGET_SCHEMAS.gridMap, 'over')).toEqual(['grid', 'atLeast', 'label', 'colour']);
    expect(groupKeys(WIDGET_SCHEMAS.gridMap, 'point')).toEqual(['latitude', 'longitude', 'label']);
  });

  it('offers a heatmap\'s sun and an overlay map\'s arc the month rows they read', () => {
    const arcDisc = WIDGET_SCHEMAS.overlayMap.find((field) => field.key === 'arcDisc');

    expect(groupKeys(WIDGET_SCHEMAS.heatmap, 'sun')).toEqual(['rows', 'monthKey', 'sunriseKey', 'sunsetKey']);
    expect(groupKeys(arcDisc?.kind === 'group' ? arcDisc.of : [], 'arc'))
      .toEqual(['rows', 'monthKey', 'startBearingKey', 'endBearingKey', 'topHeightKey']);
  });

  it('offers a table column, a list-and-detail label and a depth profile the row key holding their words (Test Cases 9635, 9636, 9637)', () => {
    const label = WIDGET_SCHEMAS.listDetail?.find((field) => field.key === 'label');
    const offered = [COLUMN_FIELDS, label?.kind === 'group' ? label.of : [], WIDGET_SCHEMAS.depthProfile ?? []]
      .map((fields) => fields.find((field) => field.key === 'wordingKey'));

    for (const wordingKey of offered) expect(wordingKey).toMatchObject({ kind: 'text', offers: 'rowKey' });
  });

  it('offers a table column the words and the colours of each name its cells hold (Bugs 10587, 10588)', () => {
    for (const key of ['reads', 'tones']) expect(COLUMN_FIELDS.find((field) => field.key === key)).toMatchObject({ kind: 'json' });
  });

  it('offers an action list the words of each name its shown cells hold (Bug 10587)', () => {
    expect(WIDGET_SCHEMAS.action.find((field) => field.key === 'reads')).toMatchObject({ kind: 'json' });
  });
});

describe('what the designer offers as a number format', () => {
  it('offers the latitude, the longitude and the offset from UTC wherever it offers a format', () => {
    const offered = [WIDGET_SCHEMAS.kpi, WIDGET_SCHEMAS.columns, COLUMN_FIELDS]
      .map((fields) => fields.find((field) => field.key === 'format'));

    for (const format of offered) {
      expect(format).toMatchObject({ kind: 'choice' });
      expect((format as { options: readonly string[] }).options).toEqual(expect.arrayContaining(['latitude', 'longitude', 'utcOffset']));
    }
  });
});
