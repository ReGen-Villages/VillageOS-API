import { describe, it, expect } from 'vitest';
import { render } from '@testing-library/react';
import { ReactFlowProvider, type NodeProps } from '@xyflow/react';
import { PipelineNodeView } from './PipelineNodeView';

describe('PipelineNodeView', () => {
  it('gives each port a handle keyed by its identifier, so an in port and an out port of one name are two handles', () => {
    const ports = [
      { portId: 'upper.in.text', portName: 'text', direction: 'in' as const, type: 'string', required: true },
      { portId: 'upper.out.text', portName: 'text', direction: 'out' as const, type: 'string', required: false },
    ];
    const props = { id: 'upper', data: { label: 'Uppercase', ports } } as unknown as NodeProps;

    const { container } = render(<ReactFlowProvider><PipelineNodeView {...props} /></ReactFlowProvider>);

    const handles = [...container.querySelectorAll('[data-handleid]')].map((handle) =>
      [handle.getAttribute('data-handleid'), handle.classList.contains('source') ? 'out' : 'in']);
    expect(handles).toEqual([['upper.in.text', 'in'], ['upper.out.text', 'out']]);
  });

  it('keeps a crossed-out handle for a port its service no longer has while a wire hangs on it', () => {
    const lostPorts = [
      { portId: 'copy.in.copy', portName: 'copy', direction: 'in' as const, type: 'object', required: true },
      { portId: 'copy.out.call', portName: 'call', direction: 'out' as const, type: 'object', required: false },
    ];
    const props = { id: 'fetch', data: { label: 'Fetch', ports: [], lostPorts } } as unknown as NodeProps;

    const { container } = render(<ReactFlowProvider><PipelineNodeView {...props} /></ReactFlowProvider>);

    expect([...container.querySelectorAll('s')].map((crossedOut) => crossedOut.textContent)).toEqual(['copy', 'call']);
    const handles = [...container.querySelectorAll('[data-handleid]')];
    expect(handles.map((handle) => [handle.getAttribute('data-handleid'), handle.classList.contains('connectable')]))
      .toEqual([['copy.in.copy', false], ['copy.out.call', false]]);
  });

  it.each([
    ['input', 'input'],
    ['output', 'output'],
    ['tell', 'tell'],
    ['followOn', 'follow-on'],
    ['stop', 'stop'],
  ])('names a %s node’s kind in the page’s language where a service node names what it calls', (kind, named) => {
    const props = { id: 'node', data: { label: 'Node', kind, ports: [] } } as unknown as NodeProps;

    const { container } = render(<ReactFlowProvider><PipelineNodeView {...props} /></ReactFlowProvider>);

    expect(container.querySelector('span.font-mono.text-zinc-400')).toHaveTextContent(new RegExp(`^${named}$`));
  });

  it('shows what a relate box relates along, as the drawing worked it out', () => {
    const props = { id: 'relate', data: { label: 'Relate', kind: 'relate', ports: [], relating: 'relates along overflows, then waits for overflowing' } } as unknown as NodeProps;

    const { getByText } = render(<ReactFlowProvider><PipelineNodeView {...props} /></ReactFlowProvider>);

    expect(getByText('relates along overflows, then waits for overflowing')).toBeInTheDocument();
  });

  it.each([
    ['one of three readings reached the node', { done: 1, reached: 1, spreadOver: 3 }, '1/1'],
    ['two of three items have finished', { done: 2, reached: 3, spreadOver: 3 }, '2/3'],
    ['the node ran over a single item', { done: 1, reached: 1, spreadOver: 1 }, null],
  ])('shows finished items out of those that reached it when %s', (_, progress, badge) => {
    const props = { id: 'tell', data: { label: 'Tell operator', subdomain: 'tell', ports: [], progress } } as unknown as NodeProps;

    const { container } = render(<ReactFlowProvider><PipelineNodeView {...props} /></ReactFlowProvider>);

    const shown = [...container.querySelectorAll('span.font-mono')].map((span) => span.textContent).filter((text) => text?.includes('/'));
    expect(shown).toEqual(badge === null ? [] : [badge]);
  });

  const shownAt = (data: Record<string, unknown>) => {
    const props = { id: 'fetch', data: { label: 'Fetch', subdomain: 'fetch', ports: [], ...data } } as unknown as NodeProps;
    return render(<ReactFlowProvider><PipelineNodeView {...props} /></ReactFlowProvider>);
  };

  it.each(['trying', 'notTaken', 'interrupted', 'refused', 'rehearsed', 'cannotRehearse'])(
    'rings a node the orchestrator marked %s, so every status it writes is shown',
    (status) => {
      const { container } = shownAt({ status });

      expect((container.firstChild as HTMLElement).className).toMatch(/\bring-2\b/);
    },
  );

  it.each(['refused', 'cannotRehearse'])('shows the sentence the orchestrator wrote on a %s node', (status) => {
    const { getByText } = shownAt({ status, error: 'Billing does not rehearse.' });

    expect(getByText('Billing does not rehearse.')).toBeInTheDocument();
  });

  it('says how many of its attempts a trying node has made', () => {
    const { getByText } = shownAt({ status: 'trying', attemptsMade: 2, retry: { attempts: 5 } });

    expect(getByText('2 of 5 attempts made')).toBeInTheDocument();
  });
});
