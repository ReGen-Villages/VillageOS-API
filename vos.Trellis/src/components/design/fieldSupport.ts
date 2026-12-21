import type { TFunction } from 'i18next';
import { formatPropertyValue } from '../../utils/formatters';
import type { BindingFieldKey, Offering, WidgetFieldKey } from '../../utils/widgetSchema';
import type { BindingContext } from './bindingContext';

export interface Offered {
  /** What the specification holds, such as a kind's identifier. */
  value: string;
  /** What the field shows in its place, such as the kind's name; the value itself where there is none. */
  shown?: string;
  caption?: string;
}

export function shownFor(value: string, offered: Offered[]): string {
  return offered.find((option) => option.value === value)?.shown ?? value;
}

export function valueFor(text: string, offered: Offered[]): string {
  return offered.find((option) => (option.shown ?? option.value) === text)?.value ?? text;
}

interface Named {
  value: string;
  name: string;
  /** What tells this one from another offer of the same name. */
  apart: string;
  caption?: string;
}

/** Each shown by its name, and by its name and what tells it apart where two share the name, so the field
 *  writes the one whose words were chosen. */
function shownApart(named: Named[]): Offered[] {
  const timesNamed = new Map<string, number>();
  for (const each of named) timesNamed.set(each.name, (timesNamed.get(each.name) ?? 0) + 1);
  const firstShown = named.map((each) => ((timesNamed.get(each.name) ?? 0) > 1 ? `${each.name} (${each.apart})` : each.name));
  const timesShown = new Map<string, number>();
  for (const shown of firstShown) timesShown.set(shown, (timesShown.get(shown) ?? 0) + 1);
  return named.map((each, at) => ({
    value: each.value,
    shown: (timesShown.get(firstShown[at]) ?? 0) > 1 ? each.value : firstShown[at],
    ...(each.caption ? { caption: each.caption } : {}),
  }));
}

export function kindNameOf(kind: string, context: BindingContext): string {
  return context.offers.kinds.find((each) => each.id === kind)?.name ?? kind;
}

export function predicateNameOf(predicate: string, context: BindingContext): string {
  return context.offers.predicates.find((each) => each.id === predicate)?.name ?? predicate;
}

export function kindOffers(context: BindingContext): Offered[] {
  return shownApart(context.offers.kinds.map((kind) => ({ value: kind.id, name: kind.name, apart: kind.id })));
}

export function memberOffers(context: BindingContext, kind: string): Offered[] {
  return shownApart(context.offers.membersOf(kind).map((member) => ({ value: member.id, name: member.name, apart: member.id })));
}

export function predicateOffers(context: BindingContext): Offered[] {
  return shownApart(context.offers.predicates.map((predicate) => ({ value: predicate.id, name: predicate.name, apart: predicate.id })));
}

/** The words a text field offers, by what the schema says fills it. */
export function offeredFor(offers: Offering | undefined, context: BindingContext, kind: string | undefined, t: TFunction): Offered[] {
  switch (offers) {
    case 'kinds':
      return kindOffers(context);
    case 'property': {
      const kindName = context.offers.kinds.find((each) => each.id === kind)?.name;
      return kind
        ? shownApart(context.offers.propertiesOf(kind).map((property) => ({
            value: property.reference,
            name: property.name,
            apart: property.declaredBy,
            caption: [
              property.declaredBy !== kindName ? t('design.offers.declaredBy', { kind: property.declaredBy }) : '',
              property.example !== undefined && property.example !== '' ? t('design.offers.example', { value: formatPropertyValue(property.example) }) : '',
            ].filter(Boolean).join(' · '),
          })))
        : [];
    }
    case 'state':
      return kind ? context.statesOf(kind).map((value) => ({ value })) : [];
    case 'thing':
      return context.rowKind || context.offers.compareKind ? [{ value: '$scope' }] : [];
    case 'endpoint':
      return context.endpoints.map((subdomain) => ({ value: `/api/endpoints/${subdomain}` }));
    case 'predicate':
      return predicateOffers(context);
    case 'rowKey':
      return context.rowKeys ?? [];
    default:
      return [];
  }
}

export function valueAt(held: object, key: string): unknown {
  return (held as Record<string, unknown>)[key];
}

/** The object with one key written, or taken away where the value is nothing. */
export function withKey<T extends object>(held: T, key: string, value: unknown): T {
  const next = { ...held } as Record<string, unknown>;
  if (value === undefined) delete next[key];
  else next[key] = value;
  return next as T;
}

export const smallButtonClass =
  'inline-flex items-center gap-1 rounded-md border border-zinc-200 bg-white px-2 py-0.5 text-[11px] font-semibold text-zinc-600 hover:text-zinc-900 dark:border-zinc-700 dark:bg-zinc-800 dark:text-zinc-400 dark:hover:text-zinc-100';

/** The indent a binding's or a list's parts stand at, under the control that holds them. */
export const nestedClass = 'mt-1 ml-1 border-l-2 border-zinc-200 dark:border-zinc-700 pl-2 space-y-2';

export type FieldFamily = 'widgetField' | 'bindingField';

export function labelFor(family: FieldFamily, key: string, t: TFunction): string {
  return family === 'widgetField' ? t(`design.widgetField.${key as WidgetFieldKey}`) : t(`design.bindingField.${key as BindingFieldKey}`);
}
