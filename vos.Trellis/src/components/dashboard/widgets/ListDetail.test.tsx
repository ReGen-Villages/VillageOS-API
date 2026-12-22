import { describe, it, expect, vi, afterEach } from 'vitest';
import { act, fireEvent, render, screen, within } from '@testing-library/react';
import type { ListDetailWidget, ResolveContext, Row } from '@tendril-ui/tendril';

const answered: { rows: Row[]; keepersOf: Record<string, Row[]>; figures: Record<string, number | null> } = { rows: [], keepersOf: {}, figures: {} };
vi.mock('@tendril-ui/tendril', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@tendril-ui/tendril')>()),
  useBinding: (binding: { archetype: string }, context: ResolveContext) => ({
    loading: false,
    error: false,
    value: binding.archetype === 'Keeper' ? (answered.keepersOf[context.scopeId ?? ''] ?? []) : answered.rows,
  }),
  useBindings: (figures: { property: string }[]) =>
    figures.map((figure) => ({ loading: false, error: false, value: answered.figures[figure.property] ?? null })),
}));

import i18n from '../../../i18n';

const { ListDetail } = await import('./ListDetail');

const widget: ListDetailWidget = {
  type: 'listDetail',
  title: 'Springs assessed',
  rows: { kind: 'thingList', archetype: 'Spring' },
  label: { key: 'name' },
  badge: { key: 'level' },
  detail: [
    { key: 'advice', label: 'Advice' },
    { key: 'level', label: 'Graded', render: 'badge' },
    { key: 'flow', label: 'Flow', numeric: true, format: 'decimal1' },
    { key: 'catchment', label: 'Catchment' },
  ],
};

const rows: Row[] = [
  { id: 'spring-1', name: 'North spring', level: 'High', advice: 'Fence the source.', flow: 2.345, catchment: 'Upper' },
  { id: 'spring-2', name: 'South spring', level: 'Low', advice: 'Nothing to do.', flow: 0.5 },
];

function draw(held: Row[] = rows, written: ListDetailWidget = widget) {
  answered.rows = held;
  render(<ListDetail widget={written} context={{} as ResolveContext} />);
}

const detail = () => screen.getByRole('group', { name: /spring$/ });

describe('ListDetail', () => {
  it('lists each row as a button worded by its label, with its badge in the colours of a table badge', () => {
    draw();

    const north = screen.getByRole('button', { name: /North spring/ });
    const south = screen.getByRole('button', { name: /South spring/ });
    expect(within(north).getByText('High').className).toContain('bg-amber-100');
    expect(within(south).getByText('Low').className).toContain('bg-zinc-100');
    expect(screen.getAllByRole('button')).toHaveLength(2);
  });

  it('draws the buttons with no badge when the widget names none', () => {
    draw(rows, { ...widget, badge: undefined });

    expect(within(screen.getByRole('button', { name: /North spring/ })).queryByText('High')).toBeNull();
  });

  it('shows the first row chosen when it is drawn, each field with its label and its cell formatted as a table column', () => {
    draw();

    expect(screen.getByRole('button', { name: /North spring/ })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByRole('button', { name: /South spring/ })).toHaveAttribute('aria-pressed', 'false');
    expect(detail()).toHaveAccessibleName('North spring');
    expect(within(detail()).getByText('Advice')).toBeVisible();
    expect(within(detail()).getByText('Fence the source.')).toBeVisible();
    expect(within(detail()).getByText('High').className).toContain('bg-amber-100');
    expect(within(detail()).getByText('2.3')).toBeVisible();
    expect(within(detail()).getByText('Upper')).toBeVisible();
  });

  it('draws a field written without a label as its value alone, with no term', () => {
    draw(rows, { ...widget, detail: [{ key: 'advice' }, { key: 'catchment', label: 'Catchment' }] });

    expect(within(detail()).getByText('Fence the source.')).toBeVisible();
    expect(within(detail()).getAllByRole('term')).toHaveLength(1);
  });

  it('shows the pressed row in place of the one shown before', () => {
    draw();

    fireEvent.click(screen.getByRole('button', { name: /South spring/ }));

    expect(screen.getByRole('button', { name: /South spring/ })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByRole('button', { name: /North spring/ })).toHaveAttribute('aria-pressed', 'false');
    expect(detail()).toHaveAccessibleName('South spring');
    expect(within(detail()).getByText('Nothing to do.')).toBeVisible();
    expect(within(detail()).queryByText('Fence the source.')).toBeNull();
  });

  it('leaves out a field whose cell is absent or empty, and draws the others', () => {
    draw([{ id: 'spring-3', name: 'East spring', level: '', advice: 'Test the water.', flow: 0 }]);

    expect(within(detail()).getByText('Advice')).toBeVisible();
    expect(within(detail()).getByText('Flow')).toBeVisible();
    expect(within(detail()).getByText('0.0')).toBeVisible();
    expect(within(detail()).queryByText('Graded')).toBeNull();
    expect(within(detail()).queryByText('Catchment')).toBeNull();
  });

  describe('a figures field', () => {
    const floodDays = {
      label: 'Flooding',
      wording: '{days} days a year at or above {level} m',
      figures: {
        days: { kind: 'property', thing: '$scope', property: 'floodDaysPerYear' },
        level: { kind: 'property', thing: '$scope', property: 'floodLevelMetres' },
      },
      format: 'decimal1',
    } as const;
    const withFloodDays = (field: object): ListDetailWidget =>
      ({ ...widget, detail: [{ key: 'advice', label: 'Advice' }, field] }) as ListDetailWidget;

    it('draws its sentence with each figure in its place, in its format, under its label', () => {
      answered.figures = { floodDaysPerYear: 42, floodLevelMetres: 3.46 };
      draw(rows, withFloodDays(floodDays));

      expect(within(detail()).getByText('Flooding')).toBeVisible();
      expect(within(detail()).getByText('42.0 days a year at or above 3.5 m')).toBeVisible();
    });

    it('is left out, label and sentence, while a figure has no answer, and the other fields are drawn', () => {
      answered.figures = { floodDaysPerYear: 42, floodLevelMetres: null };
      draw(rows, withFloodDays(floodDays));

      expect(within(detail()).queryByText('Flooding')).toBeNull();
      expect(within(detail()).queryByText(/days a year/)).toBeNull();
      expect(within(detail()).getByText('Fence the source.')).toBeVisible();
    });

    it('is left out when it is written without wording, and the other fields are drawn', () => {
      answered.figures = { floodDaysPerYear: 42, floodLevelMetres: 3.46 };
      draw(rows, withFloodDays({ label: 'Flooding', figures: floodDays.figures }));

      expect(within(detail()).queryByText('Flooding')).toBeNull();
      expect(within(detail()).getByText('Fence the source.')).toBeVisible();
    });

    it('is drawn only on the rows its rule names', () => {
      answered.figures = { floodDaysPerYear: 42, floodLevelMetres: 3.46 };
      draw(rows, withFloodDays({ ...floodDays, shownWhere: { key: 'level', equals: 'Low' } }));
      expect(within(detail()).queryByText(/days a year/)).toBeNull();

      fireEvent.click(screen.getByRole('button', { name: /South spring/ }));
      expect(within(detail()).getByText('42.0 days a year at or above 3.5 m')).toBeVisible();
    });
  });

  describe('a field listing the Things a row relates to', () => {
    const keepers: ListDetailWidget = {
      ...widget,
      detail: [
        { key: 'advice', label: 'Advice' },
        {
          label: 'Keepers',
          rows: { kind: 'thingList', archetype: 'Keeper', via: [{ predicate: 'keptBy' }] },
          nameKey: 'name',
          lines: [
            { key: 'webAddress', link: 'web' },
            { key: 'phoneNumber', link: 'telephone' },
            { key: 'emailAddress', link: 'email' },
            { key: 'postalAddress' },
          ],
        },
      ],
    };
    const listed = () => within(screen.getByRole('list', { name: 'Keepers' }));

    afterEach(() => {
      answered.keepersOf = {};
    });

    it('draws each Thing by its name with its own lines beneath, and leaves out a line it holds nothing for', () => {
      answered.keepersOf = {
        'spring-1': [
          { id: 'k1', name: 'Hill survey', webAddress: 'https://hill.example/springs', phoneNumber: '+31 20 555 0100', emailAddress: '' },
          { id: 'k2', name: 'River board', webAddress: 'http://river.example', emailAddress: 'office@river.example' },
        ],
      };
      draw(rows, keepers);

      const [survey, board] = listed().getAllByRole('listitem');
      expect(within(survey).getByText('Hill survey')).toBeVisible();
      expect(within(survey).getAllByRole('link').map((link) => link.getAttribute('href'))).toEqual(['https://hill.example/springs', 'tel:+31205550100']);
      expect(within(board).getAllByRole('link').map((link) => link.getAttribute('href'))).toEqual(['http://river.example', 'mailto:office@river.example']);
    });

    it('opens a web address in a window of its own and tells it nothing of the page', () => {
      answered.keepersOf = { 'spring-1': [{ id: 'k1', name: 'Hill survey', webAddress: 'https://hill.example/springs' }] };
      draw(rows, keepers);

      const link = listed().getByRole('link', { name: 'https://hill.example/springs' });
      expect(link).toHaveAttribute('target', '_blank');
      expect(link).toHaveAttribute('rel', 'noreferrer');
    });

    it.each(['javascript:alert(1)', 'data:text/html,hello', 'hill.example/springs'])('draws the address %s as text and never as a link', (address) => {
      answered.keepersOf = { 'spring-1': [{ id: 'k1', name: 'Hill survey', webAddress: address }] };
      draw(rows, keepers);

      expect(listed().getByText(address)).toBeVisible();
      expect(listed().queryByRole('link')).toBeNull();
    });

    it('draws a line that names no kind of link as text', () => {
      answered.keepersOf = { 'spring-1': [{ id: 'k1', name: 'Hill survey', postalAddress: '4 Mill Lane' }] };
      draw(rows, keepers);

      expect(listed().getByText('4 Mill Lane').closest('a')).toBeNull();
    });

    it('lists the chosen row\'s Things, and is left out, label included, for a row that relates to none', () => {
      answered.keepersOf = { 'spring-1': [{ id: 'k1', name: 'Hill survey' }] };
      draw(rows, keepers);
      expect(listed().getByText('Hill survey')).toBeVisible();

      fireEvent.click(screen.getByRole('button', { name: /South spring/ }));

      expect(screen.queryByText('Hill survey')).toBeNull();
      expect(screen.queryByText('Keepers')).toBeNull();
      expect(within(detail()).getByText('Nothing to do.')).toBeVisible();
    });
  });

  it('draws a plain field only on the rows its rule names', () => {
    draw(rows, { ...widget, detail: [{ key: 'advice', label: 'Advice', shownWhere: { key: 'level', equals: 'High' } }] });
    expect(within(detail()).getByText('Fence the source.')).toBeVisible();

    fireEvent.click(screen.getByRole('button', { name: /South spring/ }));
    expect(within(detail()).queryByText('Advice')).toBeNull();
    expect(within(detail()).queryByText('Nothing to do.')).toBeNull();
  });

  it('says a list with no rows is empty and draws no detail', () => {
    draw([]);

    expect(screen.getByText('No rows.')).toBeVisible();
    expect(screen.queryByRole('button')).toBeNull();
    expect(screen.queryByRole('group')).toBeNull();
  });
});

describe('ListDetail label naming a wordingKey (Test Case 9636)', () => {
  const worded: ListDetailWidget = { ...widget, title: 'Hazards assessed', label: { key: 'hazard', wordingKey: 'hazardWording' }, badge: undefined };
  const hazards: Row[] = [
    { id: 'h1', hazard: 'extreme-heat', hazardWording: JSON.stringify({ en: 'Extreme heat', de: 'Extreme Hitze' }), advice: 'Shade the yards.' },
    { id: 'h2', hazard: 'wildfire', hazardWording: JSON.stringify({ en: 'Wildfire' }), advice: 'Clear the margins.' },
    { id: 'h3', hazard: 'drought', advice: 'Store water.' },
  ];

  afterEach(async () => {
    await act(() => i18n.changeLanguage('en'));
  });

  it('words each row and the chosen row by its words in the page language, then the English words, then the label cell', async () => {
    await act(() => i18n.changeLanguage('de'));
    draw(hazards, worded);

    expect(screen.getAllByRole('button').map((button) => button.textContent)).toEqual(['Extreme Hitze', 'Wildfire', 'drought']);
    expect(screen.getByRole('group')).toHaveAccessibleName('Extreme Hitze');
  });

  it('words each row by its label cell where the label names no wordingKey', async () => {
    await act(() => i18n.changeLanguage('de'));
    draw(hazards, { ...worded, label: { key: 'hazard' } });

    expect(screen.getAllByRole('button').map((button) => button.textContent)).toEqual(['extreme-heat', 'wildfire', 'drought']);
  });
});
