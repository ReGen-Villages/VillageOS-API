import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, within } from '@testing-library/react';
import i18n from '../i18n';
import { LayerDrawer } from './LayerDrawer';
import type { KindFeatures, LayerKind, ThemeKinds } from './layerKindsAndFeatures';

const SPRING: LayerKind = { id: 'spring', name: 'spring', colour: null, themes: ['Water'] };
const RESERVOIR: LayerKind = { id: 'reservoir', name: 'reservoir', colour: null, themes: ['Water', 'Terrain'] };
const THEMES: ThemeKinds[] = [
  { theme: 'Water', kinds: [SPRING, RESERVOIR] },
  { theme: 'Terrain', kinds: [RESERVOIR] },
];
const FEATURES: KindFeatures[] = [
  {
    kind: 'reservoir',
    features: [
      {
        id: 'a',
        name: 'North reservoir',
        kind: 'reservoir',
        geometry: null,
        figures: [
          { key: 'shareOfSitePercent', label: 'Share of the site', unit: '%', value: 12.5 },
          { key: 'crossesBorder', label: 'Crosses the border', unit: null, value: true },
        ],
      },
      { id: 'b', name: 'South reservoir', kind: 'reservoir', geometry: null, figures: [] },
    ],
  },
];

const onKindShown = vi.fn();
const onKindHovered = vi.fn();

function draw(hiddenKinds: ReadonlySet<string> = new Set(), features: KindFeatures[] = FEATURES) {
  render(
    <LayerDrawer
      title="Location"
      subtitle="Where the site is, and what each map layer shows there"
      themes={THEMES}
      features={features}
      hiddenKinds={hiddenKinds}
      onKindShown={onKindShown}
      onKindHovered={onKindHovered}
      kindLabel={(kind) => `${kind[0].toUpperCase()}${kind.slice(1)}`}
    />,
  );
}

beforeEach(async () => {
  vi.clearAllMocks();
  await i18n.changeLanguage('en');
});

describe('the drawer beside the map', () => {
  it("explains the step with the page's own title and subtitle", () => {
    draw();
    expect(screen.getByRole('tab', { name: 'Explain' })).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByText('Where the site is, and what each map layer shows there')).toBeInTheDocument();
  });

  it('lists each kind once under each theme it is shown under, and hides a kind when it is unticked', () => {
    draw(new Set(['spring']));
    fireEvent.click(screen.getByRole('tab', { name: 'Layers' }));

    const water = screen.getByRole('group', { name: 'Water' });
    const terrain = screen.getByRole('group', { name: 'Terrain' });
    expect(within(water).getAllByRole('checkbox').map((box) => box.getAttribute('aria-label'))).toEqual(['Spring', 'Reservoir']);
    expect(within(terrain).getAllByRole('checkbox').map((box) => box.getAttribute('aria-label'))).toEqual(['Reservoir']);
    expect(within(water).getByRole('checkbox', { name: 'Spring' })).not.toBeChecked();

    fireEvent.click(within(terrain).getByRole('checkbox', { name: 'Reservoir' }));
    expect(onKindShown).toHaveBeenCalledWith('reservoir', false);
  });

  it("highlights a kind's shapes while its row is hovered", () => {
    draw();
    fireEvent.click(screen.getByRole('tab', { name: 'Layers' }));
    const row = within(screen.getByRole('group', { name: 'Terrain' })).getByText('Reservoir');

    fireEvent.mouseEnter(row);
    expect(onKindHovered).toHaveBeenLastCalledWith('reservoir');
    fireEvent.mouseLeave(row);
    expect(onKindHovered).toHaveBeenLastCalledWith(null);
  });

  it('shows each feature under its kind with its own figures, nothing added up, and "not yet" where none is written', () => {
    draw();
    fireEvent.click(screen.getByRole('tab', { name: 'Numbers' }));

    const kind = screen.getByRole('region', { name: 'Reservoir' });
    const north = within(kind).getByRole('listitem', { name: 'North reservoir' });
    expect(within(north).getByText('Share of the site')).toBeInTheDocument();
    expect(within(north).getByText('12.5 %')).toBeInTheDocument();
    expect(within(north).getByText('Yes')).toBeInTheDocument();
    expect(within(within(kind).getByRole('listitem', { name: 'South reservoir' })).getByText('not yet')).toBeInTheDocument();
  });

  it('says no data layer has been added yet when there is no feature to show', () => {
    draw(new Set(), []);
    fireEvent.click(screen.getByRole('tab', { name: 'Numbers' }));

    expect(screen.getByText('No data layer has been added yet. Add one to see its features here.')).toBeInTheDocument();
  });

  it('folds away and opens again', () => {
    draw();
    fireEvent.click(screen.getByRole('button', { name: 'Hide details' }));
    expect(screen.queryByRole('tablist')).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Show details' }));
    expect(screen.getByRole('tablist')).toBeInTheDocument();
  });
});
