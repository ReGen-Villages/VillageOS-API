// The model's types, with field names in Pascal case because Mycelium writes its JSON that way.

/**
 * Which kinds of write a property accepts, as the model declares it: a value a person asserts
 * (`FactOnly`), or a value sampled or fetched from outside (`ObservationOnly`). The platform sends
 * it only where the declaration narrows what the property takes, so a property open to either
 * carries none — and a property nothing declares is silent rather than described as one or the other.
 */
export const DECLARED_WRITE_KINDS = ['FactOnly', 'ObservationOnly'] as const;
export type DeclaredWriteKind = (typeof DECLARED_WRITE_KINDS)[number];

/**
 * Where a value came from: stated by whoever the Thing is about, measured or fetched from outside,
 * assumed by the platform because the archetype supplies it, or unrecorded.
 *
 * Structural, not domain vocabulary — how a value entered the model, in words that hold for any
 * model. What each one *reads as* on a page is the model's to write. Resolved by
 * `valueOrigin` in src/utils/propertyOrigin.ts.
 */
export const ORIGIN_KINDS = ['stated', 'measured', 'assumed', 'unknown'] as const;
export type OriginKind = (typeof ORIGIN_KINDS)[number];

export interface ValueOrigin {
  origin: OriginKind;
  /** The Thing an assumption was inherited from, which is what says so. Null for every other
   *  origin: a value the Thing itself holds is not inherited from anywhere. */
  assumedFrom: string | null;
}

export interface VosThing {
  Id: string;
  Name: string;
  /** Declared when the Thing was created, because nothing can re-derive it: a type and a member are
   *  the same shape, and a type whose members do not exist yet has no `is` relationship to give it away. */
  IsArchetype?: boolean;
  Properties: Record<string, unknown>;
  /** The write kind each stored property was declared with, keyed the way `Properties` is. Unwrapping
   *  keeps only what a value *is*; this is what the model says about how it came to be one, and it is
   *  the only record of that a client holds. */
  PropertyWriteKinds?: Record<string, DeclaredWriteKind>;
  /** The platform type each property arrives with, such as `vos.String`, keyed the way `Properties` is. */
  PropertyTypes?: Record<string, string>;
  /** Stored per-instance overrides of inherited names, keyed by source (the wire field
   *  `InheritedOverrides`). Override-only — NOT the full inherited view; for that read the
   *  server-resolved effective properties (GET /api/things/{id}/properties). */
  InheritedOverrides?: Record<string, InheritedPropertySet>;
  /** How each computed value this Thing OWNS is worked out, keyed the way `Properties` is. A value the
   *  platform derives arrives with its number and a type that says only that it was computed; this is
   *  what says from what. Own definitions only — a member computing its own value carries the value and
   *  not the formula, so read the formula off the archetype by walking `is`, the way an inherited value
   *  is read. */
  DerivedProperties?: Record<string, DerivedDefinition>;
}

/** How one computed value is worked out. One form is described and never both: `Expression` for a
 *  formula, or the reduction's fields. `Reads` names what it reads by the name you can look up on the
 *  Thing you already have — never parse `Expression` to recover them, since a second parser in a client
 *  can disagree with the one the platform evaluates with. */
export interface DerivedDefinition {
  Expression?: string;
  Function?: string;
  Path?: string;
  RelatedType?: string;
  PropertyPath?: string;
  /** The platform type of the value a `Single` reduction passes on from the Thing it reaches. */
  PassedType?: string;
  Scope?: string;
  Reads?: string[];
  /** Which way the result moves as each input rises, where the definition's structure settles it —
   *  each a subset of `Reads`. A name in `Reads` and in neither list has no one direction, and
   *  nothing is offered for it: under a shortfall a wrong direction is worse than none. */
  RisesWith?: string[];
  FallsWith?: string[];
  /** Given as steps so a client follows a path without parsing `Expression`. */
  ReadsAlong?: TermReadAlong[];
}

/** `Direction` is given only for a step against the relationship, `Kind` only where the formula names one. */
export interface PathStep {
  Predicate: string;
  Direction?: 'Incoming';
  Kind?: string;
}

export interface TermReadAlong {
  Path: PathStep[];
  Term: string;
}

export interface InheritedPropertySet {
  SourceId: string;
  SourceName: string;
  Properties: Record<string, unknown>;
  /** As on {@link VosThing} — a value stored under an inherited name keeps the write kind the
   *  declaration gave it. */
  PropertyWriteKinds?: Record<string, DeclaredWriteKind>;
  PropertyTypes?: Record<string, string>;
  Inherited?: Record<string, InheritedPropertySet>;
}

export interface VosRelationship {
  Id: string;
  /** Present only for a relationship given a name of its own when it was created. Every other relationship is called
   *  "subject predicate target", composed on each read. Read it through `relationshipLabel`, which
   *  composes that form from the endpoints when this is absent. */
  Name?: string;
  SubjectId: string;
  PredicateId: string;
  TargetId: string;
  Properties: Record<string, unknown>;
  /** As on {@link VosThing}. */
  PropertyWriteKinds?: Record<string, DeclaredWriteKind>;
  PropertyTypes?: Record<string, string>;
}

export interface ModelSummary {
  Id: string;
  Name: string;
}

export interface PropertyVersion {
  Timestamp: string;
  Value: unknown;
}

/** A reduction of one type's instances into fixed time buckets across the trailing window. The
 *  window must be a whole number of buckets. */
export interface TemporalAggregateQuery {
  function: 'Min' | 'Max' | 'Sum' | 'Average' | 'Count';
  memberType: string;
  timestampProperty: string;
  measureProperty?: string;
  windowSeconds: number;
  bucketSeconds: number;
  within?: string;
}

export interface TemporalAggregateResponse {
  /** The reduced value of each bucket, oldest first. */
  Buckets: number[];
  FirstBucketStart: string;
  BucketSeconds: number;
  /** Members carrying no readable instant or measure. A metric reading zero because nobody stamped
   *  it looks exactly like one reading zero because nothing happened. */
  UnusableMembers: number;
}

/** How samples or groups are keyed by one step of a history reduction. */
export type HistoryFold =
  | 'hour' | 'day' | 'month' | 'year'
  | 'hourOfDay' | 'dayOfYear' | 'monthOfYear'
  | 'hourOfDay,dayOfYear' | 'monthOfYear,hourOfDay'
  | 'all'
  | 'value' | 'monthOfYear,value'
  | 'cell' | 'monthOfYear,cell';

export type HistoryFunction =
  | 'Min' | 'Max' | 'Average' | 'Sum' | 'Count' | 'Percentile' | 'ShareWithin'
  | 'CountAtOrBelow' | 'CountAbove' | 'SumAbove' | 'SumBelow' | 'CountAtOrAbove';

/** One step of a history reduction: the first reads the samples, each later one the previous step's
 *  groups. `percentile` goes with `Percentile`, `from` and `to` (closed on both ends) with
 *  `ShareWithin`, `threshold` with the count and sum functions that name one. A group of fewer than
 *  `minimumCount` values is dropped before the next step. */
export interface HistoryStep {
  fold: HistoryFold;
  function: HistoryFunction;
  percentile?: number;
  from?: number;
  to?: number;
  threshold?: number;
  minimumCount?: number;
}

/** A `vos.Grid` value: numbers sampled at points over the ground, row by row from the south-west point,
 *  west to east, `null` where a value is not known. */
export interface GridValue {
  originLatitude: number;
  originLongitude: number;
  cellSizeMetres: number;
  latitudeStepDegrees: number;
  longitudeStepDegrees: number;
  rows: number;
  columns: number;
  values: (number | null)[];
}

/** Bins of one property's readings, counted from nought in steps of `width`; a reading at or above `upTo`
 *  falls in the bin below it. */
export interface HistoryBins {
  width: number;
  upTo?: number;
}

/** A second property of the same Thing, read at the same instants as the first, with its own bins. */
export interface HistoryPairing {
  property: string;
  bins: HistoryBins;
}

/** POST /api/temporal/reduce: one property's observation history on one Thing, reduced by the steps
 *  in order. Calendar folds are taken in `utcOffsetSeconds`, zero when omitted. A `cell` fold reads
 *  `bins` and `pairedWith`, and keys each instant by the lower bounds of its two readings' bins. */
export interface TemporalReduceQuery {
  thingId: string;
  property: string;
  windowSeconds?: number;
  calendarYears?: number;
  minimumDaysPerYear?: number;
  utcOffsetSeconds?: number;
  steps: HistoryStep[];
  bins?: HistoryBins;
  pairedWith?: HistoryPairing;
}

export interface PromotionChangesRequest {
  RecordIds: string[];
  FollowedPredicateNames: string[];
}

export interface InputChange {
  thing: string;
  thingName: string;
  /** Null for a choice, which `predicate` names, and whose two sides are Things. */
  property: string | null;
  predicate: { id: string; name: string | null } | null;
  /** False where the model kept no history of the input, which is not the same as an empty value. */
  earlierKnown: boolean;
  earlier: unknown;
  now: unknown;
}

/** `comparedWith` is null where the record was never decided, or where `error` says why nothing was compared. */
export interface RecordChanges {
  record: string;
  comparedWith: 'promotion' | 'decision' | null;
  comparedAt: string | null;
  error: string | null;
  changes: InputChange[];
}

export interface PromotionChangesResponse {
  records: RecordChanges[];
}

export interface TemporalReduceGroup {
  Key: string;
  Value: number;
}

/** Answered with the capitals every Mycelium route answers in, as the bucketed reduction is. */
export interface TemporalReduceResponse {
  /** Ordered by key — numerically where the key is a number, part by part where it is composite. */
  Groups: TemporalReduceGroup[];
  /** Readings in the window the reduction could read. */
  Samples: number;
  /** Readings carrying nothing the reduction could read — so an answer with no groups says whether
   *  the window was empty or unreadable. */
  UnusableSamples: number;
  /** A paired read's readings with no reading of the other property at the same instant. */
  UnpairedSamples?: number;
  /** The local years a calendar window counted, in order: those with readings on enough days. Left out
   *  of a trailing window's answer. */
  CountedYears?: number[];
}

export interface PropertyVersionsResponse {
  ObjectId: string;
  /** The Thing whose history this is: the one asked about, or the kind it inherits the value from. An older
   *  broker does not say. */
  HeldBy?: { Id: string; Name: string };
  PropertyName: string;
  StartTime: string;
  EndTime: string;
  Versions: PropertyVersion[];
}

export interface MutationDto {
  Timestamp: string;
  PropertyName: string;
  OldValue: unknown;
  NewValue: unknown;
}

export interface ThingMutations {
  ObjectId: string;
  ObjectName: string;
  StartTime: string;
  EndTime: string;
  Mutations: MutationDto[];
}

export interface ModelMutations {
  StartTime: string;
  EndTime: string;
  ThingMutations: Record<string, ThingMutations>;
  TotalMutations: number;
}

export interface RelationshipMutations {
  RelationshipId: string;
  RelationshipName: string;
  SubjectId: string;
  PredicateId: string;
  TargetId: string;
  StartTime: string;
  EndTime: string;
  Mutations: MutationDto[];
}

export interface PropertyBindingDto {
  PropertyName: string;
  BoundsDescription: string;
  BoundsType: string;
  GuardCriteria?: string;
  IsActive: boolean;
  CurrentValue?: unknown;
  IsInBounds?: boolean;
  DeviationDelta?: number;
  DeviationSeverity?: number;
}

/** What a range's criteria compare a property of the judged Thing against, read by the platform from
 *  the parsed criteria rather than its text. Empty wherever the criteria name no threshold, which is
 *  more cases than it looks — a presence test, a pattern, a negated comparison, and two properties
 *  compared with each other all report nothing rather than a number a reader would take for one. */
export interface CriteriaComparisonDto {
  PropertyName: string;
  /** The operator as the criteria language writes it, such as ">=". */
  Operator: string;
  Value: unknown;
}

export interface RangeDto {
  Name: string;
  Criteria: string;
  IsInherited: boolean;
  InheritedFromId?: string;
  ActiveBindings: number;
  Bindings: PropertyBindingDto[];
  Comparisons: CriteriaComparisonDto[];
  /** The range Thing's `wording`, words by language as JSON text; absent where its range Thing states none. */
  Wording?: string;
}

export interface InheritedRangeSetDto {
  SourceId: string;
  SourceName: string;
  Ranges: RangeDto[];
  Inherited: InheritedRangeSetDto[];
}

export interface ThingRangesResponse {
  ThingId: string;
  ThingName: string;
  OwnRanges: RangeDto[];
  InheritedRanges: InheritedRangeSetDto[];
}

export interface RangeEvaluation {
  RangeName: string;
  IsActive: boolean;
  Criteria: string;
  Error?: string;
}

export interface ThingStates {
  ThingId: string;
  ThingName: string;
  CurrentStates: string[];
  RangeEvaluations: RangeEvaluation[];
  OutOfBoundsCount: number;
}

export interface RelationshipRangesResponse {
  RelationshipId: string;
  RelationshipName: string;
  OwnRanges: RangeDto[];
}

export interface RelationshipStates {
  RelationshipId: string;
  RelationshipName: string;
  CurrentStates: string[];
  RangeEvaluations: RangeEvaluation[];
  OutOfBoundsCount: number;
}

// Composite range summary, answered in one call rather than one fetch per range and state
export interface RelationshipRangeSummary {
  RelationshipId: string;
  RelationshipName: string;
  SubjectId: string;
  PredicateId: string;
  TargetId: string;
  SubjectName: string;
  PredicateName: string;
  TargetName: string;
  OwnRanges: RangeDto[];
  CurrentStates: string[];
  RangeEvaluations: RangeEvaluation[];
  OutOfBoundsCount: number;
}

export interface ThingRangeSummary {
  ObjectId: string;
  ObjectName: string;
  OwnRanges: RangeDto[];
  InheritedRanges: InheritedRangeSetDto[];
  CurrentStates: string[];
  RangeEvaluations: RangeEvaluation[];
  OutOfBoundsCount: number;
  Relationships: RelationshipRangeSummary[];
}

export interface EffectiveProperty {
  Value: unknown;
  Type: string;
  IsInherited: boolean;
  InheritedFrom?: string;
}

export interface CreateRangeRequest {
  Name: string;
  Criteria: string;
  Property?: string;
  Bounds?: { Min?: number; Max?: number };
}

export interface CriteriaValidationResult {
  IsValid: boolean;
  Error?: string;
}

/** Response of GET /api/states/{state}/things. The kinds Things `is` are left out unless the
 *  request asks for them, and `Properties` is present only on the entries of a request that named
 *  properties — a name the Thing does not hold is absent from it rather than null. */
export interface ThingsInStateResponse {
  StateName: string;
  /** Absent when the request asked for the count alone. */
  Things?: Array<{ Id: string; Name: string; Properties?: Record<string, unknown> }>;
  /** Present only when the request asked for the count alone, so no answer carries both a number
   *  and the members it is supposed to be counting. */
  Count?: number;
}

/** Only a range that names a State Thing is recorded, so a range keeping no history answers no
 *  transitions however often it held. */
export interface StateHistoryCoverage {
  From: string;
  To: string;
  RangesKeepingHistory: string[];
  RangesKeepingNoHistory: string[];
}

/** One change point: the states entered and exited at `At`, the full set after it, and the
 *  property write that caused it. */
export interface StateTransition {
  At: string;
  Entered: string[];
  Exited: string[];
  States: string[];
  TriggeringProperty?: string | null;
  OldValue?: unknown;
  NewValue?: unknown;
}

/** Response of GET /api/things/{id}/state-transitions. */
export interface StateTransitionsResponse {
  ThingId: string;
  ThingName: string;
  Coverage: StateHistoryCoverage;
  Transitions: StateTransition[];
}

/** One interval a Thing held a state; `ExitedAt` is null while it is still in it. */
export interface StateOccurrence {
  EnteredAt: string;
  ExitedAt?: string | null;
}

/** Response of GET /api/things/{id}/states/{stateName}/occurrences. */
export interface StateOccurrencesResponse {
  ThingId: string;
  ThingName: string;
  StateName: string;
  Coverage: StateHistoryCoverage;
  Occurrences: StateOccurrence[];
}

export interface PropertyModeConfiguration {
  Mode: string;
  RingBufferSize?: number;
  SampleRate?: number;
  SampleSeconds?: number;
  /** For the whole model: the most versions a full-history property keeps in memory besides its first. Zero sets no limit. */
  FullHistoryVersionsInMemory?: number;
  /** For the whole model: how long a replaced version of a full-history property stays in memory. Zero sets no limit. */
  FullHistorySecondsInMemory?: number;
  AvailableModes?: string[];
}

/** The values an object held at an instant for names one of its sources declares, nested as the
 *  override store nests them. Values are bare, as every value on a point-in-time read is. A set with
 *  nothing to say at the instant is not carried: the source's own value in the same snapshot is what
 *  the object held then. */
export interface InheritedPropertySetAtAnInstant {
  SourceId: string;
  SourceName: string;
  Properties: Record<string, unknown>;
  Inherited: Record<string, InheritedPropertySetAtAnInstant>;
}

/** An object as it stood at an instant: its own properties and its overrides, each as of then. */
export interface ValuesAtAnInstant {
  Properties: Record<string, unknown>;
  InheritedOverrides: Record<string, InheritedPropertySetAtAnInstant>;
}

export interface TemporalSnapshot {
  Timestamp: string;
  Things: Array<{ Id: string; Name: string } & ValuesAtAnInstant>;
  Relationships: Array<{ Id: string; SubjectId: string; PredicateId: string; TargetId: string } & ValuesAtAnInstant>;
}
