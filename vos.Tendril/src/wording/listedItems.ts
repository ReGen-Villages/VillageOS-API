import { asRows, nullableNumber, type BindingResult, type ModelIndex, type Row } from '../api/dashboardApi';
import { PROPERTY_NAME_WORDING } from '../api/propertyNames';
import { inputOn, type StudyInput } from '../api/studyInputs';
import { wordsInLanguage } from '../i18n/termWording';
import type { CheckListWidget, CriteriaListWidget, NumberFormat } from '../types/dashboard';
import { effectiveProperties } from '../utils/propertyMapper';
import { chartWordsIn } from '../i18n/chartWords';
import { rowLabel } from './chartGroups';
import { formatNumberIn } from './formatNumber';

export interface CheckListItem {
  input: StudyInput;
  label: string;
  group: string;
  isIncluded: boolean | null;
  isAvailable: boolean;
}

/** The items a check list draws, by label; its groups are drawn in the order the widget lists them. */
export function checkListItems(rows: readonly Row[], widget: CheckListWidget, index: ModelIndex, language: string): CheckListItem[] {
  return rows
    .filter((row) => widget.groups.includes(String(row[widget.groupKey])))
    .flatMap((row) => {
      const thing = index.byId.get(String(row.id));
      if (!thing) return [];
      const input = inputOn(thing, widget.property, index);
      const inForce = nullableNumber(row[widget.inForceKey]);
      const available = widget.availableKey === undefined ? null : nullableNumber(row[widget.availableKey]);
      return [{
        input,
        label: rowLabel(row, widget.labelKey, widget.wordingKey, language),
        group: String(row[widget.groupKey]),
        isIncluded: typeof input.value === 'boolean' ? input.value : inForce === null ? null : inForce > 0,
        isAvailable: available !== 0,
      }];
    })
    .sort((one, other) => one.label.localeCompare(other.label, language));
}

export function checkListGroupName(group: string, index: ModelIndex, language: string): string {
  const thing = index.byId.get(group);
  if (!thing) return group;
  const { name = thing.Name, [PROPERTY_NAME_WORDING]: wording } = effectiveProperties(thing, index);
  return rowLabel({ name, [PROPERTY_NAME_WORDING]: wording }, 'name', PROPERTY_NAME_WORDING, language);
}

export function criteriaInOrder(rows: readonly Row[], widget: CriteriaListWidget): Row[] {
  const placeOf = (row: Row) => (widget.orderKey === undefined ? null : nullableNumber(row[widget.orderKey])) ?? Infinity;
  return [...rows].sort((one, other) => (placeOf(one) === placeOf(other) ? 0 : placeOf(one) - placeOf(other)));
}

export function answersTo(criterion: Row, widget: CriteriaListWidget): Row[] {
  return asRows((criterion[widget.answersKey] ?? null) as BindingResult);
}

export function statesAnswering(criteria: readonly Row[], widget: CriteriaListWidget): string[] {
  return [...new Set(criteria.flatMap((criterion) => answersTo(criterion, widget)).map(({ name }) => String(name)))];
}

export function writtenToItsStep(value: number | null, step: number | undefined): string {
  if (value === null) return '';
  if (step === undefined) return String(value);
  const places = String(step).split('.')[1]?.length ?? 0;
  return String(Number(value.toFixed(places)));
}

export function inputName(input: StudyInput, property: string, language: string): string {
  return wordsInLanguage(input.words, language) ?? property;
}

export function inputText(input: StudyInput, format: NumberFormat | undefined, language: string): string {
  if (input.isYesOrNo) {
    const words = chartWordsIn(language);
    return input.value === null ? '—' : input.value === true ? words.yes : words.no;
  }
  const value = nullableNumber(input.value);
  if (value === null || format !== undefined) return formatNumberIn(value, format, language);
  return writtenToItsStep(value, input.step);
}
