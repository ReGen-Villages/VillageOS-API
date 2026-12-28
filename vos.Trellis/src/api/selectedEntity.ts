import { SCOPE_REFERENCE, type Binding, type Widget } from '@tendril-ui/tendril';
import { slotsOf } from './dashboardSubscription';

/** A `property` read off the selected entity averages across all of them when none is selected, and a
 *  service is asked about all of them at once, so neither needs one. */
export function needsOneEntity(binding: Binding): boolean {
  switch (binding.kind) {
    case 'related':
    case 'stateOf':
    case 'verdict':
    case 'origin':
    case 'working':
      return binding.thing === undefined || binding.thing === SCOPE_REFERENCE;
    case 'history':
      return true;
    case 'ratio':
      return needsOneEntity(binding.numerator) || needsOneEntity(binding.denominator);
    default:
      return false;
  }
}

/** The origin line is left out: it only explains a figure, and a figure averaged across the entities has
 *  no one origin to give. */
export function widgetNeedsOneEntity(widget: Widget): boolean {
  return slotsOf(widget).some((binding) => binding.kind !== 'origin' && needsOneEntity(binding));
}

const CHOSEN_ENTITY_KEY_PREFIX = 'vos-chosen-entity:';

export function rememberedEntity(pageKey: string): string | null {
  return localStorage.getItem(CHOSEN_ENTITY_KEY_PREFIX + pageKey);
}

export function rememberEntity(pageKey: string, entityId: string): void {
  localStorage.setItem(CHOSEN_ENTITY_KEY_PREFIX + pageKey, entityId);
}

/** All would leave a widget that needs one entity asking for a choice, so a page holding one opens on an entity. */
export function openingEntity(entityIds: readonly string[], holdsWidgetNeedingOne: boolean, remembered: string | null): string | null {
  if (entityIds.length === 1) return entityIds[0];
  if (!holdsWidgetNeedingOne || entityIds.length === 0) return null;
  return remembered !== null && entityIds.includes(remembered) ? remembered : entityIds[0];
}

/** Until an entity is chosen a figure named in the title has no words, so the hint stands in for the title. */
export function titleWhileNoEntityIsChosen(widget: Widget): string | undefined {
  const namesAFigure = (text: string | undefined) =>
    text !== undefined && (widget.figures ?? []).some((figure) => text.includes(`{${figure.key}}`));
  const hint = 'hint' in widget ? widget.hint : undefined;
  if (!namesAFigure(widget.title)) return widget.title;
  return namesAFigure(hint) ? undefined : hint;
}
