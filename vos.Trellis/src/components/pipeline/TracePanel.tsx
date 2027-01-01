import { useTranslation } from 'react-i18next';
import clsx from 'clsx';
import { Ban } from 'lucide-react';
import type { TracedRun } from '../../pipeline/model';
import { RUN_STATUS_COLOR } from './runStatusColor';

interface Props {
  thingName: string;
  runs: TracedRun[];
  error: string | null;
  onOpenRun: (run: TracedRun) => void;
  onStop: () => void;
}

export function TracePanel({ thingName, runs, error, onOpenRun, onStop }: Props) {
  const { t } = useTranslation();
  const goingAbout = runs.filter((run) => run.about && run.going).length;
  const stop = () => {
    if (window.confirm(t('pipeline.trace.stopQuestion', { count: goingAbout, name: thingName }))) onStop();
  };
  const title = t('pipeline.trace.title', { name: thingName });

  return (
    <section aria-label={title} className="flex-1 min-w-0 overflow-y-auto p-4 space-y-3">
      <div className="flex flex-wrap items-center gap-2">
        <h2 className="text-base font-semibold text-zinc-800 dark:text-zinc-100">{title}</h2>
        {goingAbout > 0 && (
          <button type="button" onClick={stop} className="ms-auto flex items-center gap-1 px-3 py-1 text-sm rounded bg-amber-600 text-white">
            <Ban size={14} /> {t('pipeline.trace.stopEvery', { name: thingName })}
          </button>
        )}
      </div>
      {error && <p className="text-sm text-red-500">{error}</p>}
      {runs.length === 0 && <p className="text-sm text-zinc-500 dark:text-zinc-400">{t('pipeline.trace.none')}</p>}
      <ul className="space-y-2">
        {runs.map((run) => (
          <li key={run.runId} className="rounded border border-zinc-200 dark:border-zinc-700 p-2 text-sm">
            <button type="button" onClick={() => onOpenRun(run)} className="w-full text-start hover:underline">
              <span className="font-medium text-zinc-800 dark:text-zinc-100">{run.pipelineName || t('pipeline.runLabel')}</span>
              <span className="ms-2 text-xs text-zinc-500"><bdi dir="ltr">{run.startedUtc.slice(0, 16).replace('T', ' ')}</bdi></span>
              <span className={clsx('ms-2 text-xs', RUN_STATUS_COLOR[run.status])}><bdi>{run.status}</bdi></span>
            </button>
            <div className="flex flex-wrap gap-2 text-xs text-zinc-600 dark:text-zinc-300">
              {run.about && <span>{t('pipeline.trace.about')}</span>}
              {run.producedBy.length > 0 && <span>{t('pipeline.trace.producedAt', { nodes: run.producedBy.join(', ') })}</span>}
            </div>
            <ul className="mt-1 space-y-0.5 text-xs">
              {run.nodes.map((node) => (
                <li key={node.nodeId} className={clsx(node.status === 'waiting' ? 'font-medium text-amber-600' : 'text-zinc-500 dark:text-zinc-400')}>
                  {t('pipeline.nodeStatus', { label: node.name, status: node.status })}
                </li>
              ))}
            </ul>
          </li>
        ))}
      </ul>
      <p className="text-xs text-zinc-500 dark:text-zinc-400">{t('pipeline.trace.keptOnly')}</p>
    </section>
  );
}
