import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { Edge } from '@xyflow/react';
import type { RemovedSetting, ServiceChange } from '../../pipeline/serviceChange';

interface Props {
  service: { id: string; name: string } | undefined;
  onShowService: (serviceId: string) => void;
  servicesOffered: () => ServiceChange<Edge>[];
  nameOf: (thingId: string) => string;
  onGive: (change: ServiceChange<Edge>) => void;
}

const LINK = 'text-blue-500 hover:text-blue-600 text-start';
const SECTION = 'mb-2 pb-2 border-b border-zinc-200 dark:border-zinc-700 flex flex-col gap-1';

export function AnotherService({ service, onShowService, servicesOffered, nameOf, onGive }: Props) {
  const { t } = useTranslation();
  const [choosing, setChoosing] = useState(false);
  const [consideredConnectionId, setConsideredConnectionId] = useState<string | null>(null);
  const [changed, setChanged] = useState(false);
  const offers = useMemo(() => (choosing ? servicesOffered() : []), [choosing, servicesOffered]);
  const considered = offers.find((offer) => offer.connection.connectionId === consideredConnectionId);

  const give = (change: ServiceChange<Edge>) => {
    onGive(change);
    setChoosing(false);
    setConsideredConnectionId(null);
    setChanged(true);
  };

  return (
    <div className={SECTION}>
      {service && (
        <div>
          <span className="text-zinc-400">{t('pipeline.anotherService.service')}</span>{' '}
          <button type="button" onClick={() => onShowService(service.id)} className={`${LINK} break-words`}>{service.name}</button>
        </div>
      )}
      {considered ? (
        <ConsideredChange change={considered} nameOf={nameOf} onGive={() => give(considered)} onBack={() => setConsideredConnectionId(null)} />
      ) : (
        <>
          <button type="button" aria-expanded={choosing} onClick={() => setChoosing(!choosing)} className={LINK}>
            {t('pipeline.anotherService.use')}
          </button>
          {choosing && (
            <ul aria-label={t('pipeline.anotherService.offered')} className="max-h-48 overflow-y-auto flex flex-col gap-1">
              {offers.map(({ connection, looseWires }) => (
                <li key={connection.connectionId}>
                  <button
                    type="button"
                    onClick={() => setConsideredConnectionId(connection.connectionId)}
                    className="w-full text-start rounded border border-zinc-200 dark:border-zinc-700 hover:border-blue-400 px-1.5 py-1"
                  >
                    <span className="block break-words text-zinc-800 dark:text-zinc-100">{connection.name}</span>
                    <span className="block break-words text-zinc-600 dark:text-zinc-300">
                      {t('pipeline.outputs.callsService', { name: connection.serviceName })}
                    </span>
                    <span className="block text-zinc-500 dark:text-zinc-400">
                      {looseWires.length === 0
                        ? t('pipeline.anotherService.keepsEveryWire')
                        : t('pipeline.anotherService.leavesLoose', { wires: looseWires.length })}
                    </span>
                  </button>
                </li>
              ))}
            </ul>
          )}
        </>
      )}
      {changed && <p role="status" className="leading-snug text-zinc-500 dark:text-zinc-400">{t('pipeline.anotherService.tryItShows')}</p>}
    </div>
  );
}

interface ConsideredChangeProperties {
  change: ServiceChange<Edge>;
  nameOf: (thingId: string) => string;
  onGive: () => void;
  onBack: () => void;
}

function ConsideredChange({ change, nameOf, onGive, onBack }: ConsideredChangeProperties) {
  const { t } = useTranslation();
  const { connection, wiresKept, looseWires, removed, choicesToCheck } = change;
  const describe = (setting: RemovedSetting): string => {
    switch (setting.kind) {
      case 'parameter': return t('pipeline.anotherService.removedParameter', { value: setting.value, port: setting.port });
      case 'chosen': return t('pipeline.anotherService.removedChosen', { thing: nameOf(setting.thingId), port: setting.port });
      case 'worksBy': return t('pipeline.anotherService.removedWorksBy', { thing: nameOf(setting.thingId) });
      case 'fixedValue': return t('pipeline.anotherService.removedFixedValue', { name: setting.name });
      case 'waitsFor': return t('pipeline.anotherService.removedWaitsFor', { thing: nameOf(setting.thingId) });
    }
  };
  return (
    <div className="flex flex-col gap-1">
      <div className="font-semibold break-words">{t('pipeline.anotherService.changeTo', { name: connection.name })}</div>
      <p className="leading-snug text-zinc-600 dark:text-zinc-300">{t('pipeline.anotherService.stays', { wires: wiresKept })}</p>
      {looseWires.length === 0 && removed.length === 0 && <p>{t('pipeline.anotherService.nothingIsLost')}</p>}
      <NamedList heading={t('pipeline.anotherService.comeLoose')} entries={looseWires.map((wire) => `${wire.from} → ${wire.to}`)} />
      <NamedList heading={t('pipeline.anotherService.removed')} entries={removed.map(describe)} />
      <NamedList heading={t('pipeline.anotherService.pleaseCheck')} entries={choicesToCheck} />
      <div className="flex gap-2">
        <button type="button" onClick={onGive} className="px-2 py-0.5 rounded bg-blue-600 hover:bg-blue-700 text-white">
          {t('pipeline.anotherService.change')}
        </button>
        <button type="button" onClick={onBack} className="text-zinc-500 hover:text-zinc-700 dark:hover:text-zinc-300">
          {t('pipeline.anotherService.back')}
        </button>
      </div>
    </div>
  );
}

function NamedList({ heading, entries }: { heading: string; entries: string[] }) {
  if (entries.length === 0) return null;
  return (
    <div>
      <div className="text-zinc-400 leading-snug">{heading}</div>
      <ul aria-label={heading} className="list-disc ps-4">
        {entries.map((entry, index) => <li key={index} className="break-words">{entry}</li>)}
      </ul>
    </div>
  );
}
