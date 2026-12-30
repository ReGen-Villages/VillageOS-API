import { describe, expect, it, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import type { Binding, DepthProfileWidget, ResolveContext, ShareBoxesWidget, VosRelationship, VosThing, Widget } from '@tendril-ui/tendril';
import { buildModelIndex, readWidget, resolveBinding } from '@tendril-ui/tendril';
import { values } from '../../../testBindingValues';

vi.mock('@tendril-ui/tendril', async (importOriginal) =>
  (await import('../../../testBindingValues')).withAnsweredBindings(importOriginal));

const { DepthProfile } = await import('./DepthProfile');
const { ShareBoxes } = await import('./ShareBoxes');

const thing = (Id: string, Properties: Record<string, unknown> = {}, IsArchetype = false): VosThing =>
  ({ Id, Name: Id, IsArchetype, Properties }) as VosThing;

function contextOf(kind: string, members: VosThing[]): ResolveContext {
  const relationships = members.map(({ Id }): VosRelationship =>
    ({ Id: `${Id}-is-${kind}`, Name: '', SubjectId: Id, PredicateId: 'is', TargetId: kind, Properties: {} }));
  return { index: buildModelIndex([thing('is'), thing(kind, {}, true), ...members], relationships), scopeId: null, language: 'en' } as ResolveContext;
}

type Series = { label: string; unit?: string; figures: { label?: string; worded: string }[] };

async function seriesRead(widget: Widget & { rows: Binding }, context: ResolveContext): Promise<Series[]> {
  values.set(JSON.stringify(widget.rows), await resolveBinding(widget.rows, context));
  return (await readWidget(widget, context) as unknown as { series: Series[] }).series;
}

const withUnit = (worded: string, unit: string | undefined) => (worded === '—' || !unit ? worded : `${worded} ${unit}`);

describe('a chart read out for a reader with no screen', () => {
  it('gives share boxes in the order, by the names and with the figures the page draws', async () => {
    const widget: ShareBoxesWidget = {
      type: 'shareBoxes', rows: { kind: 'thingList', archetype: 'Crop' }, property: 'share', labelKey: 'name', colourKey: 'colour', orderKey: 'order',
      amountKey: 'hectares', format: 'decimal1', unit: 'ha',
    };
    const context = contextOf('Crop', [
      thing('Unplaced', { share: 5, hectares: 2.5 }), thing('Meadow', { order: 2, share: 53.8, hectares: 26.9 }),
      thing('Orchard', { order: 1, share: 34.2, hectares: 17.1 }), thing('Fallow', { order: 2, share: null, hectares: 0.4 }),
    ]);

    const [shares, amounts] = await seriesRead(widget, context);
    render(<ShareBoxes widget={widget} context={context} />);

    const boxes = screen.getAllByRole('group');
    expect(boxes.map((box) => box.getAttribute('aria-label'))).toEqual(['Orchard', 'Fallow', 'Meadow', 'Unplaced']);
    expect(shares.figures.map(({ label }) => label)).toEqual(boxes.map((box) => box.getAttribute('aria-label')));
    boxes.forEach((box, at) => {
      expect(within(box).getByText(shares.figures[at].worded)).toBeInTheDocument();
      expect(within(box).getByText(withUnit(amounts.figures[at].worded, amounts.unit))).toBeInTheDocument();
    });
  });

  it('gives the layers of a depth profile in the order, by the names and with the figures the page draws', async () => {
    const widget: DepthProfileWidget = {
      type: 'depthProfile', rows: { kind: 'thingList', archetype: 'Layer' }, labelKey: 'name', orderKey: 'top',
      parts: [{ label: 'Sand', key: 'sand', colour: '#e0b973' }, { label: 'Clay', key: 'clay', colour: '#7f5539' }], format: 'decimal1', unit: '%',
    };
    const context = contextOf('Layer', [
      thing('Unplaced', { sand: 70, clay: 14 }), thing('Lower', { top: 30, sand: 78.26, clay: null }),
      thing('Empty', { top: 15 }), thing('Upper', { top: 0, sand: 88, clay: 5 }),
    ]);

    const parts = await seriesRead(widget, context);
    const { container } = render(<DepthProfile widget={widget} context={context} />);

    const drawn = [...container.querySelectorAll('[data-layer]')].map((layer) => layer.getAttribute('aria-label'));
    expect(drawn).toEqual(['Upper: Sand 88.0 %, Clay 5.0 %', 'Lower: Sand 78.3 %, Clay —', 'Unplaced: Sand 70.0 %, Clay 14.0 %']);
    expect(parts[0].figures.map(({ label }, at) =>
      `${label}: ${parts.map((part) => `${part.label} ${withUnit(part.figures[at].worded, part.unit)}`).join(', ')}`)).toEqual(drawn);
  });
});
