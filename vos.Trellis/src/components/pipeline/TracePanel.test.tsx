import { describe, it, expect, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import type { TracedRun } from '../../pipeline/model';
import { expectKeptApart } from '../../testKeptApart';
import { TracePanel } from './TracePanel';

const run: TracedRun = {
  runId: 'run-1',
  pipelineName: 'Reservoir levels',
  startedUtc: '2027-01-01T06:30:00Z',
  status: 'succeeded',
  about: false,
  going: false,
  producedBy: [],
  nodes: [],
};

describe('TracePanel', () => {
  it('Bug 10872: keeps the start time and the status apart from the name in both reading directions', () => {
    render(<TracePanel thingName="North spring" runs={[run]} error={null} onOpenRun={vi.fn()} onStop={vi.fn()} />);

    expectKeptApart(screen.getByText('2027-01-01 06:30'));
    expectKeptApart(screen.getByText('succeeded'));
  });

  it('Bug 10872: keeps the date in front of the time, because a text of digits alone would run from right to left in Arabic', () => {
    render(<TracePanel thingName="North spring" runs={[run]} error={null} onOpenRun={vi.fn()} onStop={vi.fn()} />);

    expect(screen.getByText('2027-01-01 06:30')).toHaveAttribute('dir', 'ltr');
  });
});
