import type { VosRelationship, VosThing } from '@tendril-ui/tendril';
import { PipelineModel, ROLE } from './model';
import { playing, withRoles } from './roles.test.fixture';

const SERVICES: Record<string, [portName: string, direction: 'in' | 'out', type?: string][]> = {
  CopyReading: [['copy', 'in'], ['outcome', 'out'], ['call', 'out']],
  FetchReading: [['call', 'in'], ['outcome', 'out']],
  MeasureSpring: [['subject', 'in'], ['subject', 'out'], ['method', 'in']],
  MeasureReservoir: [['subject', 'in'], ['subject', 'out'], ['method', 'in']],
  CountReadings: [['subject', 'in', 'number'], ['subject', 'out']],
};

/** Each service is reached through a connection named after it; MeasureSpring is also reached through a second. */
export function modelWithServices(): PipelineModel {
  const things: VosThing[] = [];
  const relationships: VosRelationship[] = [];
  const thing = (id: string, name: string, properties: Record<string, unknown> = {}) => { things.push({ Id: id, Name: name, Properties: properties }); };
  const relate = (subject: string, predicate: string, target: string) => {
    relationships.push({ Id: `r${relationships.length}`, Name: '', SubjectId: subject, PredicateId: predicate, TargetId: target, Properties: {} });
  };
  thing('is', 'is');
  thing('holds-port', 'holdsPort', playing(ROLE.HoldsPort));
  thing('runs-on', 'runsOn', playing(ROLE.RunsOn));
  thing('offers', 'offers', playing(ROLE.Choice));
  thing('connection', 'Connection', playing(ROLE.Connection));
  thing('service', 'Machine', playing(ROLE.Service));
  thing('port', 'Opening', playing(ROLE.Port));
  const connect = (id: string, service: string) => {
    thing(id, id, { Subdomain: id.toLowerCase() });
    relate(id, 'is', 'connection'); relate(id, 'runs-on', `${service}.service`);
  };
  for (const [name, ports] of Object.entries(SERVICES)) {
    thing(`${name}.service`, name); relate(`${name}.service`, 'is', 'service');
    for (const [portName, direction, type = 'object'] of ports) {
      const portId = `${name}.${direction}.${portName}`;
      thing(portId, portName, { portName, direction, type, required: 'false' });
      relate(portId, 'is', 'port'); relate(`${name}.service`, 'holds-port', portId);
    }
    connect(name, name);
  }
  connect('MeasureSpringSlowly', 'MeasureSpring');
  thing('by-hand', 'By hand'); thing('by-gauge', 'By gauge');
  relate('MeasureSpring.in.method', 'offers', 'by-hand'); relate('MeasureSpring.in.method', 'offers', 'by-gauge');
  relate('MeasureReservoir.in.method', 'offers', 'by-gauge');
  return new PipelineModel(...withRoles(things, relationships));
}
