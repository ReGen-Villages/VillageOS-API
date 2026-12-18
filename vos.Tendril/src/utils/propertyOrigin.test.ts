import { describe, it, expect } from 'vitest';
import { resolvedWriteKind, valueOrigin } from './propertyOrigin';
import type { IsChainLookup } from './propertyMapper';
import type { DeclaredWriteKind, VosThing } from '../types/vos';

const thing = (
  id: string,
  name: string,
  parts: Partial<VosThing> = {},
): VosThing => ({ Id: id, Name: name, Properties: {}, ...parts });

const chain = (things: VosThing[], parents: Record<string, string[]>): IsChainLookup => ({
  byId: new Map(things.map((t) => [t.Id, t])),
  isParents: new Map(Object.entries(parents)),
});

const alone: IsChainLookup = { byId: new Map(), isParents: new Map() };

/** A value stored under a name the archetype declares, which is where the platform puts one. */
const stored = (
  source: string,
  values: Record<string, unknown>,
  kinds?: Record<string, DeclaredWriteKind>,
) => ({
  [source]: {
    SourceId: source,
    SourceName: source,
    Properties: values,
    PropertyWriteKinds: kinds,
  },
});

describe('valueOrigin', () => {
  it('reads a value the submitter asserted as stated', () => {
    const site = thing('s', 'Willow Bend', {
      Properties: { statedAreaHectares: 24 },
      PropertyWriteKinds: { statedAreaHectares: 'FactOnly' },
    });
    expect(valueOrigin(site, 'statedAreaHectares', alone))
      .toEqual({ origin: 'stated', assumedFrom: null });
  });

  it('reads a value sampled or fetched from outside as measured', () => {
    const site = thing('s', 'Willow Bend', {
      Properties: { rainfallMillimetresPerYear: 700 },
      PropertyWriteKinds: { rainfallMillimetresPerYear: 'ObservationOnly' },
    });
    expect(valueOrigin(site, 'rainfallMillimetresPerYear', alone))
      .toEqual({ origin: 'measured', assumedFrom: null });
  });

  // The two the design exists to separate: one property name each, and nothing about either name
  // says which is which.
  it('separates a stated figure from a fetched one on the same Thing', () => {
    const site = thing('s', 'Willow Bend', {
      Properties: { latitude: 39.5, elevationMetres: 210 },
      PropertyWriteKinds: { latitude: 'FactOnly', elevationMetres: 'ObservationOnly' },
    });
    expect(valueOrigin(site, 'latitude', alone).origin).toBe('stated');
    expect(valueOrigin(site, 'elevationMetres', alone).origin).toBe('measured');
  });

  // The platform relocates a value written under an inherited name into the override store, so
  // reading own Properties alone would call every submitted figure an assumption.
  it('reads a value stored under an inherited name as the Thing\'s own claim', () => {
    const archetype = thing('Site', 'Site', {
      Properties: { statedAreaHectares: null },
      PropertyWriteKinds: { statedAreaHectares: 'FactOnly' },
    });
    const site = thing('s', 'Willow Bend', {
      InheritedOverrides: stored('Site', { statedAreaHectares: 24 }, { statedAreaHectares: 'FactOnly' }),
    });
    expect(valueOrigin(site, 'statedAreaHectares', chain([archetype], { s: ['Site'] })))
      .toEqual({ origin: 'stated', assumedFrom: null });
  });

  it('reads a value only the archetype carries as the platform\'s assumption, and names it', () => {
    const archetype = thing('a', 'Site', {
      Properties: { householdSize: 2.4 },
      PropertyWriteKinds: { householdSize: 'FactOnly' },
    });
    const site = thing('s', 'Willow Bend');
    expect(valueOrigin(site, 'householdSize', chain([archetype], { s: ['a'] })))
      .toEqual({ origin: 'assumed', assumedFrom: 'Site' });
  });

  it('names the Thing that stated an assumption, not the archetype it travelled through', () => {
    const far = thing('f', 'Place', { Properties: { householdSize: 2.4 } });
    const near = thing('n', 'Site');
    const site = thing('s', 'Willow Bend');
    expect(valueOrigin(site, 'householdSize', chain([far, near], { s: ['n'], n: ['f'] })).assumedFrom)
      .toBe('Place');
  });

  // The platform reads a name two kinds each declare as ambiguous, so naming either kind as where the
  // value came from would name a value nothing computes with.
  it('reads a name two unrelated archetypes each declare as ambiguous, and names neither', () => {
    const zone = thing('z', 'Zone', { Properties: { householdSize: 2 } });
    const field = thing('f', 'Åker', { Properties: { householdSize: 3 } });
    const site = thing('s', 'Lot 4');
    expect(valueOrigin(site, 'householdSize', chain([zone, field], { s: ['z', 'f'] })))
      .toEqual({ origin: 'ambiguous', assumedFrom: null });
    expect(valueOrigin(site, 'householdSize', chain([zone, field], { s: ['f', 'z'] })))
      .toEqual({ origin: 'ambiguous', assumedFrom: null });
  });

  it('reads a value the Thing stored against one of two archetypes that each declare the name as ambiguous', () => {
    const zone = thing('z', 'Zone', { Properties: { householdSize: 2 }, PropertyWriteKinds: { householdSize: 'FactOnly' } });
    const field = thing('f', 'Åker', { Properties: { householdSize: 3 } });
    const site = thing('s', 'Lot 4', {
      InheritedOverrides: { z: { SourceId: 'z', SourceName: 'Zone', Properties: { householdSize: 4 } } },
    });
    expect(valueOrigin(site, 'householdSize', chain([zone, field], { s: ['z', 'f'] })))
      .toEqual({ origin: 'ambiguous', assumedFrom: null });
  });

  it('reads where each of two kinds\' values came from by the kind\'s full path', () => {
    const zone = thing('z', 'Zone', { Properties: { householdSize: 2 }, PropertyWriteKinds: { householdSize: 'FactOnly' } });
    const field = thing('f', 'Åker', { Properties: { householdSize: 3 } });
    const site = thing('s', 'Lot 4', {
      InheritedOverrides: { z: { SourceId: 'z', SourceName: 'Zone', Properties: { householdSize: 4 } } },
    });
    const lookup = chain([zone, field], { s: ['z', 'f'] });
    expect(valueOrigin(site, '{z}.householdSize', lookup)).toEqual({ origin: 'stated', assumedFrom: null });
    expect(valueOrigin(site, '{f}.householdSize', lookup)).toEqual({ origin: 'assumed', assumedFrom: 'Åker' });
  });

  it('reads a full path through a kind the Thing is not as unrecorded', () => {
    const zone = thing('z', 'Zone', { Properties: { householdSize: 2 } });
    const site = thing('s', 'Lot 4');
    expect(valueOrigin(site, '{elsewhere}.householdSize', chain([zone], { s: ['z'] })))
      .toEqual({ origin: 'unknown', assumedFrom: null });
  });

  it('reads the Thing\'s own value over two archetypes that each declare the name as its own', () => {
    const zone = thing('z', 'Zone', { Properties: { householdSize: 2 } });
    const field = thing('f', 'Åker', { Properties: { householdSize: 3 } });
    const site = thing('s', 'Lot 4', { Properties: { householdSize: 5 }, PropertyWriteKinds: { householdSize: 'FactOnly' } });
    expect(valueOrigin(site, 'householdSize', chain([zone, field], { s: ['z', 'f'] })))
      .toEqual({ origin: 'stated', assumedFrom: null });
  });

  it('names the kind that stated its own value over the kind above it, which is one source', () => {
    const dwelling = thing('d', 'Dwelling', { Properties: { factor: 1.25 } });
    const cottage = thing('c', 'Cottage', {
      InheritedOverrides: { d: { SourceId: 'd', SourceName: 'Dwelling', Properties: { factor: 2.75 } } },
    });
    const home = thing('s', 'Rose Cottage');
    expect(valueOrigin(home, 'factor', chain([dwelling, cottage], { s: ['c'], c: ['d'] })))
      .toEqual({ origin: 'assumed', assumedFrom: 'Cottage' });
  });

  it('lets an assumption the Thing overrode become the Thing\'s own claim', () => {
    const archetype = thing('Site', 'Site', {
      Properties: { householdSize: 2.4 },
      PropertyWriteKinds: { householdSize: 'FactOnly' },
    });
    const site = thing('s', 'Willow Bend', {
      InheritedOverrides: stored('Site', { householdSize: 3.1 }, { householdSize: 'FactOnly' }),
    });
    expect(valueOrigin(site, 'householdSize', chain([archetype], { s: ['Site'] })))
      .toEqual({ origin: 'stated', assumedFrom: null });
  });

  // The failure the whole design exists to prevent: silence read as evidence.
  it('reads a value the model declares nothing about as unknown, never as measured', () => {
    const site = thing('s', 'Willow Bend', { Properties: { somethingUndeclared: 12 } });
    expect(valueOrigin(site, 'somethingUndeclared', alone))
      .toEqual({ origin: 'unknown', assumedFrom: null });
  });

  it('reads a declared property nothing has valued as unknown', () => {
    const archetype = thing('a', 'Site', {
      Properties: { solarResourceKwhPerM2PerYear: null },
      PropertyWriteKinds: { solarResourceKwhPerM2PerYear: 'ObservationOnly' },
    });
    const site = thing('s', 'Willow Bend');
    expect(valueOrigin(site, 'solarResourceKwhPerM2PerYear', chain([archetype], { s: ['a'] })))
      .toEqual({ origin: 'unknown', assumedFrom: null });
  });

  it('reads a property the Thing does not hold at all as unknown', () => {
    expect(valueOrigin(thing('s', 'Willow Bend'), 'absent', alone))
      .toEqual({ origin: 'unknown', assumedFrom: null });
  });

  // The origin comes from what the model declares, so the same value under any other
  // name answers the same way.
  it('decides the origin from the declaration, not from the property name', () => {
    const underOneName = thing('s', 'Willow Bend', {
      Properties: { rainfallMillimetresPerYear: 700 },
      PropertyWriteKinds: { rainfallMillimetresPerYear: 'ObservationOnly' },
    });
    const underAnother = thing('s', 'Willow Bend', {
      Properties: { howMuchItRains: 700 },
      PropertyWriteKinds: { howMuchItRains: 'ObservationOnly' },
    });
    expect(valueOrigin(underOneName, 'rainfallMillimetresPerYear', alone).origin)
      .toBe(valueOrigin(underAnother, 'howMuchItRains', alone).origin);
  });

  // A name that reads like a measurement is still only a name.
  it('does not read a measurement into a name that sounds like one', () => {
    const site = thing('s', 'Willow Bend', {
      Properties: { measuredAreaHectares: 23.4 },
      PropertyWriteKinds: { measuredAreaHectares: 'FactOnly' },
    });
    expect(valueOrigin(site, 'measuredAreaHectares', alone).origin).toBe('stated');
  });

  it('finds the declaration up the is-chain when the stored value carries none', () => {
    const archetype = thing('a', 'Site', {
      Properties: { elevationMetres: null },
      PropertyWriteKinds: { elevationMetres: 'ObservationOnly' },
    });
    const site = thing('s', 'Willow Bend', { Properties: { elevationMetres: 210 } });
    expect(valueOrigin(site, 'elevationMetres', chain([archetype], { s: ['a'] })).origin)
      .toBe('measured');
  });

  it('names the one kind two archetypes both inherit a value from', () => {
    const building = thing('b', 'Building', { Properties: { householdSize: 2 } });
    const home = thing('h', 'Home');
    const office = thing('o', 'Office');
    const site = thing('s', 'Willow Bend');
    expect(valueOrigin(site, 'householdSize', chain([building, home, office], { s: ['h', 'o'], h: ['b'], o: ['b'] })))
      .toEqual({ origin: 'assumed', assumedFrom: 'Building' });
  });

  // A value inherited through two archetypes is stored under the nearer one, with the farther one's
  // set nested inside it.
  it('reads a value stored under a nested inherited name as the Thing\'s own claim', () => {
    const site = thing('s', 'Willow Bend', {
      InheritedOverrides: {
        Site: {
          SourceId: 'Site', SourceName: 'Site',
          Properties: {},
          Inherited: stored('Place', { latitude: 39.5 }, { latitude: 'FactOnly' }),
        },
      },
    });
    expect(valueOrigin(site, 'latitude', alone)).toEqual({ origin: 'stated', assumedFrom: null });
  });

  // A Thing stores under as many sources as it inherits names from, and only one of them holds any
  // given name. Stopping at the first that does not would lose every value stored after it.
  it('keeps looking past a stored set that holds nothing of the name', () => {
    const site = thing('s', 'Willow Bend', {
      InheritedOverrides: {
        Contact: {
          SourceId: 'Contact', SourceName: 'Contact',
          Properties: {},
          Inherited: stored('Party', { emailAddress: 'someone@example.com' }),
        },
        ...stored('Site', { latitude: 39.5 }, { latitude: 'FactOnly' }),
      },
    });
    expect(valueOrigin(site, 'latitude', alone)).toEqual({ origin: 'stated', assumedFrom: null });
  });

  it('answers rather than hanging when the is-chain loops back on itself', () => {
    const first = thing('a', 'First');
    const second = thing('b', 'Second');
    expect(valueOrigin(first, 'anything', chain([first, second], { a: ['b'], b: ['a'] })))
      .toEqual({ origin: 'unknown', assumedFrom: null });
  });

  // The declaration is looked up along the same chain, so it needs its own guard: here the Thing holds a
  // value, which carries the walk on to look for the declaration.
  it('answers rather than hanging when a loop is walked looking for the declaration', () => {
    const first = thing('a', 'First', { Properties: { anything: 1 } });
    const second = thing('b', 'Second');
    expect(valueOrigin(first, 'anything', chain([first, second], { a: ['b'], b: ['a'] })))
      .toEqual({ origin: 'unknown', assumedFrom: null });
  });
});

// The platform refuses a hand-written value by the write kind of the property a write lands on: the one the
// Thing holds, or else the nearest archetype's, valued or not.
describe('resolvedWriteKind', () => {
  it('reads the write kind of a property the Thing holds itself', () => {
    const site = thing('s', 'Willow Bend', {
      Properties: { rainfallMillimetresPerYear: 700 },
      PropertyWriteKinds: { rainfallMillimetresPerYear: 'ObservationOnly' },
    });
    expect(resolvedWriteKind(site, 'rainfallMillimetresPerYear', alone)).toBe('ObservationOnly');
  });

  it('reads the write kind of a value stored under an inherited name', () => {
    const archetype = thing('a', 'Site', {
      Properties: { rainfallMillimetresPerYear: null },
      PropertyWriteKinds: { rainfallMillimetresPerYear: 'ObservationOnly' },
    });
    const site = thing('s', 'Willow Bend', {
      InheritedOverrides: stored('Site', { rainfallMillimetresPerYear: 700 }, { rainfallMillimetresPerYear: 'ObservationOnly' }),
    });
    expect(resolvedWriteKind(site, 'rainfallMillimetresPerYear', chain([archetype], { s: ['a'] })))
      .toBe('ObservationOnly');
  });

  it('reads the archetype\'s write kind for a property only the archetype holds', () => {
    const archetype = thing('a', 'Site', {
      Properties: { rainfallMillimetresPerYear: 650 },
      PropertyWriteKinds: { rainfallMillimetresPerYear: 'ObservationOnly' },
    });
    const site = thing('s', 'Willow Bend');
    expect(resolvedWriteKind(site, 'rainfallMillimetresPerYear', chain([archetype], { s: ['a'] })))
      .toBe('ObservationOnly');
  });

  it('reads the archetype\'s write kind for a property it declares with no value yet', () => {
    const archetype = thing('a', 'Site', {
      Properties: { rainfallMillimetresPerYear: null },
      PropertyWriteKinds: { rainfallMillimetresPerYear: 'ObservationOnly' },
    });
    const site = thing('s', 'Willow Bend');
    expect(resolvedWriteKind(site, 'rainfallMillimetresPerYear', chain([archetype], { s: ['a'] })))
      .toBe('ObservationOnly');
  });

  // A value the Thing holds with no write kind is open to either kind of write, so the platform takes a
  // hand-written value for it whatever its archetype declares.
  it('does not walk past a property the Thing holds that declares nothing', () => {
    const archetype = thing('a', 'Site', {
      Properties: { rainfallMillimetresPerYear: null },
      PropertyWriteKinds: { rainfallMillimetresPerYear: 'ObservationOnly' },
    });
    const site = thing('s', 'Willow Bend', { Properties: { rainfallMillimetresPerYear: 700 } });
    expect(resolvedWriteKind(site, 'rainfallMillimetresPerYear', chain([archetype], { s: ['a'] })))
      .toBeUndefined();
  });

  it('does not walk past a value stored under an inherited name that declares nothing', () => {
    const archetype = thing('a', 'Site', {
      Properties: { rainfallMillimetresPerYear: null },
      PropertyWriteKinds: { rainfallMillimetresPerYear: 'ObservationOnly' },
    });
    const site = thing('s', 'Willow Bend', {
      InheritedOverrides: stored('Site', { rainfallMillimetresPerYear: 700 }),
    });
    expect(resolvedWriteKind(site, 'rainfallMillimetresPerYear', chain([archetype], { s: ['a'] })))
      .toBeUndefined();
  });

  it('answers nothing for a property nothing holds', () => {
    expect(resolvedWriteKind(thing('s', 'Willow Bend'), 'absent', alone)).toBeUndefined();
  });

  it('answers rather than hanging when the is-chain loops back on itself', () => {
    const first = thing('a', 'First');
    const second = thing('b', 'Second');
    expect(resolvedWriteKind(first, 'anything', chain([first, second], { a: ['b'], b: ['a'] })))
      .toBeUndefined();
  });
});
