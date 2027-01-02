/**
 * A model writes its specification in one language and adds a `translations` block,
 * `{ [locale]: { [baseString]: translatedString } }`; a missing locale or string falls back to the base text.
 * Only display strings are translated. Everything a binding resolves against is model vocabulary and passes
 * through untouched, so a label that matches a binding value can never change what it resolves to.
 */
import type {
  Binding,
  BoxPlotWidget,
  BulletWidget,
  DepthProfileWidget,
  InputsWidget,
  PieWidget,
  ShareBoxesWidget,
  PolarSharesWidget,
  DensityGridWidget,
  GridMapWidget,
  PlacesMapWidget,
  ProfileLineWidget,
  RaisedSurfaceWidget,
  DashboardSection,
  DashboardSpecification,
  DetailSpecification,
  DivergingBarWidget,
  ExceptionWidget,
  FunnelWidget,
  GanttWidget,
  HeatmapWidget,
  HistoryTableWidget,
  KpiWidget,
  LeaderboardWidget,
  LineSeriesWidget,
  ListDetailWidget,
  ColumnsWidget,
  MonthStripWidget,
  OverlayMapWidget,
  RangeBarWidget,
  RelationSpecification,
  SmallMultiplesWidget,
  StackedSharesWidget,
  TableColumn,
  TableWidget,
  VerdictWidget,
  WorkingWidget,
  Widget,
  ActionWidget,
  AskedValue,
  FormWidget,
} from '@tendril-ui/tendril';
import { primarySubtag } from '@tendril-ui/tendril';

type SpecificationTranslator = <T extends string | undefined>(text: T) => T;

/** The language's block with the exact locale's laid over it, so `ar` written once serves `ar-SA` and
 *  `ar-AE`, and an `ar-AE` block carries only the words that differ. */
function translationsFor(specification: DashboardSpecification, locale: string): Record<string, string> | undefined {
  const regional = specification.translations?.[locale];
  const language = specification.translations?.[primarySubtag(locale)];
  if (!regional || !language || regional === language) return regional ?? language;
  return { ...language, ...regional };
}

export function makeSpecificationTranslator(specification: DashboardSpecification, locale: string): SpecificationTranslator {
  const table = translationsFor(specification, locale);
  return (<T extends string | undefined>(text: T): T => {
    if (text === undefined || table === undefined) return text;
    return (table[text] ?? text) as T;
  }) as SpecificationTranslator;
}

function localizeColumns(columns: TableColumn[] | undefined, tr: SpecificationTranslator): TableColumn[] | undefined {
  return columns?.map((column) => ({
    ...column,
    label: tr(column.label),
    unit: tr(column.unit),
    ...(column.reads ? { reads: localizeWordsByName(column.reads, tr) } : {}),
  }));
}

function localizeWordsByName(words: Partial<Record<string, string>>, tr: SpecificationTranslator): Record<string, string> {
  return Object.fromEntries(Object.entries(words).map(([name, wording]) => [name, tr(wording)])) as Record<string, string>;
}

/** A verdict's and an origin's wording are the only display strings a binding keeps, so they alone are
 *  translated. The state name and origin beside them stay as written, because the platform resolves them. */
function localizeWording(binding: Binding | undefined, tr: SpecificationTranslator): Binding | undefined {
  if (binding?.kind === 'verdict') {
    return {
      ...binding,
      states: binding.states.map((c) => ({
        ...c,
        reads: tr(c.reads),
        ...(c.levers ? { levers: { raise: tr(c.levers.raise), lower: tr(c.levers.lower) } } : {}),
      })),
    };
  }
  if (binding?.kind === 'origin') return { ...binding, reads: localizeWordsByName(binding.reads, tr) };
  return binding;
}

function localizeWidget(widget: Widget, tr: SpecificationTranslator): Widget {
  switch (widget.type) {
    case 'kpi': {
      const w: KpiWidget = {
        ...widget,
        title: tr(widget.title),
        unit: tr(widget.unit),
        targetLabel: tr(widget.targetLabel),
        sparkBaselineLabel: tr(widget.sparkBaselineLabel),
        footnote: tr(widget.footnote),
        origin: localizeWording(widget.origin, tr),
      };
      return w;
    }
    case 'funnel': {
      const w: FunnelWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        searchNoun: tr(widget.searchNoun),
        stages: widget.stages.map((stage) => ({
          ...stage,
          label: tr(stage.label),
          sublabel: tr(stage.sublabel),
        })),
        drillColumns: localizeColumns(widget.drillColumns, tr),
      };
      return w;
    }
    case 'bullet': {
      const w: BulletWidget = {
        ...widget,
        title: tr(widget.title),
        rows: widget.rows.map((row) => ({ ...row, label: tr(row.label) })),
      };
      return w;
    }
    case 'table': {
      const w: TableWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        columns: localizeColumns(widget.columns, tr) ?? widget.columns,
      };
      return w;
    }
    case 'listDetail': {
      const w: ListDetailWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        detail: widget.detail.map((field) =>
          'figures' in field ? { ...field, label: tr(field.label), wording: tr(field.wording) } : { ...field, label: tr(field.label) },
        ),
      };
      return w;
    }
    case 'gantt': {
      const w: GanttWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        ticks: widget.ticks?.map((tick) => tr(tick)),
      };
      return w;
    }
    case 'leaderboard': {
      const w: LeaderboardWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        metrics: widget.metrics.map((metric) => ({ ...metric, label: tr(metric.label) })),
      };
      return w;
    }
    case 'working': {
      // The label and unit are the specification's words; the formula and input names are the model's property
      // names, and a translated one would name a property the model does not have.
      const w: WorkingWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        rows: widget.rows.map((row) => ({ ...row, label: tr(row.label), unit: tr(row.unit) })),
      };
      return w;
    }
    case 'verdict': {
      const w: VerdictWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        rows: widget.rows.map((row) => ({
          ...row,
          label: tr(row.label),
          unit: tr(row.unit),
          verdicts: localizeWording(row.verdicts, tr) ?? row.verdicts,
        })),
      };
      return w;
    }
    case 'exceptionBar': {
      const w: ExceptionWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        note: tr(widget.note),
        buckets: widget.buckets.map((bucket) => ({ ...bucket, label: tr(bucket.label) })),
      };
      return w;
    }
    case 'depthProfile': {
      const w: DepthProfileWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        unit: tr(widget.unit),
        parts: widget.parts.map((part) => ({ ...part, label: tr(part.label) })),
      };
      return w;
    }
    case 'pie': {
      const w: PieWidget = { ...widget, title: tr(widget.title), hint: tr(widget.hint), unit: tr(widget.unit) };
      return w;
    }
    case 'shareBoxes': {
      const w: ShareBoxesWidget = { ...widget, title: tr(widget.title), hint: tr(widget.hint), unit: tr(widget.unit) };
      return w;
    }
    case 'checkList':
    case 'criteriaList':
      return { ...widget, title: tr(widget.title), hint: tr(widget.hint) };
    case 'polarShares': {
      const w: PolarSharesWidget = { ...widget, title: tr(widget.title), hint: tr(widget.hint) };
      return w;
    }
    case 'densityGrid': {
      const w: DensityGridWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        across: { label: tr(widget.across.label), unit: tr(widget.across.unit) },
        up: { label: tr(widget.up.label), unit: tr(widget.up.unit) },
        outlines: widget.outlines?.map((outline) => ({ ...outline, label: tr(outline.label) })),
      };
      return w;
    }
    case 'raisedSurface': {
      const w: RaisedSurfaceWidget = { ...widget, title: tr(widget.title), hint: tr(widget.hint), unit: tr(widget.unit) };
      return w;
    }
    case 'profileLine': {
      const w: ProfileLineWidget = { ...widget, title: tr(widget.title), hint: tr(widget.hint), unit: tr(widget.unit) };
      return w;
    }
    case 'gridMap': {
      const w: GridMapWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        unit: tr(widget.unit),
        over: widget.over && { ...widget.over, label: tr(widget.over.label) },
        point: widget.point && { ...widget.point, label: tr(widget.point.label) },
        classes: widget.classes?.map((entry) => ({ ...entry, label: tr(entry.label) })),
      };
      return w;
    }
    case 'placesMap': {
      const w: PlacesMapWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        groups: widget.groups?.map((group) => ({ ...group, label: tr(group.label) })),
        circles: widget.circles?.map((circle) => ({ ...circle, label: tr(circle.label) })),
        places: widget.places?.map((place) => ({ ...place, label: tr(place.label), mobilityHubLabel: tr(place.mobilityHubLabel) })),
        outlines: widget.outlines?.map((outline) => ({ ...outline, label: tr(outline.label) })),
        lines: widget.lines?.map((line) => ({ ...line, label: tr(line.label) })),
        plots: widget.plots?.map((plot) => ({ ...plot, label: tr(plot.label) })),
        arrow: widget.arrow && { ...widget.arrow, label: tr(widget.arrow.label) },
        zones: widget.zones && {
          ...widget.zones,
          label: tr(widget.zones.label),
          limits: widget.zones.limits.map((limit) => ({ ...limit, label: tr(limit.label), unit: tr(limit.unit) })),
        },
      };
      return w;
    }
    case 'rangeBar':
    case 'boxPlot': {
      const w: RangeBarWidget | BoxPlotWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        unit: tr(widget.unit),
        bands: widget.bands?.map((band) => ({ ...band, label: tr(band.label) })),
      };
      return w;
    }
    case 'lineSeries': {
      const w: LineSeriesWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        unit: tr(widget.unit),
        series: widget.series.map((entry) => ({ ...entry, label: tr(entry.label) })),
        bands: widget.bands?.map((band) => ({ ...band, label: tr(band.label) })),
      };
      return w;
    }
    case 'monthStrip': {
      const w: MonthStripWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        unit: tr(widget.unit),
        classes: widget.classes?.map((entry) => ({ ...entry, label: tr(entry.label) })),
        note: widget.note ? { ...widget.note, unit: tr(widget.note.unit) } : undefined,
      };
      return w;
    }
    case 'overlayMap': {
      const w: OverlayMapWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        classTint: widget.classTint
          ? { ...widget.classTint, classes: widget.classTint.classes.map((entry) => ({ ...entry, label: tr(entry.label) })) }
          : undefined,
      };
      return w;
    }
    case 'columns': {
      const w: ColumnsWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        unit: tr(widget.unit),
        series: widget.series.map((entry) => ({ ...entry, label: tr(entry.label) })),
      };
      return w;
    }
    case 'historyTable': {
      const w: HistoryTableWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        series: widget.series.map((column) => ({ ...column, label: tr(column.label), unit: tr(column.unit) })),
      };
      return w;
    }
    case 'heatmap': {
      const w: HeatmapWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        unit: tr(widget.unit),
        classes: widget.classes?.map((entry) => ({ ...entry, label: tr(entry.label) })),
      };
      return w;
    }
    case 'divergingBar': {
      const w: DivergingBarWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        unit: tr(widget.unit),
        up: { ...widget.up, label: tr(widget.up.label) },
        down: { ...widget.down, label: tr(widget.down.label) },
      };
      return w;
    }
    case 'smallMultiples': {
      const w: SmallMultiplesWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        bars: { ...widget.bars, label: tr(widget.bars.label), unit: tr(widget.bars.unit) },
        line: { ...widget.line, label: tr(widget.line.label), unit: tr(widget.line.unit) },
        band: widget.band ? { ...widget.band, label: tr(widget.band.label) } : undefined,
      };
      return w;
    }
    case 'stackedShares': {
      const w: StackedSharesWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        classes: widget.classes.map((entry) => ({ ...entry, label: tr(entry.label) })),
      };
      return w;
    }
    // A choice's label and a field's label are the specification's words; the act, the reason and the key
    // each is sent under are what the endpoint reads, and stay as written.
    case 'action': {
      const w: ActionWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        reads: widget.reads && Object.fromEntries(
          Object.entries(widget.reads).map(([key, words]) => [key, localizeWordsByName(words, tr)]),
        ),
        asks: localizeFields(widget.asks, tr),
        writes: {
          ...widget.writes,
          choices: widget.writes.choices.map((choice) => ({ ...choice, label: tr(choice.label), asks: localizeFields(choice.asks, tr) })),
        },
      };
      return w;
    }
    case 'inputs': {
      const w: InputsWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        fields: widget.fields.map((field) =>
          'predicate' in field ? { ...field, label: tr(field.label) } : { ...field, estimateLabel: tr(field.estimateLabel) }),
      };
      return w;
    }
    case 'form': {
      const w: FormWidget = {
        ...widget,
        title: tr(widget.title),
        hint: tr(widget.hint),
        fields: localizeFields(widget.fields, tr) ?? widget.fields,
        submit: tr(widget.submit),
        preview: widget.preview ? { ...widget.preview, label: tr(widget.preview.label) } : undefined,
      };
      return w;
    }
  }
}

function localizeFields(fields: AskedValue[] | undefined, tr: SpecificationTranslator): AskedValue[] | undefined {
  return fields?.map((field) => ({ ...field, label: tr(field.label) }));
}

function localizeSection(section: DashboardSection, tr: SpecificationTranslator): DashboardSection {
  return {
    ...section,
    title: tr(section.title),
    hint: tr(section.hint),
    widgets: section.widgets.map((widget) => localizeWords(localizeWidget(widget, tr), tr)),
    ...(section.backdrop ? { backdrop: localizeWidget(section.backdrop, tr) as OverlayMapWidget } : {}),
  };
}

function localizeWords(widget: Widget, tr: SpecificationTranslator): Widget {
  if (widget.figures === undefined && widget.says === undefined && widget.overlayTag === undefined) return widget;
  return {
    ...widget,
    figures: widget.figures?.map((figure) => ({ ...figure, unit: tr(figure.unit) })),
    says: widget.says?.map((sentence) => ({ ...sentence, reads: tr(sentence.reads), whenEmpty: tr(sentence.whenEmpty) })),
    overlayTag: widget.overlayTag?.map((sentence) => ({
      ...sentence,
      wordingKey: tr(sentence.wordingKey),
      figures: sentence.figures.map((figure) => ({ ...figure, unit: tr(figure.unit) })),
    })),
  };
}

function localizeRelation(relation: RelationSpecification, tr: SpecificationTranslator): RelationSpecification {
  return {
    ...relation,
    label: tr(relation.label),
    relations: relation.relations?.map((child) => localizeRelation(child, tr)),
  };
}

function localizeDetail(detail: DetailSpecification, tr: SpecificationTranslator): DetailSpecification {
  return {
    ...detail,
    propertyGroups: detail.propertyGroups?.map((group) => ({ ...group, label: tr(group.label) })),
    relations: detail.relations?.map((relation) => localizeRelation(relation, tr)),
  };
}

function localizeWith(specification: DashboardSpecification, tr: SpecificationTranslator): DashboardSpecification {
  return {
    ...specification,
    title: tr(specification.title),
    subtitle: tr(specification.subtitle),
    compare: specification.compare ? { ...specification.compare, label: tr(specification.compare.label) } : undefined,
    sections: specification.sections.map((section) => localizeSection(section, tr)),
    detail: specification.detail ? localizeDetail(specification.detail, tr) : undefined,
  };
}

export function localizeSpecification(specification: DashboardSpecification, locale: string): DashboardSpecification {
  if (!translationsFor(specification, locale)) return specification;
  return localizeWith(specification, makeSpecificationTranslator(specification, locale));
}

/** The localiser's own walk with a translator that records, so a translations panel never misses a
 *  string the localiser reads. */
export function displayStringsOf(specification: DashboardSpecification): string[] {
  const seen: string[] = [];
  const recording = (<T extends string | undefined>(text: T): T => {
    if (text && !seen.includes(text)) seen.push(text);
    return text;
  }) as SpecificationTranslator;
  localizeWith(specification, recording);
  return seen;
}
