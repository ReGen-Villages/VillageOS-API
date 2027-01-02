import { describe, it, expect, vi } from 'vitest';
import { fireEvent, render, screen } from '@testing-library/react';
import type { ModelIndex } from '@tendril-ui/tendril';

vi.mock('../../hooks/useDeclaredPropertyTypes', () => ({ useDeclaredPropertyTypes: () => null }));
vi.mock('../dashboard/detail/EntityDetailWindow', () => ({
  EntityDetailWindow: ({ modelIndex, thingId, openDetail, onClose }: {
    modelIndex: ModelIndex; thingId: string; openDetail: (thingId: string) => void; onClose: () => void;
  }) => (
    <section aria-label={modelIndex.byId.get(thingId)?.Name}>
      <button onClick={() => openDetail('port')}>related</button>
      <button onClick={onClose}>close</button>
    </section>
  ),
}));

import { useModelStore } from '../../stores/modelStore';
import { ServiceDetails } from './ServiceDetails';

describe('ServiceDetails', () => {
  it('shows the service in the window a dashboard opens on a Thing, and a related Thing in its place', () => {
    useModelStore.setState({
      things: [{ Id: 'service', Name: 'Measure a spring', Properties: {} }, { Id: 'port', Name: 'level', Properties: {} }],
      relationships: [], loaded: true,
    });
    const onClose = vi.fn();
    render(<ServiceDetails serviceId="service" mayChangeData={false} onClose={onClose} />);
    expect(screen.getByRole('region', { name: 'Measure a spring' })).toBeInTheDocument();

    fireEvent.click(screen.getByText('related'));
    expect(screen.getByRole('region', { name: 'level' })).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Measure a spring' })).toBeNull();

    fireEvent.click(screen.getByText('close'));
    expect(onClose).toHaveBeenCalledOnce();
  });
});
