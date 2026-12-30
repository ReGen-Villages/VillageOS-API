import { describe, expect, it } from 'vitest';
import type { TableColumn } from '@tendril-ui/tendril';
import {
  awaitsFigures,
  featuresByKind,
  featuresShown,
  kindsByTheme,
  withKindShown,
  type LayerKind,
} from './layerKindsAndFeatures';

const SPRING: LayerKind = { id: 'spring', name: 'spring', colour: '#2F80ED', themes: ['Water'] };
const RESERVOIR: LayerKind = { id: 'reservoir', name: 'reservoir', colour: null, themes: ['Water', 'Terrain', 'Water'] };
const TRACK: LayerKind = { id: 'track', name: 'track', colour: null, themes: [] };
const RIDGE: LayerKind = { id: 'ridge', name: 'ridge', colour: null, themes: ['Slopes'] };

const THEMES = [
  { id: 'theme-terrain', name: 'Terrain', colour: null, icon: null, order: 2 },
  { id: 'theme-water', name: 'Water', colour: null, icon: null, order: 1 },
  { id: 'theme-buildings', name: 'Buildings', colour: null, icon: null, order: 3 },
];

describe('kinds grouped by theme', () => {
  it('lists each kind once under each theme it is shown under, themes in their order', () => {
    expect(kindsByTheme([SPRING, RESERVOIR], THEMES)).toEqual([
      { theme: 'Water', kinds: [SPRING, RESERVOIR] },
      { theme: 'Terrain', kinds: [RESERVOIR] },
    ]);
  });

  it('puts a theme the form does not declare, and the kinds shown under no theme, last', () => {
    expect(kindsByTheme([TRACK, RIDGE, SPRING], THEMES)).toEqual([
      { theme: 'Water', kinds: [SPRING] },
      { theme: 'Slopes', kinds: [RIDGE] },
      { theme: null, kinds: [TRACK] },
    ]);
  });
});

const COLUMNS: TableColumn[] = [
  { key: 'kind', label: 'Kind' },
  { key: 'shareOfSitePercent', label: 'Share of the site', unit: '%' },
  { key: 'metresInside', label: 'Length inside the site', unit: 'm' },
  { key: 'crossesBorder', label: 'Crosses the border' },
];

const AREA = { type: 'Polygon', coordinates: [[[0, 0], [1, 0], [1, 1], [0, 0]]] };
const LINE = { type: 'LineString', coordinates: [[0, 0], [1, 1]] };

describe('the Location page rows grouped by kind', () => {
  it('gives each feature only the figures that hold a value, with the column label and unit', () => {
    const grouped = featuresByKind(
      [
        { id: 'a', name: 'North reservoir', kind: 'reservoir', geometry: AREA, shareOfSitePercent: 12.5, metresInside: null },
        { id: 'b', name: 'East track', kind: 'track', geometry: JSON.stringify(LINE), metresInside: 140, crossesBorder: false },
        { id: 'c', name: 'South reservoir', kind: 'reservoir', geometry: AREA },
      ],
      COLUMNS,
    );

    expect(grouped).toEqual([
      {
        kind: 'reservoir',
        features: [
          {
            id: 'a',
            name: 'North reservoir',
            kind: 'reservoir',
            geometry: AREA,
            figures: [{ key: 'shareOfSitePercent', label: 'Share of the site', unit: '%', value: 12.5 }],
          },
          { id: 'c', name: 'South reservoir', kind: 'reservoir', geometry: AREA, figures: [] },
        ],
      },
      {
        kind: 'track',
        features: [
          {
            id: 'b',
            name: 'East track',
            kind: 'track',
            geometry: LINE,
            figures: [
              { key: 'metresInside', label: 'Length inside the site', unit: 'm', value: 140 },
              { key: 'crossesBorder', label: 'Crosses the border', unit: null, value: false },
            ],
          },
        ],
      },
    ]);
  });

  it('draws no shape for a feature whose geometry is not one', () => {
    const [group] = featuresByKind([{ id: 'a', name: 'Spring', kind: 'spring', geometry: 'not a shape' }], COLUMNS);
    expect(group.features[0].geometry).toBeNull();
  });

  it('hands the map both parts of a shape that holds an area and a line', () => {
    const both = { type: 'GeometryCollection', geometries: [AREA, LINE] };
    const grouped = featuresByKind([{ id: 'a', name: 'North spring', kind: 'spring', geometry: JSON.stringify(both) }], COLUMNS);

    expect(featuresShown(grouped, [SPRING], new Set(), null)).toEqual([{ geometry: both, colour: '#2F80ED', highlighted: false }]);
  });

  it('draws no shape for a collection that holds no list of shapes', () => {
    const [group] = featuresByKind([{ id: 'a', name: 'Spring', kind: 'spring', geometry: { type: 'GeometryCollection' } }], COLUMNS);
    expect(group.features[0].geometry).toBeNull();
  });

  it("draws the features of each kind still ticked, in its kind's colour, and marks the hovered kind's", () => {
    const grouped = featuresByKind(
      [
        { id: 'a', name: 'North reservoir', kind: 'reservoir', geometry: AREA },
        { id: 'b', name: 'East track', kind: 'track', geometry: LINE },
        { id: 'c', name: 'Spring', kind: 'spring', geometry: 'not a shape' },
      ],
      COLUMNS,
    );

    expect(featuresShown(grouped, [SPRING, RESERVOIR, TRACK], withKindShown(new Set(), 'track', false), 'reservoir')).toEqual([
      { geometry: AREA, colour: null, highlighted: true },
    ]);
    expect(featuresShown(grouped, [SPRING, RESERVOIR, TRACK], withKindShown(new Set(['track']), 'track', true), null)).toEqual([
      { geometry: AREA, colour: null, highlighted: false },
      { geometry: LINE, colour: null, highlighted: false },
    ]);
  });

  it('reads again while any feature has no figure yet', () => {
    const covered = featuresByKind([{ id: 'a', name: 'A', kind: 'spring', crossesBorder: true }], COLUMNS);
    const waiting = featuresByKind([{ id: 'a', name: 'A', kind: 'spring', crossesBorder: true }, { id: 'b', name: 'B', kind: 'spring' }], COLUMNS);

    expect(awaitsFigures(covered)).toBe(false);
    expect(awaitsFigures(waiting)).toBe(true);
  });
});
