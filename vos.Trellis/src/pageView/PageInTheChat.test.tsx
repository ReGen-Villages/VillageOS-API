import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import type { DashboardSpecification, Widget } from '@tendril-ui/tendril';
import i18n from '../i18n';
import { SUPPORTED_LANGUAGES } from '../i18n/languages';
import { PageInTheChat } from './PageInTheChat';
import type { HandedPage } from './handedPage';
import { handedForTheRecordedPage, handedWithOnlyWhatWasUsed, recordedPage, widgetsTheReaderWorded } from './testRecordedPage';

const [firstScope, secondScope] = recordedPage.scopes;

function cardTitled(title: string): HTMLElement {
  const titled = screen.getAllByRole('heading', { level: 3, name: (name) => name.startsWith(title) }).map((heading) => heading.parentElement!.parentElement!);
  const cards = titled.filter((element) => element.tagName !== 'SECTION');
  expect(cards).toHaveLength(1);
  return cards[0];
}

function withPage(handed: HandedPage, change: (page: DashboardSpecification) => DashboardSpecification): HandedPage {
  return {
    ...handed,
    things: handed.things.map((thing) => {
      if (thing.Id !== handed.pageId) return thing;
      const written = thing.Properties.specification as { value: string };
      const changed = JSON.stringify(change(JSON.parse(written.value) as DashboardSpecification));
      return { ...thing, Properties: { ...thing.Properties, specification: { ...written, value: changed } } };
    }),
  };
}

const holdingOnly = (...widgets: unknown[]) =>
  withPage(handedForTheRecordedPage([firstScope.id]), (page) => ({ ...page, sections: [{ widgets: widgets as Widget[] }] }));

const thingNamed = (name: string) => handedForTheRecordedPage([null]).things.find((thing) => thing.Name === name)!;

const shapesIn = (drawn: HTMLElement) =>
  [...drawn.querySelectorAll('svg *')].map((shape) => `${shape.tagName} ${shape.getAttribute('d') ?? shape.getAttribute('height')}`);

async function drawnTheSameFromTheThingsUsed(whole: HandedPage, isDrawn: (drawn: HTMLElement) => void): Promise<string[]> {
  const handed = await handedWithOnlyWhatWasUsed(whole);
  expect(handed.things.length).toBeLessThan(whole.things.length);
  const fromAll = render(<PageInTheChat handed={whole} />).container;
  const fromUsed = render(<PageInTheChat handed={handed} />).container;

  await waitFor(() => {
    isDrawn(fromAll);
    expect(fromUsed.textContent).toBe(fromAll.textContent);
  });
  await act(() => new Promise((settled) => { setTimeout(settled, 50); }));

  expect(fromUsed.textContent).toBe(fromAll.textContent);
  expect(shapesIn(fromUsed)).toEqual(shapesIn(fromAll));
  expect(within(fromUsed).queryByRole('note', { name: 'Not read' })).not.toBeInTheDocument();
  return handed.things.map((thing) => thing.Name);
}

describe('a page drawn in the chat', () => {
  const sent = vi.fn();

  beforeEach(() => {
    sent.mockReset();
    vi.stubGlobal('fetch', sent);
    vi.stubGlobal('XMLHttpRequest', sent);
    vi.stubGlobal('EventSource', sent);
  });

  afterEach(async () => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
    await act(() => i18n.changeLanguage('en'));
  });

  it('shows each figure as the reader worded it for one Thing', async () => {
    render(<PageInTheChat handed={handedForTheRecordedPage([firstScope.id])} />);

    const figures = widgetsTheReaderWorded(firstScope.id).filter((widget) => widget.type === 'kpi');
    expect(figures.length).toBeGreaterThan(5);
    await waitFor(() => {
      for (const figure of figures) expect(cardTitled(figure.title)).toHaveTextContent(figure.worded!);
    });
  });

  it('read for everything it compares, asks for one by name where a figure needs one, and shows the other figures', async () => {
    const needOneSite = ['Area', 'Yearly rainfall', 'Runoff', 'Silt depth'];
    render(<PageInTheChat handed={handedForTheRecordedPage([null])} />);

    const figures = widgetsTheReaderWorded(null).filter((widget) => widget.type === 'kpi');
    expect(figures.map((figure) => figure.title)).toEqual(expect.arrayContaining(needOneSite));
    await waitFor(() => {
      for (const { title, worded } of figures) {
        expect(cardTitled(title)).toHaveTextContent(
          needOneSite.includes(title) ? 'Shown for one choice of “site” at a time: ask for one by name.' : worded!,
        );
      }
    });
  });

  it.each([['no one Thing', null] as const, ...recordedPage.scopes.map((scope) => [scope.name, scope.id] as const)])(
    'handed only the Things its reading for %s used, draws the same as from every Thing selected', async (_name, scopeId) => {
      await drawnTheSameFromTheThingsUsed(handedForTheRecordedPage([scopeId]), (drawn) => {
        for (const { type, worded } of widgetsTheReaderWorded(scopeId)) if (type === 'kpi' && worded !== '—') expect(drawn).toHaveTextContent(worded!);
      });
    });

  it('handed only what its reading in German looked up, draws the same in German as from everything', async () => {
    await drawnTheSameFromTheThingsUsed(handedForTheRecordedPage([firstScope.id], 'de'), (drawn) => {
      expect(within(drawn).getByRole('heading', { level: 1, name: 'Einzugsgebiete' })).toBeInTheDocument();
    });
  });

  it('is handed the kind of the site it is read for with the property it looked up and no other', async () => {
    const handed = await handedWithOnlyWhatWasUsed(holdingOnly({
      type: 'kpi', title: 'Height', value: { kind: 'property', thing: '$scope', property: 'elevationMetres' },
    }));

    const kindOfTheSite = handed.things.find((thing) => thing.Name === 'Site')!;
    expect(Object.keys(thingNamed('Site').Properties)).toContain('rainfallMillimetres');
    expect(Object.keys(kindOfTheSite.Properties)).toEqual(['elevationMetres']);
  });

  it('handed a map of places, is given what its sentence says and not the places it does not draw', async () => {
    const used = await drawnTheSameFromTheThingsUsed(holdingOnly({
      type: 'placesMap',
      title: 'Where the springs lie',
      outline: { kind: 'value', property: 'boundary' },
      places: [{ label: 'Spring', colour: '#2563eb', rows: { kind: 'thingList', archetype: thingNamed('Spring').Id }, latitudeKey: 'latitude', longitudeKey: 'longitude' }],
      figures: [{ key: 'area', value: { kind: 'property', thing: thingNamed('Upper terrace').Id, property: 'areaHectares' } }],
      says: [{ reads: 'The upper terrace covers {area} hectares.' }],
    }), (drawn) => {
      expect(drawn).toHaveTextContent('This drawing is shown in the console.');
      expect(drawn).toHaveTextContent(/The upper terrace covers \d+ hectares\./);
    });

    expect(used).toContain('Upper terrace');
    expect(used).not.toContain('Fern spring');
  });

  it('handed a table with a column a person can set, is given the Thing that says how the figure is set', async () => {
    const used = await drawnTheSameFromTheThingsUsed(holdingOnly({
      type: 'table',
      title: 'Areas',
      columns: [{ key: 'name', label: 'Catchment' }, { key: 'areaHectares', label: 'Area', numeric: true, editable: true }],
      rows: { kind: 'thingList', archetype: thingNamed('Catchment').Id },
    }), (drawn) => expect(drawn).toHaveTextContent('Upper terrace'));

    expect(used).toContain('Catchment areaHectares');
  });

  it('is drawn once under the name of each Thing it was read for', async () => {
    render(<PageInTheChat handed={handedForTheRecordedPage([firstScope.id, secondScope.id])} />);

    expect(await screen.findAllByText('Elevation')).toHaveLength(2);
    expect(screen.getByRole('heading', { name: firstScope.name })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: secondScope.name })).toBeInTheDocument();
  });

  it('sends no request while it is drawn and used', async () => {
    render(<PageInTheChat handed={handedForTheRecordedPage([firstScope.id])} />);
    await screen.findByText('Elevation');

    for (const button of screen.queryAllByRole('button')) if (button.isConnected) fireEvent.click(button);

    await waitFor(() => expect(sent).not.toHaveBeenCalled());
  });

  it('draws a name that holds markup as it is written', async () => {
    const markup = '<img src="x" alt="planted">';
    const handed = handedForTheRecordedPage([firstScope.id]);
    const things = handed.things.map((thing) => (thing.Id === firstScope.id ? { ...thing, Name: markup } : thing));

    render(<PageInTheChat handed={{ ...handed, things }} />);

    expect(await screen.findByRole('heading', { name: markup })).toBeInTheDocument();
    expect(screen.queryByAltText('planted')).not.toBeInTheDocument();
  });

  it('names each read the platform refused, and says that no other read is missing', async () => {
    render(<PageInTheChat handed={handedForTheRecordedPage([firstScope.id])} />);
    await screen.findByText('Elevation');

    expect(screen.getByRole('note', { name: 'Refused' })).toHaveTextContent('/api/endpoints/echo');
    expect(screen.queryByRole('note', { name: 'Not read' })).not.toBeInTheDocument();
  });

  it('names a read no answer was handed over for as one that could not be read', async () => {
    const asking = { type: 'kpi', title: 'Inflow', value: { kind: 'service', endpoint: '/api/endpoints/inflow', select: 'litres' } };

    render(<PageInTheChat handed={holdingOnly(asking)} />);

    expect(await screen.findByRole('note', { name: 'Not read' })).toHaveTextContent('/api/endpoints/inflow');
  });

  it('says in a table by period that a figure could not be read, and leaves the address to the note', async () => {
    const value = { kind: 'history', property: 'flowM3PerDay', windowSeconds: 86400, steps: [{ fold: 'day', function: 'Average' }] };
    const table = { type: 'historyTable', title: 'Flow by day', series: [{ label: 'Flow', value }] };

    render(<PageInTheChat handed={holdingOnly(table)} />);

    expect(await screen.findByRole('note', { name: 'Not read' })).toHaveTextContent('/api/temporal/reduce');
    await waitFor(() => expect(cardTitled('Flow by day')).toHaveTextContent('Some of these figures could not be read.'));
    expect(cardTitled('Flow by day')).not.toHaveTextContent('/api/');
  });

  it('says of a map with a backdrop that the console shows it', async () => {
    render(<PageInTheChat handed={holdingOnly({ type: 'overlayMap', title: 'Where the water runs' })} />);

    await waitFor(() => expect(cardTitled('Where the water runs')).toHaveTextContent('This drawing is shown in the console.'));
  });

  it('says of a raised surface that the console shows it, and keeps its table', async () => {
    const endpoint = '/api/endpoints/ground';
    const ground = {
      originLatitude: 25, originLongitude: 55, cellSizeMetres: 10, latitudeStepDegrees: 0.0001, longitudeStepDegrees: 0.0001,
      rows: 2, columns: 2, values: [100, 100.5, 101, 101.2],
    };
    const handed = holdingOnly({ type: 'raisedSurface', title: 'The ground', surface: { kind: 'service', endpoint, select: 'ground' } });
    const answers = [...handed.answers, { method: 'POST', path: endpoint, body: '{}', answer: JSON.stringify({ ground }) }];

    render(<PageInTheChat handed={{ ...handed, answers }} />);

    await waitFor(() => expect(cardTitled('The ground')).toHaveTextContent('This drawing is shown in the console.'));
    expect(screen.queryByRole('img')).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Table' }));
    expect(screen.getByRole('table')).toHaveTextContent('101.2');
  });

  it('offers neither a download nor how a figure was worked out, which a chat application was handed nothing for', async () => {
    render(<PageInTheChat handed={handedForTheRecordedPage([firstScope.id])} />);

    expect(await screen.findByText('Elevation')).toBeInTheDocument();
    expect(cardTitled('Every catchment')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: new RegExp(i18n.t('breakdown.title')) })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: i18n.t('table.downloadAsCsv') })).not.toBeInTheDocument();
  });

  it('shows the action list and the form as their title and where to find them, without a control', async () => {
    render(<PageInTheChat handed={handedForTheRecordedPage([firstScope.id])} />);
    await screen.findByText('Elevation');

    const actions = cardTitled('Springs waiting for a decision');
    const form = cardTitled('Report a spring');

    expect(actions).toHaveTextContent('Shown in the console. You can ask the assistant what is waiting here.');
    expect(form).toHaveTextContent('Shown in the console. You can ask the assistant what this form asks for.');
    for (const card of [actions, form]) {
      expect(within(card).queryAllByRole('button')).toEqual([]);
      expect(within(card).queryAllByRole('textbox')).toEqual([]);
      expect(within(card).queryAllByRole('combobox')).toEqual([]);
    }
  });

  it.each(SUPPORTED_LANGUAGES.map(({ code }) => code))('is worded in %s where the page was read in it, though nothing may be stored', async (language) => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => { throw new DOMException('refused', 'SecurityError'); });
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => { throw new DOMException('refused', 'SecurityError'); });

    render(<PageInTheChat handed={handedForTheRecordedPage([firstScope.id], language)} />);

    const waiting = i18n.getFixedT(language)('pageView.actionList');
    expect(await screen.findByText(waiting)).toBeInTheDocument();
    if (!language.startsWith('en')) expect(waiting).not.toBe(i18n.getFixedT('en')('pageView.actionList'));
  });

  it('shows the words of the page itself in the language it was read in, where the page translates them', async () => {
    render(<PageInTheChat handed={handedForTheRecordedPage([firstScope.id], 'de')} />);

    expect(await screen.findByRole('heading', { level: 1, name: 'Einzugsgebiete' })).toBeInTheDocument();
  });

  it.each([['ar', 'rtl'], ['en', 'ltr']])('read in %s runs %s', async (language, direction) => {
    render(<PageInTheChat handed={handedForTheRecordedPage([firstScope.id], language)} />);

    expect(await screen.findByRole('main')).toHaveAttribute('dir', direction);
  });

  it('says that the page is not drawn where what was handed over does not hold it', async () => {
    render(<PageInTheChat handed={{ ...handedForTheRecordedPage([firstScope.id]), things: [], relationships: [] }} />);

    expect(await screen.findByText('This page is not drawn here. Ask the assistant, or open the page in the console.')).toBeInTheDocument();
  });
});
