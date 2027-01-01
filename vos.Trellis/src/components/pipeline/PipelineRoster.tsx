import { useTranslation } from 'react-i18next';
import clsx from 'clsx';
import { NewNameField } from '../common/NewNameField';
import { SidePanel } from '../common/SidePanel';
import { TraceField } from './TraceField';
import type { RosterRow } from '../../pipeline/drafts';


interface Props {
  pipelines: RosterRow[];
  openedPipelineId: string | null;
  onOpen: (pipelineId: string) => void;
  onCreate: (name: string) => void;
  tracedThings: { id: string; name: string }[];
  onTrace: (thingId: string) => void;
}

const ROSTER_BOUNDS = { initial: 208, min: 160, max: 480 };

/** Every pipeline the model holds, and the field that names a new one. */
export function PipelineRoster({ pipelines, openedPipelineId, onOpen, onCreate, tracedThings, onTrace }: Props) {
  const { t } = useTranslation();

  return (
    <SidePanel
      side="start"
      bounds={ROSTER_BOUNDS}
      name={t('pipeline.roster.title')}
      labels={{ expand: t('pipeline.roster.expand'), collapse: t('pipeline.roster.collapse'), resize: t('pipeline.roster.resize') }}
    >
      <ul className="flex-1 overflow-y-auto p-2 space-y-0.5">
        {pipelines.length === 0 && <li className="px-2.5 text-xs text-zinc-400">{t('pipeline.roster.none')}</li>}
        {pipelines.map((pipeline) => (
          <li key={pipeline.id}>
            <button
              type="button"
              onClick={() => onOpen(pipeline.id)}
              aria-current={pipeline.id === openedPipelineId ? 'true' : undefined}
              className={clsx(
                'w-full text-start rounded-md px-2.5 py-2 text-sm',
                pipeline.id === openedPipelineId
                  ? 'bg-blue-100 text-blue-800 dark:bg-blue-900/30 dark:text-blue-300'
                  : 'text-zinc-700 dark:text-zinc-300 hover:bg-zinc-100 dark:hover:bg-zinc-800',
              )}
            >
              <span className="block break-words">
                {pipeline.name}
                {pipeline.draft && (
                  <span className="ms-1.5 rounded bg-amber-100 px-1 text-xs text-amber-800 dark:bg-amber-900/30 dark:text-amber-300">
                    {t('pipeline.roster.draft')}
                  </span>
                )}
              </span>
              <span className="block text-xs text-zinc-500 dark:text-zinc-400">{t('pipeline.roster.nodes', { count: pipeline.nodeCount })}</span>
            </button>
          </li>
        ))}
      </ul>
      <NewNameField
        label={t('pipeline.roster.newPipeline')}
        addLabel={() => t('pipeline.roster.addPipeline')}
        onName={onCreate}
      />
      <TraceField tracedThings={tracedThings} onTrace={onTrace} />
    </SidePanel>
  );
}
