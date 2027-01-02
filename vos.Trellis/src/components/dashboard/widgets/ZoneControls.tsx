import { useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import type { PlacesMapZones, ZoneOnTheGround, ZonesReading } from '@tendril-ui/tendril';
import type { ZoneChange } from '../../../study/zoneChanges';
import { formatWithUnit } from './format';
import type { ZoneDrawing } from './useZoneDrawing';

const BUTTON_CLASSES = 'rounded border border-zinc-300 px-2 py-1 aria-disabled:cursor-not-allowed aria-disabled:opacity-50 dark:border-zinc-600';
const FIELD_CLASSES = 'rounded border border-zinc-300 bg-white px-2 py-1 dark:border-zinc-600 dark:bg-zinc-900';

export function ZoneControls({ zones, reading, drawing }: { zones: PlacesMapZones; reading: ZonesReading; drawing: ZoneDrawing }) {
  const { t } = useTranslation();
  const drawButton = useRef<HTMLButtonElement>(null);
  const { isOffered, corners, problem, outcome } = drawing;
  const isSending = outcome?.kind === 'sending';
  const keepTheFocusAfter = async (made: Promise<boolean>) => {
    if (await made) drawButton.current?.focus();
  };

  return (
    <section aria-label={zones.label} className="mt-2 text-[13px] text-zinc-600 dark:text-zinc-300">
      {isOffered && (
        <div className="flex flex-wrap gap-2">
          <button ref={drawButton} type="button" aria-pressed={corners !== null} onClick={corners === null ? drawing.start : drawing.cancel} className={BUTTON_CLASSES}>
            {t(corners === null ? 'widgets.placesMap.zones.draw' : 'widgets.placesMap.zones.cancel')}
          </button>
          {corners !== null && (
            <>
              <button type="button" onClick={drawing.undo} className={BUTTON_CLASSES}>{t('study.location.undoCorner')}</button>
              <button type="button" aria-disabled={isSending} onClick={() => void keepTheFocusAfter(drawing.finish())} className={BUTTON_CLASSES}>
                {t('widgets.placesMap.zones.finish')}
              </button>
            </>
          )}
        </div>
      )}
      {corners !== null && <p className="mt-1">{t('widgets.placesMap.zones.howToDraw', { corners: corners.length })}</p>}
      {problem !== null && (
        <p role="alert" className="mt-1 text-red-700 dark:text-red-400">
          {t(problem === 'crosses' ? 'study.location.bordersCannotCross' : 'refusal.zoneUnreadable')}
        </p>
      )}
      {reading.drawn.map((zone) => (
        <details key={zone.id} className="mt-1">
          <summary className="cursor-pointer font-medium text-zinc-700 dark:text-zinc-200">{zone.name}</summary>
          {isOffered ? (
            <ZoneForm
              zone={zone}
              zones={zones}
              uses={reading.uses}
              isSending={isSending}
              onChange={(asked) => drawing.change(zone.name, asked)}
              onRemove={() => void keepTheFocusAfter(drawing.remove(zone.name, zone.id))}
            />
          ) : (
            <ZoneFacts zone={zone} zones={zones} uses={reading.uses} />
          )}
        </details>
      ))}
      <p role="status" className="mt-1">
        {isSending && t('widgets.placesMap.sending')}
        {outcome?.kind === 'drawn' && t('widgets.placesMap.zones.drawn')}
        {outcome?.kind === 'changed' && t('widgets.placesMap.changed', { name: outcome.name })}
        {outcome?.kind === 'removed' && t('widgets.placesMap.removed', { name: outcome.name })}
      </p>
      {outcome?.kind === 'refused' && <p role="alert" className="mt-1 text-red-700 dark:text-red-400">{outcome.reason}</p>}
    </section>
  );
}

interface ZoneShown {
  zone: ZoneOnTheGround;
  zones: PlacesMapZones;
  uses: ZonesReading['uses'];
}

function ZoneFacts({ zone, zones, uses }: ZoneShown) {
  const { t } = useTranslation();
  const notAllowed = uses.filter(({ id }) => zone.usesNotAllowed.includes(id)).map(({ label }) => label);
  const notKnown = t('widgets.placesMap.zones.notKnown');
  return (
    <dl className="ms-4 mt-1 grid grid-cols-[auto_1fr] gap-x-3 gap-y-1">
      <dt>{t('widgets.placesMap.zones.usesNotAllowed')}</dt>
      <dd>{notAllowed.length > 0 ? notAllowed.join(', ') : t('widgets.placesMap.zones.noUseExcluded')}</dd>
      {zones.limits.map(({ codeLimit: limit, label, unit }) => {
        const stated = zone.limits.find((held) => held.limit === limit);
        const figure = stated && formatWithUnit(stated.figure, undefined, unit);
        return [
          <dt key={`${limit} name`}>{label}</dt>,
          <dd key={limit}>{figure === undefined ? notKnown : stated?.source ? `${figure} (${stated.source})` : figure}</dd>,
        ];
      })}
      <dt>{t('widgets.placesMap.zones.source')}</dt>
      <dd>{zone.source || notKnown}</dd>
    </dl>
  );
}

interface TypedLimit {
  figure?: string;
  source?: string;
}

/** What a person typed stands over what the model holds, so a reading that arrives meanwhile takes nothing typed away. */
function ZoneForm({ zone, zones, uses, isSending, onChange, onRemove }: ZoneShown & {
  isSending: boolean;
  onChange: (asked: ZoneChange) => void;
  onRemove: () => void;
}) {
  const { t } = useTranslation();
  const [typedUses, setTypedUses] = useState<readonly string[] | null>(null);
  const [typedSource, setTypedSource] = useState<string | null>(null);
  const [typedLimits, setTypedLimits] = useState<Readonly<Record<string, TypedLimit>>>({});
  const notAllowed = typedUses ?? zone.usesNotAllowed;
  const source = typedSource ?? zone.source;
  const limits = zones.limits.map(({ codeLimit: limit, label, unit }) => {
    const held = zone.limits.find((stated) => stated.limit === limit);
    const before = { figure: held === undefined ? '' : String(held.figure), source: held?.source ?? '' };
    return { limit, label, unit, before, now: { ...before, ...typedLimits[limit] } };
  });
  const typeLimit = (limit: string, typed: TypedLimit) => setTypedLimits((held) => ({ ...held, [limit]: { ...held[limit], ...typed } }));

  const save = (event: FormEvent) => {
    event.preventDefault();
    const changedLimits = limits
      .filter(({ before, now }) => now.figure !== before.figure || (now.figure !== '' && now.source !== before.source))
      .map(({ limit, now }) => (now.figure === '' ? { limit } : { limit, figure: Number(now.figure), source: now.source }));
    const asked: ZoneChange = {
      ...(!isSameSet(notAllowed, zone.usesNotAllowed) && { usesNotAllowed: notAllowed }),
      ...(source !== zone.source && { source }),
      ...(changedLimits.length > 0 && { limits: changedLimits }),
    };
    if (!isSending && Object.keys(asked).length > 0) onChange({ id: zone.id, ...asked });
  };

  return (
    <form onSubmit={save} aria-label={zone.name} className="ms-4 mt-1 space-y-2">
      <fieldset>
        <legend>{t('widgets.placesMap.zones.usesAllowed')}</legend>
        <div className="flex flex-wrap gap-x-3 gap-y-1">
          {uses.map(({ id, label }) => (
            <label key={id} className="inline-flex items-center gap-1">
              <input
                type="checkbox"
                checked={!notAllowed.includes(id)}
                onChange={(event) => setTypedUses(event.target.checked ? notAllowed.filter((use) => use !== id) : [...notAllowed, id])}
              />
              {label}
            </label>
          ))}
        </div>
      </fieldset>
      {limits.map(({ limit, label, unit, now }) => (
        <div key={limit} className="flex flex-wrap items-center gap-2">
          <label className="inline-flex items-center gap-2">
            {label}
            <input
              type="number"
              min={0}
              step="any"
              value={now.figure}
              placeholder={t('widgets.placesMap.zones.notKnown')}
              onChange={(event) => typeLimit(limit, { figure: event.target.value })}
              className={`w-28 ${FIELD_CLASSES}`}
            />
          </label>
          {unit}
          {now.figure !== '' && (
            <input
              type="text"
              aria-label={`${t('widgets.placesMap.zones.source')}: ${label}`}
              placeholder={t('widgets.placesMap.zones.source')}
              value={now.source}
              onChange={(event) => typeLimit(limit, { source: event.target.value })}
              className={FIELD_CLASSES}
            />
          )}
        </div>
      ))}
      <label className="flex items-center gap-2">
        {t('widgets.placesMap.zones.source')}
        <input type="text" value={source} onChange={(event) => setTypedSource(event.target.value)} className={FIELD_CLASSES} />
      </label>
      <div className="flex gap-2">
        <button type="submit" aria-disabled={isSending} className={BUTTON_CLASSES}>{t('widgets.placesMap.zones.save')}</button>
        <button type="button" aria-disabled={isSending} onClick={onRemove} className={BUTTON_CLASSES}>{t('widgets.placesMap.remove', { name: zone.name })}</button>
      </div>
    </form>
  );
}

function isSameSet(one: readonly string[], other: readonly string[]): boolean {
  return one.length === other.length && one.every((entry) => other.includes(entry));
}
