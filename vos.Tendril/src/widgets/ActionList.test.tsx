import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { act, render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import type { ActionWidget, Binding } from '../types/dashboard';
import { buildModelIndex, type ResolveContext } from '../api/dashboardApi';
import type { VosRelationship, VosThing } from '../types/vos';

const mockRows = vi.fn();
const mockOptions = vi.fn();
const answered = new Map<Binding, unknown>();
const heldIn = new Map<string, unknown>();
// The rows a widget acts on are a state's members; what it asks for a row is chosen from a
// roster. Told apart by the binding, so one mock serves both reads.
vi.mock('../hooks/useBinding', () => ({
  useBindings: (bindings: (Binding | undefined)[]) =>
    bindings.map((binding) => ({
      loading: false,
      error: false,
      value: binding ? (answered.get(binding) ?? (binding.kind === 'stateList' ? heldIn.get(binding.state) : undefined) ?? (binding.kind === 'thingList' ? mockOptions() : mockRows())) : null,
    })),
}));

const mockResolve = vi.fn();
vi.mock('../api/dashboardApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../api/dashboardApi')>()),
  resolveBinding: (binding: Binding, context: ResolveContext) => mockResolve(binding, context),
}));

import { ActionList } from './ActionList';

const JUDGE: ActionWidget = {
  type: 'action',
  title: 'Springs awaiting a verdict',
  label: 'name',
  rows: { kind: 'stateList', state: 'sampled', archetype: 'Spring' },
  shows: ['flow'],
  writes: {
    via: 'verdicts',
    archetype: 'Verdict',
    predicate: 'about',
    choices: [
      { label: 'Potable', target: 'verdict-potable', viaPredicate: 'found' },
      { label: 'Unfit', target: 'verdict-unfit', viaPredicate: 'found' },
    ],
  },
};

/** A widget whose press marks the row itself: no Thing minted, no reason named, and a value the
 *  row is asked for first. */
const ASSIGN: ActionWidget = {
  type: 'action',
  title: 'Waiting for a reading',
  rows: { kind: 'stateList', state: 'due', archetype: 'Spring' },
  asks: [{ key: 'reader', label: 'Reader', kind: 'choice', options: { kind: 'thingList', archetype: 'Person' } }],
  writes: { via: 'readings', choices: [{ label: 'Assign', act: 'assign' }] },
};

/** A widget that administers rather than decides: the same row is pressed as often as needed, and
 *  it posts to a platform route named by its path. */
const ADMINISTER: ActionWidget = {
  type: 'action',
  title: 'Model access',
  rows: { kind: 'stateList', state: 'accounts', archetype: 'Account' },
  asks: [{ key: 'model', label: 'Model', kind: 'choice', options: { kind: 'thingList', archetype: 'Model' } }],
  writes: {
    via: '/api/auth/administration',
    repeatable: true,
    choices: [{ label: 'Grant', act: 'grant' }, { label: 'Revoke', act: 'revoke' }],
  },
};

const mockPost = vi.fn();
const mockWrote = vi.fn();
const context = {
  index: { byId: new Map([['verdict-potable', { Name: 'Potable' }], ['verdict-unfit', { Name: 'Unfit' }]]) },
  reads: { press: (endpoint: string, body: unknown) => mockPost(endpoint, body) },
  wrote: () => mockWrote(),
} as unknown as ResolveContext;

describe('ActionList', () => {
  beforeEach(() => {
    mockRows.mockReset().mockReturnValue([{ id: 's1', name: 'SPRING-1', flow: 12 }]);
    mockOptions.mockReset().mockReturnValue([{ id: 'p1', name: 'Ada' }, { id: 'p2', name: 'Grace' }]);
    mockPost.mockReset().mockResolvedValue({ said: 'Verdict recorded for SPRING-1' });
    mockWrote.mockReset();
  });

  it('tells the page a press was taken, so what the page reads from the broker is read again', async () => {
    render(<ActionList widget={JUDGE} context={context} />);
    fireEvent.click(screen.getByRole('button', { name: 'Potable' }));

    await screen.findByText('Verdict recorded for SPRING-1');
    expect(mockWrote).toHaveBeenCalledTimes(1);
  });

  it('tells the page nothing of a press the endpoint refused', async () => {
    mockPost.mockResolvedValueOnce({ error: 'no sample on record' });
    render(<ActionList widget={JUDGE} context={context} />);
    fireEvent.click(screen.getByRole('button', { name: 'Potable' }));

    await screen.findByText('no sample on record');
    expect(mockWrote).not.toHaveBeenCalled();
  });

  it('says so and sends nothing where the page cannot press', async () => {
    const fromService = vi.fn();
    render(<ActionList widget={JUDGE} context={{ ...context, reads: { fromService } } as unknown as ResolveContext} />);
    fireEvent.click(screen.getByRole('button', { name: 'Potable' }));

    expect(await screen.findByText('This page cannot send changes.')).toBeInTheDocument();
    expect(fromService).not.toHaveBeenCalled();
    expect(mockWrote).not.toHaveBeenCalled();
  });

  it('keeps a row pressable where the acts are repeatable, with the last answer beside it, and posts to a platform route as written', async () => {
    mockRows.mockReturnValue([{ id: 'u1', name: 'ada' }]);
    mockPost.mockResolvedValue({ said: 'ada may now enter Site A' });
    render(<ActionList widget={ADMINISTER} context={context} />);
    fireEvent.change(screen.getByLabelText('Model'), { target: { value: 'Ada' } });
    fireEvent.click(screen.getByRole('button', { name: 'Grant' }));

    expect(await screen.findByText('ada may now enter Site A')).toBeInTheDocument();
    expect(mockPost).toHaveBeenCalledWith('/api/auth/administration', { view: 'grant', record: 'ada', recordId: 'u1', model: 'Ada' });
    expect(screen.getByRole('button', { name: 'Grant' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Revoke' })).toBeInTheDocument();

    mockPost.mockResolvedValue({ said: 'ada may no longer enter Site A' });
    fireEvent.click(screen.getByRole('button', { name: 'Revoke' }));
    expect(await screen.findByText('ada may no longer enter Site A')).toBeInTheDocument();
    expect(screen.queryByText('ada may now enter Site A')).toBeNull();
  });

  describe('a choice that asks from a roster of its own', () => {
    const qualified: Binding = { kind: 'thingList', archetype: 'Person' };
    const SEND: ActionWidget = {
      type: 'action',
      rows: { kind: 'stateList', state: 'due', archetype: 'Spring' },
      writes: {
        via: 'readings',
        choices: [{ label: 'Send a reader', act: 'send', asks: [{ key: 'reader', label: 'Reader', kind: 'choice', options: qualified }] }],
      },
    };

    beforeEach(() => {
      mockRows.mockReturnValue([{ id: 's1', name: 'SPRING-1' }, { id: 's2', name: 'SPRING-2' }]);
      mockResolve.mockReset().mockResolvedValue([{ id: 'p1', name: 'Ada' }]);
    });

    const openOn = (rowName: string) =>
      fireEvent.click(within(screen.getByText(rowName).closest('div')!).getByRole('button', { name: 'Send a reader' }));

    it('reads nothing for it until the choice is opened', () => {
      render(<ActionList widget={SEND} context={context} />);

      expect(mockResolve).not.toHaveBeenCalled();
    });

    it('reads it for the row the choice was opened on, with that row as the scope', async () => {
      render(<ActionList widget={SEND} context={context} />);
      openOn('SPRING-2');

      await screen.findByRole('option', { name: 'Ada' });
      expect(mockResolve).toHaveBeenCalledTimes(1);
      expect(mockResolve.mock.calls[0][0]).toBe(qualified);
      expect(mockResolve.mock.calls[0][1].scopeId).toBe('s2');
    });

    it('posts what was chosen from it for that row', async () => {
      render(<ActionList widget={SEND} context={context} />);
      openOn('SPRING-1');
      await screen.findByRole('option', { name: 'Ada' });
      fireEvent.change(screen.getByLabelText('Reader'), { target: { value: 'Ada' } });
      openOn('SPRING-1');

      await waitFor(() => expect(mockPost).toHaveBeenCalledWith('/api/endpoints/readings', { view: 'send', record: 'SPRING-1', reader: 'Ada' }));
    });

    it('drops a roster that arrives after the choice was opened on another row', async () => {
      let answerFirstRow: (rows: unknown) => void = () => {};
      mockResolve
        .mockReturnValueOnce(new Promise((resolve) => { answerFirstRow = resolve; }))
        .mockResolvedValueOnce([{ id: 'p2', name: 'Grace' }]);
      render(<ActionList widget={SEND} context={context} />);
      openOn('SPRING-1');
      openOn('SPRING-2');
      await screen.findByRole('option', { name: 'Grace' });

      await act(async () => {
        answerFirstRow([{ id: 'p1', name: 'Ada' }]);
        await new Promise((settle) => setTimeout(settle, 0));
      });
      expect(screen.queryByRole('option', { name: 'Ada' })).toBeNull();
    });

    it('says the roster could not be read, rather than offering nobody, and allows no press', async () => {
      mockResolve.mockRejectedValue(new Error('the platform did not answer'));
      render(<ActionList widget={SEND} context={context} />);
      openOn('SPRING-1');

      expect(await screen.findByText('The list to choose from could not be read.')).toBeInTheDocument();
      expect(within(screen.getByText('SPRING-1').closest('div')!).getByRole('button', { name: 'Send a reader' })).toBeDisabled();
    });
  });

  describe('visibleRows', () => {
    const listOf = (name: string) => screen.getByText(name).closest('div')!.parentElement!;

    beforeEach(() => {
      mockRows.mockReturnValue([1, 2, 3, 4, 5].map((n) => ({ id: `s${n}`, name: `SPRING-${n}` })));
    });

    it('caps the list at that many rows and scrolls the rest inside it', () => {
      render(<ActionList widget={{ ...JUDGE, visibleRows: 3 }} context={context} />);

      expect(listOf('SPRING-1').style.maxHeight).toBe('calc(7.5rem)');
      expect(listOf('SPRING-1')).toHaveClass('overflow-y-auto');
    });

    it('keeps every row in the page, so what a person typed in one scrolled away is kept', () => {
      render(<ActionList widget={{ ...JUDGE, visibleRows: 3 }} context={context} />);

      expect(screen.getByText('SPRING-5')).toBeInTheDocument();
    });

    it('lets the list grow with its rows where no cap is given', () => {
      render(<ActionList widget={JUDGE} context={context} />);

      expect(listOf('SPRING-1').style.maxHeight).toBe('');
      expect(listOf('SPRING-1')).not.toHaveClass('overflow-y-auto');
    });

    describe('Bug 10904: the first record', () => {
      const observers = new Map<Element, ResizeObserverCallback>();
      const drawnAs = (name: string, height: number) => {
        const record = screen.getByText(name).closest('div')!;
        record.getBoundingClientRect = () => ({ height }) as DOMRect;
        act(() => observers.get(record)?.([{ target: record } as unknown as ResizeObserverEntry], {} as ResizeObserver));
      };
      const capped: ActionWidget = { ...JUDGE, visibleRows: 2 };

      beforeEach(() => {
        observers.clear();
        vi.stubGlobal('ResizeObserver', class {
          callback: ResizeObserverCallback;
          observed: Element[] = [];
          constructor(callback: ResizeObserverCallback) { this.callback = callback; }
          observe(element: Element) { this.observed.push(element); observers.set(element, this.callback); }
          unobserve() {}
          disconnect() { this.observed.forEach((element) => observers.delete(element)); }
        });
      });
      afterEach(() => vi.unstubAllGlobals());

      it('is never cut off where its fields and buttons wrap', () => {
        render(<ActionList widget={capped} context={context} />);

        drawnAs('SPRING-1', 130.4);

        expect(listOf('SPRING-1').style.minHeight).toBe('131px');
      });

      it('sets the height anew when it is drawn higher or lower, as in another width or language', () => {
        render(<ActionList widget={capped} context={context} />);

        drawnAs('SPRING-1', 130);
        drawnAs('SPRING-1', 84);

        expect(listOf('SPRING-1').style.minHeight).toBe('84px');
      });

      it('leaves the cap as it is where it is one line high', () => {
        render(<ActionList widget={capped} context={context} />);

        drawnAs('SPRING-1', 32);

        expect(listOf('SPRING-1').style.minHeight).toBe('32px');
        expect(listOf('SPRING-1').style.maxHeight).toBe('calc(4.75rem)');
      });

      it('is the next one once the first has left the list', () => {
        const { rerender } = render(<ActionList widget={capped} context={context} />);
        drawnAs('SPRING-1', 130);

        mockRows.mockReturnValue([{ id: 's2', name: 'SPRING-2' }]);
        rerender(<ActionList widget={capped} context={context} />);
        drawnAs('SPRING-2', 60);

        expect(listOf('SPRING-2').style.minHeight).toBe('60px');
      });

      it('leaves no empty height behind once the last record has left the list', () => {
        const { container, rerender } = render(<ActionList widget={capped} context={context} />);
        drawnAs('SPRING-1', 130);

        mockRows.mockReturnValue([]);
        rerender(<ActionList widget={capped} context={context} />);

        expect(parseFloat(container.querySelector<HTMLElement>('.overflow-y-auto')!.style.minHeight)).toBe(0);
      });

      it('is a decided one where no other is left', () => {
        const decidedRows: Binding = { kind: 'thingList', archetype: 'Verdict' };
        mockRows.mockReturnValue([]);
        mockOptions.mockReturnValue([{ id: 'd1', name: 'SPRING-9', verdict: 'Potable' }]);
        render(<ActionList widget={{ ...capped, decided: { rows: decidedRows, decision: 'verdict' } }} context={context} />);
        fireEvent.click(screen.getByRole('checkbox', { name: 'Show decided' }));

        drawnAs('SPRING-9', 90);

        expect(listOf('SPRING-9').style.minHeight).toBe('90px');
      });

      it('leaves a list with no cap to grow with its rows', () => {
        render(<ActionList widget={JUDGE} context={context} />);

        drawnAs('SPRING-1', 130);

        expect(listOf('SPRING-1').style.minHeight).toBe('');
      });
    });

    it('Bug 10904: draws its own scroll bar, because a Mac hides the browser\'s until somebody scrolls', () => {
      render(<ActionList widget={{ ...JUDGE, visibleRows: 3 }} context={context} />);

      expect(listOf('SPRING-1').className).toContain('[&::-webkit-scrollbar-thumb]:bg-');
    });
  });

  it('offers every choice the specification names, beside what the row shows', () => {
    render(<ActionList widget={JUDGE} context={context} />);
    expect(screen.getByRole('button', { name: 'Potable' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Unfit' })).toBeInTheDocument();
    expect(screen.getByText('12')).toBeInTheDocument();
  });

  it('shows the words stated for a name a cell holds, and a name with no words as it is (Bug 10587)', () => {
    mockRows.mockReturnValue([
      { id: 's1', name: 'SPRING-1', standing: 'inUse', flow: 'inUse' },
      { id: 's2', name: 'SPRING-2', standing: 'paused' },
      { id: 's3', name: 'SPRING-3', standing: 'constructor' },
    ]);
    render(<ActionList widget={{ ...JUDGE, shows: ['standing', 'flow'], reads: { standing: { inUse: 'in Gebrauch' } } }} context={context} />);

    expect(screen.getByText('in Gebrauch · inUse')).toBeInTheDocument();
    expect(screen.getByText('paused')).toBeInTheDocument();
    expect(screen.getByText('constructor')).toBeInTheDocument();
  });

  it('posts the row and the choice to the endpoint the specification names, and nothing naming who asked', async () => {
    render(<ActionList widget={JUDGE} context={context} />);
    fireEvent.click(screen.getByRole('button', { name: 'Potable' }));

    await waitFor(() => expect(mockPost).toHaveBeenCalledTimes(1));
    expect(mockPost).toHaveBeenCalledWith('/api/endpoints/verdicts', { record: 'SPRING-1', reason: 'Potable' });
  });

  it('shows a refusal in the words the endpoint used, whether it refused with a status or with an answer', async () => {
    mockPost.mockRejectedValueOnce(new Error('SPRING-1 was judged an hour ago'));
    render(<ActionList widget={JUDGE} context={context} />);
    fireEvent.click(screen.getByRole('button', { name: 'Potable' }));
    expect(await screen.findByText('SPRING-1 was judged an hour ago')).toBeInTheDocument();

    mockPost.mockResolvedValueOnce({ error: 'no sample on record' });
    fireEvent.click(screen.getByRole('button', { name: 'Unfit' }));
    expect(await screen.findByText('no sample on record')).toBeInTheDocument();
  });

  it('shows a refusal in the words the application gives it', async () => {
    mockPost.mockResolvedValueOnce({ error: 'refused', rolesNeeded: ['steward'] });
    const wording = { ...context, wordRefusal: () => 'Needs the steward role' } as ResolveContext;
    render(<ActionList widget={JUDGE} context={wording} />);
    fireEvent.click(screen.getByRole('button', { name: 'Potable' }));

    expect(await screen.findByText('Needs the steward role')).toBeInTheDocument();
  });

  it('says what the endpoint said once it has taken the press, and offers no second press on the row', async () => {
    render(<ActionList widget={JUDGE} context={context} />);
    fireEvent.click(screen.getByRole('button', { name: 'Potable' }));

    expect(await screen.findByText('Verdict recorded for SPRING-1')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Potable' })).toBeNull();
  });

  it('offers what a row is asked for from the roster the specification names, and waits for it before a press', async () => {
    render(<ActionList widget={ASSIGN} context={context} />);
    const reader = screen.getByLabelText('Reader');
    expect(screen.getByRole('option', { name: 'Grace' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Assign' })).toBeDisabled();

    fireEvent.change(reader, { target: { value: 'Ada' } });
    fireEvent.click(screen.getByRole('button', { name: 'Assign' }));

    await waitFor(() => expect(mockPost).toHaveBeenCalledWith('/api/endpoints/readings', { view: 'assign', record: 'SPRING-1', reader: 'Ada' }));
  });

  describe('with choices the model holds', () => {
    const verdicts: Binding = { kind: 'thingList', archetype: 'Verdict' };
    const judged: Binding = { kind: 'stateList', state: 'judged', archetype: 'Spring' };
    const REVIEW: ActionWidget = {
      type: 'action',
      rows: { kind: 'stateList', state: 'sampled', archetype: 'Spring' },
      writes: {
        choicesFrom: { from: verdicts, predicate: 'predicate-judgedAs' },
        stamps: 'judgedAt',
        choices: [
          {
            label: 'Close the spring',
            target: 'v3',
            via: '/api/springs/close',
            asks: [{ key: 'until', label: 'Closed until' }],
          },
        ],
      },
      decided: { rows: judged, decision: 'verdict' },
    };

    const mockRelate = vi.fn();
    const mockStamp = vi.fn();
    const writing = {
      ...context,
      index: { ...context.index, predicateIdToName: new Map([['predicate-judgedAs', 'judgedAs']]) },
      reads: { ...context.reads, relate: mockRelate, stampTime: mockStamp },
    } as unknown as ResolveContext;

    beforeEach(() => {
      answered.clear();
      heldIn.clear();
      answered.set(verdicts, [
        { id: 'v1', name: 'potable', wording: JSON.stringify({ en: 'Potable', nl: 'Drinkbaar' }) },
        { id: 'v2', name: 'unfit' },
        { id: 'v3', name: 'closed' },
      ]);
      answered.set(judged, [{ id: 's9', name: 'SPRING-9', verdict: 'unfit' }]);
      mockRelate.mockReset().mockResolvedValue(undefined);
      mockStamp.mockReset().mockResolvedValue(undefined);
    });

    it('offers one choice for each Thing the binding returns, by its wording or else its name', () => {
      render(<ActionList widget={REVIEW} context={writing} />);
      expect(screen.getAllByRole('button').map((button) => button.textContent)).toEqual(['Potable', 'unfit', 'Close the spring']);
    });

    it('relates the row to the Thing pressed, then stamps the time on the row, and posts nothing', async () => {
      render(<ActionList widget={REVIEW} context={writing} />);
      fireEvent.click(screen.getByRole('button', { name: 'unfit' }));

      await waitFor(() => expect(mockStamp).toHaveBeenCalledWith('s1', 'judgedAt', expect.any(Date)));
      expect(mockRelate).toHaveBeenCalledWith('s1', 'predicate-judgedAs', 'v2');
      expect(mockPost).not.toHaveBeenCalled();
      expect(mockWrote).toHaveBeenCalledTimes(1);
    });

    it('says so and writes nothing where the page cannot relate along the predicate', async () => {
      const unwritable = { ...writing, reads: { ...writing.reads, relate: undefined } } as unknown as ResolveContext;
      render(<ActionList widget={REVIEW} context={unwritable} />);
      fireEvent.click(screen.getByRole('button', { name: 'unfit' }));

      expect(await screen.findByText('This page cannot relate a row along “judgedAs”.')).toBeInTheDocument();
      expect(mockStamp).not.toHaveBeenCalled();
    });

    it('shows a refused stamp in the words it was refused in, and keeps the row pressable', async () => {
      mockStamp.mockRejectedValueOnce(new Error('judgedAt takes a date and time'));
      render(<ActionList widget={REVIEW} context={writing} />);
      fireEvent.click(screen.getByRole('button', { name: 'unfit' }));

      expect(await screen.findByText('judgedAt takes a date and time')).toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'unfit' })).toBeInTheDocument();
      expect(mockWrote).not.toHaveBeenCalled();
    });

    it('stamps nothing where the relationship was refused', async () => {
      mockRelate.mockRejectedValueOnce(new Error('SPRING-1 is already judged'));
      render(<ActionList widget={REVIEW} context={writing} />);
      fireEvent.click(screen.getByRole('button', { name: 'unfit' }));

      expect(await screen.findByText('SPRING-1 is already judged')).toBeInTheDocument();
      expect(mockStamp).not.toHaveBeenCalled();
    });

    it('offers a choice that reaches a state only on the rows in that state, and every other choice on every row', () => {
      const offeredInAState: ActionWidget = {
        ...REVIEW,
        writes: { ...REVIEW.writes, choicesFrom: { ...REVIEW.writes.choicesFrom!, offeredIn: 'predicate-offeredIn' } },
      };
      const index = {
        ...writing.index,
        byId: new Map([['state-reopened', { Id: 'state-reopened', Name: 'reopened' }]]),
        predicateIdToName: new Map([['predicate-judgedAs', 'judgedAs'], ['predicate-offeredIn', 'offeredIn']]),
        relationshipsByPredicate: new Map([['predicate-offeredIn', [{ SubjectId: 'v2', PredicateId: 'predicate-offeredIn', TargetId: 'state-reopened' }]]]),
        adjacencyByPredicate: new Map(),
      };
      mockRows.mockReturnValue([{ id: 's1', name: 'SPRING-1' }, { id: 's2', name: 'SPRING-2' }]);
      heldIn.set('reopened', [{ id: 's2', name: 'SPRING-2' }]);
      render(<ActionList widget={offeredInAState} context={{ ...writing, index } as unknown as ResolveContext} />);

      const offeredOn = (spring: string) =>
        within(screen.getByText(spring).closest('div')!).getAllByRole('button').map((button) => button.textContent);
      expect(offeredOn('SPRING-1')).toEqual(['Potable', 'Close the spring']);
      expect(offeredOn('SPRING-2')).toEqual(['Potable', 'unfit', 'Close the spring']);
    });

    it('asks a listed choice its own questions and posts it to its own route, in place of the Thing it names', async () => {
      render(<ActionList widget={REVIEW} context={writing} />);
      fireEvent.click(screen.getByRole('button', { name: 'Close the spring' }));
      const confirm = screen.getByRole('button', { name: 'Close the spring' });
      expect(confirm).toBeDisabled();

      fireEvent.change(screen.getByLabelText('Closed until'), { target: { value: 'spring thaw' } });
      fireEvent.click(confirm);

      await waitFor(() => expect(mockPost).toHaveBeenCalledWith('/api/springs/close', { record: 'SPRING-1', recordId: 's1', reason: 'v3', until: 'spring thaw' }));
      expect(mockRelate).not.toHaveBeenCalled();
      await waitFor(() => expect(mockWrote).toHaveBeenCalledTimes(1));
      expect(mockStamp).not.toHaveBeenCalled();
    });

    describe('where the route answers that the project and the submission differ', () => {
      const APPROVE: ActionWidget = {
        ...REVIEW,
        writes: { ...REVIEW.writes, choices: [{ label: 'Approve', target: 'v1', act: 'approve', via: '/api/model/promote' }] },
      };
      const depth = { thing: 'p1', thingName: 'North pond', property: 'depthMetres', predicate: null, lastCopied: 3, project: 4, submission: 5 };
      const width = { ...depth, property: 'widthMetres', lastCopied: 20, project: 30, submission: 40 };
      const approved = { view: 'approve', record: 'SPRING-1', recordId: 's1', reason: 'v1' };
      const side = (line: string, name: string) => within(screen.getByRole('group', { name: line })).getByRole('radio', { name });

      it('asks for one side of each line and sends the same press again with them', async () => {
        mockPost.mockResolvedValueOnce({ error: 'Both changed.', toChoose: [depth, width] }).mockResolvedValueOnce({ said: 'Copied' });
        render(<ActionList widget={APPROVE} context={writing} />);
        fireEvent.click(screen.getByRole('button', { name: 'Approve' }));

        await screen.findByRole('group', { name: 'North pond · depthMetres' });
        expect(screen.queryByText('Both changed.')).not.toBeInTheDocument();
        expect(mockWrote).not.toHaveBeenCalled();
        fireEvent.click(side('North pond · depthMetres', 'Submission: 5'));
        expect(screen.getByRole('button', { name: 'Approve' })).toBeDisabled();
        fireEvent.click(side('North pond · widthMetres', 'Project: 30'));
        fireEvent.click(screen.getByRole('button', { name: 'Approve' }));

        expect(await screen.findByText('Copied')).toBeInTheDocument();
        expect(mockPost).toHaveBeenLastCalledWith('/api/model/promote', {
          ...approved,
          choices: [
            { thing: 'p1', property: 'depthMetres', predicate: null, chosen: 5 },
            { thing: 'p1', property: 'widthMetres', predicate: null, chosen: 30 },
          ],
        });
      });

      it('puts only the line that changed again, and still sends the side chosen for the other', async () => {
        mockPost
          .mockResolvedValueOnce({ error: 'Both changed.', toChoose: [depth, width] })
          .mockResolvedValueOnce({ error: 'Both changed.', toChoose: [{ ...depth, submission: 6 }] })
          .mockResolvedValueOnce({ said: 'Copied' });
        render(<ActionList widget={APPROVE} context={writing} />);
        fireEvent.click(screen.getByRole('button', { name: 'Approve' }));
        await screen.findByRole('group', { name: 'North pond · depthMetres' });
        fireEvent.click(side('North pond · depthMetres', 'Submission: 5'));
        fireEvent.click(side('North pond · widthMetres', 'Project: 30'));
        fireEvent.click(screen.getByRole('button', { name: 'Approve' }));

        await screen.findByRole('radio', { name: 'Submission: 6' });
        expect(screen.queryByRole('group', { name: 'North pond · widthMetres' })).not.toBeInTheDocument();
        expect(screen.getByRole('button', { name: 'Approve' })).toBeDisabled();
        fireEvent.click(side('North pond · depthMetres', 'Submission: 6'));
        fireEvent.click(screen.getByRole('button', { name: 'Approve' }));

        await screen.findByText('Copied');
        expect(mockPost.mock.lastCall![1].choices).toEqual([
          { thing: 'p1', property: 'widthMetres', predicate: null, chosen: 30 },
          { thing: 'p1', property: 'depthMetres', predicate: null, chosen: 6 },
        ]);
      });

      it('goes back to every choice when choosing is cancelled, and sends nothing more', async () => {
        mockPost.mockResolvedValueOnce({ error: 'Both changed.', toChoose: [depth] });
        render(<ActionList widget={APPROVE} context={writing} />);
        fireEvent.click(screen.getByRole('button', { name: 'Approve' }));
        await screen.findByRole('group', { name: 'North pond · depthMetres' });
        fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));

        expect(screen.getAllByRole('button').map((button) => button.textContent)).toEqual(['Approve', 'unfit', 'closed']);
        expect(mockPost).toHaveBeenCalledTimes(1);
      });

      it('keeps the lines of two Things of one name apart, to choose and once kept', async () => {
        const reported = vi.spyOn(console, 'error').mockImplementation(() => {});
        const ofTheOtherPond = { ...depth, thing: 'p2', submission: 7 };
        mockPost
          .mockResolvedValueOnce({ error: 'Both changed.', toChoose: [depth, ofTheOtherPond] })
          .mockResolvedValueOnce({ said: 'Copied', keptInTheProject: [depth, ofTheOtherPond] });
        render(<ActionList widget={APPROVE} context={writing} />);
        fireEvent.click(screen.getByRole('button', { name: 'Approve' }));
        const [first, second] = await screen.findAllByRole('group', { name: 'North pond · depthMetres' });
        fireEvent.click(within(first).getByRole('radio', { name: 'Submission: 5' }));
        fireEvent.click(within(second).getByRole('radio', { name: 'Project: 4' }));
        fireEvent.click(screen.getByRole('button', { name: 'Approve' }));

        await screen.findByText('Copied');
        expect(mockPost.mock.lastCall![1].choices).toEqual([
          { thing: 'p1', property: 'depthMetres', predicate: null, chosen: 5 },
          { thing: 'p2', property: 'depthMetres', predicate: null, chosen: 4 },
        ]);
        expect(screen.getAllByText(/^North pond · depthMetres\. Project: 4\./)).toHaveLength(2);
        const said = reported.mock.calls.map(String);
        reported.mockRestore();
        expect(said.filter((message) => message.includes('same key'))).toEqual([]);
      });

      it('says which values of the project a press left as they were, also once the row has gone', async () => {
        mockPost.mockResolvedValueOnce({ said: 'Copied', keptInTheProject: [depth] });
        const { rerender } = render(<ActionList widget={APPROVE} context={writing} />);
        fireEvent.click(screen.getByRole('button', { name: 'Approve' }));
        await screen.findByText('Copied');
        mockRows.mockReturnValue([]);
        rerender(<ActionList widget={APPROVE} context={writing} />);

        expect(screen.getByText('The project’s own values were kept:')).toBeInTheDocument();
        expect(screen.getByText('North pond · depthMetres. Project: 4. Submission: 5.')).toBeInTheDocument();
      });
    });

    it('goes back to every choice when asking is cancelled', async () => {
      render(<ActionList widget={REVIEW} context={writing} />);
      fireEvent.click(screen.getByRole('button', { name: 'Close the spring' }));
      await screen.findByLabelText('Closed until');
      fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));

      expect(screen.getByRole('button', { name: 'unfit' })).toBeInTheDocument();
      expect(screen.queryByLabelText('Closed until')).toBeNull();
    });

    it('draws the rows already decided only behind the switch, with what was decided and nothing to press', () => {
      render(<ActionList widget={REVIEW} context={writing} />);
      expect(screen.queryByText('SPRING-9')).toBeNull();

      fireEvent.click(screen.getByLabelText('Show decided'));
      const decidedRow = screen.getByText('SPRING-9').closest('div')!;
      expect(decidedRow).toHaveTextContent('unfit');
      expect(decidedRow.querySelector('button')).toBeNull();
    });
  });

  describe('where the widget shows what changed since the last promotion', () => {
    const followed: Binding = { kind: 'thingList', archetype: 'FollowedPredicate' };
    const CHANGED: ActionWidget = { ...JUDGE, changesSincePromotion: { follows: followed } };
    const mockChanges = vi.fn();
    const readingChanges = { ...context, reads: { ...context.reads, changesSincePromotion: mockChanges } } as unknown as ResolveContext;
    const flow = { thing: 's1', thingName: 'SPRING-1', property: 'flowM3PerDay', predicate: null, earlierKnown: true, earlier: 500, now: 800 };
    const compared = { record: 's1', comparedWith: 'promotion', comparedAt: '2026-03-02T12:00:00Z', error: null, changes: [flow] };

    beforeEach(() => {
      answered.clear();
      answered.set(followed, [{ id: 'p-has', name: 'has' }]);
      mockRows.mockReturnValue([{ id: 's1', name: 'SPRING-1', flow: 12 }, { id: 's2', name: 'SPRING-2', flow: 3 }]);
      mockChanges.mockReset().mockResolvedValue({ records: [compared, { ...compared, record: 's2', comparedWith: null, comparedAt: null, changes: [] }] });
    });

    it('asks once for every row and shows each change on its own row, before what can be pressed', async () => {
      render(<ActionList widget={CHANGED} context={readingChanges} />);

      const line = await screen.findByText('SPRING-1 · flowM3PerDay: 500 → 800');
      const row = line.closest('[data-decided]') as HTMLElement;
      expect(row).toHaveTextContent('Changed since the promotion of Mar 2, 2026');
      expect(line.compareDocumentPosition(within(row).getByRole('button', { name: 'Potable' }))).toBe(Node.DOCUMENT_POSITION_FOLLOWING);
      expect(screen.getAllByText(/Changed since/)).toHaveLength(1);
      expect(mockChanges.mock.calls).toEqual([[{ RecordIds: ['s1', 's2'], FollowedPredicateNames: ['p-has'] }]]);
    });

    it('says on the row why its changes could not be read, and keeps the row pressable', async () => {
      mockChanges.mockResolvedValue({ records: [{ ...compared, comparedWith: null, comparedAt: null, error: 'It proposes no site.', changes: [] }] });
      render(<ActionList widget={CHANGED} context={readingChanges} />);

      expect(await screen.findByText('What changed could not be read. It proposes no site.')).toBeInTheDocument();
      expect(screen.getAllByRole('button', { name: 'Potable' })).toHaveLength(2);
    });

    it('says once above the list why no change could be read, and keeps the rows pressable', async () => {
      mockChanges.mockRejectedValue(new Error('Forbidden'));
      render(<ActionList widget={CHANGED} context={readingChanges} />);

      expect(await screen.findByText('What changed could not be read. Forbidden')).toBeInTheDocument();
      expect(screen.getAllByRole('button', { name: 'Potable' })).toHaveLength(2);
    });
  });

  describe('whose press corrects the row itself in the model', () => {
    const CORRECT: ActionWidget = {
      type: 'action',
      rows: { kind: 'stateList', state: 'sampled', archetype: 'Spring' },
      shows: ['flow'],
      writes: {
        repeatable: true,
        choices: [
          {
            label: 'Correct',
            asks: [{ key: 'flow', label: 'Flow', kind: 'number', optional: true }],
            changes: { fields: { flow: { property: '{spring}.flow', type: 'vos.Double' } } },
          },
          { label: 'Close', changes: { sets: [{ property: '{spring}.isOpen', type: 'vos.Boolean', value: false }] } },
        ],
      },
    };
    const index = buildModelIndex([{ Id: 's1', Name: 'SPRING-1', Properties: {} } as unknown as VosThing], []);
    const mockChange = vi.fn();
    const mayChange = { ...context, index, reads: { changeModel: mockChange } } as unknown as ResolveContext;

    beforeEach(() => {
      mockRows.mockReturnValue([{ id: 's1', name: 'SPRING-1', flow: 12 }]);
      mockChange.mockReset().mockResolvedValue('written');
    });

    it('sends the value typed for the row, in one change', async () => {
      render(<ActionList widget={CORRECT} context={mayChange} />);
      fireEvent.click(screen.getByRole('button', { name: 'Correct' }));
      fireEvent.change(await screen.findByLabelText('Flow'), { target: { value: '14' } });
      fireEvent.click(screen.getByRole('button', { name: 'Correct' }));

      await waitFor(() => expect(mockChange).toHaveBeenCalledTimes(1));
      expect(mockChange.mock.calls[0][0].Things[0]).toMatchObject({ Id: 's1', Properties: { flow: { value: 14 } } });
    });

    it('sends the value the press itself states', async () => {
      render(<ActionList widget={CORRECT} context={mayChange} />);
      fireEvent.click(screen.getByRole('button', { name: 'Close' }));

      await waitFor(() => expect(mockChange).toHaveBeenCalledTimes(1));
      expect(mockChange.mock.calls[0][0].Things[0]).toMatchObject({ Id: 's1', Properties: { isOpen: { value: false } } });
    });

    it('withdraws the relationship somebody else made while the choice stood open, not the one it opened on', async () => {
      const reader: ActionWidget = {
        ...CORRECT,
        writes: {
          repeatable: true,
          choices: [{
            label: 'Correct',
            asks: [{ key: 'reader', label: 'Reader' }],
            changes: { fields: { reader: { predicate: 'readBy' } } },
          }],
        },
      };
      const readBy = (Id: string, TargetId: string) =>
        buildModelIndex(
          [{ Id: 's1', Name: 'SPRING-1', Properties: {} } as unknown as VosThing],
          [{ Id, SubjectId: 's1', PredicateId: 'readBy', TargetId, Properties: {} } as unknown as VosRelationship],
        );
      const { rerender } = render(<ActionList widget={reader} context={{ ...mayChange, index: readBy('r1', 'ada') }} />);
      fireEvent.click(screen.getByRole('button', { name: 'Correct' }));
      fireEvent.change(await screen.findByLabelText('Reader'), { target: { value: 'cleo' } });

      rerender(<ActionList widget={reader} context={{ ...mayChange, index: readBy('r2', 'ben') }} />);
      fireEvent.click(screen.getByRole('button', { name: 'Correct' }));

      await waitFor(() => expect(mockChange).toHaveBeenCalledTimes(1));
      expect(mockChange.mock.calls[0][0]).toMatchObject({
        Relationships: [{ Subject: 's1', Predicate: 'readBy', Target: 'cleo' }],
        Retractions: [{ Id: 'r2' }],
      });
    });

    it('shows a row, and what stands beside it, in words where the model holds words by language', () => {
      const words = (en: string, de: string) => JSON.stringify({ en, de });
      mockRows.mockReturnValue([{ id: 's1', name: 'SPRING-1', wording: words('Upper spring', 'Obere Quelle'), status: words('Checked', 'Geprüft'), flow: 12 }]);
      render(<ActionList widget={{ ...CORRECT, label: 'wording', shows: ['status', 'flow'] }} context={mayChange} />);

      expect(screen.getByText('Upper spring')).toBeInTheDocument();
      expect(screen.getByText('Checked · 12')).toBeInTheDocument();
    });

    it('lists the rows without a button for a person who may not change the model', () => {
      render(<ActionList widget={CORRECT} context={{ ...mayChange, reads: {} } as unknown as ResolveContext} />);
      expect(screen.getByText('SPRING-1')).toBeInTheDocument();
      expect(screen.getByText('12')).toBeInTheDocument();
      expect(screen.queryByRole('button')).toBeNull();
    });
  });
});
