import { beforeEach, describe, it, expect, vi } from 'vitest';
import { render, screen, fireEvent, within } from '@testing-library/react';
import { useContext } from 'react';
import type { Binding, BindingResult, DashboardSection, DeclaredTheme, OverlayMapWidget, Widget } from '@tendril-ui/tendril';
import { buildModelIndex, type ResolveContext } from '@tendril-ui/tendril';
import type { ModelReads } from '@tendril-ui/tendril';
import { BulletinMonth } from './widgets/bulletinMonth';

// The gallery draws the section's widgets through the one renderer every page draws them with, which is
// proven where it lives. Here a widget only has to be told apart from its neighbours.
vi.mock('./widgets/WidgetRenderer', () => ({
  WidgetRenderer: ({ widget }: { widget: Widget }) => {
    const shown = useContext(BulletinMonth);
    return (
      <>
        <div data-testid={widget.type === 'overlayMap' ? 'backdrop' : 'widget'} data-month={shown?.month}>{widget.title}</div>
        {shown && widget.type !== 'overlayMap' && <button type="button" onClick={() => shown.showMonth(7)}>Show July</button>}
      </>
    );
  },
}));

vi.mock('lucide-react/dynamic', () => ({
  iconNames: ['droplet', 'thermometer'],
  DynamicIcon: ({ name }: { name: string }) => <svg data-testid="theme-icon" data-icon={name} />,
}));

vi.mock('@tendril-ui/tendril', async (importOriginal) =>
  (await import('../../testBindingValues')).withAnsweredBindings(importOriginal));

import i18n from '../../i18n';
import { values } from '../../testBindingValues';

const { ThemedTiles } = await import('./ThemedTiles');

const asWritten = (text: string) => text;

function answered(name: string, value: BindingResult): Binding {
  const binding: Binding = { kind: 'property', thing: '$scope', property: name };
  values.set(JSON.stringify(binding), value);
  return binding;
}

function verdict(state: string, holds: boolean): Binding {
  const binding: Binding = { kind: 'verdict', states: [{ state, reads: 'Data found' }] };
  values.set(JSON.stringify(binding), holds ? [{ state, reads: 'Data found' }] : []);
  return binding;
}

beforeEach(async () => {
  values.clear();
  await i18n.changeLanguage('en');
});

const themes: DeclaredTheme[] = [
  { id: 'theme-water', name: 'Water', colour: '#3B7DE0', icon: 'droplet', order: 2 },
  { id: 'theme-temperature', name: 'Temperature', colour: '#F0A840', icon: 'thermometer', order: 1 },
  { id: 'theme-sun', name: 'Sun', colour: '#FFF0C0', icon: 'sun', order: 4 },
];

const sections: DashboardSection[] = [
  { title: 'Rain', theme: 'theme-water', widgets: [] },
  {
    title: 'Temperature',
    theme: 'theme-temperature',
    widgets: [
      { type: 'kpi', title: 'Thermal comfort', value: { kind: 'const', value: 0.276 }, format: 'percent1' },
      { type: 'kpi', title: 'Hot days', value: { kind: 'const', value: 38.6 }, format: 'decimal1', unit: 'days' },
      { type: 'verdict', title: 'Monthly range', rows: [] },
      { type: 'table', title: 'Degree days', columns: [], rows: { kind: 'const', value: 0 } },
    ],
  },
  { title: 'Sunshine', theme: 'theme-sun', widgets: [{ type: 'verdict', title: 'Sunshine hours', rows: [] }] },
  { title: 'Rock', theme: 'theme-terrain', widgets: [{ type: 'verdict', title: 'Slope', rows: [] }] },
];

const context: ResolveContext = {
  index: buildModelIndex([], []),
  scopeId: null,
  reads: {} as ModelReads,
};

function draw() {
  render(<ThemedTiles sections={sections} themes={themes} wording={{}} context={context} translate={asWritten} />);
}

describe('a tile\'s name', () => {
  const untitled: DashboardSection[] = [
    { theme: 'theme-water', widgets: [{ type: 'verdict', title: 'Rain', rows: [] }] },
    { theme: 'theme-sun', widgets: [{ type: 'verdict', title: 'Sunshine hours', rows: [] }] },
    { title: 'Warmth', theme: 'theme-temperature', widgets: [{ type: 'verdict', title: 'Range', rows: [] }] },
  ];
  const wording = {
    Water: { en: 'Precipitation and humidity', de: 'Niederschlag und Feuchte' },
    Temperature: { en: 'Temperature and comfort' },
  };

  it('is the theme\'s words in the page language, then the section\'s own title, then the theme\'s name', () => {
    render(<ThemedTiles sections={untitled} themes={themes} wording={wording} context={context} translate={asWritten} />);

    expect(screen.getAllByRole('button').map((card) => card.getAttribute('aria-label')))
      .toEqual(['Warmth', 'Precipitation and humidity', 'Sun']);
  });

  it('heads the gallery the tile opens with the same name', () => {
    render(<ThemedTiles sections={untitled} themes={themes} wording={wording} context={context} translate={asWritten} />);

    fireEvent.click(screen.getByRole('button', { name: 'Precipitation and humidity' }));

    expect(screen.getByRole('heading', { name: 'Precipitation and humidity' })).toBeInTheDocument();
  });
});

describe('the themed cards', () => {
  it('draws one card per themed section, in the order the themes declare, faced in each theme colour', () => {
    draw();

    const cards = screen.getAllByLabelText(/^(Temperature|Rain|Sunshine|Rock)$/);
    expect(cards.map((card) => card.getAttribute('aria-label'))).toEqual([
      'Temperature', 'Rain', 'Sunshine', 'Rock',
    ]);
    expect(cards[0]).toHaveStyle({ backgroundColor: '#F0A840' });
  });

  it('draws the icon its theme names, and none where the icon set has no such name or the theme is not declared', () => {
    draw();

    expect(within(screen.getByRole('button', { name: 'Temperature' })).getByTestId('theme-icon')).toHaveAttribute('data-icon', 'thermometer');
    expect(within(screen.getByRole('group', { name: 'Rain' })).getByTestId('theme-icon')).toHaveAttribute('data-icon', 'droplet');
    expect(within(screen.getByRole('button', { name: 'Sunshine' })).queryByTestId('theme-icon')).toBeNull();
    expect(within(screen.getByRole('button', { name: 'Rock' })).queryByTestId('theme-icon')).toBeNull();
  });

  it('shows no summary of the section\'s figures while a card is hovered or focused', () => {
    draw();
    const card = screen.getByRole('button', { name: 'Temperature' });

    fireEvent.mouseEnter(card);
    fireEvent.focus(card);

    expect(screen.queryByText('Thermal comfort')).toBeNull();
    expect(screen.queryByText('Summary')).toBeNull();
  });

  it('reads "not assessed" on a themed section with no card and no widgets, and is not a button', () => {
    draw();

    expect(within(screen.getByRole('group', { name: 'Rain' })).getByText('Not assessed')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Rain' })).toBeNull();
  });

  it('does not read "not assessed" on a section with widgets that declares no card', () => {
    draw();

    expect(within(screen.getByRole('button', { name: 'Temperature' })).queryByText('Not assessed')).toBeNull();
  });

  it('opens every widget of the section on click, figures among them, one full width, and finds its way back', () => {
    draw();

    fireEvent.click(screen.getByRole('button', { name: 'Temperature' }));
    expect(screen.getAllByTestId('widget').map((widget) => widget.textContent)).toEqual([
      'Thermal comfort', 'Hot days', 'Monthly range', 'Degree days',
    ]);

    fireEvent.click(screen.getByRole('button', { name: 'Open Degree days' }));
    expect(screen.getAllByTestId('widget').map((widget) => widget.textContent)).toEqual(['Degree days']);

    fireEvent.click(screen.getByRole('button', { name: 'All Temperature charts' }));
    expect(screen.getAllByTestId('widget')).toHaveLength(4);

    fireEvent.click(screen.getByRole('button', { name: 'Back to the topics' }));
    expect(screen.queryByTestId('widget')).toBeNull();
    expect(screen.getByRole('button', { name: 'Temperature' })).toBeInTheDocument();
  });

  it('still draws a section naming a theme the model does not declare, on a neutral face', () => {
    draw();
    const card = screen.getByRole('button', { name: 'Rock' });

    expect(card).not.toHaveStyle({ backgroundColor: '#F0A840' });
    fireEvent.click(card);
    expect(screen.getByTestId('widget')).toHaveTextContent('Slope');
  });

  it('draws nothing where no section names a theme', () => {
    const { container } = render(
      <ThemedTiles sections={[{ title: 'Balances', widgets: [] }]} themes={themes} wording={{}} context={context} translate={asWritten} />,
    );

    expect(container).toBeEmptyDOMElement();
  });
});

describe('a bulletin section opened as a topic', () => {
  const page = (title: string): Widget => ({ type: 'kpi', title, value: { kind: 'const', value: 1 } }) as Widget;
  const climate: DashboardSection = {
    title: 'Climate',
    theme: 'theme-temperature',
    layout: 'bulletin',
    widgets: [page('Rain by month'), page('Heat by month'), page('Warnings')],
  };
  const drawn = () => screen.getAllByTestId('widget').map((widget) => widget.textContent);
  const open = (section: DashboardSection) => {
    render(<ThemedTiles sections={[section]} themes={themes} wording={{}} context={context} translate={asWritten} />);
    fireEvent.click(screen.getByRole('button', { name: 'Climate' }));
  };

  it('shows one widget at a time under the topic heading, says which page of how many it is, and turns the pages', () => {
    open(climate);

    expect(drawn()).toEqual(['Rain by month']);
    expect(screen.getByText('Page 1 of 3')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: /^Climate/ })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Back to the topics' })).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Next page' }));
    expect(drawn()).toEqual(['Heat by month']);
    expect(screen.getByText('Page 2 of 3')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Previous page' }));
    expect(drawn()).toEqual(['Rain by month']);
  });

  it('draws the map the section declares behind its pages, and the month chosen holds when the page turns', () => {
    const backdrop: OverlayMapWidget = { type: 'overlayMap', title: 'Map' };
    open({ ...climate, backdrop });

    expect(screen.getByTestId('backdrop')).toHaveTextContent('Map');
    fireEvent.click(screen.getByRole('button', { name: 'Show July' }));
    fireEvent.click(screen.getByRole('button', { name: 'Next page' }));

    expect(screen.getByTestId('widget')).toHaveTextContent('Heat by month');
    expect(screen.getByTestId('widget')).toHaveAttribute('data-month', '7');
    expect(screen.getByTestId('backdrop')).toHaveAttribute('data-month', '7');
  });

  it('opens a section of any other layout with every widget at once and no page turns', () => {
    open({ ...climate, layout: 'grid' });

    expect(drawn()).toEqual(['Rain by month', 'Heat by month', 'Warnings']);
    expect(screen.queryByText(/^Page \d+ of \d+$/)).toBeNull();
    expect(screen.queryByRole('button', { name: 'Next page' })).toBeNull();
  });
});

describe('a card the section declares', () => {
  const german: Record<string, string> = {
    '°C': 'Grad Celsius',
    'Yearly peak {peak} °C': 'Jährlicher Höchstwert {peak} °C',
  };

  function carded(): DashboardSection[] {
    return [
      {
        theme: 'theme-sun',
        widgets: [{ type: 'verdict', title: 'Sunshine hours', rows: [] }],
        card: {
          reading: answered('sunshineHours', null),
          format: 'integer',
          unit: 'hours of sunshine',
          detail: { wordingKey: 'Longest day {longest} hours', figures: [{ key: 'longest', value: answered('longestDay', 13.7), format: 'decimal1' }] },
          tick: verdict('SunDataFound', true),
        },
      },
      {
        theme: 'theme-temperature',
        widgets: [{ type: 'verdict', title: 'Monthly range', rows: [] }],
        card: {
          reading: answered('meanTemperature', 21.44),
          format: 'decimal1',
          unit: '°C',
          detail: { wordingKey: 'Yearly peak {peak} °C', figures: [{ key: 'peak', value: answered('yearlyPeak', 44.06), format: 'decimal1' }] },
          tick: verdict('TemperatureDataFound', true),
        },
      },
      {
        theme: 'theme-water',
        widgets: [],
        card: {
          reading: answered('rain', 97.2),
          format: 'integer',
          unit: 'mm per year',
          detail: {
            wordingKey: 'Humidity {humidity} % at {height} m',
            figures: [
              { key: 'humidity', value: answered('humidity', 61), format: 'integer' },
              { key: 'height', value: answered('height', null), format: 'integer' },
            ],
          },
          secondDetail: { wordingKey: '{working} gauges working', figures: [{ key: 'working', value: answered('workingGauges', 3), format: 'integer' }] },
          tick: verdict('WaterDataFound', false),
        },
      },
    ];
  }

  function drawCards(translate: (text: string) => string = asWritten) {
    render(
      <ThemedTiles
        sections={carded()}
        themes={themes}
        wording={{}}
        context={context}
        translate={translate}
        facts={(layout) => <p data-testid="facts">{layout}</p>}
      />,
    );
  }

  describe('opened', () => {
    const escape = () => fireEvent.keyDown(window, { key: 'Escape' });

    it('is headed by the topic\'s words and the card\'s reading with its unit', () => {
      drawCards();

      fireEvent.click(screen.getByRole('button', { name: 'Temperature' }));

      expect(screen.getByRole('heading')).toHaveTextContent(/^Temperature\s*21\.4 °C$/);
    });

    it('is headed by the topic\'s words and "not assessed" where the card reads so', () => {
      drawCards();

      fireEvent.click(screen.getByRole('button', { name: 'Sun' }));

      expect(screen.getByRole('heading')).toHaveTextContent(/^Sun\s*Not assessed$/);
    });

    it('keeps the heading on a chart opened full width', () => {
      drawCards();

      fireEvent.click(screen.getByRole('button', { name: 'Temperature' }));
      fireEvent.click(screen.getByRole('button', { name: 'Open Monthly range' }));

      expect(screen.getByRole('heading')).toHaveTextContent(/^Temperature\s*21\.4 °C$/);
    });

    it('steps back on Escape from a chart to its topic, from the topic to the cards, and no further', () => {
      drawCards();
      fireEvent.click(screen.getByRole('button', { name: 'Temperature' }));
      fireEvent.click(screen.getByRole('button', { name: 'Open Monthly range' }));

      escape();
      expect(screen.getByRole('button', { name: 'Open Monthly range' })).toBeInTheDocument();

      escape();
      expect(screen.queryByTestId('widget')).toBeNull();
      expect(screen.getByRole('list')).toBeInTheDocument();

      escape();
      expect(screen.getByRole('button', { name: 'Temperature' })).toBeInTheDocument();
    });

    it('leaves Escape to a panel inside a chart that has already taken it', () => {
      drawCards();
      fireEvent.click(screen.getByRole('button', { name: 'Temperature' }));
      const taken = (event: Event) => event.preventDefault();
      document.addEventListener('keydown', taken);

      fireEvent.keyDown(document.body, { key: 'Escape' });
      document.removeEventListener('keydown', taken);

      expect(screen.getByTestId('widget')).toBeInTheDocument();
    });

    it('steps back on no other key', () => {
      drawCards();
      fireEvent.click(screen.getByRole('button', { name: 'Temperature' }));

      fireEvent.keyDown(window, { key: 'Enter' });

      expect(screen.getByTestId('widget')).toBeInTheDocument();
    });

    it('offers the way back to the topic by its name from a chart, and the way back to the cards from both', () => {
      drawCards();
      fireEvent.click(screen.getByRole('button', { name: 'Temperature' }));
      expect(screen.queryByRole('button', { name: 'All Temperature charts' })).toBeNull();

      fireEvent.click(screen.getByRole('button', { name: 'Open Monthly range' }));
      fireEvent.click(screen.getByRole('button', { name: 'All Temperature charts' }));
      expect(screen.getByRole('button', { name: 'Open Monthly range' })).toBeInTheDocument();

      fireEvent.click(screen.getByRole('button', { name: 'Open Monthly range' }));
      fireEvent.click(screen.getByRole('button', { name: 'Back to the topics' }));
      expect(screen.getByRole('list')).toBeInTheDocument();
    });

    it('words the way back to the topic in the page language chosen', async () => {
      await i18n.changeLanguage('de');
      drawCards();
      fireEvent.click(screen.getByRole('button', { name: 'Temperature' }));
      fireEvent.click(screen.getByRole('button', { name: 'Monthly range öffnen' }));

      expect(screen.getByRole('button', { name: 'Alle Diagramme zu Temperature' })).toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'Zurück zu den Themen' })).toBeInTheDocument();
    });

    it('draws the facts as a row over the cards and over an opened topic, and as a list beside an opened chart', () => {
      drawCards();
      expect(screen.getByTestId('facts')).toHaveTextContent('row');

      fireEvent.click(screen.getByRole('button', { name: 'Temperature' }));
      expect(screen.getByTestId('facts')).toHaveTextContent('row');

      fireEvent.click(screen.getByRole('button', { name: 'Open Monthly range' }));
      expect(screen.getByTestId('facts')).toHaveTextContent('list');
    });
  });

  it('shows the topic\'s words, its reading in its format with its unit, and its detail line', () => {
    drawCards();
    const card = within(screen.getByRole('button', { name: 'Temperature' }));

    expect(card.getByText('Temperature')).toBeInTheDocument();
    expect(card.getByText('21.4')).toBeInTheDocument();
    expect(card.getByText('°C')).toBeInTheDocument();
    expect(card.getByText('Yearly peak 44.1 °C')).toBeInTheDocument();
  });

  it('Bug 10895: lets the unit of a card keep its own direction', () => {
    drawCards();

    expect(within(screen.getByRole('button', { name: 'Temperature' })).getByText('°C').tagName).toBe('BDI');
  });

  it('reads "not assessed" with no number, unit or detail line where the reading has no answer', () => {
    drawCards();
    const card = within(screen.getByRole('button', { name: 'Sun' }));

    expect(card.getByText('Not assessed')).toBeInTheDocument();
    expect(card.queryByText('hours of sunshine')).toBeNull();
    expect(card.queryByText(/Longest day/)).toBeNull();
  });

  function drawSunWaiting(holds: boolean) {
    const sections = carded().map((section) =>
      section.theme === 'theme-sun' ? { ...section, card: { ...section.card, waiting: verdict('SunBeingWorkedOut', holds) } } : section);
    render(
      <ThemedTiles
        sections={sections}
        themes={themes}
        wording={{}}
        context={context}
        translate={asWritten}
        facts={(layout) => <p data-testid="facts">{layout}</p>}
      />,
    );
  }

  it('reads "waiting for its reading" while the state it waits on holds and the reading has no answer', () => {
    drawSunWaiting(true);
    const card = within(screen.getByRole('button', { name: 'Sun' }));

    expect(card.getByText('Waiting for its reading')).toBeInTheDocument();
    expect(card.queryByText('Not assessed')).toBeNull();
  });

  it('reads "not assessed" once the state it waits on no longer holds and the reading still has no answer', () => {
    drawSunWaiting(false);
    const card = within(screen.getByRole('button', { name: 'Sun' }));

    expect(card.getByText('Not assessed')).toBeInTheDocument();
    expect(card.queryByText('Waiting for its reading')).toBeNull();
  });

  it('leaves the detail line out whole where one of its figures has no answer', () => {
    drawCards();
    const card = within(screen.getByRole('group', { name: 'Water' }));

    expect(card.getByText('97')).toBeInTheDocument();
    expect(card.getByText('mm per year')).toBeInTheDocument();
    expect(card.queryByText(/Humidity/)).toBeNull();
  });

  it('shows the second detail line where the first is left out', () => {
    drawCards();
    const card = within(screen.getByRole('group', { name: 'Water' }));

    expect(card.getByText('3 gauges working')).toBeInTheDocument();
  });

  it('words the detail line and the unit in the page language chosen', async () => {
    await i18n.changeLanguage('de');
    drawCards((text) => german[text] ?? text);
    const card = within(screen.getByRole('button', { name: 'Temperature' }));

    expect(card.getByText('Jährlicher Höchstwert 44,1 °C')).toBeInTheDocument();
    expect(card.getByText('21,4')).toBeInTheDocument();
    expect(card.getByText('Grad Celsius')).toBeInTheDocument();
  });

  it('is ticked in the verdict\'s words when its verdict holds, with or without a reading', () => {
    drawCards();

    expect(within(screen.getByRole('button', { name: 'Temperature' })).getByRole('img', { name: 'Data found' })).toBeInTheDocument();
    expect(within(screen.getByRole('button', { name: 'Sun' })).getByRole('img', { name: 'Data found' })).toBeInTheDocument();
    expect(within(screen.getByRole('group', { name: 'Water' })).queryByRole('img')).toBeNull();
  });

  it('is a button that opens its topic over widgets, and no button over none', () => {
    drawCards();

    expect(screen.queryByRole('button', { name: 'Water' })).toBeNull();
    expect(screen.getByRole('group', { name: 'Water' })).not.toHaveAttribute('tabindex');

    fireEvent.click(screen.getByRole('button', { name: 'Temperature' }));
    expect(screen.getByTestId('widget')).toHaveTextContent('Monthly range');
  });

  describe('the strip under the cards', () => {
    function entries() {
      return within(screen.getByRole('list')).getAllByRole('listitem');
    }

    it('holds one entry per topic in the themes\' order: a dot in its colour, its words and its reading', () => {
      drawCards();

      expect(entries().map((entry) => entry.textContent)).toEqual([
        'Temperature21.4 °C', 'Water97 mm per year', 'SunNot assessed',
      ]);
      expect(entries()[0].firstElementChild).toHaveStyle({ backgroundColor: '#F0A840' });
      expect(entries()[1].firstElementChild).toHaveStyle({ backgroundColor: '#3B7DE0' });
    });

    it('is hidden while a topic or one of its widgets is open, and returns with the cards', () => {
      drawCards();

      fireEvent.click(screen.getByRole('button', { name: 'Temperature' }));
      expect(screen.queryByRole('list')).toBeNull();

      fireEvent.click(screen.getByRole('button', { name: 'Open Monthly range' }));
      expect(screen.queryByRole('list')).toBeNull();

      fireEvent.click(screen.getByRole('button', { name: 'All Temperature charts' }));
      fireEvent.click(screen.getByRole('button', { name: 'Back to the topics' }));
      expect(entries()).toHaveLength(3);
    });
  });
});

describe('the kinds of chart an opened topic offers as tiles', () => {
  const kinds = ['lineSeries', 'columns', 'rangeBar', 'boxPlot', 'heatmap', 'stackedShares', 'divergingBar', 'densityGrid', 'depthProfile'];

  it.each(kinds)('offers a %s as one tile named by its title', (kind) => {
    const charted = [{ theme: 'theme-water', widgets: [{ type: kind, title: 'A chart' } as unknown as Widget] }];
    render(<ThemedTiles sections={charted} themes={themes} wording={{}} context={context} translate={asWritten} />);

    fireEvent.click(screen.getByRole('button', { name: 'Water' }));

    expect(screen.getByRole('button', { name: 'A chart' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Open A chart' })).toBeNull();
  });
});
