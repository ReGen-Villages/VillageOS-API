import { describe, it, expect, beforeEach, afterEach, vi } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import type { VosThing, VosRelationship } from '@tendril-ui/tendril';

vi.mock('../../hooks/useAuthentication', () => ({
  useAuthentication: () => ({ modelName: 'test-model', logout: vi.fn(), switchModel: vi.fn() }),
}));
vi.mock('../../hooks/useSse', async (importOriginal) => {
  const stream = { connection: 'live', on: () => () => {} };
  return { ...(await importOriginal<typeof import('../../hooks/useSse')>()), useSse: () => stream };
});

import i18n from '../../i18n';
import { useModelStore } from '../../stores/modelStore';
import { PAGE_ROLE_ID } from '@tendril-ui/tendril';
import { usePlatformPagesStore } from '../../stores/platformPagesStore';
import { Sidebar } from './Sidebar';
import { stubScreenWidth } from '../../testScreenWidth';

interface PublishedDashboard {
  name: string;
  specification: Record<string, unknown>;
}

function publish(dashboards: PublishedDashboard[]) {
  const things: VosThing[] = [
    { Id: 'is', Name: 'is', Properties: {} },
    { Id: 'binds', Name: 'binds', Properties: {} },
    { Id: PAGE_ROLE_ID, Name: 'Page', Properties: {} },
    { Id: 'arch-dash', Name: 'Dashboard', Properties: {}, IsArchetype: true },
    ...dashboards.map((d, i) => ({ Id: `dash-${i}`, Name: d.name, Properties: { specification: JSON.stringify(d.specification) } })),
  ];
  const relationships: VosRelationship[] = [
    { Id: 'page-binds', Name: '', SubjectId: PAGE_ROLE_ID, PredicateId: 'binds', TargetId: 'arch-dash', Properties: {} },
    ...dashboards.map((_, i) => ({
      Id: `dash-${i}-is`,
      Name: `dash-${i} is Dashboard`,
      SubjectId: `dash-${i}`,
      PredicateId: 'is',
      TargetId: 'arch-dash',
      Properties: {},
    })),
  ];
  useModelStore.setState({ things, relationships, loaded: true });
}

function entryLabels(): string[] {
  return screen.getAllByRole('link').map((link) => link.textContent ?? '');
}

function hrefOf(label: string): string | null {
  return screen.getByRole('link', { name: label }).getAttribute('href');
}

describe('Sidebar', () => {
  beforeEach(async () => {
    useModelStore.setState({ things: [], relationships: [], loaded: true });
    usePlatformPagesStore.setState({ pages: [], loadedFor: null });
    await i18n.changeLanguage('en');
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  function renderSidebar() {
    render(
      <MemoryRouter>
        <Sidebar />
      </MemoryRouter>,
    );
  }

  it('keeps the built-in operations entry while the model publishes no dashboard', () => {
    renderSidebar();

    expect(entryLabels()).toContain('Operations');
    expect(hrefOf('Operations')).toBe('/operations');
  });

  it('lists one entry per published dashboard in place of the built-in one', () => {
    publish([
      { name: 'Springs', specification: { title: 'Springs', icon: 'droplet', sections: [] } },
      { name: 'Arrays', specification: { title: 'Arrays', icon: 'grid-3x3', sections: [] } },
    ]);
    renderSidebar();

    const labels = entryLabels();
    expect(labels).toContain('Arrays');
    expect(labels).toContain('Springs');
    expect(labels).not.toContain('Operations');
  });

  it('lists a page the platform declares before the model’s own, with an address of its own', () => {
    usePlatformPagesStore.setState({
      pages: [{ id: 'declared:accounts', name: 'Accounts', routeKey: 'accounts', specification: { title: 'Accounts', icon: 'users', sections: [] } }],
    });
    publish([{ name: 'Arrays', specification: { title: 'Arrays', sections: [] } }]);
    renderSidebar();

    const labels = entryLabels();
    expect(labels.indexOf('Accounts')).toBeLessThan(labels.indexOf('Arrays'));
    expect(hrefOf('Accounts')).toBe('/operations/accounts');
    expect(labels).not.toContain('Operations');
  });

  it('gives each entry an address of its own', () => {
    publish([{ name: 'Site catchments', specification: { title: 'Catchments', sections: [] } }]);
    renderSidebar();

    expect(hrefOf('Catchments')).toBe('/operations/site-catchments');
  });

  it('labels an entry with the dashboard title in the active language', async () => {
    publish([
      { name: 'Springs', specification: { title: 'Springs', sections: [], translations: { nl: { Springs: 'Bronnen' } } } },
    ]);
    await i18n.changeLanguage('nl');
    renderSidebar();

    expect(entryLabels()).toContain('Bronnen');
  });

  it('still lists a dashboard whose specification names no icon', () => {
    publish([{ name: 'Reservoirs', specification: { title: 'Reservoirs', sections: [] } }]);
    renderSidebar();

    expect(entryLabels()).toContain('Reservoirs');
  });

  it('still lists a dashboard naming an icon the set does not have', () => {
    publish([{ name: 'Reservoirs', specification: { title: 'Reservoirs', icon: 'not-an-icon-name', sections: [] } }]);
    renderSidebar();

    expect(entryLabels()).toContain('Reservoirs');
  });
  describe('on a screen narrower than a tablet', () => {
    beforeEach(() => {
      stubScreenWidth(false);
    });

    afterEach(() => {
      vi.unstubAllGlobals();
    });

    it('starts collapsed to its icons, so the page keeps the width', () => {
      renderSidebar();

      expect(screen.getByRole('button', { name: 'Expand sidebar' })).toBeInTheDocument();
      expect(screen.queryByText('Graph')).not.toBeInTheDocument();
    });

    it('lies over the page when opened, rather than squeezing it', () => {
      renderSidebar();
      fireEvent.click(screen.getByRole('button', { name: 'Expand sidebar' }));

      expect(screen.getByRole('complementary')).toHaveClass('fixed');
    });

    it('collapses again once a page is chosen from it', () => {
      renderSidebar();
      fireEvent.click(screen.getByRole('button', { name: 'Expand sidebar' }));
      fireEvent.click(screen.getByRole('link', { name: 'Graph' }));

      expect(screen.getByRole('button', { name: 'Expand sidebar' })).toBeInTheDocument();
    });
  });

  it('starts open on a screen as wide as a tablet', () => {
    renderSidebar();

    expect(screen.getByRole('button', { name: 'Collapse sidebar' })).toBeInTheDocument();
    expect(screen.getByRole('complementary')).not.toHaveClass('fixed');
  });

  it('collapses when the window is narrowed below a tablet, and opens again when widened', () => {
    const { resize } = stubScreenWidth(true);
    renderSidebar();

    resize(false);
    expect(screen.getByRole('button', { name: 'Expand sidebar' })).toBeInTheDocument();

    resize(true);
    expect(screen.getByRole('button', { name: 'Collapse sidebar' })).toBeInTheDocument();
  });
});
