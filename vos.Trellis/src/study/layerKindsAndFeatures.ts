import type { Geometry } from 'geojson';
import type { Row, TableColumn } from '@tendril-ui/tendril';
import type { FormOptions } from '../api/intakeApi';

export type LayerKind = FormOptions['layerKinds'][number];

export interface ThemeKinds {
  /** Null for the kinds the model shows under no theme. */
  theme: string | null;
  kinds: LayerKind[];
}

export interface FeatureFigure {
  key: string;
  label: string;
  unit: string | null;
  value: number | boolean;
}

export interface LayerFeature {
  id: string;
  name: string;
  kind: string;
  geometry: Geometry | null;
  figures: FeatureFigure[];
}

export interface KindFeatures {
  kind: string;
  features: LayerFeature[];
}

export function kindsByTheme(layerKinds: readonly LayerKind[], themes: FormOptions['themes']): ThemeKinds[] {
  void layerKinds;
  void themes;
  return [];
}

export function featuresByKind(rows: readonly Row[], columns: readonly TableColumn[]): KindFeatures[] {
  void rows;
  void columns;
  return [];
}

export function awaitsFigures(features: readonly KindFeatures[]): boolean {
  void features;
  return false;
}
