import { afterEach, describe, it, expect, vi } from 'vitest';
import { act, fireEvent, render, screen, within } from '@testing-library/react';
import { useContext } from 'react';
import type { DashboardSection, OverlayMapWidget, Widget } from '@tendril-ui/tendril';
import type { ResolveContext } from '@tendril-ui/tendril';
import { usePopUps } from './popUps';
import { BulletinMonth } from './widgets/bulletinMonth';

vi.mock('./widgets/WidgetRenderer', () => ({
  WidgetRenderer: ({ widget }: { widget: Widget }) => {
    const shown = useContext(BulletinMonth);
    const popUps = usePopUps();
    if (widget.type === 'pie')
      return <button type="button" aria-pressed={popUps?.opened === 'food-land'} onClick={() => popUps?.open('food-land', 'Food')}>Food</button>;
    return (
      <>
        <div
          data-testid={widget.type === 'overlayMap' ? 'backdrop' : 'widget'}
          data-month={shown?.month}
          data-moving={shown?.moving}
          data-overlays={shown?.page.overlays?.join(',') ?? ''}
        >
          {widget.title}
        </div>
        {shown && widget.type !== 'overlayMap' && <button type="button" onClick={() => shown.showMonth(7)}>Show July</button>}
      </>
    );
  },
}));

const { DashboardSections } = await import('./DashboardSections');

const figure = (title: string, placement?: Widget['placement']): Widget =>
  ({ type: 'kpi', title, value: { kind: 'const', value: 1 }, placement }) as Widget;

function draw(section: DashboardSection, isWide: boolean) {
  const { container } = render(
    <DashboardSections sections={[section]} context={{} as ResolveContext} isWide={isWide} whenEmpty={null} />,
  );
  const grid = container.querySelector('.grid') as HTMLElement;
  return { grid, cells: [...grid.children] as HTMLElement[] };
}

describe('the sections of a pop-up', () => {
  const chooser = { type: 'pie', title: 'Land' } as Widget;
  const sections: DashboardSection[] = [
    { widgets: [chooser] },
    { popUpFor: 'food-land', title: 'Crops', widgets: [figure('Wheat')] },
    { popUpFor: 'water-land', title: 'Storage', widgets: [figure('Cistern')] },
    { popUpFor: 'food-land', title: 'Animals', widgets: [figure('Goats')] },
  ];
  const drawPage = (drawn = sections) =>
    render(<DashboardSections sections={drawn} context={{} as ResolveContext} isWide whenEmpty="Nothing yet" />);
  const openFood = () => fireEvent.click(screen.getByRole('button', { name: 'Food' }));

  it('are not on the page until their Thing is chosen', () => {
    drawPage();

    expect(screen.queryByText('Wheat')).not.toBeInTheDocument();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('open together, in the page order, under the name of what was chosen', () => {
    drawPage();
    openFood();

    const popUp = within(screen.getByRole('dialog', { name: 'Food' }));
    expect(popUp.getAllByTestId('widget').map((widget) => widget.textContent)).toEqual(['Wheat', 'Goats']);
    expect(screen.queryByText('Cistern')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Food' })).toHaveAttribute('aria-pressed', 'true');
  });

  it('stay open while the person uses the page behind them', () => {
    drawPage();
    openFood();
    fireEvent.pointerDown(document.body);

    expect(screen.getByRole('dialog')).toBeInTheDocument();
  });

  it.each([
    ['the close button', () => fireEvent.click(screen.getByRole('button', { name: 'Close' }))],
    ['Escape', () => fireEvent.keyDown(document, { key: 'Escape' })],
  ])('close with %s', (_, close) => {
    drawPage();
    openFood();
    close();

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('open nothing for a Thing that no section names', () => {
    drawPage(sections.filter((section) => section.popUpFor !== 'food-land'));
    openFood();

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('leave a page that holds nothing else saying that it is empty', () => {
    drawPage(sections.slice(1));

    expect(screen.getByText('Nothing yet')).toBeInTheDocument();
  });
});

describe('a grid section', () => {
  const section: DashboardSection = {
    layout: 'grid',
    widgets: [figure('right', { column: 6, row: 0, width: 6, height: 2 }), figure('left', { column: 0, row: 0, width: 6, height: 3 })],
  };

  it('places each widget by its column span and row span on twelve columns', () => {
    const { grid, cells } = draw(section, true);
    expect(grid.style.gridTemplateColumns).toBe('repeat(12, minmax(0, 1fr))');
    expect(grid.style.gridAutoRows).toBe('40px');
    expect(cells[0].style.gridColumn).toBe('7 / span 6');
    expect(cells[1].style.gridRow).toBe('1 / span 3');
  });

  it('Bug 10906: scrolls inside a place that is lower than its widget, so the one below is not covered', () => {
    const { cells } = draw(section, true);
    for (const cell of cells) expect(cell).toHaveClass('overflow-auto');
  });

  it('Bug 10906: does not scroll where a widget is as high as it needs, on a narrow screen or in another layout', () => {
    const { cells } = draw(section, false);
    const { cells: single } = draw({ layout: 'single', widgets: [figure('a')] }, true);
    for (const cell of [...cells, ...single]) expect(cell).not.toHaveClass('overflow-auto');
  });

  it('stacks in reading order when the screen is narrow', () => {
    const { grid, cells } = draw(section, false);
    expect(grid.style.gridTemplateColumns).toBe('minmax(0, 1fr)');
    expect(cells[0].style.order).toBe('1');
    expect(cells[1].style.order).toBe('0');
  });
});

describe('a strip', () => {
  it('draws as many columns as it has figures, up to four', () => {
    const { grid } = draw({ widgets: [figure('a'), figure('b')] }, true);
    expect(grid.style.gridTemplateColumns).toBe('repeat(2, minmax(0, 1fr))');
  });
});

describe('a bulletin section', () => {
  const bulletin: DashboardSection = { layout: 'bulletin', widgets: [figure('Headline'), figure('Temperature'), figure('Rain')] };
  const shown = () => screen.getAllByTestId('widget').map((drawn) => drawn.textContent);

  it('draws its first widget alone and says which page of how many it is', () => {
    render(<DashboardSections sections={[bulletin]} context={{} as ResolveContext} isWide whenEmpty={null} />);

    expect(shown()).toEqual(['Headline']);
    expect(screen.getByText('Page 1 of 3')).toBeInTheDocument();
  });

  it('goes forward and back one widget at a time, in the order the section lists them', () => {
    render(<DashboardSections sections={[bulletin]} context={{} as ResolveContext} isWide whenEmpty={null} />);

    fireEvent.click(screen.getByRole('button', { name: 'Next page' }));
    fireEvent.click(screen.getByRole('button', { name: 'Next page' }));
    expect(shown()).toEqual(['Rain']);
    expect(screen.getByText('Page 3 of 3')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Previous page' }));
    expect(shown()).toEqual(['Temperature']);
  });

  it('offers no way back from the first page and no way on from the last', () => {
    render(<DashboardSections sections={[bulletin]} context={{} as ResolveContext} isWide whenEmpty={null} />);

    expect(screen.getByRole('button', { name: 'Previous page' })).toBeDisabled();
    fireEvent.click(screen.getByRole('button', { name: 'Next page' }));
    fireEvent.click(screen.getByRole('button', { name: 'Next page' }));
    expect(screen.getByRole('button', { name: 'Next page' })).toBeDisabled();
  });
});

describe('a bulletin over an overlay map', () => {
  const backdrop: OverlayMapWidget = { type: 'overlayMap', title: 'Map' };
  const drawing = (title: string, overlays: Widget['overlays']): Widget => ({ ...figure(title), overlays }) as Widget;
  const bulletin: DashboardSection = {
    layout: 'bulletin',
    backdrop,
    widgets: [drawing('Tinted', ['classTint']), drawing('Still', undefined), drawing('Disc', ['arcDisc'])],
  };
  const page = () => screen.getByTestId('widget');
  const map = () => screen.getByTestId('backdrop');
  const at = (seconds: number) => act(() => { vi.advanceTimersByTime(seconds * 1000); });
  const drawBulletin = (section: DashboardSection = bulletin) =>
    render(<DashboardSections sections={[section]} context={{} as ResolveContext} isWide whenEmpty={null} />);

  afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
  });

  it('draws the map behind each page and hands the page and the map January at first', () => {
    drawBulletin();

    expect(map()).toHaveTextContent('Map');
    expect(page()).toHaveAttribute('data-month', '1');
    expect(map()).toHaveAttribute('data-month', '1');
  });

  it('shows the month pressed on a page on the page and on the map', () => {
    drawBulletin();

    fireEvent.click(screen.getByRole('button', { name: 'Show July' }));

    expect(page()).toHaveAttribute('data-month', '7');
    expect(map()).toHaveAttribute('data-month', '7');
  });

  it('keeps the month shown when the page turns', () => {
    drawBulletin();

    fireEvent.click(screen.getByRole('button', { name: 'Show July' }));
    fireEvent.click(screen.getByRole('button', { name: 'Next page' }));

    expect(page()).toHaveTextContent('Still');
    expect(page()).toHaveAttribute('data-month', '7');
  });

  it('hands the map the drawings the page shown lists, and none for a page that lists none', () => {
    drawBulletin();

    expect(map()).toHaveAttribute('data-overlays', 'classTint');
    fireEvent.click(screen.getByRole('button', { name: 'Next page' }));
    expect(map()).toHaveAttribute('data-overlays', '');
    expect(map()).toHaveTextContent('Map');
  });

  it('plays through the months of a page that lists a drawing, rests on one that lists none, and stops after the last page', () => {
    vi.useFakeTimers();
    drawBulletin();

    fireEvent.click(screen.getByRole('button', { name: 'Play' }));
    at(1.5);
    expect(page()).toHaveAttribute('data-month', '2');
    at(1.5 * 10);
    expect(page()).toHaveTextContent('Tinted');
    expect(page()).toHaveAttribute('data-month', '12');

    at(1.5);
    expect(page()).toHaveTextContent('Still');
    expect(page()).toHaveAttribute('data-month', '1');
    at(5.9);
    expect(page()).toHaveTextContent('Still');
    at(0.1);
    expect(page()).toHaveTextContent('Disc');
    expect(page()).toHaveAttribute('data-month', '1');

    at(1.5 * 11);
    expect(page()).toHaveAttribute('data-month', '12');
    expect(screen.getByRole('button', { name: 'Pause' })).toBeInTheDocument();
    at(1.5);
    expect(screen.getByRole('button', { name: 'Play' })).toBeInTheDocument();
    expect(page()).toHaveTextContent('Disc');
    expect(page()).toHaveAttribute('data-month', '12');
  });

  it('plays from the month shown', () => {
    vi.useFakeTimers();
    drawBulletin();

    fireEvent.click(screen.getByRole('button', { name: 'Show July' }));
    fireEvent.click(screen.getByRole('button', { name: 'Play' }));
    at(1.5);

    expect(page()).toHaveAttribute('data-month', '8');
  });

  it('moves the map only while it plays, and a pause stops the stepping and the motion', () => {
    vi.useFakeTimers();
    drawBulletin();

    expect(map()).toHaveAttribute('data-moving', 'false');
    fireEvent.click(screen.getByRole('button', { name: 'Play' }));
    expect(map()).toHaveAttribute('data-moving', 'true');

    fireEvent.click(screen.getByRole('button', { name: 'Pause' }));
    at(15);
    expect(map()).toHaveAttribute('data-moving', 'false');
    expect(page()).toHaveAttribute('data-month', '1');
  });

  it('draws still pictures for a reader who asks for reduced motion, and still steps the months', () => {
    vi.stubGlobal('matchMedia', (query: string) => ({
      matches: query === '(prefers-reduced-motion: reduce)',
      media: query,
      addEventListener: () => {},
      removeEventListener: () => {},
    }));
    vi.useFakeTimers();
    drawBulletin();

    fireEvent.click(screen.getByRole('button', { name: 'Play' }));
    at(1.5);

    expect(map()).toHaveAttribute('data-moving', 'false');
    expect(page()).toHaveAttribute('data-month', '2');
  });

  it('offers no play and draws no map where the bulletin declares no backdrop', () => {
    drawBulletin({ ...bulletin, backdrop: undefined });

    expect(screen.queryByRole('button', { name: 'Play' })).not.toBeInTheDocument();
    expect(screen.queryByTestId('backdrop')).not.toBeInTheDocument();
  });
});
