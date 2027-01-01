import { describe, it, expect } from 'vitest';
import { render, screen } from '@testing-library/react';
import { ModelStatisticsCard } from './ModelStatisticsCard';
import type { VosThing, VosRelationship } from '@tendril-ui/tendril';
import { ROLE } from '../../pipeline/model';

const thing = (Id: string, Properties: Record<string, unknown> = {}) => ({ Id, Name: Id, Properties }) as unknown as VosThing;
const relationship = (Id: string, PredicateId: string) =>
  ({ Id, SubjectId: 'a', PredicateId, TargetId: 'b', Properties: {} }) as unknown as VosRelationship;

const things = [thing('a', { area: 1, height: 2 }), thing('b'), thing('feeds')];
const relationships = [relationship('r1', 'feeds'), relationship('r2', 'feeds')];

const figure = (label: string) => screen.getByText(label).previousSibling?.textContent;

describe('ModelStatisticsCard', () => {
  it('counts what the model holds once the whole of it is held', () => {
    render(<ModelStatisticsCard things={things} relationships={relationships} wholeModelHeld />);

    expect(figure('Things')).toBe('3');
    expect(figure('Relationships')).toBe('2');
    expect(figure('Properties')).toBe('2');
    expect(screen.getByText('feeds')).toBeInTheDocument();
    expect(screen.queryByText('Reading the model…')).toBeNull();
  });

  it('counts as handlers the connections bound to a service', () => {
    const named = (Id: string, Name: string, IsArchetype = false) => ({ ...thing(Id), Name, IsArchetype }) as VosThing;
    const joined = (SubjectId: string, PredicateId: string, TargetId: string) =>
      ({ Id: `${SubjectId} ${PredicateId} ${TargetId}`, SubjectId, PredicateId, TargetId, Properties: {} }) as unknown as VosRelationship;
    const model = [
      named('is', 'is'), named('binds', 'binds'), named('has', 'has'),
      named(ROLE.Connection, 'Connection'), named(ROLE.Service, 'Service'), named(ROLE.RunsOn, 'RunsOn'),
      named('connection-kind', 'PlatformServiceConnection', true), named('service-kind', 'Service', true),
      named('echo', 'echo'), named('echo-service', 'Echo service'), named('unbound', 'unbound'), named('pond', 'Mill pond'),
      { ...named('settings', 'Echo launch settings'), Properties: { ExecutablePath: '/bin/echo' } } as unknown as VosThing,
    ];
    const joins = [
      joined(ROLE.Connection, 'binds', 'connection-kind'), joined(ROLE.Service, 'binds', 'service-kind'), joined(ROLE.RunsOn, 'binds', 'has'),
      joined('echo', 'is', 'connection-kind'), joined('unbound', 'is', 'connection-kind'), joined('echo-service', 'is', 'service-kind'),
      joined('echo', 'has', 'echo-service'), joined('unbound', 'has', 'pond'),
    ];

    render(<ModelStatisticsCard things={model} relationships={joins} wholeModelHeld />);

    expect(figure('Handlers')).toBe('1');
  });

  it('says the model is being read, and counts nothing, until the whole of it is held', () => {
    render(<ModelStatisticsCard things={things} relationships={relationships} wholeModelHeld={false} />);

    expect(screen.getByText('Reading the model…')).toBeInTheDocument();
    expect(figure('Things')).toBe('—');
    expect(figure('Relationships')).toBe('—');
    expect(screen.queryByText('feeds')).toBeNull();
  });
});
