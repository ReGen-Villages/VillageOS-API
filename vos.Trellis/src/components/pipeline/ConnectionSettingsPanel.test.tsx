import { describe, it, expect, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import type { VosThing } from '@tendril-ui/tendril';
import { ConnectionSettingsPanel } from './ConnectionSettingsPanel';
import { PipelineModel } from '../../pipeline/model';
import { withRoles } from '../../pipeline/roles.test.fixture';

vi.mock('../../hooks/useConnectionSettings', () => ({ useConnectionSettings: () => ({ kind: 'reading' }) }));

describe('ConnectionSettingsPanel', () => {
  it('names the connection by the words the page gives it, not by its name', () => {
    const connection: VosThing = { Id: 'water', Name: 'WaterReserve', Properties: { wording: JSON.stringify({ en: 'Water Reserve' }) } };
    const model = new PipelineModel(...withRoles([connection], []));

    render(<ConnectionSettingsPanel model={model} connection={connection} mayChange={false} onClose={vi.fn()} />);

    expect(screen.getByRole('region', { name: /Water Reserve/ })).toBeInTheDocument();
    expect(screen.queryByText(/WaterReserve/)).not.toBeInTheDocument();
  });
});
