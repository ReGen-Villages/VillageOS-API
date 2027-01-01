import { useEffect, useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { NoSourceMark } from '../components/dashboard/widgets/InputControl';
import { numberIn } from '../i18n/numbers';

export interface StudySources {
  groups: readonly AssumptionGroup[];
  dataRequests: readonly { name: string; state: string; termsAddress: string | null }[];
}

export interface AssumptionGroup {
  title: string;
  assumptions: readonly ListedAssumption[];
}

export interface ListedAssumption {
  name: string;
  /** `of` names the Thing a value is stated on, where several state one. */
  values: readonly { of: string | null; value: number | boolean | string | null }[];
  unit: string | null;
  status: string | null;
  isUnsourced: boolean;
  explanation: string | null;
  workingNote: string | null;
  restsOn: readonly { title: string; address: string | null }[];
}

export const COLUMNS = ['assumption', 'value', 'unit', 'status', 'restsOn', 'note'] as const;

export function AssumptionsRegister({ read }: { read: (language: string) => Promise<StudySources> }) {
  const { t, i18n } = useTranslation();
  const [sources, setSources] = useState<StudySources | null>(null);
  const [isRefused, setIsRefused] = useState(false);
  const readNow = useRef(read);
  useEffect(() => {
    readNow.current = read;
  });

  useEffect(() => {
    let live = true;
    readNow.current(i18n.language).then(
      (answer) => {
        if (!live) return;
        setSources(answer);
        setIsRefused(false);
      },
      () => live && setIsRefused(true),
    );
    return () => {
      live = false;
    };
  }, [i18n.language]);

  return (
    <>
      {isRefused && (
        <p role="alert" className="mt-3 text-red-700 dark:text-red-400">
          {t('study.register.refused')}
        </p>
      )}
      {sources === null && !isRefused && (
        <p role="status" className="mt-3 text-zinc-600 dark:text-zinc-300">
          {t('study.register.reading')}
        </p>
      )}
      {sources !== null && (
        <>
          <div className="mt-3 overflow-x-auto">
            <table aria-label={t('study.register.title')} className="w-full [&_th]:text-start text-xs">
              <thead>
                <tr>
                  {COLUMNS.map((column) => (
                    <th key={column} scope="col" className="py-1 pe-3 align-bottom">
                      {t(`study.register.${column}`)}
                    </th>
                  ))}
                </tr>
              </thead>
              {sources.groups.map((group, at) => (
                <Group key={at} group={group} />
              ))}
            </table>
          </div>
          <DataRequests requests={sources.dataRequests} />
        </>
      )}
    </>
  );
}

function Group({ group }: { group: AssumptionGroup }) {
  const titleId = useId();
  return (
    <tbody aria-labelledby={titleId}>
      <tr>
        <th id={titleId} scope="rowgroup" colSpan={COLUMNS.length} className="pb-1 pt-4 text-sm font-semibold">
          {group.title}
        </th>
      </tr>
      {group.assumptions.map((assumption, at) => (
        <Assumption key={at} assumption={assumption} />
      ))}
    </tbody>
  );
}

function Assumption({ assumption }: { assumption: ListedAssumption }) {
  const { t } = useTranslation();
  const inWords = (value: number | boolean | string | null) => {
    if (value === null) return t('study.register.unknown');
    if (typeof value === 'boolean') return t(value ? 'study.drawer.yes' : 'study.drawer.no');
    return typeof value === 'number' ? numberIn(value, { maximumSignificantDigits: 12 }) : value;
  };

  return (
    <tr className="border-t border-zinc-200 align-top dark:border-zinc-800">
      <th scope="row" className="py-1 pe-3 font-normal">
        {assumption.isUnsourced && <NoSourceMark status={assumption.status ?? undefined} />} {assumption.name}
      </th>
      <td className="py-1 pe-3 tabular-nums">
        {assumption.values.length === 0
          ? t('study.register.unknown')
          : assumption.values.map(({ of, value }, at) => (
              <span key={at} className="block">
                {of === null ? inWords(value) : `${of}: ${inWords(value)}`}
              </span>
            ))}
      </td>
      <td className="py-1 pe-3"><bdi>{assumption.unit}</bdi></td>
      <td className="py-1 pe-3">{assumption.status}</td>
      <td className="py-1 pe-3">
        {assumption.restsOn.map(({ title, address }, at) => (
          <Titled key={at} title={title} address={address} />
        ))}
      </td>
      <td className="py-1">
        {assumption.explanation !== null && <p>{assumption.explanation}</p>}
        {assumption.workingNote !== null && (
          <p dir="auto" className="text-zinc-600 dark:text-zinc-300">
            {assumption.workingNote}
          </p>
        )}
      </td>
    </tr>
  );
}

function DataRequests({ requests }: { requests: StudySources['dataRequests'] }) {
  const { t } = useTranslation();
  return (
    <section aria-label={t('study.register.dataRequests')} className="mt-4">
      <h3 className="font-semibold">{t('study.register.dataRequests')}</h3>
      {requests.length === 0 ? (
        <p className="text-zinc-500 dark:text-zinc-400">{t('study.sources.none')}</p>
      ) : (
        <ul>
          {requests.map((request, at) => (
            <li key={at} className="mt-1">
              <Titled title={request.name} address={request.termsAddress} />
              <span className="text-xs text-zinc-600 dark:text-zinc-300">{request.state}</span>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

function Titled({ title, address }: { title: string; address: string | null }) {
  return address === null ? (
    <span dir="auto" className="block">
      {title}
    </span>
  ) : (
    <a dir="auto" href={address} target="_blank" rel="noreferrer" className="block underline">
      {title}
    </a>
  );
}
