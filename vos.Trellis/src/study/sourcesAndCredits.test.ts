import { describe, expect, it } from 'vitest';
import type { DashboardSpecification, PageSource } from '@tendril-ui/tendril';
import type { DeclaredLicence, DeclaredLookup } from '../api/intakeApi';
import type { BasemapSource } from '../types/basemap';
import {
  basemapsCredited,
  lookupsCalled,
  propertiesReadBy,
  SHIPPED_CREDITS,
  sourcesTheBindingsRead,
  withCall,
} from './sourcesAndCredits';

const OPEN_LICENCE = {
  name: 'Open licence',
  creditLine: '© Rainfall archive',
  termsAddress: 'https://licence.example/terms',
  commercialUseAllowed: true,
  creditRequired: true,
};

const RAINFALL: PageSource = {
  name: 'Rainfall archive',
  credits: ['© Rainfall archive'],
  resolved: true,
  propertyNames: ['rainfallMillimetres'],
  licences: [OPEN_LICENCE],
};
const SOILS: PageSource = { name: 'Soil survey', credits: [], resolved: true, propertyNames: ['soilDepthMetres'], licences: [] };

describe('the properties a page reads', () => {
  it("names each property its widgets' bindings and its tiles' readings read, once", () => {
    const specification = {
      title: 'Site data',
      sections: [
        {
          widgets: [
            { type: 'kpi', title: 'Rain', value: { kind: 'property', thing: '$scope', property: 'rainfallMillimetres' } },
            {
              type: 'kpi',
              title: 'Flow',
              value: { kind: 'history', thing: '$scope', property: 'flowLitres', steps: [], pairedWith: { property: 'levelMetres' } },
            },
            {
              type: 'kpi',
              title: 'Rain per area',
              value: {
                kind: 'ratio',
                numerator: { kind: 'property', thing: '$scope', property: 'rainfallMillimetres' },
                denominator: { kind: 'property', thing: '$scope', property: 'areaSquareMetres' },
              },
            },
          ],
          card: { reading: { kind: 'property', thing: '$scope', property: 'rainfallMillimetres' } },
        },
      ],
    } as unknown as DashboardSpecification;

    expect(propertiesReadBy(specification).sort()).toEqual(['areaSquareMetres', 'flowLitres', 'levelMetres', 'rainfallMillimetres']);
  });
});

describe('the sources a page lists', () => {
  it('lists only the sources whose properties the page reads, each with its licences', () => {
    expect(sourcesTheBindingsRead([RAINFALL, SOILS], ['rainfallMillimetres', 'slopePercent'])).toEqual([
      { name: 'Rainfall archive', credits: ['© Rainfall archive'], licences: [OPEN_LICENCE] },
    ]);
  });
});

const GAZETTEER_LICENCE: DeclaredLicence = {
  id: 'gazetteer-licence',
  name: 'gazetteerLicence',
  wordingByLanguage: { en: 'Gazetteer licence', nl: 'Licentie van het register' },
  creditLine: '© Gazetteer contributors',
  termsAddress: null,
  commercialUseAllowed: null,
  creditRequired: true,
};
const DECLARED: DeclaredLookup[] = [
  { role: 'place-search-role', id: 'gazetteer', name: 'Gazetteer', licences: [GAZETTEER_LICENCE] },
  { role: 'border-elevation-role', id: 'elevation', name: 'Elevation model', licences: [] },
  { role: 'plots-role', id: 'plots', name: 'Plot register', licences: [] },
];

describe('the lookups a page lists', () => {
  it('lists each lookup the page called once, with the credits its route answered and its licences in the page language', () => {
    let called = withCall([], 'place-search-role', ['© Gazetteer']);
    called = withCall(called, 'border-elevation-role', [null]);
    called = withCall(called, 'place-search-role', ['© Gazetteer', '© Gazetteer mirror', '']);

    expect(lookupsCalled(called, DECLARED, 'nl')).toEqual([
      {
        name: 'Gazetteer',
        credits: ['© Gazetteer', '© Gazetteer mirror'],
        licences: [
          {
            name: 'Licentie van het register',
            creditLine: '© Gazetteer contributors',
            termsAddress: null,
            commercialUseAllowed: null,
            creditRequired: true,
          },
        ],
      },
      { name: 'Elevation model', credits: [], licences: [] },
    ]);
  });

  it('names a licence the model words in no language by its own name', () => {
    const called = withCall([], 'place-search-role', []);
    const unworded = [{ ...DECLARED[0], licences: [{ ...GAZETTEER_LICENCE, wordingByLanguage: {} }] }];
    expect(lookupsCalled(called, unworded, 'nl')[0].licences[0].name).toBe('gazetteerLicence');
  });

  it('keeps the same list when a call adds nothing new', () => {
    const called = withCall([], 'plots-role', ['© Plot register']);
    expect(withCall(called, 'plots-role', ['© Plot register'])).toBe(called);
  });
});

describe('the basemaps a page lists', () => {
  it('lists each basemap once with the credit the form route answers', () => {
    const streets = { id: 'streets', name: 'Streets', attribution: '© Street map', kind: 'raster', tileUrl: 'x', maximumZoom: 19 } as BasemapSource;
    const again = { ...streets, id: 'streets-2' } as BasemapSource;

    expect(basemapsCredited([streets, again])).toEqual([{ name: 'Streets', credits: ['© Street map'], licences: [] }]);
  });
});

describe('the libraries the console ships', () => {
  it('names each with its licence', () => {
    expect(SHIPPED_CREDITS.map((credit) => credit.name)).toContain('MapLibre GL JS');
    expect(SHIPPED_CREDITS.every((credit) => credit.licence.length > 0)).toBe(true);
  });
});
