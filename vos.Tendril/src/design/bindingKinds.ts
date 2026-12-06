import type { Binding } from '../types/dashboard';

const EVERY_BINDING_KIND: Record<Binding['kind'], true> = {
  const: true,
  stateCount: true,
  stateList: true,
  thingList: true,
  aggregate: true,
  property: true,
  related: true,
  value: true,
  stateOf: true,
  verdict: true,
  working: true,
  origin: true,
  ratio: true,
  compareEntities: true,
  timeseries: true,
  latest: true,
  service: true,
  history: true,
};

export const BINDING_KINDS = Object.keys(EVERY_BINDING_KIND) as Binding['kind'][];
