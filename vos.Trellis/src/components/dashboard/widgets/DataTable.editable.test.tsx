import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen } from '@testing-library/react';
import type { EditableTableColumn, ResolveContext } from '@tendril-ui/tendril';
import type { StudyEdit } from '../../../study/editsPerPause';
import { StudyEditingProvider, type StudyEditing } from '../../../study/studyEditing';
import { studyModel, type StudyDeclared } from '../../../study/studyModel.test.fixture';

vi.mock('../../../utils/logDownload', () => ({ triggerDownload: vi.fn() }));

import { triggerDownload } from '../../../utils/logDownload';
import { DataTable } from './DataTable';

const columns: EditableTableColumn[] = [{ key: 'name', label: 'House' }, { key: 'storeys', label: 'Levels', numeric: true, editable: true }];
const rows = [{ id: 'town house', name: 'Town house', storeys: 1.5 }, { id: 'farm house', name: 'Farm house', storeys: 2.5 }];

const edit = vi.fn<StudyEditing['edit']>();
const onRowClick = vi.fn();
beforeEach(() => {
  edit.mockReset();
  onRowClick.mockReset();
});

const manyRows = [...rows, ...Array.from({ length: 30 }, (_, at) => ({ id: `shed ${at}`, name: `Shed ${at}`, storeys: 0 }))];

interface Drawn extends StudyDeclared { unsaved?: Record<string, number>; refusal?: string; editing?: boolean; isLong?: boolean }

function table({ unsaved = {}, refusal, editing = true, isLong = false, ...declared }: Drawn = {}) {
  const provided: StudyEditing = {
    edit,
    dropUnsent: vi.fn(),
    unsaved: (thingId, inputId) => (inputId in unsaved ? ({ thingId, inputId, value: unsaved[inputId] } satisfies StudyEdit) : undefined),
    refusal: (_, inputId) => (inputId === 'townLevels name' ? refusal : undefined),
  };
  return (
    <StudyEditingProvider value={editing ? provided : null}>
      <DataTable
        columns={columns}
        rows={isLong ? manyRows : rows}
        visibleRows={isLong ? 1 : undefined}
        context={{ index: studyModel(declared) } as ResolveContext}
        sortKey="storeys"
        onRowClick={onRowClick}
      />
    </StudyEditingProvider>
  );
}
const townLevels = () => screen.getByRole('spinbutton', { name: 'Town levels' });
const housesInOrder = () => screen.getAllByRole('row').slice(1).map((row) => row.querySelector('td')?.textContent);

function scrollTo(scrollTop: number) {
  const scroller = screen.getByRole('table').parentElement!;
  Object.defineProperty(scroller, 'scrollTop', { value: scrollTop, configurable: true });
  fireEvent.scroll(scroller);
}

describe('an editable column', () => {
  it('shows and sets the input each row works its figure out from', () => {
    render(table());

    expect(townLevels()).toHaveValue(2);
    expect(screen.getByRole('spinbutton', { name: 'Farm levels' })).toHaveValue(3);
    fireEvent.change(townLevels(), { target: { value: '4' } });

    expect(edit).toHaveBeenCalledExactlyOnceWith({ thingId: 'study', inputId: 'townLevels name', value: 4 });
  });

  it.each<[string, Drawn]>([['the page takes no edits', { editing: false }], ['no submitter may set the input', { maySet: false }]])(
    'shows figures and no controls where %s', (_, drawn) => {
      render(table(drawn));

      expect(screen.queryByRole('spinbutton')).toBeNull();
    });

  it('shows the input as a figure too where the page takes no edits', () => {
    render(table({ editing: false }));

    expect(screen.getByRole('cell', { name: '2' })).toBeInTheDocument();
  });

  it('marks what no source is found for, and says why the last value was refused', () => {
    render(table({ refusal: 'The site allows 5 levels.' }));

    expect(screen.getAllByRole('img', { name: 'No source yet' })).toHaveLength(1);
    expect(screen.getByRole('alert')).toHaveTextContent('The site allows 5 levels.');
  });

  it('keeps each row in its place while a cell is typed in, and sorts again when the cell is left', () => {
    const { rerender } = render(table());
    expect(housesInOrder()).toEqual(['Farm house', 'Town house']);

    fireEvent.focus(townLevels());
    rerender(table({ stated: { townLevels: 9 } }));
    expect(housesInOrder()).toEqual(['Farm house', 'Town house']);

    fireEvent.blur(townLevels());
    expect(housesInOrder()).toEqual(['Town house', 'Farm house']);
  });

  it('sorts again once the row typed in is scrolled out of the page', () => {
    const { rerender } = render(table({ isLong: true }));
    fireEvent.focus(townLevels());

    scrollTo(1000);
    expect(screen.queryByRole('spinbutton')).toBeNull();
    rerender(table({ isLong: true, stated: { townLevels: 9 } }));
    scrollTo(0);

    expect(housesInOrder().slice(0, 2)).toEqual(['Town house', 'Farm house']);
  });

  it('opens no detail when a cell is pressed to type in it', () => {
    render(table());

    fireEvent.click(townLevels());

    expect(onRowClick).not.toHaveBeenCalled();
  });

  it('exports the values its cells show', async () => {
    render(table());

    fireEvent.click(screen.getByRole('button', { name: 'Download as CSV' }));

    const [exported] = vi.mocked(triggerDownload).mock.calls[0];
    expect(await exported.text()).toBe('House,Levels\r\nFarm house,3\r\nTown house,2\r\n');
  });
});
