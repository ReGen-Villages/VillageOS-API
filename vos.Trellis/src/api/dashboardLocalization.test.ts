import { describe, it, expect } from 'vitest';
import { localizeSpecification, displayStringsOf } from './dashboardLocalization';
import type {
  Binding,
  BoxPlotWidget,
  DashboardSpecification,
  DepthProfileWidget,
  FunnelWidget,
  GridMapWidget,
  PlacesMapWidget,
  ProfileLineWidget,
  RaisedSurfaceWidget,
  PolarSharesWidget,
  KpiWidget,
  LeaderboardWidget,
  TableWidget,
  VerdictWidget,
  RangeBarWidget,
  LineSeriesWidget,
  ColumnsWidget,
  HeatmapWidget,
  HistoryTableWidget,
  StackedSharesWidget,
  DivergingBarWidget,
  SmallMultiplesWidget,
  ActionWidget,
  FormWidget,
  InputsWidget,
  MonthStripWidget,
  OverlayMapWidget,
  PieWidget,
  Widget,
} from '@tendril-ui/tendril';

/** Every widget type and a detail card. The exceptions section title is left untranslated to show fallback
 *  for one string, and the state name "Overflowing" is also a KPI unit, to show a binding value matching a
 *  translation is never rewritten. */
function fixture(): DashboardSpecification {
  return {
    title: 'Village Operations',
    subtitle: 'Live view',
    compare: { label: 'site', archetype: 'Site' },
    sections: [
      {
        title: 'Yield',
        hint: 'last hour',
        widgets: [
          {
            type: 'kpi',
            title: 'Overflow logged',
            value: { kind: 'stateCount', state: 'Overflowing' },
            unit: 'Overflowing',
            targetLabel: 'goal',
            footnote: 'since midnight',
          } satisfies KpiWidget,
          {
            type: 'funnel',
            title: 'Filling',
            hint: 'by stage',
            searchNoun: 'reservoirs',
            stages: [{ label: 'Filled', sublabel: 'ready to draw', count: { kind: 'const', value: 1 } }],
            drillColumns: [{ key: 'name', label: 'Reservoir' }],
          } satisfies FunnelWidget,
          {
            type: 'table',
            title: 'Backlog',
            hint: 'oldest first',
            columns: [{ key: 'name', label: 'Reservoir' }, { key: 'age', label: 'Age', unit: 'weeks' }],
            rows: { kind: 'stateList', state: 'Open' },
          } satisfies TableWidget,
          {
            type: 'bullet',
            title: 'Targets',
            rows: [{ label: 'Fill rate', value: { kind: 'const', value: 0.9 } }],
          },
          {
            type: 'leaderboard',
            title: 'Sites',
            entities: { kind: 'compareEntities', properties: ['yield'] },
            metrics: [{ key: 'yield', label: 'Yield' }],
          } satisfies LeaderboardWidget,
          {
            type: 'gantt',
            title: 'Schedule',
            rows: { kind: 'const', value: 0 },
            ticks: ['Morning', 'Afternoon'],
          },
        ],
      },
      {
        title: 'Exceptions',
        widgets: [
          {
            type: 'exceptionBar',
            title: 'Problems',
            note: 'needs attention',
            buckets: [{ label: 'Late', value: { kind: 'const', value: 2 }, severity: 'warning' }],
          },
        ],
      },
    ],
    detail: {
      propertyGroups: [{ label: 'Details', keys: ['status'] }],
      relations: [{ predicate: 'has', label: 'Tasks', relations: [{ predicate: 'for', label: 'Resource' }] }],
    },
    translations: {
      es: {
        'Village Operations': 'Operaciones del pueblo',
        'Live view': 'Vista en vivo',
        site: 'sitio',
        Yield: 'Rendimiento',
        'last hour': 'última hora',
        'Overflow logged': 'Desbordamiento registrado',
        goal: 'objetivo',
        'since midnight': 'desde medianoche',
        Filling: 'Llenado',
        'by stage': 'por etapa',
        reservoirs: 'embalses',
        Filled: 'Lleno',
        'ready to draw': 'listo para extraer',
        Reservoir: 'Embalse',
        Backlog: 'Pendientes',
        'oldest first': 'más antiguos primero',
        Age: 'Antigüedad',
        weeks: 'semanas',
        Targets: 'Objetivos',
        'Fill rate': 'Tasa de ocupación',
        Sites: 'Sitios',
        Schedule: 'Horario',
        Morning: 'Mañana',
        Afternoon: 'Tarde',
        Problems: 'Problemas',
        'needs attention': 'requiere atención',
        Late: 'Retrasado',
        Details: 'Detalles',
        Tasks: 'Tareas',
        Resource: 'Recurso',
        // "Yield" (metric label) shares the section-title translation above.
        // "Overflowing" is intentionally absent: it is a state name / binding value,
        // never a translatable label.
      },
    },
  };
}

describe('localizeSpecification', () => {
  it('renders display strings in the active locale', () => {
    const specification = localizeSpecification(fixture(), 'es');
    expect(specification.title).toBe('Operaciones del pueblo');
    expect(specification.subtitle).toBe('Vista en vivo');
    expect(specification.compare?.label).toBe('sitio');

    const [yieldSection, exceptions] = specification.sections;
    expect(yieldSection.title).toBe('Rendimiento');
    expect(yieldSection.hint).toBe('última hora');

    const kpi = yieldSection.widgets[0] as KpiWidget;
    expect(kpi.title).toBe('Desbordamiento registrado');
    expect(kpi.targetLabel).toBe('objetivo');
    expect(kpi.footnote).toBe('desde medianoche');

    const funnel = yieldSection.widgets[1] as FunnelWidget;
    expect(funnel.title).toBe('Llenado');
    expect(funnel.searchNoun).toBe('embalses');
    expect(funnel.stages[0].label).toBe('Lleno');
    expect(funnel.stages[0].sublabel).toBe('listo para extraer');
    expect(funnel.drillColumns?.[0].label).toBe('Embalse');

    const table = yieldSection.widgets[2] as TableWidget;
    expect(table.columns.map((c) => c.label)).toEqual(['Embalse', 'Antigüedad']);
    expect(table.columns.map((c) => c.unit)).toEqual([undefined, 'semanas']);

    const leaderboard = yieldSection.widgets[4] as LeaderboardWidget;
    expect(leaderboard.metrics[0].label).toBe('Rendimiento');

    expect(exceptions.widgets[0].title).toBe('Problemas');
    expect(specification.detail?.propertyGroups?.[0].label).toBe('Detalles');
    expect(specification.detail?.relations?.[0].label).toBe('Tareas');
    expect(specification.detail?.relations?.[0].relations?.[0].label).toBe('Recurso');
  });

  it('never translates binding values or model-vocabulary keys', () => {
    const specification = localizeSpecification(fixture(), 'es');
    const kpi = specification.sections[0].widgets[0] as KpiWidget;
    // The state name stays "Overflowing" even though the KPI unit "Overflowing" was translatable.
    expect(kpi.value).toEqual({ kind: 'stateCount', state: 'Overflowing' });
    const table = specification.sections[0].widgets[2] as TableWidget;
    expect(table.columns.map((c) => c.key)).toEqual(['name', 'age']);
    expect(specification.detail?.relations?.[0].predicate).toBe('has');
  });

  it('falls back to the base text when the active locale is absent', () => {
    const specification = localizeSpecification(fixture(), 'de');
    expect(specification.title).toBe('Village Operations');
    expect(specification.sections[0].title).toBe('Yield');
  });

  it('falls back to the base text for a key missing within a present locale', () => {
    const specification = localizeSpecification(fixture(), 'es');
    expect(specification.sections[1].title).toBe('Exceptions');
  });

  it('reads a language-level block for a regional locale', () => {
    const specification = localizeSpecification(fixture(), 'es-MX');
    expect(specification.title).toBe('Operaciones del pueblo');
    expect(specification.sections[0].title).toBe('Rendimiento');
  });

  it('lets a regional block override single words without restating the language block', () => {
    const base = fixture();
    base.translations!['es-MX'] = { 'Village Operations': 'Operaciones del pueblito' };
    const specification = localizeSpecification(base, 'es-MX');
    expect(specification.title).toBe('Operaciones del pueblito');
    expect(specification.sections[0].title).toBe('Rendimiento');
  });

  it('returns a specification with no translations block unchanged (no regression)', () => {
    const base = fixture();
    delete base.translations;
    const specification = localizeSpecification(base, 'es');
    expect(specification).toBe(base);
  });
});

// The verdict wording is display text kept on a binding, so it is translated where other binding values are not.
describe('localizeSpecification over a verdict widget', () => {
  function verdictSpecification(): DashboardSpecification {
    return {
      title: 'Analysis',
      sections: [
        {
          widgets: [
            {
              type: 'verdict',
              title: 'Balances',
              hint: 'as judged',
              rows: [
                {
                  label: 'Energy',
                  unit: 'days',
                  verdicts: {
                    kind: 'verdict',
                    states: [
                      {
                        state: 'EnergyShortOfTarget',
                        reads: 'short of the {target} target',
                        levers: { raise: 'more {term}', lower: 'less {term}' },
                      },
                      { state: 'EnergyNotAssessed', reads: 'not assessed' },
                    ],
                  },
                },
              ],
            } satisfies VerdictWidget,
          ],
        },
      ],
      translations: {
        es: {
          Balances: 'Balances energéticos',
          'as judged': 'según se juzga',
          Energy: 'Energía',
          days: 'días',
          'short of the {target} target': 'por debajo del objetivo de {target}',
          'more {term}': 'más {term}',
          'less {term}': 'menos {term}',
          EnergyShortOfTarget: 'NUNCA',
        },
      },
    };
  }

  const localized = localizeSpecification(verdictSpecification(), 'es').sections[0].widgets[0] as VerdictWidget;
  const binding = localized.rows[0].verdicts as Extract<Binding, { kind: 'verdict' }>;

  it('translates the wording each verdict reads as', () => {
    expect(binding.states[0].reads).toBe('por debajo del objetivo de {target}');
  });

  it('leaves the placeholders in place for the figures to fill', () => {
    expect(binding.states[0].reads).toContain('{target}');
  });

  it('falls back to the base wording a locale does not carry', () => {
    expect(binding.states[1].reads).toBe('not assessed');
  });

  // A state name is model vocabulary the platform resolves against, never display text.
  it('never rewrites the state name, even when a translation entry matches it', () => {
    expect(binding.states[0].state).toBe('EnergyShortOfTarget');
  });

  // The lever wording is display text the way `reads` is; the `{term}` placeholder stays for the
  // model's own property name, which is never translated.
  it('translates the lever wording a state declares, keeping its placeholder', () => {
    expect(binding.states[0].levers).toEqual({ raise: 'más {term}', lower: 'menos {term}' });
  });

  it('translates the widget and row labels around it', () => {
    expect(localized.title).toBe('Balances energéticos');
    expect(localized.hint).toBe('según se juzga');
    expect(localized.rows[0].label).toBe('Energía');
    expect(localized.rows[0].unit).toBe('días');
  });
});

describe('localizeSpecification over an origin binding', () => {
  const localized = localizeSpecification({
    title: 'Analysis',
    sections: [
      {
        widgets: [
          {
            type: 'kpi',
            title: 'Rainfall',
            value: { kind: 'property', thing: '$scope', property: 'rainfallMillimetresPerYear' },
            origin: {
              kind: 'origin',
              property: 'rainfallMillimetresPerYear',
              reads: {
                measured: 'resolved {resolvedAt} from {source}',
                unknown: 'origin not recorded',
              },
            },
          } satisfies KpiWidget,
        ],
      },
    ],
    translations: {
      es: {
        Rainfall: 'Lluvia',
        'resolved {resolvedAt} from {source}': 'obtenido el {resolvedAt} de {source}',
        rainfallMillimetresPerYear: 'NUNCA',
        measured: 'NUNCA',
      },
    },
  }, 'es').sections[0].widgets[0] as KpiWidget;
  const binding = localized.origin as Extract<Binding, { kind: 'origin' }>;

  it('translates the wording each origin reads as, placeholders intact', () => {
    expect(binding.reads.measured).toBe('obtenido el {resolvedAt} de {source}');
  });

  it('falls back to the base wording a locale does not carry', () => {
    expect(binding.reads.unknown).toBe('origin not recorded');
  });

  // The origin names and the property are what the model is read by, never display text.
  it('never rewrites the origin the wording is keyed by, nor the property it reads', () => {
    expect(Object.keys(binding.reads)).toEqual(['measured', 'unknown']);
    expect(binding.property).toBe('rainfallMillimetresPerYear');
  });
});

describe('localizeSpecification over a boxPlot widget', () => {
  const one = { kind: 'const', value: 1 } as const;
  const specification: DashboardSpecification = {
    title: 'Analysis',
    sections: [{ widgets: [{
              type: 'boxPlot',
              title: 'Wet bulb',
              hint: 'by month',
              unit: 'degrees',
              months: { whiskerLow: one, boxLow: one, median: one, boxHigh: one, whiskerHigh: one },
              bands: [{ label: 'Danger', colour: '#f00' }],
            } satisfies BoxPlotWidget] }],
    translations: { es: { 'Wet bulb': 'Bulbo húmedo', 'by month': 'por mes', 'degrees': 'grados', 'Danger': 'Peligro' } },
  };
  const localized = localizeSpecification(specification, 'es').sections[0].widgets[0] as BoxPlotWidget;

  it('translates the wording the widget shows', () => {
    expect(localized.title).toBe('Bulbo húmedo');
    expect(localized.hint).toBe('por mes');
    expect(localized.unit).toBe('grados');
    expect(localized.bands?.[0].label).toBe('Peligro');
  });
});

describe('localizeSpecification over a pie widget', () => {
  it('translates the title, the hint and the unit, and keeps the row keys it reads', () => {
    const pie: PieWidget = {
      type: 'pie', title: 'The land', hint: 'by use', unit: 'acres', rows: { kind: 'const', value: 1 },
      shareKey: 'percent', labelKey: 'name', colourKey: 'colour',
    };
    const specification: DashboardSpecification = {
      title: 'Analysis',
      sections: [{ widgets: [pie] }],
      translations: { es: { 'The land': 'El terreno', 'by use': 'por uso', acres: 'acres (es)', percent: 'por ciento' } },
    };

    expect(localizeSpecification(specification, 'es').sections[0].widgets[0]).toEqual({
      ...pie, title: 'El terreno', hint: 'por uso', unit: 'acres (es)',
    });
  });
});

describe('localizeSpecification over an inputs widget', () => {
  it('translates the words the page gives its fields, and keeps the properties and predicates they name', () => {
    const inputs: InputsWidget = {
      type: 'inputs', title: 'Water', hint: 'in use',
      fields: [
        { property: 'depth', estimateLabel: 'Use the estimate' },
        { property: 'rain', readOnly: true },
        { predicate: 'stores', label: 'Storage', choicesFrom: { kind: 'thingList', archetype: 'Water' } },
      ],
    };
    const specification: DashboardSpecification = {
      title: 'Analysis',
      sections: [{ widgets: [inputs] }],
      translations: {
        es: { Water: 'Agua', 'in use': 'en uso', 'Use the estimate': 'Usar la estimación', Storage: 'Depósito', depth: 'no', stores: 'no' },
      },
    };

    expect(localizeSpecification(specification, 'es').sections[0].widgets[0]).toEqual({
      type: 'inputs', title: 'Agua', hint: 'en uso',
      fields: [
        { property: 'depth', estimateLabel: 'Usar la estimación' },
        { property: 'rain', readOnly: true },
        { predicate: 'stores', label: 'Depósito', choicesFrom: { kind: 'thingList', archetype: 'Water' } },
      ],
    });
  });
});

describe('localizeSpecification over a polarShares widget', () => {
  const specification: DashboardSpecification = {
    title: 'Analysis',
    sections: [{ widgets: [{
              type: 'polarShares',
              title: 'Wind rose',
              hint: 'whole year',
              counts: { kind: 'const', value: 1 },
              cells: { kind: 'const', value: 1 },
              bearingKey: 'centreDegrees', classOrderKey: 'order', classLabelKey: 'name', classColourKey: 'colour',
            } satisfies PolarSharesWidget] }],
    translations: { es: { 'Wind rose': 'Rosa de los vientos', 'whole year': 'todo el año' } },
  };
  const localized = localizeSpecification(specification, 'es').sections[0].widgets[0] as PolarSharesWidget;

  it('translates the wording the widget shows, and keeps the row keys it reads', () => {
    expect(localized.title).toBe('Rosa de los vientos');
    expect(localized.hint).toBe('todo el año');
    expect(localized.bearingKey).toBe('centreDegrees');
  });
});

describe('localizeSpecification over a depthProfile widget', () => {
  const specification: DashboardSpecification = {
    title: 'Analysis',
    sections: [{ widgets: [{
              type: 'depthProfile',
              title: 'Soil texture',
              hint: 'by depth',
              unit: 'per cent',
              rows: { kind: 'const', value: 1 },
              labelKey: 'name',
              parts: [{ label: 'Sand', key: 'sandPercent', colour: '#e0b973' }],
            } satisfies DepthProfileWidget] }],
    translations: { es: { 'Soil texture': 'Textura del suelo', 'by depth': 'por profundidad', 'per cent': 'por ciento', 'Sand': 'Arena' } },
  };
  const localized = localizeSpecification(specification, 'es').sections[0].widgets[0] as DepthProfileWidget;

  it('translates the wording the widget shows, and keeps the keys it reads', () => {
    expect(localized.title).toBe('Textura del suelo');
    expect(localized.hint).toBe('por profundidad');
    expect(localized.unit).toBe('por ciento');
    expect(localized.parts[0]).toEqual({ label: 'Arena', key: 'sandPercent', colour: '#e0b973' });
  });
});

describe('localizeSpecification over a rangeBar widget', () => {
  const specification: DashboardSpecification = {
    title: 'Analysis',
    sections: [{ widgets: [{
              type: 'rangeBar',
              title: 'Temperature',
              hint: 'by month',
              unit: 'degrees',
              months: {
                recordedHigh: { kind: 'const', value: 1 }, designHigh: { kind: 'const', value: 1 },
                averageHigh: { kind: 'const', value: 1 }, mean: { kind: 'const', value: 1 },
                averageLow: { kind: 'const', value: 1 }, designLow: { kind: 'const', value: 1 },
                recordedLow: { kind: 'const', value: 1 },
              },
              bands: [{ label: 'Comfort', colour: 'Comfort' }],
            } satisfies RangeBarWidget] }],
    translations: {
      es: {
          'Temperature': 'Temperatura',
          'by month': 'por mes',
          'degrees': 'grados',
          'Comfort': 'Confort',
      },
    },
  };
  const localized = localizeSpecification(specification, 'es').sections[0].widgets[0] as RangeBarWidget;

  it('translates the wording the widget shows', () => {
    expect(localized.title).toBe('Temperatura');
    expect(localized.hint).toBe('por mes');
    expect(localized.unit).toBe('grados');
    expect(localized.bands![0].label).toBe('Confort');
  });

  it('never rewrites a value that is not wording, even when a translation entry matches it', () => {
    expect(localized.bands![0].colour).toBe('Comfort');
  });
});

describe('localizeSpecification over a lineSeries widget', () => {
  const specification: DashboardSpecification = {
    title: 'Analysis',
    sections: [{ widgets: [{
              type: 'lineSeries',
              title: 'Rain',
              hint: 'monthly',
              unit: 'millimetres',
              series: [{ label: 'This year', value: { kind: 'const', value: 1 } }],
            } satisfies LineSeriesWidget] }],
    translations: {
      es: {
          'Rain': 'Lluvia',
          'monthly': 'mensual',
          'millimetres': 'milímetros',
          'This year': 'Este año',
      },
    },
  };
  const localized = localizeSpecification(specification, 'es').sections[0].widgets[0] as LineSeriesWidget;

  it('translates the wording the widget shows', () => {
    expect(localized.title).toBe('Lluvia');
    expect(localized.hint).toBe('mensual');
    expect(localized.unit).toBe('milímetros');
    expect(localized.series[0].label).toBe('Este año');
  });
});

describe('localizeSpecification over a heatmap widget', () => {
  const specification: DashboardSpecification = {
    title: 'Analysis',
    sections: [{ widgets: [{
              type: 'heatmap',
              title: 'Sun',
              hint: 'hour by day',
              unit: 'watts',
              value: { kind: 'const', value: 1 },
              classes: [{ label: 'bright', colour: '#ffcc00' }],
            } satisfies HeatmapWidget] }],
    translations: {
      es: {
          'Sun': 'Sol',
          'hour by day': 'hora por día',
          'watts': 'vatios',
          'bright': 'brillante',
      },
    },
  };
  const localized = localizeSpecification(specification, 'es').sections[0].widgets[0] as HeatmapWidget;

  it('translates the wording the widget shows', () => {
    expect(localized.title).toBe('Sol');
    expect(localized.hint).toBe('hora por día');
    expect(localized.unit).toBe('vatios');
    expect(localized.classes?.[0].label).toBe('brillante');
  });
});

describe('localizeSpecification over a placesMap widget', () => {
  it('translates the title, the hint and the name of everything it draws', () => {
    const rows: Binding = { kind: 'thingList', archetype: 'Spring' };
    const written: PlacesMapWidget = {
      type: 'placesMap', title: 'Places', hint: 'filled is used', outline: { kind: 'value', property: 'boundary' },
      circles: [{ label: 'core', colour: '#b45309', rows, latitudeKey: 'latitude', longitudeKey: 'longitude', radiusKey: 'radius' }],
      places: [{
        label: 'spring', colour: '#2563eb', rows, latitudeKey: 'latitude', longitudeKey: 'longitude', mobilityHubKey: 'hubs', mobilityHubLabel: 'hub here',
      }],
      outlines: [{ label: 'field', colour: '#94a3b8', rows, shapeKey: 'boundary' }],
      lines: [{ label: 'channel', colour: '#64748b', rows, lineKey: 'line', widthKey: 'width' }],
      plots: [{
        label: 'panel', colour: '#a16207', rows,
        latitudeKey: 'latitude', longitudeKey: 'longitude', widthKey: 'width', depthKey: 'depth', bearingKey: 'bearing',
      }],
      arrow: { label: 'wind', fromDegrees: { kind: 'const', value: 330 } },
      groups: [{ key: 'water', label: 'water', startsOff: true }],
      zones: {
        label: 'catchment', colour: '#c2557a', rows, shapeKey: 'geometry', layerKindKey: 'kind', layerKind: 'kind-1', usesNotAllowedKey: 'excluded',
        sourceKey: 'source', uses: rows, wordingKey: 'wording', limitsStated: rows, zoneKey: 'zone', limitKey: 'limited', figureKey: 'figure',
        limitSourceKey: 'source', limits: [{ codeLimit: 'limit-1', label: 'greatest depth', unit: 'metres' }],
      },
    };
    const words = {
      Places: 'Lugares', 'filled is used': 'lleno en uso', core: 'centro', spring: 'manantial',
      field: 'campo', channel: 'canal', panel: 'módulo', wind: 'viento', 'hub here': 'centro de movilidad aquí',
      water: 'agua', catchment: 'cuenca', 'greatest depth': 'profundidad máxima', metres: 'metros',
    };

    const localized = localizeSpecification(
      { title: 'Layout', sections: [{ widgets: [written] }], translations: { es: words } }, 'es').sections[0].widgets[0] as PlacesMapWidget;

    const { circles, places, outlines, lines, plots } = localized;
    const named = [circles, places, outlines, lines, plots].map((drawn) => drawn?.[0].label);
    const limit = localized.zones?.limits[0];
    expect([
      localized.title, localized.hint, ...named, localized.arrow?.label, places?.[0].mobilityHubLabel, localized.groups?.[0].label,
      localized.zones?.label, limit?.label, limit?.unit,
    ]).toEqual(Object.values(words));
    expect(localized.groups).toEqual([{ key: 'water', label: 'agua', startsOff: true }]);
  });
});

describe('localizeSpecification over a gridMap widget', () => {
  const specification: DashboardSpecification = {
    title: 'Analysis',
    sections: [{ widgets: [{
              type: 'gridMap',
              title: 'Elevation',
              hint: 'one cell per point',
              unit: 'metres',
              grid: { kind: 'value', property: 'heights' },
              classes: [{ label: 'steep', colour: '#ffcc00' }],
              over: { grid: { kind: 'value', property: 'depths' }, atLeast: { kind: 'const', value: 1 }, label: 'hollow', colour: '#225ea8' },
              point: { latitude: { kind: 'const', value: 1 }, longitude: { kind: 'const', value: 2 }, label: 'lowest' },
            } satisfies GridMapWidget] }],
    translations: {
      es: {
          'hollow': 'hondonada',
          'lowest': 'más bajo',
          'Elevation': 'Altura',
          'one cell per point': 'una celda por punto',
          'metres': 'metros',
          'steep': 'empinada',
      },
    },
  };
  const localized = localizeSpecification(specification, 'es').sections[0].widgets[0] as GridMapWidget;

  it('translates the wording the widget shows', () => {
    expect(localized.title).toBe('Altura');
    expect(localized.hint).toBe('una celda por punto');
    expect(localized.unit).toBe('metros');
    expect(localized.classes?.[0].label).toBe('empinada');
    expect(localized.over?.label).toBe('hondonada');
    expect(localized.point?.label).toBe('más bajo');
  });
});

describe('localizeSpecification over a profileLine widget', () => {
  const specification: DashboardSpecification = {
    title: 'Analysis',
    sections: [{ widgets: [{
              type: 'profileLine',
              title: 'West to east',
              hint: 'one point per cell',
              unit: 'metres',
              profile: { kind: 'value', property: 'levels' },
            } satisfies ProfileLineWidget] }],
    translations: {
      es: {
          'West to east': 'De oeste a este',
          'one point per cell': 'un punto por celda',
          'metres': 'metros',
      },
    },
  };
  const localized = localizeSpecification(specification, 'es').sections[0].widgets[0] as ProfileLineWidget;

  it('translates the wording the widget shows', () => {
    expect(localized.title).toBe('De oeste a este');
    expect(localized.hint).toBe('un punto por celda');
    expect(localized.unit).toBe('metros');
  });
});

describe('localizeSpecification over a raisedSurface widget', () => {
  const specification: DashboardSpecification = {
    title: 'Analysis',
    sections: [{ widgets: [{
              type: 'raisedSurface',
              title: 'Levels in 3D',
              hint: 'one point per cell',
              unit: 'metres',
              surface: { kind: 'value', property: 'levels' },
            } satisfies RaisedSurfaceWidget] }],
    translations: {
      es: {
          'Levels in 3D': 'Niveles en 3D',
          'one point per cell': 'un punto por celda',
          'metres': 'metros',
      },
    },
  };
  const localized = localizeSpecification(specification, 'es').sections[0].widgets[0] as RaisedSurfaceWidget;

  it('translates the wording the widget shows', () => {
    expect(localized.title).toBe('Niveles en 3D');
    expect(localized.hint).toBe('un punto por celda');
    expect(localized.unit).toBe('metros');
  });
});

describe('localizeSpecification over a stackedShares widget', () => {
  const specification: DashboardSpecification = {
    title: 'Analysis',
    sections: [{ widgets: [{
              type: 'stackedShares',
              title: 'Cover',
              hint: 'by month',
              classes: [{ label: 'Trees', colour: 'Trees', share: { kind: 'const', value: 1 } }],
            } satisfies StackedSharesWidget] }],
    translations: {
      es: {
          'Cover': 'Cubierta',
          'by month': 'por mes',
          'Trees': 'Árboles',
      },
    },
  };
  const localized = localizeSpecification(specification, 'es').sections[0].widgets[0] as StackedSharesWidget;

  it('translates the wording the widget shows', () => {
    expect(localized.title).toBe('Cubierta');
    expect(localized.hint).toBe('por mes');
    expect(localized.classes[0].label).toBe('Árboles');
  });

  it('never rewrites a value that is not wording, even when a translation entry matches it', () => {
    expect(localized.classes[0].colour).toBe('Trees');
  });
});

describe('localizeSpecification over a divergingBar widget', () => {
  const specification: DashboardSpecification = {
    title: 'Analysis',
    sections: [{ widgets: [{
              type: 'divergingBar',
              title: 'Balance',
              hint: 'by month',
              unit: 'litres',
              up: { label: 'Gain', value: { kind: 'const', value: 1 } },
              down: { label: 'Loss', value: { kind: 'const', value: 1 } },
            } satisfies DivergingBarWidget] }],
    translations: {
      es: {
          'Balance': 'Balance hídrico',
          'by month': 'por mes',
          'litres': 'litros',
          'Gain': 'Ganancia',
          'Loss': 'Pérdida',
      },
    },
  };
  const localized = localizeSpecification(specification, 'es').sections[0].widgets[0] as DivergingBarWidget;

  it('translates the wording the widget shows', () => {
    expect(localized.title).toBe('Balance hídrico');
    expect(localized.hint).toBe('por mes');
    expect(localized.unit).toBe('litros');
    expect(localized.up.label).toBe('Ganancia');
    expect(localized.down.label).toBe('Pérdida');
  });
});

describe('localizeSpecification over a smallMultiples widget', () => {
  const specification: DashboardSpecification = {
    title: 'Analysis',
    sections: [{ widgets: [{
              type: 'smallMultiples',
              title: 'Months',
              hint: 'twelve panels',
              bars: { label: 'Rain', unit: 'millimetres', value: { kind: 'const', value: 1 } },
              line: { label: 'Heat', unit: 'degrees', value: { kind: 'const', value: 1 } },
              band: { label: 'Comfort', colour: 'Comfort' },
            } satisfies SmallMultiplesWidget] }],
    translations: {
      es: {
          'Months': 'Meses',
          'twelve panels': 'doce paneles',
          'Rain': 'Lluvia',
          'millimetres': 'milímetros',
          'Heat': 'Calor',
          'degrees': 'grados',
          'Comfort': 'Confort',
      },
    },
  };
  const localized = localizeSpecification(specification, 'es').sections[0].widgets[0] as SmallMultiplesWidget;

  it('translates the wording the widget shows', () => {
    expect(localized.title).toBe('Meses');
    expect(localized.hint).toBe('doce paneles');
    expect(localized.bars.label).toBe('Lluvia');
    expect(localized.bars.unit).toBe('milímetros');
    expect(localized.line.label).toBe('Calor');
    expect(localized.line.unit).toBe('grados');
    expect(localized.band!.label).toBe('Confort');
  });

  it('never rewrites a value that is not wording, even when a translation entry matches it', () => {
    expect(localized.band!.colour).toBe('Comfort');
  });
});

describe('localizeSpecification over the writing widgets', () => {
  const specification: DashboardSpecification = {
    title: 'Springs',
    sections: [
      {
        widgets: [
          {
            type: 'action',
            title: 'Awaiting a verdict',
            rows: { kind: 'stateList', state: 'sampled' },
            shows: ['flow'],
            reads: { flow: { close: 'Book' } },
            asks: [{ key: 'reader', label: 'Reader' }],
            writes: { via: 'verdicts', choices: [{ label: 'Potable', target: 'Potable' }, { label: 'Close it', act: 'close' }] },
          },
          {
            type: 'form',
            title: 'Book a reading',
            fields: [{ key: 'litres', label: 'Litres', kind: 'number' }],
            submit: 'Book',
            preview: { act: 'cover', label: 'What this covers' },
            writes: { via: 'readings', act: 'book', archetype: 'Reading' },
          },
        ],
      },
    ],
    translations: {
      nl: { 'Awaiting a verdict': 'Wacht op oordeel', Reader: 'Lezer', Potable: 'Drinkbaar', 'Close it': 'Sluiten', 'Book a reading': 'Meting boeken', Litres: 'Liter', Book: 'Boek', 'What this covers': 'Wat dit dekt', close: 'NOOIT', book: 'NOOIT' },
    },
  };
  const [action, form] = localizeSpecification(specification, 'nl').sections[0].widgets as [ActionWidget, FormWidget];

  it('translates the labels a person reads and leaves the act and the reason as the endpoint reads them', () => {
    expect(action.title).toBe('Wacht op oordeel');
    expect(action.asks?.[0].label).toBe('Lezer');
    expect(action.writes.choices.map((choice) => choice.label)).toEqual(['Drinkbaar', 'Sluiten']);
    expect(action.writes.choices[1].act).toBe('close');
    expect(action.writes.choices[0].target).toBe('Potable');
  });

  it('translates the words an action list states for each name a cell holds, and never the name (Bug 10587)', () => {
    expect(action.reads).toEqual({ flow: { close: 'Boek' } });
  });

  it('translates a form’s field labels, button and preview label, and not its act', () => {
    expect(form.fields[0].label).toBe('Liter');
    expect(form.submit).toBe('Boek');
    expect(form.preview?.label).toBe('Wat dit dekt');
    expect(form.writes).toMatchObject({ act: 'book' });
  });
});

describe('localizeSpecification over a bulletin\'s overlay map and its pages\' tags', () => {
  const byMonth: Binding = { kind: 'history', property: 'reading', steps: [{ fold: 'monthOfYear', function: 'Average' }] };
  const specification: DashboardSpecification = {
    title: 'Analysis',
    sections: [{
      layout: 'bulletin',
      backdrop: {
        type: 'overlayMap',
        title: 'The year over the map',
        hint: 'press play',
        classTint: { value: byMonth, classes: [{ label: 'high', colour: '#ffcc00' }] },
      } satisfies OverlayMapWidget,
      widgets: [{
        type: 'monthStrip',
        title: 'Reading',
        value: byMonth,
        overlays: ['classTint'],
        overlayTag: [{ wordingKey: '{amount} in {month}', figures: [{ key: 'amount', value: byMonth, format: 'integer', unit: 'units' }] }],
      } satisfies Widget],
    }],
    translations: {
      es: {
        'The year over the map': 'El año sobre el mapa',
        'press play': 'pulse reproducir',
        'high': 'alta',
        '{amount} in {month}': '{amount} en {month}',
        'units': 'unidades',
      },
    },
  };
  const section = localizeSpecification(specification, 'es').sections[0];

  it('translates the wording the overlay map shows', () => {
    expect(section.backdrop?.title).toBe('El año sobre el mapa');
    expect(section.backdrop?.hint).toBe('pulse reproducir');
    expect(section.backdrop?.classTint?.classes[0].label).toBe('alta');
  });

  it('translates each tag sentence and its figures\' units, and leaves the figures\' bindings as written', () => {
    const tag = section.widgets[0].overlayTag?.[0];

    expect(tag?.wordingKey).toBe('{amount} en {month}');
    expect(tag?.figures[0].unit).toBe('unidades');
    expect(tag?.figures[0].value).toEqual(byMonth);
  });

  it('lists the overlay map\'s and the tags\' words among the display strings', () => {
    expect(displayStringsOf(specification)).toEqual(expect.arrayContaining(['The year over the map', 'press play', 'high', '{amount} in {month}', 'units']));
  });
});

describe('displayStringsOf', () => {
  it('lists every display string the localiser translates, once each, in the order it walks them', () => {
    const specification: DashboardSpecification = {
      title: 'Springs',
      subtitle: 'by catchment',
      compare: { label: 'Catchment', archetype: 'Catchment' },
      sections: [
        {
          title: 'Flow',
          hint: 'litres a second',
          widgets: [
            { type: 'kpi', title: 'Flowing', unit: 'l/s', value: { kind: 'const', value: 1 } },
            { type: 'table', title: 'Springs', columns: [{ key: 'flow', label: 'Flow' }], rows: { kind: 'const', value: 0 } as never },
          ],
        },
      ],
      detail: { propertyGroups: [{ label: 'Readings', keys: ['flow'] }], relations: [{ predicate: 'feeds', label: 'Feeds' }] },
    };
    expect(displayStringsOf(specification)).toEqual(['Springs', 'by catchment', 'Catchment', 'Flow', 'litres a second', 'Flowing', 'l/s', 'Springs', 'Flow', 'Readings', 'Feeds'].filter((word, at, all) => all.indexOf(word) === at));
  });

  it('agrees with what a translation reaches: every string it lists is one a translation of that string changes', () => {
    const specification: DashboardSpecification = {
      title: 'Springs',
      sections: [{ title: 'Flow', widgets: [{ type: 'kpi', title: 'Flowing', footnote: 'sampled hourly', value: { kind: 'const', value: 1 } }] }],
    };
    const translations = { nl: Object.fromEntries(displayStringsOf(specification).map((base) => [base, `${base} (nl)`])) };
    const localized = localizeSpecification({ ...specification, translations }, 'nl');
    expect(localized.title).toBe('Springs (nl)');
    expect(localized.sections[0].title).toBe('Flow (nl)');
    expect((localized.sections[0].widgets[0] as { footnote?: string }).footnote).toBe('sampled hourly (nl)');
  });
});

describe('localizeSpecification over a table column stating what each name reads as (Bug 10587)', () => {
  const specification: DashboardSpecification = {
    title: 'Keys',
    sections: [{ widgets: [{
      type: 'table',
      columns: [{ key: 'standing', label: 'Standing', reads: { inUse: 'in use', revoked: 'revoked' }, tones: { revoked: 'critical' } }],
      rows: { kind: 'service', endpoint: '/keys' },
    }] }],
    translations: { nl: { 'in use': 'in gebruik', revoked: 'ingetrokken', critical: 'kritiek' } },
  };

  it('translates the words and leaves the names and the colours as written', () => {
    const table = localizeSpecification(specification, 'nl').sections[0].widgets[0] as TableWidget;

    expect(table.columns[0]).toMatchObject({ key: 'standing', reads: { inUse: 'in gebruik', revoked: 'ingetrokken' }, tones: { revoked: 'critical' } });
  });

  it('lists the words among the page\'s display strings', () => {
    expect(displayStringsOf(specification)).toEqual(['Keys', 'Standing', 'in use', 'revoked']);
  });
});

describe('localizeSpecification over a lineSeries widget with bands', () => {
  const specification: DashboardSpecification = {
    title: 'Analysis',
    sections: [{ widgets: [{
              type: 'lineSeries',
              title: 'Temperature',
              series: [{ label: 'Daily high', scale: 3.6, value: { kind: 'const', value: 1 } }],
              bands: [{ label: 'Comfortable', from: { kind: 'const', value: 20 }, to: { kind: 'const', value: 26 }, colour: '#4f9a6a' }],
            } satisfies LineSeriesWidget] }],
    translations: { es: { 'Comfortable': 'Confortable', 'Daily high': 'Máxima diaria', '#4f9a6a': 'verde' } },
  };
  const localized = localizeSpecification(specification, 'es').sections[0].widgets[0] as LineSeriesWidget;

  it('translates each band\'s label and nothing else of the band', () => {
    expect(localized.bands).toEqual([
      { label: 'Confortable', from: { kind: 'const', value: 20 }, to: { kind: 'const', value: 26 }, colour: '#4f9a6a' },
    ]);
  });

  it('keeps a line\'s scale beside its translated label', () => {
    expect(localized.series[0]).toMatchObject({ label: 'Máxima diaria', scale: 3.6 });
  });
});

describe('localizeSpecification over a columns widget', () => {
  const value = { kind: 'history', property: 'rainfall', calendarYears: 1, steps: [{ fold: 'monthOfYear', function: 'Sum' }] } as const;
  const specification: DashboardSpecification = {
    title: 'Analysis',
    sections: [{ widgets: [{
              type: 'columns', title: 'Rain', hint: 'by month', unit: 'millimetres', format: 'integer',
              series: [{ label: 'Rain', colour: 'blue', value: { ...value, steps: [...value.steps] } }],
            } satisfies ColumnsWidget] }],
    translations: { es: { 'Rain': 'Lluvia', 'by month': 'por mes', 'millimetres': 'milímetros', 'rainfall': 'lluvia', 'blue': 'azul' } },
  };
  const localized = localizeSpecification(specification, 'es').sections[0].widgets[0] as ColumnsWidget;

  it('translates the wording the widget shows', () => {
    expect(localized?.title).toBe('Lluvia');
    expect(localized?.hint).toBe('por mes');
    expect(localized?.unit).toBe('milímetros');
    expect(localized?.series[0].label).toBe('Lluvia');
  });

  it('leaves each part\'s binding and colour as the specification wrote them', () => {
    expect(localized?.series[0]).toMatchObject({ value, colour: 'blue' });
  });
});

describe('localizeSpecification over a table of history questions', () => {
  it('translates its title, its hint, and the label and unit of each column, and leaves the question as written', () => {
    const value: Binding = { kind: 'history', property: 'rainfall', calendarYears: 1, steps: [{ fold: 'year', function: 'Sum' }] };
    const written: HistoryTableWidget = {
      type: 'historyTable', title: 'Per year', hint: 'whole years', series: [{ label: 'Rain', unit: 'millimetres', format: 'integer', value }],
    };

    const localized = localizeSpecification({
      title: 'Analysis',
      sections: [{ widgets: [written] }],
      translations: { es: { 'Per year': 'Por año', 'whole years': 'años completos', Rain: 'Lluvia', millimetres: 'milímetros', rainfall: 'lluvia' } },
    }, 'es');

    expect(localized.sections[0].widgets[0]).toEqual({
      type: 'historyTable', title: 'Por año', hint: 'años completos', series: [{ label: 'Lluvia', unit: 'milímetros', format: 'integer', value }],
    });
  });
});

describe('a list with detail', () => {
  const specification: DashboardSpecification = {
    title: 'Springs',
    sections: [
      {
        widgets: [
          {
            type: 'listDetail',
            title: 'Springs assessed',
            hint: 'by catchment',
            rows: { kind: 'thingList', archetype: 'Spring' },
            label: { key: 'name' },
            badge: { key: 'level' },
            detail: [{ key: 'advice', label: 'Advice' }, { key: 'level', label: 'Graded', render: 'badge' }],
          },
        ],
      },
    ],
    translations: { nl: { 'Springs assessed': 'Beoordeelde bronnen', 'by catchment': 'per stroomgebied', Advice: 'Advies', Graded: 'Ingedeeld' } },
  };

  it('lists its title, its hint and each detail label as display strings', () => {
    expect(displayStringsOf(specification)).toEqual(['Springs', 'Springs assessed', 'by catchment', 'Advice', 'Graded']);
  });

  it('words them in the page language and leaves the keys and the binding as written', () => {
    const [widget] = localizeSpecification(specification, 'nl').sections[0].widgets;

    expect(widget).toEqual({
      type: 'listDetail',
      title: 'Beoordeelde bronnen',
      hint: 'per stroomgebied',
      rows: { kind: 'thingList', archetype: 'Spring' },
      label: { key: 'name' },
      badge: { key: 'level' },
      detail: [{ key: 'advice', label: 'Advies' }, { key: 'level', label: 'Ingedeeld', render: 'badge' }],
    });
  });

  it('words a figures field\'s label and wording, and leaves its figures and its rule as written', () => {
    const days = { kind: 'property', thing: '$scope', property: 'floodDaysPerYear' } as const;
    const shownWhere = { key: 'level', equals: 'High' };
    const withFigures: DashboardSpecification = {
      ...specification,
      sections: [{
        ...specification.sections[0],
        widgets: [{
          type: 'listDetail', rows: { kind: 'thingList', archetype: 'Spring' }, label: { key: 'name' },
          detail: [{ label: 'Advice', wording: '{days} days a year', figures: { days }, shownWhere }],
        }],
      }],
      translations: { nl: { Advice: 'Advies', '{days} days a year': '{days} dagen per jaar' } },
    };

    expect(displayStringsOf(withFigures)).toContain('{days} days a year');
    expect(localizeSpecification(withFigures, 'nl').sections[0].widgets[0]).toMatchObject({
      detail: [{ label: 'Advies', wording: '{days} dagen per jaar', figures: { days }, shownWhere }],
    });
  });
});

describe('localizeSpecification over a monthStrip widget', () => {
  const monthly: Binding = { kind: 'const', value: 1 };
  const specification: DashboardSpecification = {
    title: 'Analysis',
    sections: [{ widgets: [{
      type: 'monthStrip',
      title: 'Rain',
      hint: 'by month',
      unit: 'mm',
      value: monthly,
      classes: [{ label: 'wet', from: monthly, colour: 'wet' }],
      note: { value: monthly, unit: 'days' },
    } satisfies MonthStripWidget] }],
    translations: { es: { Rain: 'Lluvia', 'by month': 'por mes', mm: 'mm', wet: 'húmedo', days: 'días' } },
  };
  const localized = localizeSpecification(specification, 'es').sections[0].widgets[0] as MonthStripWidget;

  it('translates the wording the widget shows', () => {
    expect(localized.title).toBe('Lluvia');
    expect(localized.hint).toBe('por mes');
    expect(localized.classes?.[0].label).toBe('húmedo');
    expect(localized.note?.unit).toBe('días');
  });

  it('never rewrites a value that is not wording, even when a translation entry matches it', () => {
    expect(localized.classes?.[0].colour).toBe('wet');
  });
});

describe('localizeSpecification over the words any widget carries', () => {
  const verdict: Binding = { kind: 'verdict', states: [{ state: 'HotClimate' }] };
  const specification: DashboardSpecification = {
    title: 'Analysis',
    sections: [{ widgets: [{
      type: 'columns',
      title: '{climate} and {rain}',
      series: [{ label: 'Rain', value: { kind: 'const', value: 1 } }],
      figures: [{ key: 'climate', value: verdict }, { key: 'veryHot', value: { kind: 'const', value: 38 }, unit: 'degrees' }],
      says: [{ reads: '{pleasantMonths} are the pleasant months.', whenEmpty: 'There is no cool season to speak of.' }],
    } satisfies Widget] }],
    translations: {
      de: {
        '{climate} and {rain}': '{climate} und {rain}',
        degrees: 'Grad',
        '{pleasantMonths} are the pleasant months.': 'Angenehm sind {pleasantMonths}.',
        'There is no cool season to speak of.': 'Eine kühle Jahreszeit gibt es nicht.',
        climate: 'Klima',
      },
    },
  };
  const localized = localizeSpecification(specification, 'de').sections[0].widgets[0];

  it('translates each sentence, the sentence for an empty list and each figure\'s unit, placeholders intact', () => {
    expect(localized.title).toBe('{climate} und {rain}');
    expect(localized.says).toEqual([{ reads: 'Angenehm sind {pleasantMonths}.', whenEmpty: 'Eine kühle Jahreszeit gibt es nicht.' }]);
    expect(localized.figures?.[1].unit).toBe('Grad');
  });

  it('never rewrites a figure\'s key, even when a translation entry matches it', () => {
    expect(localized.figures?.map((figure) => figure.key)).toEqual(['climate', 'veryHot']);
  });

  it('lists each sentence and unit among the words to translate', () => {
    expect(displayStringsOf(specification)).toEqual(expect.arrayContaining([
      '{pleasantMonths} are the pleasant months.', 'There is no cool season to speak of.', 'degrees',
    ]));
  });
});
