import { useTranslation } from 'react-i18next';
import { Plus } from 'lucide-react';
import type { StatedValue, ThingAddition, ThingChange, ValueWrittenTo } from '@tendril-ui/tendril';
import { ChoiceField, Field, NumberField, SwitchField, TextField } from './DesignFields';
import { OfferedField } from './OfferedField';
import type { BindingContext } from './bindingContext';
import { dropAt, replaceAt } from '../../utils/listEdits';
import { DEFAULT_PROPERTY_TYPE, PROPERTY_TYPES } from '../../utils/constants';
import { editorForType } from '../panels/propertyEditing';
import { kindOffers, nestedClass, offeredFor, predicateOffers, shownFor, smallButtonClass, withKey } from './fieldSupport';
import { Removable } from './Removable';

const OTHER_TYPES = PROPERTY_TYPES.map(({ value }) => value).filter((type) => type !== DEFAULT_PROPERTY_TYPE);

function AddButton({ label, disabled, onClick }: { label: string; disabled?: boolean; onClick: () => void }) {
  return (
    <button type="button" disabled={disabled} onClick={onClick} className={smallButtonClass}>
      <Plus size={11} />
      {label}
    </button>
  );
}

function PropertyAndType<T extends { property: string; type: string }>({
  value, kind, context, onChange,
}: { value: T; kind: string | undefined; context: BindingContext; onChange: (value: T) => void }) {
  const { t } = useTranslation();
  return (
    <>
      <OfferedField label={t('design.writes.writtenProperty')} value={value.property} mono offered={offeredFor('property', context, kind, t)} onCommit={(property) => onChange({ ...value, property: property.trim() })} />
      <ChoiceField label={t('design.writes.writtenType')} value={value.type === DEFAULT_PROPERTY_TYPE ? '' : value.type} options={OTHER_TYPES} emptyLabel={DEFAULT_PROPERTY_TYPE} onCommit={(type) => onChange({ ...value, type: type || DEFAULT_PROPERTY_TYPE })} />
    </>
  );
}

function WrittenFieldsEditor({
  value, kind, context, onChange,
}: { value: Record<string, ValueWrittenTo>; kind: string | undefined; context: BindingContext; onChange: (value: Record<string, ValueWrittenTo>) => void }) {
  const { t } = useTranslation();
  const held = Object.entries(value);
  const taken = new Set(held.map(([key]) => key));
  const write = (entries: [string, ValueWrittenTo][]) => onChange(Object.fromEntries(entries));
  return (
    <Field title={t('design.writes.writtenFields')}>
      {() => (
        <div className={nestedClass}>
          {held.map(([key, writtenTo], index) => {
            const set = (next: ValueWrittenTo) => write(replaceAt(held, index, [key, next]));
            const rename = (next: string) => {
              if (!taken.has(next)) write(replaceAt(held, index, [next, writtenTo]));
            };
            return (
              <Removable key={index} name={key || t('design.list.item', { position: index + 1 })} onRemove={() => write(dropAt(held, index))}>
                <TextField label={t('design.writes.fieldKey')} value={key} mono onCommit={(next) => rename(next.trim())} />
                <SwitchField
                  label={t('design.writes.relatesToChosen')}
                  value={'predicate' in writtenTo}
                  onCommit={(on) => set(on ? { predicate: '' } : { property: '', type: DEFAULT_PROPERTY_TYPE })}
                />
                {'predicate' in writtenTo ? (
                  <OfferedField label={t('design.writes.relatedThrough')} value={writtenTo.predicate} mono offered={predicateOffers(context)} onCommit={(predicate) => set({ predicate: predicate.trim() })} />
                ) : (
                  <>
                    <PropertyAndType value={writtenTo} kind={kind} context={context} onChange={set} />
                    <SwitchField label={t('design.writes.worded')} value={writtenTo.worded === true} onCommit={(on) => set(withKey(writtenTo, 'worded', on ? true : undefined))} />
                  </>
                )}
              </Removable>
            );
          })}
          <AddButton label={t('design.writes.addWrittenField')} disabled={taken.has('')} onClick={() => write([...held, ['', { property: '', type: DEFAULT_PROPERTY_TYPE }]])} />
        </div>
      )}
    </Field>
  );
}

export function AdditionEditor({ value, context, onChange }: { value: ThingAddition; context: BindingContext; onChange: (value: ThingAddition) => void }) {
  const { t } = useTranslation();
  const relates = value.relates ?? [];
  const writeRelates = (next: typeof relates) => onChange(withKey(value, 'relates', next.length ? next : undefined));
  const predicates = predicateOffers(context);
  return (
    <>
      <OfferedField label={t('design.writes.archetype')} value={value.archetype} mono offered={kindOffers(context)} onCommit={(archetype) => onChange({ ...value, archetype: archetype.trim() })} />
      <TextField label={t('design.writes.nameFrom')} value={value.nameFrom} mono onCommit={(nameFrom) => onChange({ ...value, nameFrom: nameFrom.trim() })} />
      <WrittenFieldsEditor value={value.fields} kind={value.archetype} context={context} onChange={(fields) => onChange({ ...value, fields })} />
      <Field title={t('design.writes.relates')}>
        {() => (
          <div className={nestedClass}>
            {relates.map((related, index) => {
              const set = (patch: Partial<typeof related>) => writeRelates(replaceAt(relates, index, { ...related, ...patch }));
              return (
                <Removable key={index} name={related.predicate ? shownFor(related.predicate, predicates) : t('design.list.item', { position: index + 1 })} onRemove={() => writeRelates(dropAt(relates, index))}>
                  <OfferedField label={t('design.writes.relatedThrough')} value={related.predicate} mono offered={predicates} onCommit={(predicate) => set({ predicate: predicate.trim() })} />
                  <OfferedField label={t('design.writes.relatedTarget')} value={related.target} mono offered={offeredFor('thing', context, undefined, t)} onCommit={(target) => set({ target: target.trim() })} />
                </Removable>
              );
            })}
            <AddButton label={t('design.writes.addRelated')} onClick={() => writeRelates([...relates, { predicate: '', target: '' }])} />
          </div>
        )}
      </Field>
    </>
  );
}

function firstValueOf(type: string): StatedValue['value'] {
  switch (editorForType(type)) {
    case 'checkbox': return false;
    case 'number':
    case 'wholeNumber': return 0;
    default: return '';
  }
}

function StatedValueField({ stated, onChange }: { stated: StatedValue; onChange: (value: StatedValue) => void }) {
  const { t } = useTranslation();
  const label = t('design.writes.setValue');
  const write = (value: StatedValue['value']) => onChange({ ...stated, value });
  switch (editorForType(stated.type)) {
    case 'checkbox': return <SwitchField label={label} value={stated.value === true} onCommit={write} />;
    case 'number':
    case 'wholeNumber': return <NumberField label={label} value={stated.value} onCommit={(value) => write(value ?? 0)} />;
    default: return <TextField label={label} value={String(stated.value)} onCommit={write} />;
  }
}

export function CorrectionEditor({ value, context, onChange }: { value: ThingChange; context: BindingContext; onChange: (value: ThingChange) => void }) {
  const { t } = useTranslation();
  const sets = value.sets ?? [];
  const writeSets = (next: StatedValue[]) => onChange(withKey(value, 'sets', next.length ? next : undefined));
  const properties = offeredFor('property', context, context.rowKind, t);
  return (
    <>
      <WrittenFieldsEditor value={value.fields ?? {}} kind={context.rowKind} context={context} onChange={(fields) => onChange(withKey(value, 'fields', Object.keys(fields).length ? fields : undefined))} />
      <Field title={t('design.writes.sets')}>
        {() => (
          <div className={nestedClass}>
            {sets.map((stated, index) => {
              const set = (next: StatedValue) => writeSets(replaceAt(sets, index, next));
              return (
                <Removable key={index} name={stated.property ? shownFor(stated.property, properties) : t('design.list.item', { position: index + 1 })} onRemove={() => writeSets(dropAt(sets, index))}>
                  <PropertyAndType value={stated} kind={context.rowKind} context={context} onChange={(next) => set(next.type === stated.type ? next : { ...next, value: firstValueOf(next.type) })} />
                  <StatedValueField stated={stated} onChange={set} />
                </Removable>
              );
            })}
            <AddButton label={t('design.writes.addSet')} onClick={() => writeSets([...sets, { property: '', type: DEFAULT_PROPERTY_TYPE, value: '' }])} />
          </div>
        )}
      </Field>
    </>
  );
}
