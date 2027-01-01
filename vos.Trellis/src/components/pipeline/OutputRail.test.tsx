import { describe, it, expect, vi } from 'vitest';
import { render, screen, fireEvent, within } from '@testing-library/react';
import { catalystFixture } from '../../pipeline/catalysts.test.fixture';
import { outputRail } from '../../pipeline/catalysts';
import { OutputRail } from './OutputRail';

function rail(offersWait = false, offersRelate = false) {
  const { model, id } = catalystFixture();
  const onPlaceOutput = vi.fn();
  const onAddService = vi.fn();
  const onPlaceWait = vi.fn();
  const onPlaceRelate = vi.fn();
  render(<OutputRail outputs={outputRail(model, id.readingsArrive, 'en')} connections={model.connections()} onPlaceOutput={onPlaceOutput} onAddService={onAddService}
    offersWait={offersWait} onPlaceWait={onPlaceWait} offersRelate={offersRelate} onPlaceRelate={onPlaceRelate} />);
  return { id, onPlaceOutput, onAddService, onPlaceWait, onPlaceRelate };
}

describe('OutputRail', () => {
  it('offers the answer, the other pipelines, the systems told through a predicate naming a connection with what each is told, and stopping runs', () => {
    rail();
    expect(screen.getByText('The answer')).toBeInTheDocument();
    expect(screen.getByText('Refill')).toBeInTheDocument();
    expect(screen.queryByText('Readings arrive')).toBeNull();
    expect(screen.getByText('told daily digest')).toBeInTheDocument();
    expect(screen.queryByText('Weather station')).toBeNull();
    expect(screen.getByText('Stop their runs')).toBeInTheDocument();
  });

  it.each([
    ['Place an end node standing for The answer', 'answer'],
    ['Place a follow-on node starting Refill', 'pipeline'],
    ['Place a tell node telling Reporting office', 'externalSystem'],
    ['Place a stop node', 'stop'],
  ])('says what pressing "%s" places, and places it', (name, kind) => {
    const { onPlaceOutput } = rail();
    fireEvent.click(screen.getByRole('button', { name }));
    expect(onPlaceOutput).toHaveBeenCalledWith(expect.objectContaining({ kind }));
  });

  it('says a system told through a predicate naming a connection is told nothing yet, and offers no stopping where the model binds no stop kind', () => {
    const { model } = catalystFixture({ bindsTellFollowOnAndStop: false });
    const silent = { id: 'office', kind: 'externalSystem' as const, name: 'Quiet office', told: [] };
    render(<OutputRail outputs={[...outputRail(model, null, 'en'), silent]} connections={[]} onPlaceOutput={vi.fn()} onAddService={vi.fn()}
      offersWait={false} onPlaceWait={vi.fn()} offersRelate={false} onPlaceRelate={vi.fn()} />);

    expect(screen.getByText('told nothing yet')).toBeInTheDocument();
    expect(screen.queryByText('Stopping runs')).toBeNull();
  });

  it('offers a wait box beside the services where the model binds the wait kind, and places one when pressed', () => {
    const { onPlaceWait } = rail(true);
    fireEvent.click(screen.getByRole('button', { name: 'Place a wait box' }));
    expect(onPlaceWait).toHaveBeenCalledTimes(1);
  });

  it('offers no wait box where the model binds no wait kind', () => {
    rail(false);
    expect(screen.queryByRole('button', { name: 'Place a wait box' })).toBeNull();
  });

  it('offers a relate box where the model binds the relate kind, and places one when pressed', () => {
    const { onPlaceRelate } = rail(false, true);
    fireEvent.click(screen.getByRole('button', { name: 'Place a relate box' }));
    expect(onPlaceRelate).toHaveBeenCalledTimes(1);
    expect(screen.getByText('Steps the orchestrator runs')).toBeInTheDocument();
  });

  it('offers no relate box where the model binds no relate kind', () => {
    rail(true, false);
    expect(screen.queryByRole('button', { name: 'Place a relate box' })).toBeNull();
  });

  it('lists every service a node may call under the outputs', () => {
    const { id, onAddService } = rail();
    const services = screen.getByRole('list', { name: 'Services' });
    fireEvent.click(within(services).getByRole('button', { name: /intake/ }));
    expect(onAddService).toHaveBeenCalledWith(expect.objectContaining({ connectionId: id.intakeConnection, subdomain: 'intake' }));
  });

  it('says under a connection\'s name which service it calls, also where both have one name, and what the service does where it says so', () => {
    const connection = {
      connectionId: 'sizes', name: 'Size the reservoir', subdomain: 'reservoir', serviceId: 'sizer', serviceName: 'Reservoir sizer', ports: [],
    };
    render(<OutputRail outputs={[]} onPlaceOutput={vi.fn()} onAddService={vi.fn()}
      connections={[{ ...connection, explanation: 'Works out how much water it must hold.' }, { ...connection, connectionId: 'silent', name: 'Silent', serviceName: 'Silent' }]}
      offersWait={false} onPlaceWait={vi.fn()} offersRelate={false} onPlaceRelate={vi.fn()} />);
    const [explained, silent] = within(screen.getByRole('list', { name: 'Services' })).getAllByRole('button');

    expect([...explained.children].map((line) => line.textContent)).toEqual([
      'Size the reservoir', 'Service: Reservoir sizer', 'Works out how much water it must hold.', 'reservoir · 0 ports',
    ]);
    expect([...silent.children].map((line) => line.textContent)).toEqual(['Silent', 'Service: Silent', 'reservoir · 0 ports']);
  });
});
