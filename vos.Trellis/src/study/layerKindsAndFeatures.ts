import type { Geometry } from 'geojson';
import type { Row, TableColumn } from '@tendril-ui/tendril';
import type { FormOptions } from '../api/intakeApi';
import type { DrawnLayerFeature } from '../components/map/MapView';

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

const TYPES_WITH_COORDINATES = new Set(['Point', 'MultiPoint', 'LineString', 'MultiLineString', 'Polygon', 'MultiPolygon']);

export function kindsByTheme(layerKinds: readonly LayerKind[], themes: FormOptions['themes']): ThemeKinds[] {
  const declared = [...themes]
    .sort((first, second) => (first.order ?? Number.POSITIVE_INFINITY) - (second.order ?? Number.POSITIVE_INFINITY))
    .map((theme) => theme.name);
  const named = [...new Set([...declared, ...layerKinds.flatMap((kind) => kind.themes)])];
  const grouped: ThemeKinds[] = named
    .map((theme) => ({ theme, kinds: layerKinds.filter((kind) => kind.themes.includes(theme)) }))
    .filter((group) => group.kinds.length > 0);
  const unthemed = layerKinds.filter((kind) => kind.themes.length === 0);
  return unthemed.length > 0 ? [...grouped, { theme: null, kinds: unthemed }] : grouped;
}

/** The first column names each row's kind; every other column is one of its figures. */
export function featuresByKind(rows: readonly Row[], columns: readonly TableColumn[]): KindFeatures[] {
  const [kindColumn, ...figureColumns] = columns;
  if (kindColumn === undefined) return [];
  const byKind = new Map<string, LayerFeature[]>();
  for (const row of rows) {
    const kind = String(row[kindColumn.key] ?? '');
    const feature: LayerFeature = {
      id: String(row.id ?? ''),
      name: String(row.name ?? ''),
      kind,
      geometry: geometryOf(row.geometry),
      figures: figureColumns.flatMap((column) => figureOf(column, row[column.key])),
    };
    byKind.set(kind, [...(byKind.get(kind) ?? []), feature]);
  }
  return [...byKind].map(([kind, features]) => ({ kind, features }));
}

export function featuresShown(
  features: readonly KindFeatures[],
  layerKinds: readonly LayerKind[],
  hiddenKinds: ReadonlySet<string>,
  hoveredKind: string | null,
): DrawnLayerFeature[] {
  return features
    .filter((group) => !hiddenKinds.has(group.kind))
    .flatMap((group) => {
      const colour = layerKinds.find((kind) => kind.name === group.kind)?.colour ?? null;
      return group.features.flatMap((feature) =>
        feature.geometry === null ? [] : [{ geometry: feature.geometry, colour, highlighted: group.kind === hoveredKind }],
      );
    });
}

export function withKindShown(hiddenKinds: ReadonlySet<string>, kind: string, shown: boolean): ReadonlySet<string> {
  const changed = new Set(hiddenKinds);
  if (shown) changed.delete(kind);
  else changed.add(kind);
  return changed;
}

export function awaitsFigures(features: readonly KindFeatures[]): boolean {
  return features.some((group) => group.features.some((feature) => feature.figures.length === 0));
}

function figureOf(column: TableColumn, value: unknown): FeatureFigure[] {
  const held = (typeof value === 'number' && Number.isFinite(value)) || typeof value === 'boolean';
  return held ? [{ key: column.key, label: column.label, unit: column.unit ?? null, value }] : [];
}

function geometryOf(stored: unknown): Geometry | null {
  const value = typeof stored === 'string' ? parsed(stored) : stored;
  if (typeof value !== 'object' || value === null) return null;
  const { type, coordinates, geometries } = value as { type?: unknown; coordinates?: unknown; geometries?: unknown };
  if (type === 'GeometryCollection') return Array.isArray(geometries) ? (value as Geometry) : null;
  return typeof type === 'string' && TYPES_WITH_COORDINATES.has(type) && Array.isArray(coordinates) ? (value as Geometry) : null;
}

function parsed(text: string): unknown {
  try {
    return JSON.parse(text);
  } catch {
    return null;
  }
}
