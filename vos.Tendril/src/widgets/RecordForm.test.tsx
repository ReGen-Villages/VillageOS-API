import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import type { FormWidget } from '../types/dashboard';
import { buildModelIndex, type ResolveContext } from '../api/dashboardApi';
import type { VosRelationship, VosThing } from '../types/vos';

const mockOptions = vi.fn();
vi.mock('../hooks/useBinding', () => ({
  useBindings: (bindings: unknown[]) =>
    bindings.map((binding) => ({ loading: false, error: false, value: binding ? mockOptions() : null })),
}));

import { RecordForm } from './RecordForm';

const BOOK: FormWidget = {
  type: 'form',
  title: 'Book a reading',
  fields: [
    { key: 'spring', label: 'Spring', kind: 'choice', options: { kind: 'thingList', archetype: 'Spring' } },
    { key: 'litres', label: 'Litres', kind: 'number' },
    { key: 'note', label: 'Note', optional: true },
  ],
  submit: 'Book',
  preview: { act: 'cover', label: 'What this covers' },
  writes: { via: 'readings', act: 'book', archetype: 'Reading' },
};

/** A form on a platform route: a password typed in secret, and no Thing minted. */
const ADD_ACCOUNT: FormWidget = {
  type: 'form',
  title: 'Add an account',
  fields: [
    { key: 'username', label: 'Username' },
    { key: 'password', label: 'First password', kind: 'secret' },
  ],
  submit: 'Add',
  writes: { via: '/api/auth/administration', act: 'create' },
};

const mockPost = vi.fn();
const mockWrote = vi.fn();
const context = {
  reads: { press: (endpoint: string, body: unknown) => mockPost(endpoint, body) },
  wrote: () => mockWrote(),
} as unknown as ResolveContext;

function fill() {
  fireEvent.change(screen.getByLabelText('Spring'), { target: { value: 'SPRING-1' } });
  fireEvent.change(screen.getByLabelText('Litres'), { target: { value: '12.5' } });
}

describe('RecordForm', () => {
  beforeEach(() => {
    mockOptions.mockReset().mockReturnValue([{ id: 's1', name: 'SPRING-1' }, { id: 's2', name: 'SPRING-2' }]);
    mockPost.mockReset().mockResolvedValue({ said: 'Reading booked for SPRING-1' });
    mockWrote.mockReset();
  });

  it('tells the page a press was taken, and nothing of one refused', async () => {
    mockPost.mockResolvedValueOnce({ error: 'SPRING-1 is dry this month' });
    render(<RecordForm widget={BOOK} context={context} />);
    fill();
    fireEvent.click(screen.getByRole('button', { name: 'Book' }));
    await screen.findByText('SPRING-1 is dry this month');
    expect(mockWrote).not.toHaveBeenCalled();

    fireEvent.click(screen.getByRole('button', { name: 'Book' }));
    await screen.findByText('Reading booked for SPRING-1');
    expect(mockWrote).toHaveBeenCalledTimes(1);
  });

  it('draws a secret field masked, and posts to a platform route as written', async () => {
    mockPost.mockResolvedValue({ said: 'Added ada' });
    render(<RecordForm widget={ADD_ACCOUNT} context={context} />);
    const password = screen.getByLabelText('First password') as HTMLInputElement;
    expect(password.type).toBe('password');

    fireEvent.change(screen.getByLabelText('Username'), { target: { value: 'ada' } });
    fireEvent.change(password, { target: { value: 'first-day' } });
    fireEvent.click(screen.getByRole('button', { name: 'Add' }));

    await waitFor(() => expect(mockPost).toHaveBeenCalledWith('/api/auth/administration', { view: 'create', username: 'ada', password: 'first-day' }));
  });

  it('offers the Things a choice field lists by name, with nothing chosen yet, and waits for every required field', () => {
    render(<RecordForm widget={BOOK} context={context} />);
    expect(screen.getByRole('option', { name: 'SPRING-2' })).toBeInTheDocument();
    expect((screen.getByLabelText('Spring') as HTMLSelectElement).value).toBe('');
    expect(screen.getByRole('button', { name: 'Book' })).toBeDisabled();
  });

  it('posts the act and the filled fields to the endpoint the specification names, and nothing naming who asked', async () => {
    render(<RecordForm widget={BOOK} context={context} />);
    fill();
    fireEvent.click(screen.getByRole('button', { name: 'Book' }));

    await waitFor(() => expect(mockPost).toHaveBeenCalledWith('/api/endpoints/readings', { view: 'book', spring: 'SPRING-1', litres: 12.5 }));
  });

  it('shows a refusal in the words the endpoint used and keeps what was typed', async () => {
    mockPost.mockRejectedValueOnce(new Error('SPRING-1 is dry this month'));
    render(<RecordForm widget={BOOK} context={context} />);
    fill();
    fireEvent.click(screen.getByRole('button', { name: 'Book' }));

    expect(await screen.findByText('SPRING-1 is dry this month')).toBeInTheDocument();
    expect((screen.getByLabelText('Litres') as HTMLInputElement).value).toBe('12.5');
  });

  it('says so and sends nothing where the page cannot press', async () => {
    const fromService = vi.fn();
    render(<RecordForm widget={BOOK} context={{ ...context, reads: { fromService } } as unknown as ResolveContext} />);
    fill();
    fireEvent.click(screen.getByRole('button', { name: 'Book' }));

    expect(await screen.findByText('This page cannot send changes.')).toBeInTheDocument();
    expect(fromService).not.toHaveBeenCalled();
  });

  it('shows a refusal in the words the application gives it', async () => {
    mockPost.mockResolvedValueOnce({ error: 'refused', rolesNeeded: ['steward'] });
    const wording = { ...context, wordRefusal: () => 'Needs the steward role' } as ResolveContext;
    render(<RecordForm widget={BOOK} context={wording} />);
    fill();
    fireEvent.click(screen.getByRole('button', { name: 'Book' }));

    expect(await screen.findByText('Needs the steward role')).toBeInTheDocument();
  });

  it('says what the endpoint said once it has taken the press, and clears the form', async () => {
    render(<RecordForm widget={BOOK} context={context} />);
    fill();
    fireEvent.click(screen.getByRole('button', { name: 'Book' }));

    expect(await screen.findByText('Reading booked for SPRING-1')).toBeInTheDocument();
    expect((screen.getByLabelText('Litres') as HTMLInputElement).value).toBe('');
  });

  it('posts what is filled so far under the preview act, before every required field is given', async () => {
    mockPost.mockResolvedValueOnce({ said: 'Covers the north ridge' });
    render(<RecordForm widget={BOOK} context={context} />);
    fireEvent.change(screen.getByLabelText('Spring'), { target: { value: 'SPRING-1' } });
    fireEvent.click(screen.getByRole('button', { name: 'What this covers' }));

    await waitFor(() => expect(mockPost).toHaveBeenCalledWith('/api/endpoints/readings', { view: 'cover', spring: 'SPRING-1' }));
    expect(await screen.findByText('Covers the north ridge')).toBeInTheDocument();
  });

  it('offers a field taking several names as one open list, each name beside what the field shows, and posts every name chosen', async () => {
    mockOptions.mockReturnValue([
      { id: 'p1', name: 'Ada', role: 'reader' },
      { id: 'p2', name: 'Grace', role: 'planner' },
      { id: 'p3', name: 'Mary', role: '' },
    ]);
    const invites: FormWidget = {
      ...BOOK,
      fields: [{ key: 'readers', label: 'Readers', kind: 'multichoice', options: { kind: 'thingList', archetype: 'Person' }, shows: ['role'] }],
      preview: undefined,
    };
    render(<RecordForm widget={invites} context={context} />);
    expect(screen.getByRole('option', { name: 'Ada · reader' })).toBeInTheDocument();
    expect(screen.getByRole('option', { name: 'Mary' })).toBeInTheDocument();

    const readers = screen.getByLabelText('Readers') as HTMLSelectElement;
    for (const option of readers.options) option.selected = option.value !== 'Mary';
    fireEvent.change(readers);
    fireEvent.click(screen.getByRole('button', { name: 'Book' }));

    await waitFor(() => expect(mockPost).toHaveBeenCalledWith('/api/endpoints/readings', { view: 'book', readers: ['Ada', 'Grace'] }));
  });

  it('shows no preview at all where the specification names none', () => {
    render(<RecordForm widget={{ ...BOOK, preview: undefined }} context={context} />);
    expect(screen.queryByRole('button', { name: 'What this covers' })).toBeNull();
  });

  describe('that adds a Thing to the model', () => {
    const ADD_SPRING: FormWidget = {
      type: 'form',
      fields: [
        { key: 'name', label: 'Name' },
        { key: 'reader', label: 'Reader', kind: 'choice', options: { kind: 'thingList', archetype: 'Person' } },
      ],
      submit: 'Add',
      writes: { adds: { archetype: 'spring', nameFrom: 'name', fields: { reader: { predicate: 'readBy' } } } },
    };
    const index = buildModelIndex(
      ['is', 'readBy', 'spring'].map((name) => ({ Id: name, Name: name, IsArchetype: name === 'spring', Properties: {} }) as unknown as VosThing),
      [
        { Id: 'r1', SubjectId: 'first', PredicateId: 'is', TargetId: 'spring' },
        { Id: 'r2', SubjectId: 'first', PredicateId: 'readBy', TargetId: 'p2' },
      ] as unknown as VosRelationship[],
    );
    const mockChange = vi.fn();
    const mayChange = { ...context, index, scopeId: null, reads: { changeModel: mockChange } } as unknown as ResolveContext;

    beforeEach(() => {
      mockOptions.mockReturnValue([{ id: 'p1', name: 'Same name' }, { id: 'p2', name: 'Same name' }]);
      mockChange.mockReset().mockResolvedValue(undefined);
    });

    function fillSpring() {
      fireEvent.change(screen.getByLabelText('Name'), { target: { value: 'Upper spring' } });
      fireEvent.change(screen.getByLabelText('Reader'), { target: { value: 'p2' } });
      fireEvent.click(screen.getByRole('button', { name: 'Add' }));
    }

    it('relates it to the Thing that was chosen, also where another has the same name', async () => {
      render(<RecordForm widget={ADD_SPRING} context={mayChange} />);
      fillSpring();

      await waitFor(() => expect(mockChange).toHaveBeenCalledTimes(1));
      expect(mockChange.mock.calls[0][0].Relationships).toContainEqual(expect.objectContaining({ Predicate: 'readBy', Target: 'p2' }));
      expect(mockWrote).toHaveBeenCalledTimes(1);
    });

    it('offers no field and no button to a person who may not change the model', () => {
      render(<RecordForm widget={ADD_SPRING} context={{ ...mayChange, reads: {} } as unknown as ResolveContext} />);
      expect(screen.queryByLabelText('Name')).toBeNull();
      expect(screen.queryByRole('button')).toBeNull();
    });

    it('keeps what was typed when the model refuses it, and shows why', async () => {
      mockChange.mockRejectedValueOnce(new Error('The model did not take it'));
      render(<RecordForm widget={ADD_SPRING} context={mayChange} />);
      fillSpring();

      expect(await screen.findByText('The model did not take it')).toBeInTheDocument();
      expect((screen.getByLabelText('Name') as HTMLInputElement).value).toBe('Upper spring');
      expect(mockWrote).not.toHaveBeenCalled();
    });
  });
});
