/**
 * Generic, model-agnostic dashboard contract.
 *
 * Trellis ships the *widgets* and a *binding resolver*; the model supplies the
 * mapping. A model declares one or more Things of archetype `Dashboard`, each
 * carrying a `specification` property (JSON) that conforms to {@link DashboardSpecification}.
 *
 * Nothing in this file names a domain (no domain-specific nouns at all).
 * Every domain word lives in the model's specification — see the discovery + resolver in
 * `src/api/dashboardApi.ts`.
 */
import type { HistoryBins, HistoryFold, HistoryFunction, HistoryPairing, OriginKind } from './vos';

/** The Thing property holding the JSON-encoded {@link DashboardSpecification}. */
export const DASHBOARD_SPECIFICATION_PROPERTY = 'specification';
/** The specification's reference to "the compare entity currently selected in the scope switcher", which
 *  inside a computed column is the row's own Thing. */
export const SCOPE_REFERENCE = '$scope';
/** The relationship saying what a Thing is. Every reader here follows it to resolve a type's members and
 *  the values they inherit, so both the walk and the subscription that has to carry it name the
 *  same predicate. */
export const IS_PREDICATE = 'is';
/** The property on a page's scope entity that says which clock offset its calendar is read in, which
 *  a `history` binding hands the platform so a fold by day or month is the entity's own day or month
 *  rather than the server's. The one property name this file states, like the specification's own. */
export const UTC_OFFSET_PROPERTY = 'utcOffsetSeconds';

export type NumberFormat =
  | 'integer'
  | 'decimal1'
  | 'decimal2'
  | 'percent'   // value is 0..1 → "81%"
  | 'percent1'  // value is 0..1 → "81.3%"
  | 'percentOutOf100'  // value is 0..100 → "81%"
  | 'hours'     // "2.8 h"
  | 'compact'   // 12_400 → "12.4k"
  | 'bytes'     // 32_500_000_000 → "30.3 GiB"
  | 'money'
  | 'latitude'   // signed degrees → "25.13° N"
  | 'longitude'  // signed degrees → "55.34° E"
  | 'utcOffset'; // seconds → "UTC+5:30"

/** A step of a history reduction as the specification writes it. A parameter — a percentile, a band's bound, a
 *  threshold — is a number, or a binding onto the model's own value (a setpoint a Thing declares,
 *  a bound a class Thing carries) resolved to the number before the platform is asked. A group of fewer
 *  than `minimumCount` values is left out before the next step. */
type BoundNumber = number | Binding;
export interface HistoryStepBinding {
  fold: HistoryFold;
  function: HistoryFunction;
  percentile?: BoundNumber;
  from?: BoundNumber;
  to?: BoundNumber;
  threshold?: BoundNumber;
  minimumCount?: number;
}

/**
 * A Binding is *how a widget slot gets its number/rows*. The `kind` set is
 * generic; the values (`state: 'active'`, `archetype: 'Device'`, property names)
 * are model-specific and come from the specification.
 *
 * The special thing reference `$scope` resolves to the compare-entity currently
 * selected in the page's scope switcher, or is averaged across all compare
 * entities when "All" is selected.
 */
export type Binding =
  | { kind: 'const'; value: number }
  /** Count of Things currently in a derived State, asked of the platform as a number so a figure of
   *  four hundred costs what a figure of four costs. `archetype` narrows the count to Things of that
   *  archetype; `excludeState` drops Things also in that state, so a funnel stage counts only Things
   *  that reached it and no further. */
  | { kind: 'stateCount'; state: string; scope?: ScopeReference; archetype?: string; excludeState?: string }
  /** Rows of Things currently in a State, enriched with their properties for a table.
   *  `excludeState` drops Things also in that state — for a funnel stage, set it to the next
   *  stage's state so the list shows only Things that reached this stage and no further. */
  | {
      kind: 'stateList';
      state: string;
      excludeState?: string;
      scope?: ScopeReference;
      limit?: number;
      archetype?: string;
      /** The stored properties each row carries, which the platform sends beside the id so a row
       *  arrives as it is drawn. A row's `id` and `name` always arrive; naming nothing here asks
       *  for nothing more, and a table drawing a column the binding does not name shows it empty.
       *
       *  A name the Thing does not hold is absent from the row rather than present and empty, so
       *  "no value" reads differently from "the value is nothing". An inherited value reaches the
       *  row like an owned one. A name the Thing holds by two inheritance paths is refused rather
       *  than guessed at, and the whole read fails saying which Thing and which name. */
      properties?: string[];
      computed?: ComputedColumn[];
    }
  /** Rows of every Thing of an archetype, whatever state each is in — the roster a `stateList`
   *  cannot express, since a Thing in no derived state appears in no state's list. Read from the
   *  client-side model index, so instances only: a sub-archetype is descended into, never listed.
   *  Rows are ordered by name, which is what makes a `limit`ed list the same list every time. */
  | {
      kind: 'thingList';
      archetype: string;
      scope?: ScopeReference;
      /** Keep only the Things this walk reaches from the page's scope Thing, one hop a step, as
       *  `related` walks; with no scope Thing chosen the list is not narrowed, as with `scope`. */
      via?: RelationStep[];
      limit?: number;
      computed?: ComputedColumn[];
      /** Keep only the rows the platform lists for this derived state, asked once for the roster.
       *  Unlike `stateList`, the rows are still the roster's own, so a table narrowed to a state
       *  carries every value the console holds for them. */
      inState?: string;
      /** Keep only the rows whose properties satisfy every comparison — the same comparisons an
       *  `aggregate` takes. */
      where?: PropertyFilter[];
    }
  /** Aggregate over Things of an archetype held in the model store (client-side). */
  | {
      kind: 'aggregate';
      archetype: string;
      reduction: 'count' | 'sum' | 'average' | 'min' | 'max';
      property?: string;
      where?: PropertyFilter[];
      scope?: ScopeReference;
    }
  /** A single property of a named/id'd Thing, or of the selected scope entity (`$scope`). */
  | { kind: 'property'; thing: string; property: string }
  /** What a Thing's relationships say rather than what its own properties store: follow `via` from the
   *  starting Thing and read the name of what that reaches, or the named `property` of it. The
   *  archetype a Thing `is`, the location it is `at`, the zone it `operates_in` — each is one
   *  step; a value two relationships away is two. `thing` names the starting Thing and defaults to the
   *  selected scope entity (`$scope`), which inside a computed column is the row's own Thing.
   *  A lone numeric value resolves as a number so it can feed a numeric column or a KPI;
   *  several matches resolve as their names in alphabetical order, joined with ", "; none
   *  resolves to null. With `identifier` it answers identifiers instead of names. */
  | { kind: 'related'; via: RelationStep[]; thing?: string; property?: string; identifier?: boolean }
  /** One Thing's property as the model holds it, for a widget that draws a shape or a grid rather than
   *  a figure: a GeoJson value resolves to its parsed geometry, a ChartShape to its geometry under
   *  `inChartUnits`, so no map draws it on the ground, and an object such as a grid as it is.
   *  `thing` and `via` reach the Thing as for `related`; nothing is answered unless exactly one is reached. */
  | { kind: 'value'; thing?: string; via?: RelationStep[]; property: string }
  /** The derived state a Thing currently holds, as a word for a status cell. `states` lists the
   *  candidates in priority order and the first one the Thing holds wins — derived states nest, so
   *  a Thing can hold several at once and a single-valued cell needs the model to say which state
   *  answers the question. Holding none of them resolves to null.
   *  Asks each listed state who is in it rather than asking each Thing which states it holds:
   *  the rows of one table share those answers, so a status column over a roster costs one
   *  request per listed state per refresh, not one request per row. */
  | { kind: 'stateOf'; states: string[]; thing?: string }
  /** Which of the listed verdicts a Thing holds, each carrying the target its range judged against.
   *  Resolves to one row per verdict held, with keys `state`, `reads`, `property`, `operator`,
   *  `target` and `value`.
   *
   *  Unlike `stateOf`, every candidate the Thing holds is reported rather than the first: ranges are
   *  independent criteria and several can hold at once, and a single-valued answer would hide that.
   *
   *  `property`, `operator` and `target` come from the range's own comparison, so the target named is
   *  the one the model tests and moving it in the model moves what the view says. A range that
   *  compares nothing — the criteria for a balance nobody assessed — reports them as null, which is
   *  how a withheld verdict stays distinct from a failed one. `value` is the Thing's own value for
   *  the property that comparison names, so the figure shown is the figure that was judged.
   *
   *  `via` walks from `thing` to what is actually judged, the way `related` does. A page can be
   *  scoped to one Thing only, and the Thing a view is about is not always the Thing the ranges
   *  hang off — a page about one Thing reads its verdicts off whatever Thing was judged about it.
   *  A walk reaching several judged Things reports every one, in name order.
   *
   *  Costs one range read per judged Thing per refresh, shared across every verdict binding on the
   *  page. The state reads are shared too, so a walk reaching several costs no extra ones. */
  | { kind: 'verdict'; states: VerdictCandidate[]; thing?: string; via?: RelationStep[] }
  /** Where one input came from, so an estimate and a measurement never look alike. Resolves to one
   *  row per Thing reached, with keys `origin`, `reads`, `source` and `resolvedAt`.
   *
   *  `origin` is read from what the model declares about the property, never from what the property
   *  is called: a value the Thing holds is `stated` or `measured` according to the kind of write its
   *  declaration accepts, a value only its archetype carries is `assumed`, and a value the model
   *  declares nothing about is `unknown`. A renamed property answers the same way, and silence is
   *  never reported as a measurement.
   *
   *  `reads` is the wording the specification gives that origin, and is the only wording there is — an origin
   *  the specification leaves unworded says nothing rather than something Trellis made up. `source` names
   *  what says so and `resolvedAt` when it last did: for an assumption, the archetype the value came
   *  from; otherwise what the `source` walk reaches from the Thing holding the value, which is how a
   *  fetched figure names its data source and a generated boundary says it was generated.
   *
   *  Costs no request: every answer is already in the loaded model. */
  | {
      kind: 'origin';
      property: string;
      thing?: string;
      via?: RelationStep[];
      reads: OriginWording;
      source?: OriginSource;
    }
  /** How a computed figure was worked out: the formula the model holds for it, and each input it
   *  reads. Resolves to one row per input, carrying `term` and — where the model computes the figure
   *  from a formula — that `formula` and the input's `value` on the Thing computing it.
   *
   *  Where the model reduces over members instead, the row carries a null `formula` and a
   *  `memberArchetype` rather than a value: the input is held by each member, so the Thing computing
   *  the figure has none, and a property of that name on it is some other property.
   *
   *  The inputs come from the model, never from taking `formula` apart: a client that parsed the
   *  criteria grammar would be a second parser that can disagree with the one the platform evaluates with. A
   *  formula's terms reached through a path are not among them, because a page cannot resolve one
   *  against the Thing it is showing.
   *
   *  A property the model does not derive resolves to `[]`, so a figure a service asserts shows no
   *  working rather than working Trellis invented. `via` walks to the Thing computing it, the way
   *  `related` and `verdict` do, and a walk reaching several returns each one's rows in turn.
   *
   *  Costs no request: the definition arrives with the Thing and its inputs are already resolved. */
  | { kind: 'working'; property: string; thing?: string; via?: RelationStep[] }
  /** One binding divided by another — a rate the aggregate ops cannot express, because a ratio of
   *  sums is not a sum of ratios. Resolves to null when the denominator is zero or non-numeric. */
  | { kind: 'ratio'; numerator: Binding; denominator: Binding }
  /** One row per compared Thing, carrying the listed numeric properties (leaderboard source). */
  | { kind: 'compareEntities'; properties: string[]; computed?: ComputedColumn[] }
  /** A reduction of an archetype's instances into fixed time buckets across the trailing window,
   *  answered by the platform (POST /api/temporal/aggregate). `happenedAt` names the property each
   *  member carries its event instant on, and `property` the value reduced — absent for a count,
   *  which reduces the members themselves. Buckets arrive oldest first.
   *
   *  **One bucket is a scalar.** A window as wide as its bucket is the trailing-window figure a tile
   *  shows, so a tile and the trace above it are one question asked at two granularities and cannot
   *  disagree.
   *
   *  `buckets` is how many points the line holds and `bucketsPerPoint` how many buckets each point
   *  covers. Points step one bucket on, so they overlap by the rest — which is how a line plots a
   *  figure covering an hour at every quarter hour, a shape the platform's own grid cannot take. A
   *  point is its buckets folded together, and adding needs no division, so a summed or counted
   *  point keeps the unit the tile shows.
   *
   *  An average is refused when a point covers several buckets: the average of the buckets is not
   *  the average of what went into them unless every bucket holds the same number of members, and
   *  nothing here knows that.
   *
   *  An outgoing `scope` narrows to the selected compare entity. The endpoint walks outward from a
   *  container only, so an inbound scope is refused rather than answered as though it had been
   *  applied. */
  | {
      kind: 'timeseries';
      archetype: string;
      happenedAt: string;
      property?: string;
      reduction: 'count' | 'sum' | 'average' | 'min' | 'max';
      bucketSeconds: number;
      buckets: number;
      /** Omitted means one, which is the platform's own grid. */
      bucketsPerPoint?: number;
      scope?: ScopeReference;
    }
  /** The newest point of a series, as the number a tile shows. The tile and the line beneath it then
   *  ask the platform one question — each answer costs a walk over every instance of the archetype —
   *  and the figure is a point of that line rather than a second reading that can disagree with it. */
  | { kind: 'latest'; series: Extract<Binding, { kind: 'timeseries' }> }
  /** Delegate to a model-side service via POST /api/endpoints/{subdomain}, for aggregation only
   *  the model's own service can do. `select` is a dot-path into the JSON reply, and a
   *  `$scope` anywhere in `body` is replaced with the selected compare-entity id (null for "All"),
   *  so the service can answer for the same entity the rest of the page is showing. */
  | { kind: 'service'; endpoint: string; body?: unknown; select?: string }
  /** One property's observation history on the page's scope entity, reduced by the platform
   *  (POST /api/temporal/reduce) through `steps` in order: the first reads the samples, each later one
   *  the previous step's groups. Resolves to one row per group, `{ key, value }`, in the platform's
   *  order — a fold by month of year answers keys `1`–`12`, a composite fold `H,D`, `all` one row.
   *  The offset the calendar is folded in is read off the scope entity's {@link UTC_OFFSET_PROPERTY}.
   *  The window is one of two: `windowSeconds` back from now, or the last `calendarYears` whole years in
   *  that offset, leaving out a year with fewer than `minimumDaysPerYear` days of readings.
   *  Resolves to nothing where no scope entity is selected — a series is one Thing's — and where the
   *  platform refuses the question, which it does past ten thousand groups.
   *
   *  Costs one request per distinct question per refresh: the same question from several widgets is
   *  asked once. The platform walks the property's retained samples once per question.
   *
   *  A `cell` first step pairs `property` with `pairedWith.property` at the same instants and keys each
   *  pair by the lower bounds of its two bins, `"21,14"`. With `answer: 'coverage'` the same question
   *  resolves to one row of how many readings it read, `{ samples, unpairedSamples, unusableSamples }`,
   *  instead of its groups; it is still asked once. With `answer: 'countedYears'` it resolves to the
   *  calendar years the platform counted, in order, and to nothing over `windowSeconds`. */
  | {
    kind: 'history';
    property: string;
    windowSeconds?: number;
    calendarYears?: number;
    minimumDaysPerYear?: number;
    steps: HistoryStepBinding[];
    bins?: HistoryBins;
    pairedWith?: HistoryPairing;
    answer?: 'groups' | 'coverage' | 'countedYears';
  };

/**
 * A column of a row-producing binding (`thingList`, `stateList`, `compareEntities`) derived per
 * row rather than read from a stored property. The binding resolves once per row with that row's
 * Thing as the scope, so `$scope` in it means "this row's Thing" — which is how a column holds
 * a live aggregate over the Thing's members (`aggregate`, `ratio`), what its relationships reach
 * (`related`), or the condition the platform derives for it (`stateOf`).
 *
 * The value lands on the row as it resolves: a number stays a number, text stays text. A binding
 * that resolves to a table or a series has nothing a cell can show and lands empty. A `thingList` keeps
 * its rows, for a widget that draws rows under a row; a table shows no such column.
 *
 * Cost: the rows of one resolution share their state reads, so `stateOf`, `stateCount` and
 * `stateList` columns cost one request per state name however many rows there are. A `timeseries`
 * or `service` column has no such sharing and costs one request per row on every refresh.
 */
export interface ComputedColumn {
  /** Row key the column lands on — what a LeaderMetric/TableColumn references. */
  key: string;
  value: Binding;
}

/**
 * One step of a binding's path — `related`'s, or `verdict`'s walk to the Thing the ranges judge:
 * which relationship to follow from the Things reached so far, and which of the Things it reaches to keep.
 * Unlike {@link RelationSpec}, which describes how to render a related Thing on a detail card, a
 * step only narrows a walk down to the neighbour the binding means.
 */
export interface RelationStep {
  predicate: string;
  /** 'out': the current Thing is the subject, follow to the targets. 'in': the reverse. Default 'out'. */
  direction?: 'out' | 'in';
  /** Keep only reached Things of this archetype — the filter for a predicate that reaches several. */
  archetype?: string;
  /** Keep only reached Things currently in this derived state. */
  inState?: string;
  /** Drop reached Things currently in this derived state — how a walk skips the work already
   *  finished and keeps only what is still open. */
  notInState?: string;
}

/** One column of a table a person composed from a kind's own declarations. */
export type ComposedColumn =
  /** A property the row carries, read straight off it. */
  | { source: 'property'; name: string; numeric?: boolean }
  /** What a path of links reaches from the row — the Thing's name, or a property of it. */
  | { source: 'path'; steps: RelationStep[]; property?: string; label: string }
  /** The first of these states the row holds. */
  | { source: 'state'; states: string[] };

/** What a composed table was made from: a kind of Thing, its columns, a filter and a sort. */
export interface Composition {
  kind: string;
  columns: ComposedColumn[];
  /** Keep only the rows holding this derived state. Live only: no read answers a state at an
   *  instant, so a composition carrying a moment carries no state. */
  inState?: string;
  /** Read the rows as the model stood at this instant, rather than as it stands. */
  moment?: string;
  /** Keep only the rows whose properties satisfy every comparison. */
  where?: PropertyFilter[];
  sortKey?: string;
  sortDirection?: 'ascending' | 'descending';
}

/**
 * A derived state a `verdict` binding asks about, with how it reads in words.
 *
 * The wording is the model's, never Trellis's — a client that supplied "falls short of" would be
 * naming a domain it must stay out of, and would say it in one language for every model. `{value}`
 * and `{target}` are substituted with the judged figure and the target the range tested it against,
 * formatted by the row that renders them; a placeholder the verdict has no figure for is dropped
 * along with the space beside it, which is how the same wording serves an unassessed balance.
 * Any other placeholder names a property of the judged Thing, such as `{panels}` or `{panels:integer}`.
 */
export interface VerdictCandidate {
  state: string;
  /** Left out, the held state's own wording is read, so a judgement worded on its range is not held twice. */
  reads?: string;
  /** Marks this state as one that offers what would move the judged figure, and the wording each
   *  offer reads as — `{term}` stands for the name the model declares for the input, in the reader's
   *  language, or the input's own name where the model declares none. Which
   *  inputs and which way come from the model: the judged figure's derived definition declares what
   *  it rises and falls with, and the held state's own comparison says which way the result must
   *  move to leave it. The author marks *where* levers appear; the arithmetic decides what. */
  levers?: { raise: string; lower: string };
}

/**
 * How each origin reads, in the model's own words — the same contract {@link VerdictCandidate}
 * keeps. Trellis knows that a value was stated, measured, assumed or unrecorded; it has no wording
 * for any of them, because the words belong to a domain it must stay out of and would be written in
 * one language for every model.
 *
 * `{source}` and `{resolvedAt}` are substituted with what says so and when it last did, and a
 * placeholder with nothing to put in it is dropped along with the space beside it — so one wording
 * serves a figure whose source is named and one whose is not. An origin left unworded draws no
 * line: a placeholder would read as an answer.
 */
export type OriginWording = Partial<Record<OriginKind, string>>;

/** Where to find what says a value is so: the path from the Thing holding the value to the Thing
 *  that produced it, and which property of that Thing records when it was last resolved. */
export interface OriginSource {
  via: RelationStep[];
  resolvedAt?: string;
}

export interface PropertyFilter {
  property: string;
  operator: '=' | '!=' | '>' | '>=' | '<' | '<=' | 'in';
  value: unknown;
}

/** Narrows a count/aggregate to Things related to the selected scope entity. */
export interface ScopeReference {
  /** Predicate name linking the scope entity to the counted Things. */
  viaPredicate: string;
  /** 'out' = scope is the Subject, 'in' = scope is the Target. Default 'out'. */
  direction?: 'out' | 'in';
}

export interface KpiWidget {
  type: 'kpi';
  title: string;
  value: Binding;
  format?: NumberFormat;
  unit?: string;
  target?: number;
  targetLabel?: string;
  /** Which direction is "good" for the delta + status colouring. Default 'up-good'. `neither-good`
   *  is for a delta that is a discrepancy rather than a trend — a measured area against the one
   *  somebody stated is worth noticing whichever way it went. */
  direction?: 'up-good' | 'down-good' | 'neither-good';
  /** Resolves to a signed change vs. the prior period, or to the discrepancy `neither-good`
   *  describes. */
  delta?: Binding;
  /** Resolves to number[] for the trend sparkline. */
  spark?: Binding;
  /** Resolves to the number the sparkline is read against — drawn as a dashed reference line. */
  sparkBaseline?: Binding;
  sparkBaselineLabel?: string;
  footnote?: string;
  /** Where the figure came from, drawn under it — an `origin` binding. A figure a reader cannot
   *  place is a figure they have to trust, so a tile showing a submitted number and a tile showing
   *  a fetched one say which they are. */
  origin?: Binding;
}

export interface FunnelStage {
  label: string;
  sublabel?: string;
  color?: string;
  count: Binding;
  /** Rows to show when this stage is clicked (drill-down). */
  drill?: Binding;
}

export interface FunnelWidget {
  type: 'funnel';
  title?: string;
  hint?: string;
  stages: FunnelStage[];
  drillColumns?: TableColumn[];
  /** Show a search box that filters the drill rows within a selected stage, or —
   *  with no stage selected — searches across every stage's rows at once. */
  searchable?: boolean;
  /** Row keys the search matches against. Default: every string-valued cell. */
  searchKeys?: string[];
  /** What this funnel's rows are called, in the model's own vocabulary. Names them in the
   *  search placeholder and the cross-stage results heading. Trellis never supplies this
   *  wording itself; absent, it falls back to the generic "rows". */
  searchNoun?: string;
  /** Clicking a drilled/searched row opens a detail window for that row's Thing. */
  rowDetail?: boolean;
}

export interface BulletRow {
  label: string;
  value: Binding;
  /** Track ceiling in the row's own units; the bar, target marker and band are drawn as a
   *  fraction of it. Default 1, so a 0..1 value fills the track — the utilization case. Set it
   *  (such as 200 for a percentage that can run past 100) so a value beyond 1 isn't pinned to the edge. */
  max?: number;
  /** Target marker, in the row's own units (0..{@link max}). */
  target?: number;
  /** Healthy band [lo, hi], in the row's own units (0..{@link max}). */
  band?: [number, number];
  /** Which way is "good". 'down-good' (default) keeps a value at or below target healthy, over the
   *  band critical — utilization. 'up-good' inverts it: at or above target is healthy, below the band
   *  is critical — a self-sufficiency / more-is-better metric. */
  direction?: 'up-good' | 'down-good';
  format?: NumberFormat;
}

export interface BulletWidget {
  type: 'bullet';
  title?: string;
  rows: BulletRow[];
}

export interface TableColumn {
  key: string;
  label: string;
  unit?: string;
  numeric?: boolean;
  format?: NumberFormat;
  /** 'badge' renders a status pill; 'agebar' renders value + inline severity bar; 'emphasis' draws text
   *  between `**` in bold and every other character as text; default text. */
  render?: 'text' | 'badge' | 'agebar' | 'id' | 'emphasis';
  /** Words in the cell's text that stand for another of the row's values: drawn as the value at `key`,
   *  and left out where the row holds none. The value stored is unchanged. */
  fill?: { words: string; key: string };
  /** A column holding the Thing's `wording`; the column shows, sorts by and exports its words in the page
   *  language, and the `key` column's cell where it has none. */
  wordingKey?: string;
  /** The words for each name the cells can hold; the column shows, sorts by, finds and exports them, and a
   *  name with no words as it is. */
  reads?: Record<string, string>;
  /** The badge colour for each name the cells can hold. In a column stating `reads` or `tones`, a name with
   *  no colour is neutral. */
  tones?: Record<string, BadgeTone>;
}

export interface EditableTableColumn extends TableColumn {
  /** The cell shows and sets the input its property is, or the one input that property's formula reads. `key` names
   *  the property. A cell no submitter may set stays a figure. */
  editable?: boolean;
}

export type BadgeTone = 'good' | 'warning' | 'critical';

export interface TableWidget {
  type: 'table';
  title?: string;
  hint?: string;
  columns: EditableTableColumn[];
  rows: Binding;
  minWidth?: number;
  /** Column key to sort by initially. */
  sortKey?: string;
  sortDirection?: 'ascending' | 'descending';
  /** Cap the table body at this many rows; further rows scroll vertically under the pinned header.
   *  Only the rows inside that window reach the document, so the cap is also what lets a roster
   *  binding drop its `limit` — sorting and searching still run over every row it returned. */
  visibleRows?: number;
  /** Show a search box above the table that filters its rows. */
  searchable?: boolean;
  /** Row keys the search matches against. Default: every string-valued cell. */
  searchKeys?: string[];
  /** Clicking a row opens a detail window for that row's Thing. */
  rowDetail?: boolean;
  /** The rows drawn as the chosen ones. The cell need not be a shown column. */
  markedWhere?: CellEquals;
}

export interface CellEquals {
  key: string;
  equals: string | number;
}

export type ListDetailColumnField = Omit<TableColumn, 'label'> & { label?: string; shownWhere?: CellEquals };

export interface ListDetailFiguresField {
  label?: string;
  wording: string;
  figures: Record<string, Binding>;
  format?: NumberFormat;
  shownWhere?: CellEquals;
}

export interface ListDetailLine {
  key: string;
  /** Draws the cell as a link of this kind. A `web` cell that is not an http or https address stays text. */
  link?: 'web' | 'email' | 'telephone';
}

/** The Things the chosen row relates to, each with its own lines. `rows` is resolved with the row's Thing as `$scope`. */
export interface ListDetailThingsField {
  label?: string;
  rows: Binding;
  nameKey: string;
  lines: ListDetailLine[];
  shownWhere?: CellEquals;
}

export type ListDetailField = ListDetailColumnField | ListDetailFiguresField | ListDetailThingsField;

export interface ListDetailWidget {
  type: 'listDetail';
  title?: string;
  hint?: string;
  rows: Binding;
  /** `wordingKey` names a column holding the Thing's `wording`; its words in the page language label the
   *  row, and the `key` column does where it has none. */
  label: { key: string; wordingKey?: string };
  badge?: { key: string };
  detail: ListDetailField[];
}

export interface GanttWidget {
  type: 'gantt';
  title?: string;
  hint?: string;
  /** Resolves to GanttRow[]: { row: string, bars: { label?, start, end, color? }[] }, start/end in 0..1. */
  rows: Binding;
  ticks?: string[];
  /** 0..1 position of the "now" marker. */
  now?: number;
}

export interface LeaderMetric {
  key: string;
  label: string;
  format?: NumberFormat;
  direction?: 'up-good' | 'down-good';
  /** Contribution to the weighted score (0..1). Metrics without a weight don't score. */
  weight?: number;
  /** The value that scores full marks. Left out, it is 100 for an `up-good` metric and 0 for a
   *  `down-good` one. */
  best?: number;
  /** The value that scores nothing. Left out, it is 0 for an `up-good` metric and 100 for a
   *  `down-good` one. A metric stating both bounds scores the same under either direction. */
  worst?: number;
}

export interface LeaderboardWidget {
  type: 'leaderboard';
  title?: string;
  hint?: string;
  entities: Binding;
  metrics: LeaderMetric[];
  labelKey?: string;
  sublabelKey?: string;
}

export interface ExceptionBucket {
  label: string;
  value: Binding;
  severity: 'good' | 'warning' | 'critical';
}

export interface ExceptionWidget {
  type: 'exceptionBar';
  title?: string;
  hint?: string;
  buckets: ExceptionBucket[];
  note?: string;
}

/** One judged quantity read as a sentence: what was measured, what it was judged against, and the
 *  verdict in the model's own words. A row shows every verdict its binding reports. */
export interface VerdictRow {
  label: string;
  verdicts: Binding;
  /** Applied to both the judged figure and the target, so a sentence cannot show them in
   *  different units. */
  format?: NumberFormat;
  unit?: string;
}

export interface VerdictWidget {
  type: 'verdict';
  title?: string;
  hint?: string;
  rows: VerdictRow[];
}

/** One figure whose working is shown: what it is called here, the figure itself, and the inputs it was
 *  worked out from. */
export interface WorkingRow {
  label: string;
  /** Resolves to the figure. Usually a `property` or `related` binding onto the same value `working`
   *  describes, so the result shown is the result the inputs were combined into. */
  value: Binding;
  /** A `working` binding: the formula and each input with its current value. */
  working: Binding;
  format?: NumberFormat;
  unit?: string;
}

/** How each figure was worked out, under the figure itself. A row whose working resolves to nothing —
 *  a figure a service asserts rather than one the model derives — shows its value and no working,
 *  because the client has no account of its own to put there. */
export interface WorkingWidget {
  type: 'working';
  title?: string;
  hint?: string;
  rows: WorkingRow[];
}

/** The seven statistics a range bar stacks for one period, each a binding resolving to groups — one
 *  per month for the monthly bars, one for the whole window for the annual bar. Named as a climate
 *  summary names them: the extremes ever recorded, the design values (a high percentile and a low
 *  one), the average of the daily highs and lows, and the mean. */
export interface RangeSeries {
  recordedHigh: Binding;
  designHigh: Binding;
  averageHigh: Binding;
  mean: Binding;
  averageLow: Binding;
  designLow: Binding;
  recordedLow: Binding;
}

/** A band drawn behind a chart between two bounds the model states — a comfort zone, a danger limit.
 *  A bound left unbound runs to the chart's edge, which is how a limit with no upper end is drawn.
 *  The colour is the specification's: a band means what the model says it means, and the widget colours nothing
 *  of its own. */
export interface RangeBand {
  label: string;
  from?: Binding;
  to?: Binding;
  colour: string;
}

/** Twelve stacked range bars, one a month, against bands the model declares, with the same statistics
 *  over the whole window as one bar beside them. Each bar stacks design low to average low, average
 *  low to mean, mean to average high and average high to design high, draws the mean as a line across
 *  it, and the recorded low and high as open circles. `floor` and `ceiling` fix the axis; absent, it
 *  fits the data and the bands. The window label is read off the bindings. */
export interface RangeBarWidget {
  type: 'rangeBar';
  title?: string;
  hint?: string;
  months: RangeSeries;
  annual?: RangeSeries;
  bands?: RangeBand[];
  format?: NumberFormat;
  unit?: string;
  floor?: number;
  ceiling?: number;
}

/** The five figures a box plot draws for one period, each a binding resolving to groups, one per month for
 *  the monthly boxes and one for the whole window for the annual box. Which percentile each is, is the
 *  binding's own step; the 5th, 25th, 50th, 75th and 95th are the usual five. */
export interface BoxSeries {
  whiskerLow: Binding;
  boxLow: Binding;
  median: Binding;
  boxHigh: Binding;
  whiskerHigh: Binding;
}

/** Twelve boxes, one a month, against bands the model declares, with the same figures over the whole
 *  window as one box beside them. Each box runs from `boxLow` to `boxHigh` with the median across it,
 *  and a line from `whiskerLow` to `whiskerHigh` through it. `floor` and `ceiling` fix the axis; absent,
 *  it fits the data and the bands. */
export interface BoxPlotWidget {
  type: 'boxPlot';
  title?: string;
  hint?: string;
  months: BoxSeries;
  annual?: BoxSeries;
  bands?: RangeBand[];
  format?: NumberFormat;
  unit?: string;
  floor?: number;
  ceiling?: number;
}

/** Shares drawn as a rose: each row of `cells` sits in the sector its `bearingKey` names (degrees, nought north,
 *  clockwise), coloured and labelled by the row. It states either `counts` or `shareKey`.
 *  `counts` is a `history` binding folded by `value` (one rose) or `monthOfYear,value` (a rose a month, all on one
 *  scale) and counted, keyed by the `id` of a row. The rows of one sector stack outward by `classOrderKey`, and each
 *  wedge's reach is its share of the hours counted under a declared cell.
 *  `shareKey` names the column that holds a row's own share, in percent. Each row is one petal, and the list under the
 *  rose gives every row's share by `classOrderKey`, a row with no bearing among them. */
export interface PolarSharesWidget {
  type: 'polarShares';
  title?: string;
  hint?: string;
  counts?: Binding;
  shareKey?: string;
  cells: Binding;
  bearingKey: string;
  classOrderKey: string;
  classLabelKey: string;
  classColourKey: string;
  /** A column holding the class Thing's `wording`; its words in the page language label the class, and
   *  the `classLabelKey` column does where it has none. */
  classWordingKey?: string;
}

/** The parts of a whole, each row one slice as wide as its share. What the shares leave of 100 is named as not used. */
export interface PieWidget {
  type: 'pie';
  title?: string;
  hint?: string;
  rows: Binding;
  /** A column in percent. */
  shareKey: string;
  labelKey: string;
  /** A column holding the part's `wording`; its words in the page language label the part, and the
   *  `labelKey` column does where it has none. */
  wordingKey?: string;
  colourKey: string;
  orderKey?: string;
  /** A row holding a number above nought here is laid over the others: it is listed and has no slice. */
  laidOverKey?: string;
  /** What a part measures and what the whole measures, both in `unit`, shown for the part a reader points at. */
  amountKey?: string;
  wholeKey?: string;
  format?: NumberFormat;
  unit?: string;
}

/** A box for each part of a whole. On a page that takes edits a reader moves a part's share up and down, within the
 *  limits and by the step the model declares for `property`. */
export interface ShareBoxesWidget {
  type: 'shareBoxes';
  title?: string;
  hint?: string;
  rows: Binding;
  /** The property of each row's Thing that holds the share a person set, in percent. While it holds none, the box shows
   *  the figure the model falls back to. */
  property: string;
  labelKey: string;
  /** A column holding the part's `wording`; its words in the page language label the part, and the
   *  `labelKey` column does where it has none. */
  wordingKey?: string;
  colourKey: string;
  orderKey?: string;
  /** A row holding a number above nought here is laid over the others, so neither takes room from the other. */
  laidOverKey?: string;
  /** What a part measures, in `unit`. */
  amountKey?: string;
  format?: NumberFormat;
  unit?: string;
  /** A column holding an identifier. Choosing the box opens the sections whose `popUpFor` is that identifier. */
  popUpKey?: string;
}

/** Items a reader ticks and unticks, listed under their groups. On a page that takes edits a tick sets `property` on the
 *  item's own Thing; elsewhere the boxes only show what is included. */
export interface CheckListWidget {
  type: 'checkList';
  title?: string;
  hint?: string;
  rows: Binding;
  /** The yes-or-no property of each row's Thing that holds a person's choice. While it holds none, the box shows the
   *  `inForceKey` column. */
  property: string;
  /** A column holding 1 for an item the model includes and 0 for one it leaves out. */
  inForceKey: string;
  /** A row holding 0 here cannot be ticked, because it does not suit the page's Thing. One already ticked can be unticked. */
  availableKey?: string;
  labelKey: string;
  /** A column holding the item's `wording`; its words in the page language label the item, and the
   *  `labelKey` column does where it has none. */
  wordingKey?: string;
  /** A column holding the identifier of the item's group. */
  groupKey: string;
  /** The identifiers of the groups listed, in order. An item of any other group is not drawn. */
  groups: string[];
  /** States whose wording says why an item is included or left out. Every one the item holds is given beside it. */
  reasons?: string[];
  format?: NumberFormat;
}

/** What one Thing is judged on: each row a criterion, with its result and the reason. */
export interface CriteriaListWidget {
  type: 'criteriaList';
  title?: string;
  hint?: string;
  rows: Binding;
  /** Answers the identifier of the Thing judged. */
  judged: Binding;
  labelKey: string;
  /** A column holding the criterion's `wording`; its words in the page language label the criterion, and the
   *  `labelKey` column does where it has none. */
  wordingKey?: string;
  orderKey?: string;
  /** A computed `thingList` column of the states that answer the criterion. The one the judged Thing holds gives the
   *  reason, in its own wording. */
  answersKey: string;
  /** The column of each answer holding the wording of the result it gives. */
  resultKey: string;
  format?: NumberFormat;
}

/** One axis of a density grid: what its property is called and the unit its bins are written in. */
export interface DensityGridAxis {
  label: string;
  unit?: string;
}

/** A shape drawn over a density grid, such as a comfort zone, or a line, such as a humidity curve.
 *  `shape` is a `value` binding onto a `vos.ChartShape`, a GeoJSON Polygon or LineString whose coordinates are in the
 *  chart's own units, across then up; a polygon is filled faintly and a line is not. `label` names it in the list
 *  under the chart. A line that states `percentAtEnd` instead is drawn thin, with that percentage written at its last
 *  point, and is not in the list. */
interface DensityGridOutline {
  label?: string;
  percentAtEnd?: number;
  colour: string;
  shape: Binding;
}

/** The hours two readings of one Thing spent together in each cell of their bins, as a grid shaded by
 *  each cell's share of the hours counted. `cells` is a `history` binding whose first step is `cell`,
 *  counted; across is its `property`, up its `pairedWith.property`, each cell as wide as its axis's
 *  bins. `coverage` is the same binding with `answer: 'coverage'`: where some readings had no partner
 *  at their instant, a note says how many, since the grid leaves them out. */
export interface DensityGridWidget {
  type: 'densityGrid';
  title?: string;
  hint?: string;
  cells: Binding;
  coverage?: Binding;
  across: DensityGridAxis;
  up: DensityGridAxis;
  outlines?: DensityGridOutline[];
}

/** A grid of numbers over the ground, each cell drawn where its point lies on a Web Mercator map with
 *  no imagery under it, and an outline dashed over the cells. `grid` and `outline` are `value` bindings, and the
 *  outline is a shape on the ground, never a `vos.ChartShape`. Present, `classes` colour each cell by the first class
 *  holding its value; absent, one hue runs from `floor` to `ceiling` (the grid's own range when left
 *  out), `logarithmic` placing each value by its order of magnitude. An unknown value is left blank. `over` is a
 *  second grid, each of its cells at or above `atLeast` drawn in one colour over the first grid's, and `point` marks
 *  one place. */
export interface GridMapWidget {
  type: 'gridMap';
  title?: string;
  hint?: string;
  grid: Binding;
  outline?: Binding;
  over?: { grid: Binding; atLeast: Binding; label: string; colour: string };
  point?: { latitude: Binding; longitude: Binding; label: string };
  classes?: RangeBand[];
  floor?: number;
  ceiling?: number;
  scale?: 'linear' | 'logarithmic';
  format?: NumberFormat;
  unit?: string;
}

/** Places on the page's basemap, inside the border `outline` reads through a `value` binding. Each of `circles` and
 *  `places` is a row binding, one row for each circle or place, whose latitude and longitude are in the columns it
 *  names; a row without them is left out. A circle's `radiusKey` column is in metres, so it keeps its size on the
 *  ground at every zoom. A place is drawn as its `numberKey` number, filled where its `filledKey` column holds
 *  something and as an outline where it does not; without a `filledKey` every place is filled. `arrow` points away
 *  from the direction `fromDegrees` answers, nought north, clockwise, as a wind blows.
 *
 *  `outlines`, `lines` and `plots` are row bindings too, drawn in that order over the circles. An outline's
 *  `shapeKey` column holds a Polygon, and a line's `lineKey` column a LineString, drawn as wide on the ground as its
 *  `widthKey` column says in metres. A plot is a rectangle around its position, `widthKey` metres along its
 *  `bearingKey` direction and `depthKey` metres across it. A plot's `colourKey` and `wordingKey` columns, where they
 *  hold something, stand for its `colour` and `label`, so a kind in the model gives its plots their colour and words.
 *  A plot that several entries list is drawn once, by the last of them. A line without a `widthKey` is as wide as its
 *  entry's `widthMetres` says, for a line whose own width is too small to be seen on a map.
 *
 *  A reader switches each of `groups` on and off with everything whose `group` is its `key`. A group that `startsOff`
 *  is drawn once a reader switches it on.
 *
 *  `zones` are the parts of the site with uses and limits of their own, which a person who may change the study draws,
 *  changes and removes. */
export interface PlacesMapWidget {
  type: 'placesMap';
  title?: string;
  hint?: string;
  outline: Binding;
  groups?: { key: string; label: string; startsOff?: boolean }[];
  circles?: { label: string; colour: string; group?: string; rows: Binding; latitudeKey: string; longitudeKey: string; radiusKey: string }[];
  places?: {
    label: string;
    colour: string;
    rows: Binding;
    latitudeKey: string;
    longitudeKey: string;
    numberKey?: string;
    filledKey?: string;
    group?: string;
    /** These are the entrances of the study, which a person who may change it marks, moves and removes on the map. They
     *  belong to no group, because a person can mark them only while they are drawn. */
    markedAsEntrances?: boolean;
    /** A column holding 1 for an entrance with a mobility hub and 0 for one without, which a person switches under `mobilityHubLabel`. */
    mobilityHubKey?: string;
    mobilityHubLabel?: string;
  }[];
  outlines?: { label: string; colour: string; group?: string; rows: Binding; shapeKey: string }[];
  lines?: { label: string; colour: string; group?: string; rows: Binding; lineKey: string; widthKey?: string; widthMetres?: number }[];
  plots?: {
    label: string;
    colour: string;
    group?: string;
    rows: Binding;
    latitudeKey: string;
    longitudeKey: string;
    widthKey: string;
    depthKey: string;
    bearingKey: string;
    colourKey?: string;
    wordingKey?: string;
  }[];
  arrow?: { label: string; fromDegrees: Binding };
  zones?: PlacesMapZones;
}

/** A row of `rows` is a zone where its `layerKindKey` column holds `layerKind`, so other layers of the site may be among the rows.
 *  Its `usesNotAllowedKey` column holds the identifiers of uses, as a `related` binding with `identifier` answers them.
 *  `uses` lists every use, worded by its `wordingKey` column. `limits` names the limits a person may state, and
 *  `limitsStated` lists those that are stated, each with its zone, limit, figure and source in the columns named. */
export interface PlacesMapZones {
  label: string;
  colour: string;
  rows: Binding;
  shapeKey: string;
  layerKindKey: string;
  layerKind: string;
  usesNotAllowedKey: string;
  sourceKey: string;
  uses: Binding;
  wordingKey: string;
  limitsStated: Binding;
  zoneKey: string;
  limitKey: string;
  figureKey: string;
  limitSourceKey: string;
  limits: { codeLimit: string; label: string; unit?: string }[];
}

/** Values along a line, from a one-row (west to east) or one-column (south to north) `vos.Grid` the
 *  page's own Thing holds, read through a `value` binding, each point a cell's size further along. The
 *  stretch from `span.from` to `span.to` metres along the line is shaded, and its lowest and highest
 *  value and their difference are written under the chart; with no span, the whole line's. What the
 *  values are is the page's to say, in its title and `unit`. */
export interface ProfileLineWidget {
  type: 'profileLine';
  title?: string;
  hint?: string;
  profile: Binding;
  span?: { from: Binding; to: Binding };
  format?: NumberFormat;
  unit?: string;
}

/** A grid's values drawn as a raised surface in 3D, shaded on one hue from the lowest value to the highest.
 *  `surface` is a `value` binding onto a `vos.Grid` the page's own Thing holds. Each point rises by its value
 *  above the lowest, times `exaggeration` (one when left out), the box kept between eight hundredths and
 *  four tenths of the grid's larger side. The 3D drawing loads only when the widget is shown. What the
 *  values are is the page's to say, in its title and `unit`. */
export interface RaisedSurfaceWidget {
  type: 'raisedSurface';
  title?: string;
  hint?: string;
  surface: Binding;
  exaggeration?: number;
  format?: NumberFormat;
  unit?: string;
}

/** One part of a depth profile: what it is called, the row key holding its value, and its colour. */
interface DepthProfilePart {
  label: string;
  key: string;
  colour: string;
}

/** One row a layer, top down by `orderKey` (or in the order the rows arrive), each named by `labelKey`.
 *  Several parts stack across a row; one part draws a bar from the floor. A row holding no number for
 *  any part is left out. `floor` and `ceiling` fix the axis; absent, it runs from nought to the largest
 *  row. */
export interface DepthProfileWidget {
  type: 'depthProfile';
  title?: string;
  hint?: string;
  rows: Binding;
  labelKey: string;
  /** A column holding the layer Thing's `wording`; its words in the page language label the layer, and
   *  the `labelKey` column does where it has none. */
  wordingKey?: string;
  orderKey?: string;
  parts: DepthProfilePart[];
  format?: NumberFormat;
  unit?: string;
  floor?: number;
  ceiling?: number;
}

/** One line of a series chart: what it is called in the legend, and the binding whose groups it
 *  joins — a `history` binding folded by a calendar period or by the months of the year. `scale`
 *  multiplies each value for display in the unit the chart states, such as 3.6 for metres a second
 *  drawn as kilometres an hour. */
interface LineSeriesEntry {
  label: string;
  value: Binding;
  scale?: number;
}

/** Several series over one calendar axis, one line with a point per group each, on one scale — the
 *  monthly means of the daily high, mean and low across the window. Series take the categorical
 *  palette in the order listed; the legend names them. A series the platform answered nothing for is
 *  left out. `floor` and `ceiling` fix the axis; absent, it fits the data and the bands. */
export interface LineSeriesWidget {
  type: 'lineSeries';
  title?: string;
  hint?: string;
  series: LineSeriesEntry[];
  bands?: RangeBand[];
  format?: NumberFormat;
  unit?: string;
  floor?: number;
  ceiling?: number;
}

/** One part of each bar: what it is called, the `history` binding whose groups it draws, and its colour, the
 *  categorical palette's next where none is given. */
interface ColumnsSeriesEntry {
  label: string;
  value: Binding;
  colour?: string;
}

/** One bar per group, its parts stacked from nought in the order `series` lists them, every binding folded the
 *  same way; parts under nought stack downwards. The bars stand in the order the platform answers the groups,
 *  and a part it answered nothing for is left out of that bar. The legend names the parts where there is more
 *  than one. A fold by month of year names its bars by month. */
export interface ColumnsWidget {
  type: 'columns';
  title?: string;
  hint?: string;
  series: ColumnsSeriesEntry[];
  format?: NumberFormat;
  unit?: string;
}

interface HistoryTableColumn {
  label: string;
  value: Binding;
  format?: NumberFormat;
  unit?: string;
}

/** A row for each period and a column for each of `series`, every one a `history` binding folded last by the
 *  same period. A period a column's question answers nothing for is blank in that column. */
export interface HistoryTableWidget {
  type: 'historyTable';
  title?: string;
  hint?: string;
  series: HistoryTableColumn[];
}

/** Twelve bars, one a month, each from `low` (or nought) to `value`, both `history` bindings folded
 *  last by `monthOfYear`. A bar takes the colour of the first class holding its value. `note` is a
 *  second monthly figure written under each month, and `bearing` draws an arrow under each month the
 *  rows name, pointing the way `bearingKey` gives in degrees, nought north, clockwise. `monthWords`
 *  names the months by the model's own words; left out, the reader's language names them. */
export interface MonthStripWidget {
  type: 'monthStrip';
  title?: string;
  hint?: string;
  value: Binding;
  low?: Binding;
  scale?: number;
  classes?: RangeBand[];
  note?: { value: Binding; format?: NumberFormat; unit?: string };
  bearing?: { rows: Binding; monthKey: string; bearingKey: string };
  monthWords?: { rows: Binding; orderKey: string; wordingKey: string };
  icon?: string;
  format?: NumberFormat;
  unit?: string;
}

export type OverlayDrawing = 'classTint' | 'bearingLines' | 'leaningDrops' | 'arcDisc';

export const OVERLAY_DRAWINGS: readonly OverlayDrawing[] = ['classTint', 'bearingLines', 'leaningDrops', 'arcDisc'];

/** A map of the page's subject, its border read through `outline`, with drawings over it for the month a
 *  bulletin shows, each read from `history` bindings folded last by `monthOfYear`. A bulletin declares it as
 *  its `backdrop`, and each page lists in `overlays` the drawings it shows. `classTint` takes the colour of
 *  the first class holding the month's value, stronger the higher the month stands in the year;
 *  `bearingLines` run along the month's bearing at its speed, straight from `straightAt`; `leaningDrops` fall
 *  more thickly the higher the month's value, leaning along the lines' bearing fully from `fullLeanAt`;
 *  `arcDisc` crosses the month's arc over the north-up map, larger the higher the month's value. The arc runs from
 *  its start bearing to its end bearing, rising with the height of its top, all in degrees. `straightAt` and
 *  `fullLeanAt` are in the speed's unit after its `scale`. A month with no figure for a drawing draws nothing for it. */
export interface OverlayMapWidget {
  type: 'overlayMap';
  title?: string;
  hint?: string;
  outline?: Binding;
  classTint?: { value: Binding; scale?: number; classes: RangeBand[] };
  bearingLines?: {
    speed: Binding;
    scale?: number;
    bearing: { rows: Binding; monthKey: string; bearingKey: string; wordingKey: string };
    straightAt: number;
  };
  leaningDrops?: { value: Binding; fullLeanAt: number };
  arcDisc?: {
    value: Binding;
    scale?: number;
    arc: { rows: Binding; monthKey: string; startBearingKey: string; endBearingKey: string; topHeightKey: string };
  };
  monthWords?: { rows: Binding; orderKey: string; wordingKey: string };
}

/** A sentence of the tag an overlay map writes for the month shown: the description's `translations` word it
 *  under `wordingKey`, each figure put where it names its `key`, read at that month. `{month}` and `{bearing}`
 *  are the month's words and the words of the bearing row's Thing. A figure's `scale` multiplies its value
 *  into the unit shown, as a month strip's does. */
export interface OverlaySentence {
  wordingKey: string;
  figures: { key: string; value: Binding; scale?: number; format?: NumberFormat; unit?: string }[];
}

/** A bulletin page names what its section's `backdrop` draws while it is shown, and the tag it writes. */
export interface Overlaid {
  overlays?: OverlayDrawing[];
  overlayTag?: OverlaySentence[];
}

/** A figure put into a widget's title, hint and sentences where they name its `key`. `value` reads one
 *  number, or a held state's words where it is a `verdict` binding. `months` lists the months of a
 *  month strip whose drawn value is at or above, or below, a bound. */
export interface WidgetFigure {
  key: string;
  value?: Binding;
  months?: { atOrAbove?: Binding; below?: Binding };
  format?: NumberFormat;
  unit?: string;
}

/** A sentence drawn under a widget. `whenEmpty` is read instead where a list of months it names is
 *  empty; without it, the sentence is left out. */
export interface WidgetSentence {
  reads: string;
  whenEmpty?: string;
}

/** Words with figures any widget may carry. A title, hint or sentence with any figure unanswered is left out whole. */
export interface Worded {
  figures?: WidgetFigure[];
  says?: WidgetSentence[];
}

/** The hours the sun rises and sets in each month, as the model holds them: a row a month, `monthKey` its number
 *  from one, the hours in the clock the cells are folded in. A month with no hours breaks the curves. */
interface SunHours {
  rows: Binding;
  monthKey: string;
  sunriseKey: string;
  sunsetKey: string;
}

/** Every hour of every day of the year, or of every month, as one cell coloured by value — a `history`
 *  binding — painted on a canvas because the grid can be thousands of cells. Over a column a month,
 *  `sun` draws the sunrise and sunset curves; over a column a day it draws none. The ramp is one hue,
 *  light at the floor and dark at the ceiling, with a scale legend; `floor` and `ceiling` fix it,
 *  absent it fits the data. */
export interface HeatmapWidget {
  type: 'heatmap';
  title?: string;
  hint?: string;
  /** Folded by `hourOfDay,dayOfYear` for a column a day, or by `monthOfYear,hourOfDay` for a column a month. */
  value: Binding;
  sun?: SunHours;
  /** Present, each cell takes the colour of the first class holding its value, from inclusive and to
   *  exclusive, and the legend gives each class's share of the cells; a cell no class holds is not painted. */
  classes?: RangeBand[];
  format?: NumberFormat;
  unit?: string;
  floor?: number;
  ceiling?: number;
}

/** One class of a stacked share chart: what it is called, the colour the model gives it, and the
 *  binding whose groups are its share of each month — a `history` binding folded by `monthOfYear`
 *  with `ShareWithin` between the class's bounds, answering a fraction. */
interface StackedSharesClass {
  label: string;
  /** The colour as written, or bound to the class Thing's own — so the model colours its classes. */
  colour: string | Binding;
  share: Binding;
  /** Its share of the whole window: the same question folded by `all`, drawn as a column after December. */
  annual?: Binding;
}

/** Classes read from the model rather than listed: `groups` is a row binding, one row per group Thing,
 *  carrying its order, label and colour under the keys named; `counts` is a `history` binding folded by
 *  `monthOfYear,value` and counted, keyed by each group's `id`; `annual`, folded by `value`, is the column
 *  for the whole window. Each share is a group's hours over the hours counted under a declared group. */
export interface StackedSharesCounted {
  counts: Binding;
  annual?: Binding;
  groups: Binding;
  orderKey: string;
  labelKey: string;
  colourKey: string;
  /** A column holding the group Thing's `wording`; its words in the page language label the group, and
   *  the `labelKey` column does where it has none. */
  wordingKey?: string;
}

/** Twelve bars, one a month, each stacked from the classes' shares in the order listed, the first at
 *  the bottom — the thermal-stress distribution across the year. The shares are the model's answers
 *  and the colours the model's; the widget scales nothing to a hundred, so classes that do not sum
 *  to one draw a bar that does not reach the top. A class the platform answered nothing for is left
 *  out, and so is a month no class was answered for. */
export interface StackedSharesWidget {
  type: 'stackedShares';
  title?: string;
  hint?: string;
  classes: StackedSharesClass[];
  /** Present, the classes come from it and `classes` is not read. */
  counted?: StackedSharesCounted;
}

/** One direction of a diverging bar: what it is called, the binding whose groups are its monthly
 *  figures — a `history` binding folded by `monthOfYear` — and the threshold the figures were counted
 *  against, bound to the model's own value so the legend names the number the model holds. */
export interface DivergingBarSide {
  label: string;
  value: Binding;
  threshold?: Binding;
}

/** Twelve months, each one bar rising above a line and one falling below it, on one scale — the
 *  cooling and heating degree days. The up side takes the warm tone, the down side the cool one. A
 *  month neither side was answered for is left out. */
export interface DivergingBarWidget {
  type: 'divergingBar';
  title?: string;
  hint?: string;
  up: DivergingBarSide;
  down: DivergingBarSide;
  format?: NumberFormat;
  unit?: string;
}

/** One series of a small-multiples panel: what it is called, the binding whose groups are its figure
 *  per month and hour — a `history` binding folded by `monthOfYear,hourOfDay` — and how it is written. */
interface SmallMultiplesSeries {
  label: string;
  value: Binding;
  unit?: string;
  format?: NumberFormat;
}

/** Twelve monthly panels, each a bar an hour on one scale and a line through the hours on another —
 *  the humidity and the temperature through the day — with a band the model states drawn behind the
 *  line on the line's scale. A month neither series was answered for is left out. */
export interface SmallMultiplesWidget {
  type: 'smallMultiples';
  title?: string;
  hint?: string;
  bars: SmallMultiplesSeries;
  line: SmallMultiplesSeries;
  band?: RangeBand;
}

/** A value a person supplies before pressing — typed, or chosen by name from the Things a binding
 *  lists. Sent to the endpoint under `key`: as a number where `kind` is 'number', as the names
 *  chosen where it is 'multichoice', as the lines typed where it is 'lines', as text otherwise, and not at all where an optional value was
 *  left empty, because an endpoint reading "" as an answer would be answering a question nobody
 *  asked. */
export interface AskedValue {
  key: string;
  label: string;
  /** How it is entered. 'choice' offers the rows `options` resolves to, by wording, and takes the
   *  name of one of them; 'multichoice' offers the same rows and takes as many as are chosen; 'secret' is typed
   *  masked, for a password; 'lines' takes several typed entries, one on each line. Default 'text'. */
  kind?: 'text' | 'number' | 'datetime' | 'secret' | 'choice' | 'multichoice' | 'lines';
  options?: Binding;
  /** What is drawn beside each name in the roster. A field chosen from a roster draws no columns,
   *  so this is what says which values its rows carry, the way a table's columns do. */
  shows?: string[];
  optional?: boolean;
}

/** Where the answer to one asked field is written on a Thing: a property, named by the full path of the kind that
 *  declares it, or a relationship to the one Thing that was chosen. */
export type ValueWrittenTo =
  | {
      property: string;
      type: string;
      /** Kept as words by language, under the language the page is read in. */
      worded?: boolean;
    }
  | { predicate: string };

/** A value the page itself states, such as the no of a press that ends something. */
export interface StatedValue {
  property: string;
  type: string;
  value: string | number | boolean;
}

/** A Thing a form adds to the model, by the key of each asked field. */
export interface ThingAddition {
  archetype: string;
  /** The key of the field whose answer is the Thing's name. */
  nameFrom: string;
  fields: Record<string, ValueWrittenTo>;
  /** What every Thing the form adds is related to. `$scope` is the entity the page shows. */
  relates?: { predicate: string; target: string }[];
}

/** What a press changes on the row's own Thing. A field left empty changes nothing, and a chosen Thing takes the
 *  place of the one the row was related to along the same predicate. */
export interface ThingChange {
  /** By the key of each value the choice itself asks. */
  fields?: Record<string, ValueWrittenTo>;
  sets?: StatedValue[];
}

/** One button on an action widget. A choice names either the Thing the act is about besides the
 *  row — a reason, a verdict, a disposition the model declares — as `target`, by its identifier, sent
 *  as `reason` and linked from what was minted, or the act itself, by the name the endpoint accepts
 *  it under, sent as `view`. A route on the platform is sent the identifier, and a project's own
 *  endpoint the Thing's name. */
export interface ActionChoice {
  label: string;
  target?: string;
  viaPredicate?: string;
  act?: string;
  /** The route this choice posts to in place of the widget's, for an act whose route also does
   *  more than record the decision. */
  via?: string;
  /** What this choice asks for a row before it is pressed, in place of the widget's questions. A
   *  roster here is read when the choice is opened on a row, with that row as `$scope`. */
  asks?: AskedValue[];
  /** Corrects the row in the model in place of posting to a route. Offered only to a person who may change the
   *  model, and it asks only its own `asks`. */
  changes?: ThingChange;
}

/** One choice for each Thing `from` returns, labelled by that Thing's wording; a press relates the
 *  row to it along `predicate`, so a decision added to the model is offered with no page edit. */
interface DrawnChoices {
  from: Binding;
  predicate: string;
  /** The predicate a Thing `from` returns reaches states along. It is then offered only on a row in
   *  one of them, and on every row where it reaches none. */
  offeredIn?: string;
}

/** A value the minted Thing carries as `property`, read off the row under `reads`. */
export interface CarriedValue {
  property: string;
  reads: string;
}

/** What pressing a choice writes, and no service named anywhere in it. Which service wakes is the
 *  model's to decide from the relationship the endpoint lays down — a specification naming a handler would move that
 *  decision into the specification. */
export interface ActionRecords {
  /** The endpoint that accepts the act, by the name `POST /api/endpoints/{name}` forwards to — or,
   *  beginning with `/`, a route on the platform itself, posted to as written. Either names a route,
   *  not an outcome. */
  via?: string;
  /** The archetype the minted Thing `is`, where a press mints one. Declared here rather than left to
   *  the endpoint, so the page says what a press writes and the page designer can offer the model's
   *  kinds. A press that marks the row itself mints nothing and names none. */
  archetype?: string;
  /** The relationship from the minted Thing to the row it is about. */
  predicate?: string;
  /** Values the minted Thing carries, each read off the row. A declaration: the endpoint the press
   *  goes to decides what is written, and nothing here sends them. */
  carries?: CarriedValue[];
  /** Whether a row can be pressed again after an act was recorded against it. Absent, a row is
   *  decided once. An act that administers rather than decides — a grant, a password — is made as
   *  often as needed, and the answer to the last press is shown beside the row until the next. */
  repeatable?: boolean;
  choices: ActionChoice[];
  /** A listed choice whose `target` names a drawn Thing takes that Thing's place. */
  choicesFrom?: DrawnChoices;
  /** A time property set on the row once a press was taken. */
  stamps?: string;
}

/** A widget that records a decision rather than reporting one. Every other widget reads; this is
 *  the one that acts on what it lists. */
export interface ActionWidget {
  type: 'action';
  title?: string;
  hint?: string;
  /** The things a decision can be made about. */
  rows: Binding;
  /** What each row's name is read from, so a person sees what they are judging. Words by language, here and in
   *  `shows`, are drawn in the language of the page. */
  label?: string;
  /** What is drawn beside each name — a decision made by ringing somebody outside the system needs
   *  the row to say enough to act on, and a name alone is not enough. */
  shows?: string[];
  /** For a shown row key, the words for each name its cells can hold, as a table column's `reads`. */
  reads?: Record<string, Record<string, string>>;
  /** What a person supplies for a row before pressing. Read once for the widget, however many rows
   *  ask. */
  asks?: AskedValue[];
  /** Rows shown before the list scrolls inside its card, as a table's `visibleRows`. Absent, the
   *  list grows with its rows. The first row is always shown whole. Unlike a table, every row stays in
   *  the page, because a row holds what a person has typed into it. */
  visibleRows?: number;
  writes: ActionRecords;
  /** The rows already decided about, drawn behind a switch with what was decided and nothing to
   *  press. `decision` names the row value that says what was decided. */
  decided?: { rows: Binding; decision: string };
  /** Shows on each row the inputs that changed since the row was last promoted, or last decided where
   *  no promotion was made. `follows` lists the predicates a promotion follows from the row's subject. */
  changesSincePromotion?: { follows: Binding };
}

/** A widget that records something nothing on the page lists yet. Every other writing press is
 *  about a row; this one mints the row. Its fields are the values the endpoint needs, posted under
 *  the act's name. */
export interface FormWidget {
  type: 'form';
  title?: string;
  hint?: string;
  fields: AskedValue[];
  submit: string;
  /** A read of the same fields, offered beside the press that acts on them — what a choice covers
   *  before somebody commits to it. It posts what has been filled in so far under its own act and
   *  shows the endpoint's answer, so it is offered before every value the act needs has been given.
   *  Absent, nothing is offered and the form is the press alone. */
  preview?: { act: string; label: string };
  writes: FormPost | FormAddition;
}

export interface FormPost {
  /** The endpoint that accepts the act — a route, not an outcome, exactly as on an action widget. */
  via: string;
  /** The name the endpoint accepts this act under, sent as `view`. */
  act: string;
  /** The archetype the minted Thing `is`. Absent where the route mints no Thing — a platform route
   *  that records an account rather than a Thing. */
  archetype?: string;
  adds?: undefined;
}

/** A form that adds its Thing to the model with no route of its own. Drawn only for a person who may change the
 *  model, and without a preview, which only a route answers. */
export interface FormAddition {
  adds: ThingAddition;
}

/** A field is about one Thing, reached from `thing` along `via` as a `value` binding is. A value's name, limits, step, unit,
 *  hint and source come from the model. A choice's `label` is the page's, because a predicate has no words. */
export type InputField = { thing?: string; via?: RelationStep[] } & (
  | {
      property: string;
      format?: NumberFormat;
      /** Shown and never offered, whatever the model lets a person set. */
      readOnly?: boolean;
      /** What the button that takes the stated value back for the model's own is called. */
      estimateLabel?: string;
      /** Used only where the model gives both limits. A slider saves once it is let go. */
      shownAs?: 'slider';
    }
  | {
      predicate: string;
      label: string;
      choicesFrom: Binding;
      /** A column of `choicesFrom` holding a number the choices are listed by. Left out, they are listed as the rows arrive. */
      orderKey?: string;
    }
);

/** The inputs of a study that a person sets, each a field that saves as it is changed. */
export interface InputsWidget {
  type: 'inputs';
  title?: string;
  hint?: string;
  fields: InputField[];
}

/** The columns a grid section is laid out on. */
export const GRID_COLUMNS = 12;

/** Where a widget stands in a `grid` section: the column and row it starts at, counted from zero,
 *  and how many of each it spans. */
export interface Placement {
  column: number;
  row: number;
  width: number;
  height: number;
}

/** A widget in a `grid` section carries where it stands; in the three fixed layouts the section's
 *  rule places it and the placement is not read. */
export interface Placed {
  placement?: Placement;
}

export type Widget = Placed & Worded & Overlaid & (
  | KpiWidget
  | FunnelWidget
  | BulletWidget
  | TableWidget
  | ListDetailWidget
  | GanttWidget
  | LeaderboardWidget
  | VerdictWidget
  | WorkingWidget
  | ExceptionWidget
  | RangeBarWidget
  | BoxPlotWidget
  | DepthProfileWidget
  | PolarSharesWidget
  | PieWidget
  | InputsWidget
  | ShareBoxesWidget
  | CheckListWidget
  | CriteriaListWidget
  | DensityGridWidget
  | GridMapWidget
  | PlacesMapWidget
  | ProfileLineWidget
  | RaisedSurfaceWidget
  | LineSeriesWidget
  | ColumnsWidget
  | HistoryTableWidget
  | MonthStripWidget
  | OverlayMapWidget
  | HeatmapWidget
  | StackedSharesWidget
  | DivergingBarWidget
  | SmallMultiplesWidget
  | ActionWidget
  | FormWidget
);

export interface DashboardSection {
  title?: string;
  hint?: string;
  /** 'kpi-strip' = equal columns; 'split' = two weighted columns; 'single' = full width; 'grid' = each
   *  widget where its own placement says, on {@link GRID_COLUMNS} columns; 'bulletin' = one widget at a
   *  time, in order, its title the page's title, its hint the ticker line, with forward and back. */
  layout?: 'kpi-strip' | 'split' | 'single' | 'grid' | 'bulletin';
  /** Relative column widths for 'split'/'kpi-strip'. */
  widths?: number[];
  widgets: Widget[];
  /** In a 'bulletin', drawn behind its pages, which lie over its lower part. */
  backdrop?: OverlayMapWidget;
  /** The identifier of a {@link DeclaredTheme} the model holds. A page that draws themes draws this section as
   *  that theme's card, which opens the section's widgets. A section naming no theme, and every section
   *  on a page that draws no themes, renders as a list. */
  theme?: string;
  /** The identifier of a Thing a reader chooses on the page. The section is drawn only while that Thing is
   *  chosen, in a pop-up with every other section naming it. */
  popUpFor?: string;
  /** Drawn as a tab of the page's drawer, under the section's title. A page without a drawer draws it in its place. */
  drawer?: boolean;
  /** Marks the section whose `kpi` widgets are facts about the page's subject rather than a topic. */
  facts?: boolean;
  card?: SectionCard;
}

export interface SectionCard {
  reading?: Binding;
  format?: NumberFormat;
  unit?: string;
  /** A sentence the specification's `translations` hold under `wordingKey`, with each figure put where the sentence names its `key`. */
  detail?: CardDetail;
  /** Drawn under `detail`; each of the two is left out on its own while one of its figures has no answer. */
  secondDetail?: CardDetail;
  /** A `verdict` binding: the card is ticked when the model judges one of its states to hold. */
  tick?: Binding;
  /** A `verdict` binding: while the model judges one of its states to hold, a card with no reading says it is
   *  waiting for one rather than that nothing was assessed. */
  waiting?: Binding;
}

export interface CardDetail {
  wordingKey: string;
  figures: CardDetailFigure[];
}

export interface CardDetailFigure {
  key: string;
  value: Binding;
  format?: NumberFormat;
  /** A column of the rows `value` answers, holding each Thing's `wording`: the figure is then every row's words in
   *  the page language, in alphabetical order, rather than a number. */
  wordingKey?: string;
}

/** Declares the entity type compared in the scope switcher + leaderboard. */
export interface CompareConfiguration {
  label: string;
  archetype: string;
  /** A list to choose from, for a kind with many entities. Absent, each entity is a button. */
  shownAs?: 'list';
}

/**
 * One relation to surface on the detail card: which relationship to follow from the current Thing,
 * which related Thing to keep, and what of it to show. `relations` nest, so a card can walk
 * project → phase → task. Array order is the display order at every level.
 */
export interface RelationSpecification {
  predicate: string;
  /**
   * 'out': the current Thing is the subject, follow to the targets.
   * 'in': the current Thing is the target, follow to the subjects. Default 'out'.
   */
  direction?: 'out' | 'in';
  /**
   * Keep only related Things of this archetype (its `is`-target name). Omit to keep every
   * match — needed when one predicate, such as `has`, reaches several archetypes at once.
   */
  archetype?: string;
  /** Heading for the group. Defaults to the predicate name. */
  label?: string;
  /**
   * Which properties of the related Thing to show: a list of keys, or '*' for all.
   * Omit to show none (name and derived states only).
   */
  properties?: string[] | '*';
  /**
   * Fold this relation's matched Thing onto the parent row instead of rendering it as its own
   * nested card: its selected `properties` are hoisted onto the parent relationship. Use for a one-hop
   * lookup that belongs on the parent line — such as a task's resource code, which lives on the
   * referenced Resource. Ignored on a top-level relation (there is no parent row to fold onto).
   */
  inline?: boolean;
  /** Relations to follow from each matched Thing in turn. */
  relations?: RelationSpecification[];
}

/**
 * How to render a detail window for a single Thing when a row is clicked. Entirely model
 * vocabulary — Trellis reads the shape, the model supplies the property keys and predicate
 * names (like {@link ScopeReference.viaPredicate}). Absent, rows aren't clickable.
 */
export interface DetailSpecification {
  /** Property whose value titles the window. Falls back to the Thing's name. */
  titleProperty?: string;
  /** Property shown as a subtitle under the title. */
  subtitleProperty?: string;
  /** Curated property groups. Omit to show all own properties in one group. */
  propertyGroups?: { label: string; keys: string[] }[];
  /** Ordered relations to surface on the card, each optionally nesting further. */
  relations?: RelationSpecification[];
  /** Handling history — the root Thing's own derived-state changes over time. */
  history?: { enabled?: boolean };
}

/**
 * Per-locale translations of the specification's own display strings, keyed first by
 * locale code (`es`, `ar-AE`, …) then by the BASE (as-authored) string. Trellis
 * reads a display string from the exact locale's block laid over its language's, so an
 * absent locale or an untranslated string falls back to the base text — never a
 * blank or a raw key. Only human-facing labels are looked up; model vocabulary
 * (state names, property keys, predicate names, archetypes) is never translated.
 * See `localizeSpecification` in vos.Trellis/src/api/dashboardLocalization.ts and the
 * authoring contract in docs/FIELD_GUIDE.md, Part IX.
 */
export type SpecificationTranslations = Record<string, Record<string, string>>;

export interface DashboardSpecification {
  title: string;
  subtitle?: string;
  /** Name of the icon the navigation entry draws, from the set Trellis renders with — the same
   *  presentation vocabulary the specification already carries as colours and number formats. A specification that
   *  names none, or names one Trellis cannot draw, gets a generic icon rather than no entry. */
  icon?: string;
  compare?: CompareConfiguration;
  sections: DashboardSection[];
  /** Re-resolve every binding on this cadence, on top of the live-event refresh. Time-anchored
   *  widgets (a trailing-window trace) move even when nothing in the model changed. Omitted or 0
   *  leaves the page purely event-driven. */
  refreshSeconds?: number;
  /** Enables clickable rows that open a generic Thing detail window. */
  detail?: DetailSpecification;
  translations?: SpecificationTranslations;
  /** The choices a composed page was made from. Present only on a page the console kept, which is
   *  what lets it offer to rename or remove the page and leave a seeded one alone. */
  composed?: Composition;
  /** Marks a page the Design page kept. Like `composed`, it is what lets the console offer to
   *  rename or remove the page and leave a seeded one alone. */
  designed?: true;
  sources?: SourcesSpecification;
}

/** Each step is the identifier of the role that binds its predicate, so a model may call the predicate anything. */
export interface SourcesSpecification {
  held?: string;
  coverage: string;
  source: string;
  variable: string;
  licence: string;
  resolvedAt: string;
  name: string;
  propertyName: string;
  credit: string;
  termsAddress?: string;
  commercialUseAllowed?: string;
  creditRequired?: string;
}

export interface DashboardDescriptor {
  id: string;
  name: string;
  /** The URL segment this dashboard answers to, under `/operations`. Derived from the Thing's name
   *  so a link survives a reseeded model, and language-independent so an address does not change
   *  when the reader's language does. */
  routeKey: string;
  /** Null where the Thing carries a specification that could not be read. Such a dashboard is still listed
   *  and still addressable, so the author sees the fault rather than a page that is simply missing. */
  specification: DashboardSpecification | null;
}

export interface ScopeEntity {
  id: string;
  name: string;
}

/** A theme the model declares for a dashboard section to name by `id`, read by the mark its archetype carries
 *  and handed to a page as the model states it. `colour` is a CSS colour for the tile's face, `icon` a
 *  name from the icon set Trellis renders with, `order` the tile's place in the grid. Each is null
 *  where the model states none: a tile then takes a neutral face, no icon, and a place after every
 *  ordered tile. */
export interface DeclaredTheme {
  id: string;
  name: string;
  colour: string | null;
  icon: string | null;
  order: number | null;
}
