import { describe, it, expect, beforeEach, afterEach, vi } from 'vitest';
import { render, act, fireEvent } from '@testing-library/react';
import type { TableColumn } from '@tendril-ui/tendril';
import type { ResolveContext, Row } from '@tendril-ui/tendril';
import { installResizeObserverDouble } from '../../../testResizeObserver';

vi.mock('@tendril-ui/tendril', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@tendril-ui/tendril')>()),
  useBinding: () => ({ loading: false, error: false, value: null }),
}));
vi.mock('../../../utils/logDownload', () => ({ triggerDownload: vi.fn() }));

import { triggerDownload } from '../../../utils/logDownload';
import i18n from '../../../i18n';

const { DataTable } = await import('./DataTable');

const columns: TableColumn[] = [
  { key: 'name', label: 'Location' },
  { key: 'units', label: 'Units', numeric: true },
];

/** The height the ResizeObserver double reports for the header row and for a body row alike,
 *  so a window's spacer heights are a whole multiple of it. */
const REPORTED_ROW_HEIGHT = 40;

function renderTable({
  visibleRows,
  rowCount = 8,
  sortKey,
  sortDirection,
  query,
  title,
}: {
  visibleRows?: number;
  rowCount?: number;
  sortKey?: string;
  sortDirection?: 'ascending' | 'descending';
  query?: string;
  title?: string;
}) {
  const rows: Row[] = Array.from({ length: rowCount }, (_, i) => ({
    id: `location-${i}`,
    name: `Location ${i}`,
    units: i,
  }));
  const { container } = render(
    <DataTable
      columns={columns}
      rows={rows}
      context={{} as ResolveContext}
      visibleRows={visibleRows}
      sortKey={sortKey}
      sortDirection={sortDirection}
      query={query}
      title={title}
      searchKeys={query === undefined ? undefined : ['name']}
    />,
  );
  return container.querySelector('.overflow-x-auto') as HTMLElement;
}

/** A long list in its natural order: sorting by the numeric column ascending makes the row at
 *  index N `Location N`, which is what the window assertions read. */
function renderLongTable(extra: { query?: string } = {}) {
  return renderTable({ visibleRows: 10, rowCount: 500, sortKey: 'units', sortDirection: 'ascending', ...extra });
}

function dataRows(scroller: HTMLElement): HTMLElement[] {
  return Array.from(scroller.querySelectorAll('tbody tr:not([aria-hidden="true"])'));
}

function rowNames(scroller: HTMLElement): (string | null)[] {
  return dataRows(scroller).map((row) => row.querySelector('td')?.textContent ?? null);
}

function spacerHeights(scroller: HTMLElement): number[] {
  return Array.from(scroller.querySelectorAll<HTMLElement>('tbody tr[aria-hidden="true"] td')).map((cell) =>
    parseFloat(cell.style.height),
  );
}

/** jsdom performs no layout, so `scrollTop` never takes a written value. Define it, then fire the
 *  event the table listens for. */
function scrollTo(scroller: HTMLElement, scrollTop: number) {
  Object.defineProperty(scroller, 'scrollTop', { value: scrollTop, configurable: true });
  fireEvent.scroll(scroller);
}

describe('the lines of a table', () => {
  const sentences: Row[] = [{ id: 'reason', name: 'No places yet: it is not known where storm water stands or flows.' }];

  function firstCell(drawnColumns: TableColumn[], visibleRows?: number) {
    const { container } = render(
      <DataTable columns={drawnColumns} rows={sentences} context={{} as ResolveContext} visibleRows={visibleRows} />,
    );
    return { cell: container.querySelector('td')!, table: container.querySelector('table')! };
  }

  it('break where one column has the whole card, so a sentence is read without scrolling sideways', () => {
    const { cell, table } = firstCell(columns.slice(0, 1));

    expect(cell.className).not.toContain('whitespace-nowrap');
    expect(table.style.minWidth).toBe('');
  });

  it.each([
    ['several columns', columns, undefined],
    ['a cap on its rows', columns.slice(0, 1), 3],
  ])('stay whole in a table with %s', (_, drawnColumns, visibleRows) => {
    const { cell, table } = firstCell(drawnColumns, visibleRows);

    expect(cell.className).toContain('whitespace-nowrap');
    expect(table.style.minWidth).toBe('520px');
  });
});

describe('DataTable visibleRows cap (Test Case 6123)', () => {
  let observer: ReturnType<typeof installResizeObserverDouble>;

  beforeEach(() => {
    observer = installResizeObserverDouble();
  });

  afterEach(() => {
    observer.restore();
  });

  it('caps a table at the requested row count with a vertical scroll container', () => {
    const scroller = renderTable({ visibleRows: 3 });

    expect(scroller.className).toContain('overflow-y-auto');
    expect(scroller.style.maxHeight).toContain('3 *');
    expect(scroller.style.maxHeight).toContain('em');
    expect(scroller.querySelectorAll('tbody tr')).toHaveLength(8);
  });

  it('adds the measured header height so the capped rows are not clipped by it', () => {
    const scroller = renderTable({ visibleRows: 3 });

    expect(observer.observed).toHaveLength(1);
    expect(observer.observed[0].tagName).toBe('TR');

    act(() => observer.report({ height: 48 }));

    expect(scroller.style.maxHeight).toContain('48px');
  });

  it('sizes the cap to the row count', () => {
    const capOfThree = renderTable({ visibleRows: 3 }).style.maxHeight;
    const capOfFive = renderTable({ visibleRows: 5 }).style.maxHeight;

    expect(capOfFive).not.toBe(capOfThree);
  });

  it('reserves no space below a table shorter than the cap', () => {
    const scroller = renderTable({ visibleRows: 3, rowCount: 2 });

    expect(scroller.style.maxHeight).not.toBe('');
    expect(scroller.style.height).toBe('');
  });

  it('renders an uncapped table without a scroll container or a header measurement', () => {
    const scroller = renderTable({});

    expect(scroller.style.maxHeight).toBe('');
    expect(scroller.className).not.toContain('overflow-y-auto');
    expect(observer.observed).toHaveLength(0);
  });
});

describe('DataTable row window', () => {
  let observer: ReturnType<typeof installResizeObserverDouble>;

  beforeEach(() => {
    observer = installResizeObserverDouble();
  });

  afterEach(() => {
    observer.restore();
  });

  it('puts a bounded number of rows in the document when the list runs past the cap', () => {
    const scroller = renderLongTable();
    act(() => observer.report({ height: REPORTED_ROW_HEIGHT }));

    const shown = rowNames(scroller);
    expect(shown.length).toBeLessThan(40);
    expect(shown[0]).toBe('Location 0');
    expect(shown).not.toContain('Location 499');
  });

  it('measures a rendered body row, not only the header', () => {
    renderLongTable();

    expect(observer.observed.map((element) => element.tagName)).toEqual(['TR', 'TR']);
  });

  it('moves the window as the table is scrolled', () => {
    const scroller = renderLongTable();
    act(() => observer.report({ height: REPORTED_ROW_HEIGHT }));
    expect(rowNames(scroller)).toContain('Location 0');

    scrollTo(scroller, 300 * REPORTED_ROW_HEIGHT);

    const shown = rowNames(scroller);
    expect(shown).toContain('Location 300');
    expect(shown).not.toContain('Location 0');
  });

  it('holds the height of every row the list has, so the scrollbar reflects all of them', () => {
    const scroller = renderLongTable();
    act(() => observer.report({ height: REPORTED_ROW_HEIGHT }));
    scrollTo(scroller, 300 * REPORTED_ROW_HEIGHT);

    const held = spacerHeights(scroller).reduce((total, height) => total + height, 0);

    expect(held + dataRows(scroller).length * REPORTED_ROW_HEIGHT).toBe(500 * REPORTED_ROW_HEIGHT);
  });

  it('keeps the last rows reachable at the bottom of the list', () => {
    const scroller = renderLongTable();
    act(() => observer.report({ height: REPORTED_ROW_HEIGHT }));

    scrollTo(scroller, 500 * REPORTED_ROW_HEIGHT);

    expect(rowNames(scroller)).toContain('Location 499');
  });

  it('searches every row the list holds, not only the rows in the window', () => {
    const scroller = renderLongTable({ query: 'Location 480' });
    act(() => observer.report({ height: REPORTED_ROW_HEIGHT }));

    expect(rowNames(scroller)).toEqual(['Location 480']);
  });

  it('follows the container back to the top when a search narrows the list inside the cap', () => {
    const rows: Row[] = Array.from({ length: 500 }, (_, i) => ({ id: `location-${i}`, name: `Location ${i}`, units: i }));
    const table = (query?: string) => (
      <DataTable columns={columns} rows={rows} context={{} as ResolveContext} visibleRows={10} sortKey="units" sortDirection="ascending" query={query} />
    );
    const { container, rerender } = render(table());
    const scroller = container.querySelector('.overflow-x-auto') as HTMLElement;
    act(() => observer.report({ height: REPORTED_ROW_HEIGHT }));
    scrollTo(scroller, 300 * REPORTED_ROW_HEIGHT);

    rerender(table('Location 480'));
    scrollTo(scroller, 0);
    rerender(table());

    expect(rowNames(container.querySelector('.overflow-x-auto') as HTMLElement)).toContain('Location 0');
  });

  it('stops re-measuring once a row height comes back, rather than once per row crossed', () => {
    const scroller = renderLongTable();
    act(() => observer.report({ height: REPORTED_ROW_HEIGHT }));
    const afterMeasuring = observer.observed.length;

    scrollTo(scroller, 100 * REPORTED_ROW_HEIGHT);
    scrollTo(scroller, 200 * REPORTED_ROW_HEIGHT);
    scrollTo(scroller, 300 * REPORTED_ROW_HEIGHT);

    expect(observer.observed).toHaveLength(afterMeasuring);
  });

  it('renders every row when the list fits inside the cap', () => {
    const scroller = renderTable({ visibleRows: 10, rowCount: 12, sortKey: 'units', sortDirection: 'ascending' });

    expect(rowNames(scroller)).toHaveLength(12);
    expect(spacerHeights(scroller)).toEqual([]);
  });
});

describe('DataTable download', () => {
  it('offers the rows as the table shows them: sorted and under the search, named after the table', async () => {
    const scroller = renderTable({ rowCount: 12, sortKey: 'units', sortDirection: 'descending', query: 'Location 1', title: 'Water stored' });

    fireEvent.click(scroller.parentElement!.querySelector('button[data-download]')!);

    expect(triggerDownload).toHaveBeenCalledTimes(1);
    const [blob, fileName] = vi.mocked(triggerDownload).mock.calls[0];
    expect(fileName).toBe('water-stored.csv');
    expect(await blob.text()).toBe('Location,Units\r\nLocation 11,11\r\nLocation 10,10\r\nLocation 1,1\r\n');
  });
});

describe('DataTable wording', () => {
  afterEach(async () => {
    await act(() => i18n.changeLanguage('en'));
  });

  it('says a search found nothing in the chosen language, quoting what was searched for', async () => {
    await act(() => i18n.changeLanguage('de'));
    const { container } = render(
      <DataTable columns={columns} rows={[{ id: 'a', name: 'Nord', units: 1 }]} context={{} as ResolveContext} query="Süd" searchKeys={['name']} />,
    );

    expect(container.textContent).toBe('Keine Treffer für „Süd“.');
  });

  it('says a table is empty in the chosen language', async () => {
    await act(() => i18n.changeLanguage('fr'));
    const { container } = render(<DataTable columns={columns} rows={[]} context={{} as ResolveContext} />);

    expect(container.textContent).toBe('Aucune ligne.');
  });
});

describe('DataTable column naming a wordingKey (Test Case 9635)', () => {
  const wordedColumns: TableColumn[] = [
    { key: 'hazard', label: 'Hazard', wordingKey: 'hazardWording' },
    { key: 'score', label: 'Score', numeric: true },
  ];
  const hazards: Row[] = [
    { id: 'h1', hazard: 'extreme-heat', hazardWording: JSON.stringify({ en: 'Extreme heat', de: 'Extreme Hitze' }), score: 5 },
    { id: 'h2', hazard: 'wildfire', hazardWording: JSON.stringify({ en: 'Wildfire' }), score: 2 },
    { id: 'h3', hazard: 'flood', hazardWording: JSON.stringify({ en: 'Flood', de: 'Hochwasser' }), score: 3 },
    { id: 'h4', hazard: 'landslide', hazardWording: JSON.stringify({ en: 'Landslide', de: 'Erdrutsch' }), score: 4 },
    { id: 'h5', hazard: 'drought', score: 1 },
  ];

  async function drawIn(language: string) {
    await act(() => i18n.changeLanguage(language));
    return render(<DataTable columns={wordedColumns} rows={hazards} context={{} as ResolveContext} sortKey="hazard" sortDirection="ascending" />);
  }

  const shownHazards = (container: HTMLElement) =>
    Array.from(container.querySelectorAll('tbody tr td:first-child')).map((cell) => cell.textContent);

  beforeEach(() => {
    vi.mocked(triggerDownload).mockClear();
  });

  afterEach(async () => {
    await act(() => i18n.changeLanguage('en'));
  });

  it('shows each row by its words in the page language, then the English words, then its own cell, sorted by what it shows', async () => {
    const { container } = await drawIn('de');

    expect(shownHazards(container)).toEqual(['drought', 'Erdrutsch', 'Extreme Hitze', 'Hochwasser', 'Wildfire']);
  });

  it('downloads the words it shows', async () => {
    const { container } = await drawIn('de');

    fireEvent.click(container.querySelector('button[data-download]')!);

    const [blob] = vi.mocked(triggerDownload).mock.calls[0];
    expect(await blob.text()).toBe('Hazard,Score\r\ndrought,1\r\nErdrutsch,4\r\nExtreme Hitze,5\r\nHochwasser,3\r\nWildfire,2\r\n');
  });

  it('shows the cell itself in a column naming no wordingKey', async () => {
    await act(() => i18n.changeLanguage('de'));
    const { container } = render(
      <DataTable columns={[{ key: 'hazard', label: 'Hazard' }]} rows={hazards} context={{} as ResolveContext} sortKey="hazard" sortDirection="ascending" />,
    );

    expect(shownHazards(container)).toEqual(['drought', 'extreme-heat', 'flood', 'landslide', 'wildfire']);
  });
});

describe('DataTable column stating what each name reads as (Bug 10587)', () => {
  const statedColumns: TableColumn[] = [
    { key: 'standing', label: 'Status', reads: { revoked: 'widerrufen', inUse: 'in Gebrauch', expired: 'abgelaufen' } },
    { key: 'holder', label: 'Inhaber', reads: { account: '{name}', key: 'API-Schlüssel {name}', deleted: 'gelöschtes Konto' }, fill: { words: '{name}', key: 'name' } },
  ];
  const keys: Row[] = [
    { id: 'k1', standing: 'revoked', holder: 'key', name: 'Quelle' },
    { id: 'k2', standing: 'inUse', holder: 'account', name: 'rob' },
    { id: 'k3', standing: 'expired', holder: 'deleted' },
    { id: 'k4', standing: 'paused', holder: 'account', name: 'mia' },
  ];

  const drawn = (search: { query?: string; searchKeys?: string[] } = {}) =>
    render(<DataTable columns={statedColumns} rows={keys} context={{} as ResolveContext} sortKey="standing" sortDirection="ascending" {...search} />).container;

  const shownRows = (container: HTMLElement) =>
    Array.from(container.querySelectorAll('tbody tr')).map((row) => Array.from(row.querySelectorAll('td')).map((cell) => cell.textContent));

  beforeEach(() => {
    vi.mocked(triggerDownload).mockClear();
  });

  it('shows and sorts by the words, and shows a name with no words as it is', () => {
    expect(shownRows(drawn())).toEqual([
      ['abgelaufen', 'gelöschtes Konto'], ['in Gebrauch', 'rob'], ['paused', 'mia'], ['widerrufen', 'API-Schlüssel Quelle'],
    ]);
  });

  it('finds a row by the words shown and not by the name behind them', () => {
    expect(shownRows(drawn({ query: 'widerr', searchKeys: ['standing'] }))).toEqual([['widerrufen', 'API-Schlüssel Quelle']]);
    expect(shownRows(drawn({ query: 'schlüssel quelle' }))).toEqual([['widerrufen', 'API-Schlüssel Quelle']]);
    expect(drawn({ query: 'revoked', searchKeys: ['standing'] }).querySelectorAll('tbody tr')).toHaveLength(0);
  });

  it('shows a value as it is when it is the name of something every JavaScript object carries', () => {
    const { container } = render(
      <DataTable columns={statedColumns} rows={[{ standing: 'constructor', holder: 'toString' }]} context={{} as ResolveContext} />);

    expect(shownRows(container)).toEqual([['constructor', 'toString']]);
  });

  it('downloads the words with the row\'s own value filled in', async () => {
    fireEvent.click(drawn().querySelector('button[data-download]')!);

    const [blob] = vi.mocked(triggerDownload).mock.calls[0];
    expect(await blob.text()).toBe(
      'Status,Inhaber\r\nabgelaufen,gelöschtes Konto\r\nin Gebrauch,rob\r\npaused,mia\r\nwiderrufen,API-Schlüssel Quelle\r\n');
  });
});

describe('DataTable badge colour (Bug 10588)', () => {
  const badgeOf = (column: Partial<TableColumn>, standing: string) =>
    render(
      <DataTable columns={[{ key: 'standing', label: 'Standing', render: 'badge', ...column }]} rows={[{ standing }]} context={{} as ResolveContext} />,
    ).container.querySelector('tbody td span')!.className;

  it('is the one stated for the name, whatever language the words are in', () => {
    const tones = { revoked: 'critical', inUse: 'good' } as const;

    expect(badgeOf({ tones, reads: { revoked: 'revoked' } }, 'revoked')).toContain('bg-red-100');
    expect(badgeOf({ tones, reads: { revoked: 'widerrufen' } }, 'revoked')).toContain('bg-red-100');
    expect(badgeOf({ tones, reads: { inUse: 'in Gebrauch' } }, 'inUse')).toContain('bg-emerald-100');
  });

  it('is neutral for a name the column states no colour for, never worked out from its words', () => {
    expect(badgeOf({ reads: { revoked: 'revoked' } }, 'revoked')).toContain('bg-zinc-100');
    expect(badgeOf({ tones: {} }, 'revoked')).toContain('bg-zinc-100');
    expect(badgeOf({ tones: {} }, 'constructor')).toContain('bg-zinc-100');
  });

  it('stays worked out from the word where the column states neither words nor colours', () => {
    expect(badgeOf({}, 'overdue')).toContain('bg-red-100');
  });
});

describe('DataTable sorted by a value it does not show (Bug 10199)', () => {
  const nameColumn: TableColumn[] = [{ key: 'name', label: 'Class' }];

  function shownNames(container: HTMLElement): (string | null)[] {
    return Array.from(container.querySelectorAll('tbody tr:not([aria-hidden="true"])')).map((row) => row.querySelector('td')?.textContent ?? null);
  }

  it('compares numbers as numbers, so 9 comes before 10', () => {
    const rows: Row[] = [{ name: 'Tenth', order: 10 }, { name: 'Ninth', order: 9 }, { name: 'First', order: 1 }];
    const { container } = render(
      <DataTable columns={nameColumn} rows={rows} context={{} as ResolveContext} sortKey="order" sortDirection="ascending" />,
    );

    expect(shownNames(container)).toEqual(['First', 'Ninth', 'Tenth']);
  });

  it('compares words as words', () => {
    const rows: Row[] = [{ name: 'Second', code: 'b10' }, { name: 'Third', code: 'b9' }, { name: 'First', code: 'a' }];
    const { container } = render(
      <DataTable columns={nameColumn} rows={rows} context={{} as ResolveContext} sortKey="code" sortDirection="ascending" />,
    );

    expect(shownNames(container)).toEqual(['First', 'Second', 'Third']);
  });
});
