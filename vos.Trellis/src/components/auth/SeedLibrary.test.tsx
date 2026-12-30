import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen } from '@testing-library/react';
import { SeedLibrary } from './SeedLibrary';

const onLoadSeed = vi.fn(async () => {});
const onSaveSeed = vi.fn(async () => {});
const onCancel = vi.fn();

function renderLibrary(seeds = [
  { name: 'springs.seed.json', sizeMb: 12.5 },
  { name: 'catchments.seed.json', sizeMb: 1 },
  { name: 'reservoirs.seed.json', sizeMb: 40 },
]) {
  render(<SeedLibrary seeds={seeds} onLoadSeed={onLoadSeed} onSaveSeed={onSaveSeed} onCancel={onCancel} error={null} loading={false} />);
}

const seedsInOrder = () => screen.getAllByRole('button', { name: /springs|catchments|reservoirs/ }).map((row) => row.textContent);

describe('SeedLibrary', () => {
  beforeEach(() => vi.clearAllMocks());

  it('says that a seed replaces the present model', () => {
    renderLibrary();
    expect(screen.getByText(/replaces the model you are in/i)).toBeInTheDocument();
  });

  it('loads the chosen seed by its file name', () => {
    renderLibrary();
    fireEvent.click(screen.getByRole('button', { name: /catchments/ }));
    expect(onLoadSeed).toHaveBeenCalledWith('catchments.seed.json');
  });

  it('sorts the seeds by name, then by size when asked', () => {
    renderLibrary();
    expect(seedsInOrder()).toEqual(['catchments1 MB', 'reservoirs40 MB', 'springs12.5 MB']);
    fireEvent.click(screen.getByRole('button', { name: /^Size/ }));
    expect(seedsInOrder()).toEqual(['catchments1 MB', 'springs12.5 MB', 'reservoirs40 MB']);
  });

  it('turns the order round when the same column is asked for again', () => {
    renderLibrary();
    fireEvent.click(screen.getByRole('button', { name: /^Name/ }));
    expect(seedsInOrder()).toEqual(['springs12.5 MB', 'reservoirs40 MB', 'catchments1 MB']);
  });

  it('lists the seeds whose name holds what was typed, and says so when none does', () => {
    renderLibrary();
    const search = screen.getByPlaceholderText('Search seeds…');
    fireEvent.change(search, { target: { value: 'SPRING' } });
    expect(seedsInOrder()).toEqual(['springs12.5 MB']);
    fireEvent.change(search, { target: { value: 'orchard' } });
    expect(screen.queryByRole('button', { name: /springs|catchments|reservoirs/ })).toBeNull();
    expect(screen.getByText('No seeds match your search')).toBeInTheDocument();
  });

  it('saves the present model under the name typed', () => {
    renderLibrary();
    fireEvent.change(screen.getByPlaceholderText('Seed name'), { target: { value: ' uplands ' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(onSaveSeed).toHaveBeenCalledWith('uplands');
  });

  it('offers saving and a way back when the library is empty', () => {
    renderLibrary([]);
    expect(screen.getByText('No seeds available')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Save' })).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(onCancel).toHaveBeenCalledTimes(1);
  });
});
