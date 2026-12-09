import { describe, it, expect } from 'vitest';
import { buildGraph, getThingType, getLogicalChildren, countLogicalChildren, buildRelationshipIndex } from './graphologyMapper';
import type { VosThing, VosRelationship } from '@tendril-ui/tendril';
import { BINDS_PREDICATE_NAME, HOLDING_ROLE_ID } from '@tendril-ui/tendril';

function makeThing(id: string, name: string, props: Record<string, unknown> = {}): VosThing {
  return { Id: id, Name: name, Properties: props };
}

function makeRelationship(id: string, subjectId: string, predicateId: string, targetId: string): VosRelationship {
  return { Id: id, Name: `${subjectId}-${predicateId}-${targetId}`, SubjectId: subjectId, PredicateId: predicateId, TargetId: targetId, Properties: {} };
}

const isPredicate = makeThing('p-is', 'is');
const hasPredicate = makeThing('p-has', 'has');
const monitorsPredicate = makeThing('p-monitors', 'monitors');

const zone = makeThing('t-zone', 'Zone', { kind: 'type' });
const sensor = makeThing('t-sensor', 'Sensor', { kind: 'type' });

const catchmentZone = makeThing('i-catchmentzone', 'CatchmentZone', { capacity: '5000' });
const reservoirZone = makeThing('i-reservoirzone', 'ReservoirZone', { capacity: '15000' });
const tempSensor = makeThing('i-temp', 'ReservoirTempSensor', { unit: 'celsius' });
const motionSensor = makeThing('i-motion', 'CatchmentMotionSensor', { unit: 'boolean' });
const weightSensor = makeThing('i-weight', 'GateWeightSensor', { unit: 'kg' });
const leafNode = makeThing('i-leaf', 'LeafNode', {});

const allThings = [isPredicate, hasPredicate, monitorsPredicate, zone, sensor, catchmentZone, reservoirZone, tempSensor, motionSensor, weightSensor, leafNode];

const relationships: VosRelationship[] = [
  makeRelationship('r1', 'i-catchmentzone', 'p-is', 't-zone'),
  makeRelationship('r2', 'i-reservoirzone', 'p-is', 't-zone'),
  makeRelationship('r3', 'i-temp', 'p-is', 't-sensor'),
  makeRelationship('r4', 'i-motion', 'p-is', 't-sensor'),
  makeRelationship('r5', 'i-weight', 'p-is', 't-sensor'),

  makeRelationship('r6', 'i-reservoirzone', 'p-has', 'i-temp'),
  makeRelationship('r7', 'i-catchmentzone', 'p-has', 'i-motion'),

  makeRelationship('r8', 'i-temp', 'p-monitors', 'i-reservoirzone'),
  makeRelationship('r9', 'i-motion', 'p-monitors', 'i-catchmentzone'),
];

describe('getThingType', () => {
  const thingMap = new Map(allThings.map((t) => [t.Id, t]));
  const index = buildRelationshipIndex(relationships, thingMap);

  it('classifies predicate things used in relationships', () => {
    expect(getThingType(isPredicate, index)).toBe('predicate');
    expect(getThingType(hasPredicate, index)).toBe('predicate');
    expect(getThingType(monitorsPredicate, index)).toBe('predicate');
  });

  it('classifies things with ExecutablePath as predicates', () => {
    const handler = makeThing('h1', 'MyHandler', { ExecutablePath: '/bin/foo' });
    expect(getThingType(handler, index)).toBe('predicate');
  });

  it('classifies type targets of "is" relationships', () => {
    expect(getThingType(zone, index)).toBe('type');
    expect(getThingType(sensor, index)).toBe('type');
  });

  it('does not take a predicate named "Is" for "is"', () => {
    const recased = makeThing('p-Is', 'Is');
    const pond = makeThing('t-pond', 'Pond');
    const millPond = makeThing('i-millpond', 'MillPond');
    const recasedIndex = buildRelationshipIndex(
      [makeRelationship('r-mill', 'i-millpond', 'p-Is', 't-pond')],
      new Map([recased, pond, millPond].map((t) => [t.Id, t])),
    );
    expect(getThingType(pond, recasedIndex)).not.toBe('type');
  });

  it('classifies regular instances as default', () => {
    expect(getThingType(catchmentZone, index)).toBe('default');
    expect(getThingType(tempSensor, index)).toBe('default');
    expect(getThingType(leafNode, index)).toBe('default');
  });
});

describe('buildGraph', () => {
  describe('node creation', () => {
    it('creates a node for every thing', () => {
      const graph = buildGraph(allThings, relationships);
      expect(graph.order).toBe(allThings.length);
    });

    it('assigns labels from thing names', () => {
      const graph = buildGraph(allThings, relationships);
      expect(graph.getNodeAttribute('i-catchmentzone', 'label')).toBe('CatchmentZone');
      expect(graph.getNodeAttribute('t-zone', 'label')).toBe('Zone');
    });

    it('classifies node types correctly', () => {
      const graph = buildGraph(allThings, relationships);
      expect(graph.getNodeAttribute('p-is', 'thingType')).toBe('predicate');
      expect(graph.getNodeAttribute('t-zone', 'thingType')).toBe('type');
      expect(graph.getNodeAttribute('i-catchmentzone', 'thingType')).toBe('default');
    });
  });

  describe('edge creation', () => {
    it('creates edges for all valid relationships', () => {
      const graph = buildGraph(allThings, relationships);
      expect(graph.size).toBe(relationships.length);
    });

    it('skips edges with missing endpoints', () => {
      const partialThings = [isPredicate, catchmentZone, zone]; // without the sensor and the other endpoints
      const graph = buildGraph(partialThings, relationships);
      expect(graph.size).toBe(1);
    });

    it('assigns predicate ID as edge attribute', () => {
      const graph = buildGraph(allThings, relationships);
      expect(graph.getEdgeAttribute('r1', 'predicateId')).toBe('p-is');
      expect(graph.getEdgeAttribute('r6', 'predicateId')).toBe('p-has');
    });

    it('assigns predicate name as edge label', () => {
      const graph = buildGraph(allThings, relationships);
      expect(graph.getEdgeAttribute('r1', 'label')).toBe('is');
      expect(graph.getEdgeAttribute('r6', 'label')).toBe('has');
      expect(graph.getEdgeAttribute('r8', 'label')).toBe('monitors');
    });
  });

  describe('node sizing (incoming relationships only)', () => {
    it('gives minimum size (1) to nodes with no incoming edges', () => {
      const graph = buildGraph(allThings, relationships);
      expect(graph.getNodeAttribute('i-leaf', 'size')).toBe(1);
    });

    it('gives minimum size to nodes that only have outgoing edges', () => {
      const a = makeThing('a', 'Source');
      const b = makeThing('b', 'Target');
      const predicate = makeThing('pred', 'connects');
      const r = makeRelationship('r-ab', 'a', 'pred', 'b');
      const graph = buildGraph([a, b, predicate], [r]);

      expect(graph.getNodeAttribute('a', 'size')).toBe(1);
      expect(graph.getNodeAttribute('b', 'size')).toBeCloseTo(1.4, 6);
    });

    it('scales size by incoming relationship count', () => {
      const graph = buildGraph(allThings, relationships);

      expect(graph.getNodeAttribute('t-zone', 'size')).toBeCloseTo(1.8, 6);

      expect(graph.getNodeAttribute('t-sensor', 'size')).toBeCloseTo(2.2, 6);
    });

    it('does not count outgoing edges toward size', () => {
      const graph = buildGraph(allThings, relationships);

      expect(graph.getNodeAttribute('i-reservoirzone', 'size')).toBeCloseTo(1.4, 6);
    });

    it('caps size at the maximum', () => {
      const hub = makeThing('hub', 'Hub');
      const predicate = makeThing('pred', 'connects');
      const sources: VosThing[] = [];
      const hubRelationships: VosRelationship[] = [];
      for (let i = 0; i < 20; i++) {
        const source = makeThing(`s${i}`, `Source-${i}`);
        sources.push(source);
        hubRelationships.push(makeRelationship(`r-${i}`, `s${i}`, 'pred', 'hub'));
      }
      const graph = buildGraph([hub, predicate, ...sources], hubRelationships);

      expect(graph.getNodeAttribute('hub', 'size')).toBe(6);
    });
  });

  describe('geometry detection', () => {
    it('sets hasGeometry=true for things with latitude/longitude properties', () => {
      const geoThing = makeThing('g1', 'Home-1', { latitude: 40.7937, longitude: -73.6612 });
      const predicate = makeThing('pred', 'is');
      const graph = buildGraph([geoThing, predicate], []);
      expect(graph.getNodeAttribute('g1', 'hasGeometry')).toBe(true);
    });

    it('sets lat and lng attributes from latitude/longitude properties', () => {
      const geoThing = makeThing('g1', 'Home-1', { latitude: 40.7937, longitude: -73.6612 });
      const graph = buildGraph([geoThing], []);
      const lat = graph.getNodeAttribute('g1', 'lat') as number;
      const lng = graph.getNodeAttribute('g1', 'lng') as number;
      expect(lat).toBeCloseTo(40.7937, 3);
      expect(lng).toBeCloseTo(-73.6612, 3);
    });

    it('sets hasGeometry=false for things without lat/lng properties', () => {
      const graph = buildGraph(allThings, relationships);
      expect(graph.getNodeAttribute('i-catchmentzone', 'hasGeometry')).toBe(false);
      expect(graph.getNodeAttribute('p-is', 'hasGeometry')).toBe(false);
    });

    it('sets hasGeometry=false for things with non-numeric latitude', () => {
      const badGeo = makeThing('bad', 'BadGeo', { latitude: 'nope', longitude: -73.0 });
      const graph = buildGraph([badGeo], []);
      expect(graph.getNodeAttribute('bad', 'hasGeometry')).toBe(false);
    });

    it('does not set lat/lng on non-geo nodes', () => {
      const graph = buildGraph(allThings, relationships);
      expect(graph.getNodeAttribute('i-catchmentzone', 'lat')).toBeUndefined();
      expect(graph.getNodeAttribute('i-catchmentzone', 'lng')).toBeUndefined();
    });
  });

  describe('node colours derived from relationships', () => {
    it('gives predicates amber colour', () => {
      const graph = buildGraph(allThings, relationships);
      expect(graph.getNodeAttribute('p-is', 'color')).toBe('#fbbf24');
      expect(graph.getNodeAttribute('p-has', 'color')).toBe('#fbbf24');
      expect(graph.getNodeAttribute('p-monitors', 'color')).toBe('#fbbf24');
    });

    it('gives type definitions blue colour', () => {
      const graph = buildGraph(allThings, relationships);
      expect(graph.getNodeAttribute('t-zone', 'color')).toBe('#60a5fa');
      expect(graph.getNodeAttribute('t-sensor', 'color')).toBe('#60a5fa');
    });

    it('derives instance colour from "is" type name consistently', () => {
      const graph = buildGraph(allThings, relationships);
      const catchmentColor = graph.getNodeAttribute('i-catchmentzone', 'color');
      const reservoirColor = graph.getNodeAttribute('i-reservoirzone', 'color');
      expect(catchmentColor).toBe(reservoirColor);
      const tempColor = graph.getNodeAttribute('i-temp', 'color');
      const motionColor = graph.getNodeAttribute('i-motion', 'color');
      const weightColor = graph.getNodeAttribute('i-weight', 'color');
      expect(tempColor).toBe(motionColor);
      expect(motionColor).toBe(weightColor);
    });

    it('gives different types different colours', () => {
      const graph = buildGraph(allThings, relationships);
      const zoneInstanceColor = graph.getNodeAttribute('i-catchmentzone', 'color');
      const sensorInstanceColor = graph.getNodeAttribute('i-temp', 'color');
      expect(zoneInstanceColor).not.toBe(sensorInstanceColor);
    });

    it('gives slate fallback to instances with no "is" relationship', () => {
      const graph = buildGraph(allThings, relationships);
      expect(graph.getNodeAttribute('i-leaf', 'color')).toBe('#94a3b8');
    });

    it('uses vibrant (non-slate) colour for typed instances', () => {
      const graph = buildGraph(allThings, relationships);
      const catchmentColor = graph.getNodeAttribute('i-catchmentzone', 'color');
      expect(catchmentColor).not.toBe('#94a3b8');
    });
  });

  describe('multi-directed graph', () => {
    it('supports multiple edges between the same pair of nodes', () => {
      const graph = buildGraph(allThings, relationships);
      const outFromReservoir = graph.outEdges('i-reservoirzone', 'i-temp');
      const outFromTemp = graph.outEdges('i-temp', 'i-reservoirzone');
      expect(outFromReservoir.length).toBe(1);
      expect(graph.getEdgeAttribute(outFromReservoir[0], 'label')).toBe('has');
      expect(outFromTemp.length).toBe(1);
      expect(graph.getEdgeAttribute(outFromTemp[0], 'label')).toBe('monitors');
    });
  });

  describe('logical node classification', () => {
    const geometryProperties = { latitude: 40.7937, longitude: -73.6612 };

    it('marks nodes without lat/lng as isLogical=true', () => {
      const graph = buildGraph(allThings, relationships);
      expect(graph.getNodeAttribute('p-is', 'isLogical')).toBe(true);
      expect(graph.getNodeAttribute('t-zone', 'isLogical')).toBe(true);
      expect(graph.getNodeAttribute('i-catchmentzone', 'isLogical')).toBe(true);
      expect(graph.getNodeAttribute('i-leaf', 'isLogical')).toBe(true);
    });

    it('marks nodes with lat/lng as isLogical=false', () => {
      const geoNode = makeThing('geo-1', 'Home-1', geometryProperties);
      const graph = buildGraph([geoNode], []);
      expect(graph.getNodeAttribute('geo-1', 'isLogical')).toBe(false);
      expect(graph.getNodeAttribute('geo-1', 'hasGeometry')).toBe(true);
    });

    it('assigns parentGeoNodeId via "has" edge preferentially', () => {
      const geoParent = makeThing('geo-parent', 'Building-1', geometryProperties);
      const logicalChild = makeThing('logical-child', 'SensorType');
      const hasPredicateThing = makeThing('pred-has', 'has');
      const hasRelationship = makeRelationship('r-has', 'geo-parent', 'pred-has', 'logical-child');

      const graph = buildGraph([geoParent, logicalChild, hasPredicateThing], [hasRelationship]);
      expect(graph.getNodeAttribute('logical-child', 'isLogical')).toBe(true);
      expect(graph.getNodeAttribute('logical-child', 'parentGeoNodeId')).toBe('geo-parent');
    });

    it('places a logical node beside the parent holding it along the predicate the holding role binds, whatever its name', () => {
      const holder = makeThing('geo-holder', 'Building-1', geometryProperties);
      const namesake = makeThing('geo-namesake', 'Building-2', geometryProperties);
      const logicalChild = makeThing('logical-child', 'SensorType');
      const holds = makeThing('pred-holds', 'holds');
      const notTheHoldingPredicate = makeThing('pred-has', 'has');
      const binds = makeThing('pred-binds', BINDS_PREDICATE_NAME);
      const relationshipsHere = [
        makeRelationship('r-binding', HOLDING_ROLE_ID, 'pred-binds', 'pred-holds'),
        makeRelationship('r-has', 'geo-namesake', 'pred-has', 'logical-child'),
        makeRelationship('r-holds', 'geo-holder', 'pred-holds', 'logical-child'),
      ];

      const graph = buildGraph(
        [holder, namesake, logicalChild, holds, notTheHoldingPredicate, binds], relationshipsHere);

      expect(graph.getNodeAttribute('logical-child', 'parentGeoNodeId')).toBe('geo-holder');
    });

    it('falls back to any geo neighbour when no "has" edge exists', () => {
      const geoNode = makeThing('geo-1', 'Building-1', geometryProperties);
      const logicalNode = makeThing('logical-1', 'SomeType');
      const predicateThing = makeThing('pred-monitors', 'monitors');
      const relationship = makeRelationship('r-mon', 'logical-1', 'pred-monitors', 'geo-1');

      const graph = buildGraph([geoNode, logicalNode, predicateThing], [relationship]);
      expect(graph.getNodeAttribute('logical-1', 'isLogical')).toBe(true);
      expect(graph.getNodeAttribute('logical-1', 'parentGeoNodeId')).toBe('geo-1');
    });

    it('leaves parentGeoNodeId undefined for orphan logical nodes', () => {
      const graph = buildGraph([leafNode], []);
      expect(graph.getNodeAttribute('i-leaf', 'isLogical')).toBe(true);
      expect(graph.getNodeAttribute('i-leaf', 'parentGeoNodeId')).toBeUndefined();
    });
  });

  describe('getLogicalChildren / countLogicalChildren', () => {
    const geometryProperties = { latitude: 40.7937, longitude: -73.6612 };

    it('returns logical children for a geo parent', () => {
      const geoParent = makeThing('geo-p', 'Building-1', geometryProperties);
      const childA = makeThing('child-a', 'TypeA');
      const childB = makeThing('child-b', 'TypeB');
      const hasPredicateThing = makeThing('pred-has', 'has');
      const relationshipA = makeRelationship('r-a', 'geo-p', 'pred-has', 'child-a');
      const relationshipB = makeRelationship('r-b', 'geo-p', 'pred-has', 'child-b');

      const graph = buildGraph([geoParent, childA, childB, hasPredicateThing], [relationshipA, relationshipB]);
      const children = getLogicalChildren(graph, 'geo-p');
      expect(children).toHaveLength(2);
      expect(children).toContain('child-a');
      expect(children).toContain('child-b');
      expect(countLogicalChildren(graph, 'geo-p')).toBe(2);
    });

    it('returns empty array for a geo node with no logical children', () => {
      const geoA = makeThing('geo-a', 'Building-A', geometryProperties);
      const geoB = makeThing('geo-b', 'Building-B', geometryProperties);
      const hasPredicateThing = makeThing('pred-has', 'has');
      const relationship = makeRelationship('r-geo', 'geo-a', 'pred-has', 'geo-b');

      const graph = buildGraph([geoA, geoB, hasPredicateThing], [relationship]);
      expect(getLogicalChildren(graph, 'geo-a')).toHaveLength(0);
      expect(countLogicalChildren(graph, 'geo-a')).toBe(0);
    });

    it('does not return children parented to a different geo node', () => {
      const geoA = makeThing('geo-a', 'Building-A', geometryProperties);
      const geoB = makeThing('geo-b', 'Building-B', geometryProperties);
      const childOfA = makeThing('child-of-a', 'SensorA');
      const childOfB = makeThing('child-of-b', 'SensorB');
      const hasPredicateThing = makeThing('pred-has', 'has');
      const relationshipA = makeRelationship('r-a', 'geo-a', 'pred-has', 'child-of-a');
      const relationshipB = makeRelationship('r-b', 'geo-b', 'pred-has', 'child-of-b');

      const graph = buildGraph([geoA, geoB, childOfA, childOfB, hasPredicateThing], [relationshipA, relationshipB]);
      const childrenA = getLogicalChildren(graph, 'geo-a');
      expect(childrenA).toHaveLength(1);
      expect(childrenA).toContain('child-of-a');

      const childrenB = getLogicalChildren(graph, 'geo-b');
      expect(childrenB).toHaveLength(1);
      expect(childrenB).toContain('child-of-b');
    });
  });

  describe('phased loading (incremental graph construction)', () => {
    const phase1Things: VosThing[] = [
      makeThing('b1', 'Building-1', { latitude: 40.7937, longitude: -73.6612 }),
    ];

    const phase2Things: VosThing[] = [
      makeThing('p-is', 'is'),
      makeThing('p-has', 'has'),
      makeThing('t-zone', 'Zone'),
      makeThing('i-sensor', 'TempSensor', { unit: 'celsius' }),
      makeThing('room1', 'Room-1', { latitude: 40.7937, longitude: -73.6612 }),
    ];

    const allRelationships: VosRelationship[] = [
      makeRelationship('r1', 'i-sensor', 'p-is', 't-zone'),
      makeRelationship('r2', 'b1', 'p-has', 'i-sensor'),
      makeRelationship('r3', 'b1', 'p-has', 'room1'),
    ];

    it('phase 1: builds graph with surface things only', () => {
      const graph = buildGraph(phase1Things, allRelationships);
      expect(graph.order).toBe(1);
      expect(graph.hasNode('b1')).toBe(true);
      expect(graph.getNodeAttribute('b1', 'hasGeometry')).toBe(true);
    });

    it('phase 1: surface things have lat/lng', () => {
      const graph = buildGraph(phase1Things, allRelationships);
      expect(graph.getNodeAttribute('b1', 'lat')).toBeCloseTo(40.7937, 3);
      expect(graph.getNodeAttribute('b1', 'lng')).toBeCloseTo(-73.6612, 3);
    });

    it('phase 1: edges with missing endpoints are skipped', () => {
      const graph = buildGraph(phase1Things, allRelationships);
      expect(graph.size).toBe(0);
    });

    it('phase 2: merging adds remaining nodes to graph', () => {
      const merged = [...phase1Things, ...phase2Things];
      const graph = buildGraph(merged, allRelationships);
      expect(graph.order).toBe(6); // 1 surface + 5 remaining
      expect(graph.hasNode('i-sensor')).toBe(true);
      expect(graph.hasNode('room1')).toBe(true);
    });

    it('phase 2: non-surface geo nodes have lat/lng from properties', () => {
      const merged = [...phase1Things, ...phase2Things];
      const graph = buildGraph(merged, allRelationships);
      expect(graph.getNodeAttribute('room1', 'hasGeometry')).toBe(true);
      expect(graph.getNodeAttribute('room1', 'lat')).toBeCloseTo(40.7937, 3);
    });

    it('phase 2: all edges now connect', () => {
      const merged = [...phase1Things, ...phase2Things];
      const graph = buildGraph(merged, allRelationships);
      expect(graph.size).toBe(3);
      expect(graph.hasEdge('r1')).toBe(true);
      expect(graph.hasEdge('r2')).toBe(true);
      expect(graph.hasEdge('r3')).toBe(true);
    });

    it('complete 2-phase produces same graph as single-pass buildGraph', () => {
      const allThings = [...phase1Things, ...phase2Things];
      const phasedGraph = buildGraph(allThings, allRelationships);

      const allThingsSinglePass: VosThing[] = [
        makeThing('b1', 'Building-1', { latitude: 40.7937, longitude: -73.6612 }),
        makeThing('p-is', 'is'),
        makeThing('p-has', 'has'),
        makeThing('t-zone', 'Zone'),
        makeThing('i-sensor', 'TempSensor', { unit: 'celsius' }),
        makeThing('room1', 'Room-1', { latitude: 40.7937, longitude: -73.6612 }),
      ];
      const singleGraph = buildGraph(allThingsSinglePass, allRelationships);

      expect(phasedGraph.order).toBe(singleGraph.order);
      expect(phasedGraph.size).toBe(singleGraph.size);

      expect(phasedGraph.getNodeAttribute('b1', 'hasGeometry'))
        .toBe(singleGraph.getNodeAttribute('b1', 'hasGeometry'));
      expect(phasedGraph.getNodeAttribute('room1', 'hasGeometry'))
        .toBe(singleGraph.getNodeAttribute('room1', 'hasGeometry'));
    });
  });
});

// An IFC instance and its type both declare ifcClass, so the instance's own class is stored as an
// override, and reading its own properties alone would fall back to the hash palette.
describe('colouring by the classifying property', () => {
  const wallType = makeThing('t-wall', 'Basic Wall', { ifcClass: 'IfcWallType' });
  const owned = makeThing('i-owned', 'Wall-owns-its-class', { ifcClass: 'IfcWall' });
  const overridden: VosThing = {
    Id: 'i-overridden',
    Name: 'Wall-overrides-its-class',
    Properties: {},
    InheritedOverrides: {
      't-wall': { SourceId: 't-wall', SourceName: 'Basic Wall', Properties: { ifcClass: 'IfcWall' } },
    },
  };
  const things = [isPredicate, wallType, owned, overridden];
  const relationships = [
    makeRelationship('r-owned', 'i-owned', 'p-is', 't-wall'),
    makeRelationship('r-overridden', 'i-overridden', 'p-is', 't-wall'),
  ];

  it('colours an instance the same whether it owns its class or overrides it', () => {
    const graph = buildGraph(things, relationships);

    expect(graph.getNodeAttribute('i-overridden', 'color'))
      .toBe(graph.getNodeAttribute('i-owned', 'color'));
  });
});
