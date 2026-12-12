import type { PageSource } from '@tendril-ui/tendril';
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

export const SHIPPED_CREDITS: readonly ShippedCredit[] = [];

export function sourcesTheBindingsRead(pageSources: readonly PageSource[], propertyNames: readonly string[]): ListedSource[] {
  void pageSources;
  void propertyNames;
  return [];
}

export function lookupsCalled(called: readonly CalledLookup[], declared: readonly DeclaredLookup[], language: string): ListedSource[] {
  void called;
  void declared;
  void language;
  return [];
}

export function basemapsCredited(basemaps: readonly BasemapSource[]): ListedSource[] {
  void basemaps;
  return [];
}

export function withCall(called: readonly CalledLookup[], role: string, credits: readonly (string | null)[]): readonly CalledLookup[] {
  void role;
  void credits;
  return called;
}
