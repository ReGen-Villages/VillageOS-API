import { describe, it, expect, vi } from 'vitest';
import { render } from '@testing-library/react';
import type { Binding, FunnelWidget, ResolveContext } from '@tendril-ui/tendril';

vi.mock('@tendril-ui/tendril', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@tendril-ui/tendril')>()),
  useBindings: (bindings: (Binding | undefined)[]) =>
    bindings.map((binding) => ({ loading: false, error: false, value: binding?.kind === 'const' ? binding.value : null })),
}));

const { Funnel } = await import('./Funnel');

const counted = (value: number): Binding => ({ kind: 'const', value });
const UNANSWERED: Binding = { kind: 'property', thing: '$scope', property: 'checked' };

function stagesDrawn(...counts: Binding[]): string[] {
  const widget: FunnelWidget = { type: 'funnel', stages: counts.map((count, at) => ({ label: `Stage ${at + 1}:`, count })) };
  const { container } = render(<Funnel widget={widget} context={{} as ResolveContext} />);
  return [...container.querySelectorAll('.grid')].map((stage) => stage.textContent ?? '');
}

describe('Funnel', () => {
  it('draws each count and the share kept from the stage before', () => {
    expect(stagesDrawn(counted(40), counted(30))).toEqual(['Stage 1:40entry', 'Stage 2:3075% kept']);
  });

  it('draws a dash for a count without an answer, and for the share of that stage and of the next', () => {
    expect(stagesDrawn(counted(100), UNANSWERED, counted(40))).toEqual(['Stage 1:100entry', 'Stage 2:——', 'Stage 3:40—']);
  });

  it('draws a dash for the share kept from a stage that holds none', () => {
    expect(stagesDrawn(counted(0), counted(40))).toEqual(['Stage 1:0entry', 'Stage 2:40—']);
  });
});
