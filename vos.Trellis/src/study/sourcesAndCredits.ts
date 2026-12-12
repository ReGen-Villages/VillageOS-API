import {
  specificationBindings,
  wordsInLanguage,
  type Binding,
  type DashboardSpecification,
  type PageSource,
} from '@tendril-ui/tendril';
import type { DeclaredLookup } from '../api/intakeApi';
import type { BasemapSource } from '../types/basemap';

export interface ListedLicence {
  name: string;
  creditLine: string | null;
  termsAddress: string | null;
  commercialUseAllowed: boolean | null;
  creditRequired: boolean | null;
}

export interface ListedSource {
  name: string;
  credits: string[];
  licences: ListedLicence[];
}

export interface CalledLookup {
  role: string;
  credits: string[];
}

export interface ShippedCredit {
  name: string;
  licence: string;
}

export const SHIPPED_CREDITS: readonly ShippedCredit[] = [
  { name: 'React', licence: 'MIT' },
  { name: 'MapLibre GL JS', licence: 'BSD-3-Clause' },
  { name: 'i18next', licence: 'MIT' },
  { name: 'react-i18next', licence: 'MIT' },
  { name: 'Lucide', licence: 'ISC' },
  { name: 'Zustand', licence: 'MIT' },
  { name: 'Tailwind CSS', licence: 'MIT' },
];

export function propertiesReadBy(specification: DashboardSpecification): string[] {
  return [...new Set(specificationBindings(specification).flatMap(propertiesOf))];
}

function propertiesOf(binding: Binding): string[] {
  if (binding.kind === 'property') return [binding.property];
  if (binding.kind === 'history') return [binding.property, ...(binding.pairedWith ? [binding.pairedWith.property] : [])];
  return [];
}

export function sourcesTheBindingsRead(pageSources: readonly PageSource[], propertyNames: readonly string[]): ListedSource[] {
  return pageSources
    .filter((source) => source.propertyNames.some((name) => propertyNames.includes(name)))
    .map((source) => ({ name: source.name, credits: source.credits, licences: source.licences }));
}

export function lookupsCalled(called: readonly CalledLookup[], declared: readonly DeclaredLookup[], language: string): ListedSource[] {
  return called.flatMap((call) =>
    declared
      .filter((lookup) => lookup.role === call.role)
      .map((lookup) => ({
        name: lookup.name,
        credits: call.credits,
        licences: lookup.licences.map((licence) => ({
          name: wordsInLanguage(licence.wordingByLanguage, language) ?? licence.name,
          creditLine: licence.creditLine,
          termsAddress: licence.termsAddress,
          commercialUseAllowed: licence.commercialUseAllowed,
          creditRequired: licence.creditRequired,
        })),
      })),
  );
}

export function basemapsCredited(basemaps: readonly BasemapSource[]): ListedSource[] {
  const listed = new Map<string, ListedSource>();
  for (const basemap of basemaps) {
    const credited = listed.get(basemap.name) ?? { name: basemap.name, credits: [], licences: [] };
    if (basemap.attribution && !credited.credits.includes(basemap.attribution)) credited.credits.push(basemap.attribution);
    listed.set(basemap.name, credited);
  }
  return [...listed.values()];
}

export function withCall(called: readonly CalledLookup[], role: string, credits: readonly (string | null)[]): readonly CalledLookup[] {
  const earlier = called.find((call) => call.role === role);
  const added = credits.filter((credit): credit is string => !!credit && !earlier?.credits.includes(credit));
  const fresh = [...new Set(added)];
  if (earlier === undefined) return [...called, { role, credits: fresh }];
  if (fresh.length === 0) return called;
  return called.map((call) => (call === earlier ? { role, credits: [...earlier.credits, ...fresh] } : call));
}
