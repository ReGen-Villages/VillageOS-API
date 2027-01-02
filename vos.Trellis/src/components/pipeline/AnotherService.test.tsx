import { describe, it, expect, vi } from 'vitest';
import { fireEvent, render, screen, within } from '@testing-library/react';
import type { Edge } from '@xyflow/react';
import type { ServiceChange } from '../../pipeline/serviceChange';
import { AnotherService } from './AnotherService';

const change = (name: string, found: Partial<ServiceChange<Edge>> = {}): ServiceChange<Edge> => ({
  connection: { connectionId: name, name, subdomain: name, serviceId: `${name}.service`, serviceName: `${name} service`, ports: [] },
  settings: { label: name, connectionId: name, subdomain: name, ports: [] },
  edges: [], wiresKept: 0, looseWires: [], removed: [], choicesToCheck: [], ...found,
});
const keepsAll = change('Measure a reservoir', { wiresKept: 2 });
const losesSome = change('Fetch a reading', {
  wiresKept: 1,
  looseWires: [{ id: 'w', from: 'Plan calls.copies', to: 'Copy.copy' }],
  removed: [
    { kind: 'parameter', port: 'copy', value: 'source' }, { kind: 'chosen', port: 'method', thingId: 'gauge' },
    { kind: 'worksBy', thingId: 'ranges' }, { kind: 'fixedValue', name: 'region' }, { kind: 'waitsFor', thingId: 'flowing' },
  ],
  choicesToCheck: ['dry'],
});

function shown() {
  const onGive = vi.fn();
  const onShowService = vi.fn();
  render(
    <AnotherService
      service={{ id: 'copy', name: 'Copy service' }} onShowService={onShowService}
      servicesOffered={() => [keepsAll, losesSome]} nameOf={(id) => `<${id}>`} onGive={onGive}
    />,
  );
  return { onGive, onShowService };
}
const listed = (name: RegExp) => within(screen.getByRole('list', { name })).getAllByRole('listitem').map((item) => item.textContent);

describe('AnotherService', () => {
  it('names the service a box calls and opens its details', () => {
    const { onShowService } = shown();

    fireEvent.click(screen.getByRole('button', { name: 'Copy service' }));

    expect(onShowService).toHaveBeenCalledWith('copy');
  });

  it('lists the services on request, each with its connection, its service and what happens to the wires', () => {
    shown();
    expect(screen.queryByRole('list')).toBeNull();

    fireEvent.click(screen.getByRole('button', { name: 'Use another service' }));

    const [first, second] = listed(/Services this node can use/);
    expect(first).toContain('Measure a reservoir service');
    expect(first).toContain('Every wire stays attached');
    expect(second).toContain('Wires that come loose: 1');
  });

  it('says what comes loose, what is removed and which rules to check before anything changes', () => {
    const { onGive } = shown();
    fireEvent.click(screen.getByRole('button', { name: 'Use another service' }));
    fireEvent.click(screen.getByRole('button', { name: /Fetch a reading/ }));

    expect(listed(/come loose/)).toEqual(['Plan calls.copies → Copy.copy']);
    expect(listed(/are removed/)).toEqual([
      'copy from the run parameter source', '<gauge>, chosen for method', 'Works by <ranges>', 'region, sent with every call', 'Waits for <flowing>',
    ]);
    expect(listed(/check the rules/)).toEqual(['dry']);
    expect(onGive).not.toHaveBeenCalled();
  });

  it('changes the service with one press, then points to the trial run as the real check', () => {
    const { onGive } = shown();
    fireEvent.click(screen.getByRole('button', { name: 'Use another service' }));
    fireEvent.click(screen.getByRole('button', { name: /Measure a reservoir/ }));
    expect(screen.getByText('No wire comes loose and no setting is removed.')).toBeInTheDocument();
    expect(screen.queryByRole('status')).toBeNull();

    fireEvent.click(screen.getByRole('button', { name: 'Change the service' }));

    expect(onGive).toHaveBeenCalledWith(keepsAll);
    expect(screen.getByRole('status')).toHaveTextContent('“Try it” shows that');
  });

  it('goes back to the list without changing anything', () => {
    const { onGive } = shown();
    fireEvent.click(screen.getByRole('button', { name: 'Use another service' }));
    fireEvent.click(screen.getByRole('button', { name: /Fetch a reading/ }));
    fireEvent.click(screen.getByRole('button', { name: 'Back' }));

    expect(listed(/Services this node can use/)).toHaveLength(2);
    expect(onGive).not.toHaveBeenCalled();
  });
});
