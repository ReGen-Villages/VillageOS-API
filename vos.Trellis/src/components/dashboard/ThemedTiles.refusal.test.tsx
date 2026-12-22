import { beforeEach, describe, expect, it } from 'vitest';
import { fireEvent, render, screen, within } from '@testing-library/react';
import type { DashboardSection, ModelReads, ResolveContext, VosThing } from '@tendril-ui/tendril';
import { buildModelIndex } from '@tendril-ui/tendril';

import i18n from '../../i18n';
import { ThemedTiles } from './ThemedTiles';

const sections: DashboardSection[] = [
  {
    theme: 'theme-water',
    widgets: [
      {
        type: 'columns',
        title: 'Monthly precipitation',
        unit: 'mm',
        format: 'integer',
        series: [{
          label: 'Precipitation',
          value: {
            kind: 'history',
            property: 'precipitationMillimetres',
            calendarYears: 1,
            minimumDaysPerYear: 365,
            steps: [{ fold: 'monthOfYear', function: 'Sum' }],
          },
        }],
      },
    ],
  },
];

const refusing = (words: string): ResolveContext => ({
  index: buildModelIndex([{ Id: 'site-1', Name: 'North site', IsArchetype: false, Properties: { utcOffsetSeconds: 0 } } as unknown as VosThing], []),
  scopeId: 'site-1',
  reads: { reduce: () => Promise.reject(new Error(words)) } as unknown as ModelReads,
});

beforeEach(async () => {
  await i18n.changeLanguage('en');
});

describe('a chart tile whose question the platform refuses', () => {
  it('fails through the resolver and shows the refusal in the service\'s words', async () => {
    const words = '429: the request budget is spent';
    render(
      <ThemedTiles
        sections={sections}
        themes={[{ id: 'theme-water', name: 'Water', colour: '#3B7DE0', icon: 'droplet', order: 1 }]}
        wording={{}}
        context={refusing(words)}
        translate={(text) => text}
      />,
    );
    fireEvent.click(screen.getByRole('button', { name: 'Water' }));
    const tile = screen.getByRole('button', { name: 'Monthly precipitation' });

    expect(await within(tile).findByText(words)).toBeVisible();
    expect(within(tile).getByText('Press to ask again.')).toBeVisible();
    expect(within(tile).queryByText('Waiting for its figures…')).toBeNull();
  });
});
