import { describe, it, expect } from 'vitest';
import type { DerivedDefinition, VosRelationship, VosThing } from '../types/vos';
import { absentInputsOf, buildModelIndex, inputsOf } from './dashboardApi';

const reservoir = (definitions: Record<string, DerivedDefinition>): VosThing =>
  ({ Id: 'r1', Name: 'Spring reservoir', IsArchetype: false, Properties: {}, DerivedProperties: definitions }) as unknown as VosThing;

const read = (definitions: Record<string, DerivedDefinition>, figure?: string) => {
  const thing = reservoir(definitions);
  return inputsOf(thing, buildModelIndex([thing], [] as VosRelationship[]), figure);
};

describe('the inputs at the bottom of a Thing’s derived figures', () => {
  it('names each input a formula reads, its holder, and which way the figure moves with it', () => {
    const found = read({
      daysOfSupply: { Expression: 'storedLitres / drawnLitresPerDay', Reads: ['storedLitres', 'drawnLitresPerDay'], RisesWith: ['storedLitres'], FallsWith: ['drawnLitresPerDay'] },
    });

    expect(found.inputs).toEqual([
      { figure: 'daysOfSupply', term: 'storedLitres', heldBy: 'r1', figureMoves: 'with' },
      { figure: 'daysOfSupply', term: 'drawnLitresPerDay', heldBy: 'r1', figureMoves: 'against' },
    ]);
    expect(found.leftOut).toEqual([]);
  });

  it('walks through a figure defined on another figure and composes the directions', () => {
    const found = read({
      shortfallLitres: { Expression: 'neededLitres - daysOfSupply * drawnLitresPerDay', Reads: ['neededLitres', 'daysOfSupply'], RisesWith: ['neededLitres'], FallsWith: ['daysOfSupply'] },
      daysOfSupply: { Expression: 'storedLitres / lossFactor', Reads: ['storedLitres', 'lossFactor'], RisesWith: ['storedLitres'], FallsWith: ['lossFactor'] },
    }, 'shortfallLitres');

    expect(found.inputs).toEqual([
      { figure: 'shortfallLitres', term: 'neededLitres', heldBy: 'r1', figureMoves: 'with' },
      { figure: 'shortfallLitres', term: 'storedLitres', heldBy: 'r1', figureMoves: 'against' },
      { figure: 'shortfallLitres', term: 'lossFactor', heldBy: 'r1', figureMoves: 'with' },
    ]);
  });

  it('names the kind of member that holds an input a total reads, and no single holder', () => {
    const found = read({
      inflowLitresPerDay: { Function: 'sum', RelatedType: 'Spring', Reads: ['flowLitresPerDay'], RisesWith: ['flowLitresPerDay'] },
    });

    expect(found.inputs).toEqual([
      { figure: 'inflowLitresPerDay', term: 'flowLitresPerDay', memberKind: 'Spring', figureMoves: 'with' },
    ]);
  });

  it('leaves out an input the definition settles no direction for, and says so', () => {
    const found = read({
      marginLitres: { Expression: 'abs(storedLitres - targetLitres)', Reads: ['storedLitres', 'targetLitres'], RisesWith: [], FallsWith: [] },
    });

    expect(found.inputs).toEqual([]);
    expect(found.leftOut).toEqual([
      { figure: 'marginLitres', term: 'storedLitres', reason: 'noDirection' },
      { figure: 'marginLitres', term: 'targetLitres', reason: 'noDirection' },
    ]);
  });

  it('leaves out an input reached along two routes that move the figure opposite ways, and says so', () => {
    const found = read({
      netLitres: { Expression: 'gainedLitres - lostLitres', Reads: ['gainedLitres', 'lostLitres'], RisesWith: ['gainedLitres'], FallsWith: ['lostLitres'] },
      gainedLitres: { Expression: 'rainfall * area', Reads: ['rainfall', 'area'], RisesWith: ['rainfall', 'area'] },
      lostLitres: { Expression: 'evaporation * area', Reads: ['evaporation', 'area'], RisesWith: ['evaporation', 'area'] },
    }, 'netLitres');

    expect(found.inputs).toEqual([
      { figure: 'netLitres', term: 'rainfall', heldBy: 'r1', figureMoves: 'with' },
      { figure: 'netLitres', term: 'evaporation', heldBy: 'r1', figureMoves: 'against' },
    ]);
    expect(found.leftOut).toEqual([{ figure: 'netLitres', term: 'area', reason: 'routesDisagree' }]);
  });

  it('offers an input reached along two routes that agree once', () => {
    const found = read({
      totalLitres: { Expression: 'firstLitres + secondLitres', Reads: ['firstLitres', 'secondLitres'], RisesWith: ['firstLitres', 'secondLitres'] },
      firstLitres: { Expression: 'rainfall * 2', Reads: ['rainfall'], RisesWith: ['rainfall'] },
      secondLitres: { Expression: 'rainfall * 3', Reads: ['rainfall'], RisesWith: ['rainfall'] },
    }, 'totalLitres');

    expect(found.inputs).toEqual([{ figure: 'totalLitres', term: 'rainfall', heldBy: 'r1', figureMoves: 'with' }]);
  });

  it('reads a figure that names itself as an input rather than walking for ever', () => {
    const found = read({
      levelMetres: { Expression: 'levelMetres + inflowMetres', Reads: ['levelMetres', 'inflowMetres'], RisesWith: ['levelMetres', 'inflowMetres'] },
    });

    expect(found.inputs.map((input) => input.term)).toEqual(['levelMetres', 'inflowMetres']);
  });

  it('covers every derived figure of the Thing where none is named', () => {
    const found = read({
      daysOfSupply: { Expression: 'storedLitres / 7', Reads: ['storedLitres'], RisesWith: ['storedLitres'] },
      inflowLitresPerDay: { Function: 'sum', RelatedType: 'Spring', Reads: ['flowLitresPerDay'], RisesWith: ['flowLitresPerDay'] },
    });

    expect(found.inputs.map((input) => `${input.figure}:${input.term}`)).toEqual(['daysOfSupply:storedLitres', 'inflowLitresPerDay:flowLitresPerDay']);
  });

  it('answers nothing for a figure the model does not derive', () => {
    expect(read({}, 'daysOfSupply')).toEqual({ inputs: [], leftOut: [] });
  });
});

const held = (id: string, name: string, properties: Record<string, unknown> = {}, definitions: Record<string, DerivedDefinition> = {}, isKind = false): VosThing =>
  ({ Id: id, Name: name, IsArchetype: isKind, Properties: properties, DerivedProperties: definitions }) as unknown as VosThing;

const related = (subject: string, predicate: string, target: string): VosRelationship =>
  ({ Id: `${subject}-${predicate}-${target}`, SubjectId: subject, PredicateId: predicate, TargetId: target, Properties: {} }) as unknown as VosRelationship;

const absentFrom = (reservoir: VosThing, figure: string, others: VosThing[] = [], relationships: VosRelationship[] = []) =>
  absentInputsOf(reservoir, buildModelIndex([reservoir, ...others], relationships), figure);

const rainAlongTheCatchment: DerivedDefinition = {
  Expression: '[drainsFrom.Catchment].rainfallMillimetresPerYear * areaHectares',
  Reads: ['areaHectares'],
  RisesWith: ['areaHectares'],
  ReadsAlong: [{ Path: [{ Predicate: 'drainsFrom', Kind: 'Catchment' }], Term: 'rainfallMillimetresPerYear' }],
};

describe('the values an unknown figure misses', () => {
  it('names each value the Thing does not hold, whether or not its direction is settled', () => {
    const reservoir = held('r1', 'Spring reservoir', { neededLitres: 40 }, {
      marginLitres: { Expression: 'abs(storedLitres - targetLitres) + neededLitres', Reads: ['storedLitres', 'targetLitres', 'neededLitres'], RisesWith: ['neededLitres'] },
    });

    expect(absentFrom(reservoir, 'marginLitres')).toEqual([{ term: 'storedLitres' }, { term: 'targetLitres' }]);
  });

  it('names nothing for a figure that is known', () => {
    const reservoir = held('r1', 'Spring reservoir', { marginLitres: 12 }, {
      marginLitres: { Expression: 'storedLitres - targetLitres', Reads: ['storedLitres', 'targetLitres'], RisesWith: ['storedLitres'], FallsWith: ['targetLitres'] },
    });

    expect(absentFrom(reservoir, 'marginLitres')).toEqual([]);
  });

  it('names the value each member of an unknown total holds, with the members’ kind', () => {
    const reservoir = held('r1', 'Spring reservoir', {}, {
      inflowLitresPerDay: { Function: 'sum', RelatedType: 'Spring', Reads: ['flowLitresPerDay'], RisesWith: ['flowLitresPerDay'] },
      daysToFill: { Expression: 'capacityLitres / inflowLitresPerDay', Reads: ['capacityLitres', 'inflowLitresPerDay'], FallsWith: ['inflowLitresPerDay'] },
    });

    expect(absentFrom(reservoir, 'daysToFill')).toEqual([
      { term: 'capacityLitres' },
      { term: 'flowLitresPerDay', heldByEachMemberOfKind: 'Spring' },
    ]);
  });

  it('follows an unknown figure it reads to what that figure misses, and names the figure itself where nothing below it is missing', () => {
    const reservoir = held('r1', 'Spring reservoir', { storedLitres: 900, drawnLitresPerDay: 30 }, {
      shortfallLitres: { Expression: 'neededLitres - daysOfSupply - spareLitres', Reads: ['neededLitres', 'daysOfSupply', 'spareLitres'], FallsWith: ['daysOfSupply', 'spareLitres'] },
      daysOfSupply: { Expression: 'storedLitres / drawnLitresPerDay', Reads: ['storedLitres', 'drawnLitresPerDay'] },
      spareLitres: { Expression: 'storedLitres - reserveLitres', Reads: ['storedLitres', 'reserveLitres'] },
    });

    expect(absentFrom(reservoir, 'shortfallLitres')).toEqual([{ term: 'neededLitres' }, { term: 'daysOfSupply' }, { term: 'reserveLitres' }]);
  });

  it('names a value read through a relationship, with its path, where no Thing the path reaches holds it', () => {
    const reservoir = held('r1', 'Spring reservoir', { areaHectares: 3 }, { harvestLitres: rainAlongTheCatchment });
    const things = [held('p1', 'drainsFrom'), held('p2', 'is'), held('k1', 'Catchment', {}, {}, true), held('c1', 'Upper catchment')];

    expect(absentFrom(reservoir, 'harvestLitres', things, [related('r1', 'p1', 'c1'), related('c1', 'p2', 'k1')])).toEqual([
      { term: 'rainfallMillimetresPerYear', along: [{ Predicate: 'drainsFrom', Kind: 'Catchment' }] },
    ]);
  });

  it('names no value read through a relationship where a Thing the path reaches holds it', () => {
    const reservoir = held('r1', 'Spring reservoir', { areaHectares: 3 }, { harvestLitres: rainAlongTheCatchment });
    const things = [held('p1', 'drainsFrom'), held('p2', 'is'), held('k1', 'Catchment', {}, {}, true), held('c1', 'Upper catchment', { rainfallMillimetresPerYear: 640 })];

    expect(absentFrom(reservoir, 'harvestLitres', things, [related('r1', 'p1', 'c1'), related('c1', 'p2', 'k1')])).toEqual([]);
  });

  it('keeps only the kind a step names, and walks a step against the relationship where it says so', () => {
    const throughTheGauge: DerivedDefinition = {
      Expression: '[drainsFrom.Catchment.<-measures].rainfallMillimetresPerYear * 2',
      Reads: [],
      ReadsAlong: [{ Path: [{ Predicate: 'drainsFrom', Kind: 'Catchment' }, { Predicate: 'measures', Direction: 'Incoming' }], Term: 'rainfallMillimetresPerYear' }],
    };
    const gauged = held('r1', 'Spring reservoir', {}, { harvestLitres: throughTheGauge });
    const ungauged = held('r2', 'Lower reservoir', {}, { harvestLitres: throughTheGauge });
    const things = [
      gauged, ungauged,
      held('p1', 'drainsFrom'), held('p2', 'is'), held('p3', 'measures'),
      held('k1', 'Catchment', {}, {}, true), held('k2', 'Spring', {}, {}, true),
      held('c1', 'Upper catchment'), held('c2', 'Lower catchment'), held('g1', 'Upper rain gauge', { rainfallMillimetresPerYear: 640 }),
      held('s1', 'Lower spring', { rainfallMillimetresPerYear: 700 }), held('g2', 'Spring rain gauge', { rainfallMillimetresPerYear: 700 }),
    ];
    const relationships = [
      related('c1', 'p2', 'k1'), related('c2', 'p2', 'k1'), related('s1', 'p2', 'k2'),
      related('r1', 'p1', 'c1'), related('g1', 'p3', 'c1'),
      related('r2', 'p1', 'c2'), related('r2', 'p1', 's1'), related('g2', 'p3', 's1'), related('c2', 'p3', 'g1'),
    ];
    const index = buildModelIndex(things, relationships);

    expect(absentInputsOf(gauged, index, 'harvestLitres')).toEqual([]);
    expect(absentInputsOf(ungauged, index, 'harvestLitres')).toEqual([
      { term: 'rainfallMillimetresPerYear', along: throughTheGauge.ReadsAlong![0].Path },
    ]);
  });

  it('names a value missed along two routes once', () => {
    const reservoir = held('r1', 'Spring reservoir', {}, {
      totalLitres: { Expression: 'firstLitres + secondLitres', Reads: ['firstLitres', 'secondLitres'], RisesWith: ['firstLitres', 'secondLitres'] },
      firstLitres: { Expression: 'rainfall * 2', Reads: ['rainfall'], RisesWith: ['rainfall'] },
      secondLitres: { Expression: 'rainfall * 3', Reads: ['rainfall'], RisesWith: ['rainfall'] },
    });

    expect(absentFrom(reservoir, 'totalLitres')).toEqual([{ term: 'rainfall' }]);
  });

  it('names a figure that reads itself rather than walking for ever', () => {
    const reservoir = held('r1', 'Spring reservoir', {}, {
      levelMetres: { Expression: 'levelMetres + inflowMetres', Reads: ['levelMetres', 'inflowMetres'], RisesWith: ['levelMetres', 'inflowMetres'] },
    });

    expect(absentFrom(reservoir, 'levelMetres')).toEqual([{ term: 'levelMetres' }, { term: 'inflowMetres' }]);
  });
});
