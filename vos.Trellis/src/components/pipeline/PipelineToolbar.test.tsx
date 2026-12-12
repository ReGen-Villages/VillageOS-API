import { describe, it, expect, vi } from 'vitest';
import { render, screen, fireEvent, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { PipelineToolbar } from './PipelineToolbar';

type ToolbarProperties = Parameters<typeof PipelineToolbar>[0];

function shown(properties: Partial<ToolbarProperties>) {
  const all: ToolbarProperties = {
    name: 'Readings arrive', onNameChange: vi.fn(), canUndo: false, dirty: false, busy: false, nodeCount: 2,
    savedId: 'D', published: false, findings: [], runActive: false, runs: [], runId: null, chosenRunRequest: undefined,
    error: null, onNew: vi.fn(), onUndo: vi.fn(), onSave: vi.fn(), onRun: vi.fn(), onTry: vi.fn(), onPublish: vi.fn(),
    onDiscardDraft: vi.fn(), onCancel: vi.fn(), onSelectRun: vi.fn(),
    ...properties,
  };
  render(<MemoryRouter><PipelineToolbar {...all} /></MemoryRouter>);
  return all;
}
const button = (name: string) => screen.queryByRole('button', { name });

describe('PipelineToolbar — drafts and Try it', () => {
  it('offers Run and Try it on a live pipeline, and no Publish or Discard draft', () => {
    shown({ savedId: 'L', published: true });

    expect([button('Run'), button('Try it')]).not.toContain(null);
    expect([button('Publish'), button('Discard draft')]).toEqual([null, null]);
  });

  it('offers Try it, Publish and Discard draft on a draft, says whose draft it is, and offers no Run', () => {
    shown({ draftOf: 'Readings arrive' });

    expect([button('Try it'), button('Publish'), button('Discard draft')]).not.toContain(null);
    expect(button('Run')).toBeNull();
    expect(screen.getByText('Draft of Readings arrive')).toBeInTheDocument();
  });

  it('offers Try it and Publish on a pipeline never published, and no Discard draft', () => {
    shown({ savedId: 'Q' });

    expect([button('Try it'), button('Publish')]).not.toContain(null);
    expect([button('Run'), button('Discard draft')]).toEqual([null, null]);
  });

  it('withholds Try it and Publish while the drawing is unsaved', () => {
    shown({ savedId: null });

    expect(button('Try it')).toBeDisabled();
    expect(button('Publish')).toBeDisabled();
  });

  it('withholds Publish while the page finds a problem, naming it', () => {
    shown({ findings: [{ message: 'Nothing is wired into the port of “Wait”, so it has no Thing to wait for.' }] });

    expect(button('Publish')).toBeDisabled();
    expect(button('Publish')).toHaveAttribute('title', 'Nothing is wired into the port of “Wait”, so it has no Thing to wait for.');
  });

  it('withholds Run and Publish but not Try it while a node follows on to a draft, which a rehearsal never starts', () => {
    const followsOn = { kind: 'follows-on-to-a-draft', message: "'Next' starts 'Refill', which is not published, so its run would be refused." };
    shown({ savedId: 'L', published: true, findings: [followsOn] });

    expect(button('Run')).toBeDisabled();
    expect(button('Try it')).toBeEnabled();
    expect(button('Try it')).not.toHaveAttribute('title');
  });

  it('withholds Publish on a draft that follows on to a draft, and still offers Try it', () => {
    shown({ draftOf: 'Readings arrive', findings: [{ kind: 'follows-on-to-a-draft', message: "'Next' starts 'Refill', which is not published." }] });

    expect(button('Publish')).toBeDisabled();
    expect(button('Try it')).toBeEnabled();
  });

  it('hands each press to the page', () => {
    const pressed = shown({ draftOf: 'Readings arrive' });

    fireEvent.click(button('Try it')!);
    fireEvent.click(button('Publish')!);
    fireEvent.click(button('Discard draft')!);

    expect([pressed.onTry, pressed.onPublish, pressed.onDiscardDraft].map((handler) => vi.mocked(handler).mock.calls.length)).toEqual([1, 1, 1]);
  });

  it('shows Cancel in place of Run and Try it while a run goes', () => {
    shown({ savedId: 'L', published: true, runActive: true });

    expect(button('Cancel')).not.toBeNull();
    expect([button('Run'), button('Try it')]).toEqual([null, null]);
  });

  it('labels each rehearsal, and each run of the live pipeline listed on a draft', () => {
    shown({
      draftOf: 'Readings arrive',
      runs: [
        { runId: 'r1', status: 'rehearsed', startedUtc: '2026-12-07T10:00:00Z', rehearsal: true },
        { runId: 'r2', status: 'succeeded', startedUtc: '2026-12-07T09:00:00Z', live: true },
      ],
    });

    const options = within(screen.getByRole('combobox', { name: 'Run history' })).getAllByRole('option').map((option) => option.textContent);
    expect(options).toEqual(['History…', 'rehearsal · rehearsed · 10:00:00', 'live · succeeded · 09:00:00']);
  });
});
