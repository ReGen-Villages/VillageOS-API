import { useEffect, useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type {
  AttemptInformation, ChoiceInformation, DeclaredState, FailureRuleInformation, PipelineNamed, PortInformation, TypedValue,
} from '../../pipeline/model';
import { ON_ITEM_ERROR, type ItemSettings, type OnItemError } from '../../pipeline/itemSettings';
import { RETRY_FIELDS, type RetryField, type RetrySettings } from '../../pipeline/retry';
import { passedOn, removePassedOn, renamePassedOn } from '../../pipeline/passedOn';
import type { RelateChoices } from '../../pipeline/relate';
import type { VosThing } from '@tendril-ui/tendril';
import { dropAt, replaceAt } from '../../utils/listEdits';
import type { OutsideEditorLink } from '../../api/outsideEditors';
import { OutsideEditorLinks } from '../common/OutsideEditorLinks';
import { ThingPicker } from '../common/ThingPicker';
import { ExplanationTexts, OfferedChoices, type ChoiceExplanations } from './ChoiceExplanations';
import type { PipelineNodeData } from './PipelineNodeView';

interface Props {
  nodeId: string;
  data: PipelineNodeData;
  /** The input ports a wire already fills, which a parameter cannot. */
  wiredInputs: Set<string>;
  /** In-port identifier → the Things that port offers. */
  offeredByPort: Record<string, VosThing[]>;
  /** Every Thing the person may read of the kinds the in ports offer, once the page has been asked for them. */
  widerList: VosThing[];
  /** Whether a choice is searching the wider list, so the page can fetch it and let it go again. */
  onWiden: (widened: boolean) => void;
  nameOf: (thingId: string) => string;
  /** What a tell or follow-on node may stand for: the systems told through a predicate naming a connection, or the other pipelines. */
  standsForOptions: PipelineNamed[];
  onSetStandsFor: (nodeId: string, thingId: string) => void;
  onSetPorts: (nodeId: string, ports: PortInformation[]) => void;
  onSetBinding: (nodeId: string, port: string, parameterKey: string) => void;
  onSetChosen: (nodeId: string, chosen: Record<string, string>) => void;
  onSetChoices: (nodeId: string, choices: ChoiceInformation[]) => void;
  onSetRule: (nodeId: string, rule: string | undefined) => void;
  waitChoices: WaitChoices;
  onSetWait: (nodeId: string, wait: WaitSetting) => void;
  relateChoices: RelateChoices;
  onSetRetry: (nodeId: string, retry: RetrySettings) => void;
  onSetItemSettings: (nodeId: string, settings: ItemSettings) => void;
  onRemoveFixedValue: (nodeId: string, name: string) => void;
  /** The node's attempts in the chosen run, absent when no run is chosen. */
  attempts?: AttemptInformation[];
  outsideEditorLinksOf: (thingId: string) => OutsideEditorLink[];
  explanations: ChoiceExplanations;
  /** Absent for a node that calls no service. */
  service?: ReactNode;
  onClose: () => void;
}

export type WaitSetting = Partial<Pick<PipelineNodeData, 'waitsFor' | 'follows' | 'waitsAtMostMinutes' | 'waitsAtMostRealMinutes'>>;

interface WaitChoices {
  states: DeclaredState[];
  predicatesFrom: (kindId: string | undefined) => VosThing[];
}

const FIELD = 'flex-1 px-1 py-0.5 rounded border border-zinc-300 dark:border-zinc-600 bg-white dark:bg-zinc-900';
const RULE = 'w-full px-1 py-0.5 rounded border border-zinc-300 dark:border-zinc-600 bg-white dark:bg-zinc-900 font-mono';

/** A new rule starts as what having no rule means, so the person edits a rule that already works. */
const NO_FAILURE_REACHED = '$count(failures) = 0';

/** The selected node: a boundary node's declared ports and the Output node's rule, what a tell or follow-on node
 *  stands for and passes on, or the inputs of a service or stop node bound to run parameters and the choices a service
 *  node holds. */
export function NodeInspector({
  nodeId, data, wiredInputs, offeredByPort, widerList, onWiden, nameOf, standsForOptions, onSetStandsFor,
  onSetPorts, onSetBinding, onSetChosen, onSetChoices, onSetRule, waitChoices, onSetWait, relateChoices,
  onSetRetry, onSetItemSettings, onRemoveFixedValue, attempts, outsideEditorLinksOf, explanations, service, onClose,
}: Props) {
  const { t } = useTranslation();
  const [searchingChoices, setSearchingChoices] = useState<ReadonlySet<string>>(new Set());
  const widened = searchingChoices.size > 0;
  useEffect(() => { onWiden(widened); }, [widened, onWiden]);
  useEffect(() => () => onWiden(false), [onWiden]);
  const setSearching = (choiceId: string, searching: boolean) => setSearchingChoices((before) => {
    const next = new Set(before);
    if (searching) next.add(choiceId);
    else next.delete(choiceId);
    return next;
  });
  const inputs = data.ports.filter((p) => p.direction === 'in');
  const bindings = data.parameterBindings ?? {};
  const chosen = data.chosen ?? {};
  const offeringInputs = inputs.filter((p) => (offeredByPort[p.portId] ?? []).length > 0);
  const offered = [...new Map(offeringInputs.flatMap((p) => offeredByPort[p.portId]).map((thing) => [thing.Id, thing])).values()];
  const choose = (portId: string, thingId: string) => {
    const next = { ...chosen };
    if (thingId) next[portId] = thingId;
    else delete next[portId];
    onSetChosen(nodeId, next);
  };
  const choices = data.choices ?? [];
  const setChoice = (index: number, changed: Partial<ChoiceInformation>) =>
    onSetChoices(nodeId, replaceAt(choices, index, { ...choices[index], ...changed }));

  return (
    <div className="absolute top-2 right-2 w-64 max-h-[calc(100%-1rem)] overflow-y-auto bg-white dark:bg-zinc-800 border border-zinc-300 dark:border-zinc-600 rounded shadow-lg p-2 text-xs z-10">
      <div className="font-semibold mb-1.5 flex items-center justify-between gap-2">
        <span className="truncate">{data.label}</span>
        <button onClick={onClose} aria-label={t('pipeline.closeInspector')} className="text-zinc-400 hover:text-zinc-600">×</button>
      </div>
      {service}
      <ExplanationTexts label={t('pipeline.explained.of', { name: data.label })} texts={explanations.service} />
      {data.standsForId && <OutsideEditorLinks links={outsideEditorLinksOf(data.standsForId)} />}
      {data.standsForIds && (
        <div className="mb-2">
          <div className="text-zinc-400">{t('pipeline.worksBy')}</div>
          <ul aria-label={t('pipeline.worksBy')}>
            {data.standsForIds.map((thingId) => (
              <li key={thingId}>
                <span className="block break-words text-zinc-600 dark:text-zinc-300">{nameOf(thingId)}</span>
                <OutsideEditorLinks links={outsideEditorLinksOf(thingId)} />
              </li>
            ))}
          </ul>
        </div>
      )}
      {data.kind === 'wait' ? (
        <WaitSettings nodeId={nodeId} data={data} choices={waitChoices} nameOf={nameOf} onSetWait={onSetWait} />
      ) : data.kind === 'relate' ? (
        <RelateSettings nodeId={nodeId} data={data} choices={relateChoices} onSetStandsFor={onSetStandsFor} onSetWait={onSetWait} />
      ) : data.kind === 'tell' || data.kind === 'followOn' ? (
        <PassedOn
          nodeId={nodeId}
          data={data}
          standsForOptions={standsForOptions}
          nameOf={nameOf}
          onSetStandsFor={onSetStandsFor}
          onSetPorts={onSetPorts}
        />
      ) : data.kind === 'input' || data.kind === 'output' ? (
        <div className="flex flex-col gap-1">
          <div className="text-zinc-400">{t('pipeline.ports', { direction: data.kind === 'input' ? t('pipeline.outputs.word') : t('pipeline.inputs') })}</div>
          {data.ports.map((p, i) => (
            <div key={p.portId} className="flex items-center gap-1">
              <input
                aria-label={t('pipeline.portName', { index: i + 1 })}
                value={p.portName}
                onChange={(e) => onSetPorts(nodeId, data.ports.map((q, j) => (j === i ? { ...q, portName: e.target.value } : q)))}
                className={FIELD}
              />
              <button
                onClick={() => onSetPorts(nodeId, data.ports.filter((_, j) => j !== i))}
                aria-label={t('pipeline.removePort', { name: p.portName })}
                className="text-zinc-400 hover:text-red-400 px-1"
              >×</button>
            </div>
          ))}
          <button
            onClick={() => onSetPorts(nodeId, [...data.ports, { portId: crypto.randomUUID(), portName: `port${data.ports.length + 1}`, direction: data.kind === 'input' ? 'out' : 'in', type: 'any', required: data.kind === 'output' }])}
            className="mt-1 text-blue-500 hover:text-blue-600 text-start"
          >{t('pipeline.addPort')}</button>
          {data.kind === 'output' && (
            <>
              <div className="text-zinc-400 mt-2">{t('pipeline.ruleLabel')}</div>
              {data.rule === undefined ? (
                <>
                  <div className="text-zinc-500 italic">{t('pipeline.noRule')}</div>
                  <button onClick={() => onSetRule(nodeId, NO_FAILURE_REACHED)} className="text-blue-500 hover:text-blue-600 text-start">
                    {t('pipeline.addRule')}
                  </button>
                </>
              ) : (
                <>
                  <textarea
                    aria-label={t('pipeline.outputRule')}
                    value={data.rule}
                    onChange={(e) => onSetRule(nodeId, e.target.value)}
                    rows={2}
                    className={RULE}
                  />
                  <button onClick={() => onSetRule(nodeId, undefined)} className="text-zinc-400 hover:text-red-400 text-start">
                    {t('pipeline.removeRule')}
                  </button>
                </>
              )}
            </>
          )}
        </div>
      ) : (
        <div className="flex flex-col gap-1">
          {inputs.length === 0 ? (
            <div className="text-zinc-400">{t('pipeline.noInputPorts')}</div>
          ) : (
            <>
              <div className="text-zinc-400">{t('pipeline.bindInput')}</div>
              {inputs.map((p) => (
                <label key={p.portId} className="flex items-center gap-1">
                  <span className="w-16 truncate text-zinc-600 dark:text-zinc-300">{p.portName}</span>
                  {wiredInputs.has(p.portId) ? (
                    <span className="flex-1 italic text-zinc-400">{t('pipeline.wired')}</span>
                  ) : (
                    <input
                      placeholder={t('pipeline.fromParameter')}
                      value={bindings[p.portName] ?? ''}
                      onChange={(e) => onSetBinding(nodeId, p.portName, e.target.value)}
                      className={FIELD}
                    />
                  )}
                </label>
              ))}
            </>
          )}
          {offeringInputs.length > 0 && (
            <>
              <div className="text-zinc-400 mt-2">{t('pipeline.chosenLabel')}</div>
              {offeringInputs.map((p) => (
                <div key={p.portId}>
                  <label className="flex items-center gap-1">
                    <span className="w-16 truncate text-zinc-600 dark:text-zinc-300">{p.portName}</span>
                    <select
                      aria-label={t('pipeline.chosenFor', { port: p.portName })}
                      value={chosen[p.portId] ?? ''}
                      onChange={(e) => choose(p.portId, e.target.value)}
                      className={FIELD}
                    >
                      <option value="">{t('pipeline.nothingChosen')}</option>
                      {offeredByPort[p.portId].map((thing) => <option key={thing.Id} value={thing.Id}>{nameOf(thing.Id)}</option>)}
                    </select>
                  </label>
                  {chosen[p.portId] && <OutsideEditorLinks links={outsideEditorLinksOf(chosen[p.portId])} />}
                  <OfferedChoices offered={offeredByPort[p.portId]} chosenId={chosen[p.portId]} explanations={explanations} nameOf={nameOf} />
                </div>
              ))}
            </>
          )}
          {data.kind !== 'stop' && (
            <>
              <div className="text-zinc-400 mt-2">{t('pipeline.choicesLabel')}</div>
              {choices.map((choice, index) => (
                <div key={choice.id} className="flex flex-col gap-0.5 border-s-2 border-zinc-200 dark:border-zinc-700 ps-1">
                  <div className="flex items-center gap-1">
                    <input
                      aria-label={t('pipeline.choiceName', { index: index + 1 })}
                      value={choice.name}
                      onChange={(e) => setChoice(index, { name: e.target.value })}
                      className={FIELD}
                    />
                    <button
                      onClick={() => onSetChoices(nodeId, dropAt(choices, index))}
                      aria-label={t('pipeline.removeChoice', { name: choice.name })}
                      className="text-zinc-400 hover:text-red-400 px-1"
                    >×</button>
                  </div>
                  <textarea
                    aria-label={t('pipeline.choiceRule', { index: index + 1 })}
                    value={choice.when}
                    onChange={(e) => setChoice(index, { when: e.target.value })}
                    rows={2}
                    className={RULE}
                  />
                  <ComparedThings
                    index={index + 1}
                    comparesWith={choice.comparesWith}
                    offered={offered}
                    widerList={widerList}
                    searching={searchingChoices.has(choice.id)}
                    onSearch={(searching) => setSearching(choice.id, searching)}
                    nameOf={nameOf}
                    onChange={(comparesWith) => setChoice(index, { comparesWith })}
                  />
                </div>
              ))}
              <button
                onClick={() => onSetChoices(nodeId, [...choices, { id: crypto.randomUUID(), name: `choice${choices.length + 1}`, when: '', comparesWith: [] }])}
                className="text-blue-500 hover:text-blue-600 text-start"
              >{t('pipeline.addChoice')}</button>
            </>
          )}
        </div>
      )}
      {!data.kind && (
        <>
          <RetryFields nodeId={nodeId} retry={data.retry ?? {}} onSetRetry={onSetRetry} />
          {data.failureRules && data.failureRules.length > 0 && <FailureRuleList rules={data.failureRules} nameOf={nameOf} />}
          <ItemFields nodeId={nodeId} settings={data} onSetItemSettings={onSetItemSettings} />
          <FixedValues values={data.fixedValues ?? {}} onRemove={(name) => onRemoveFixedValue(nodeId, name)} />
        </>
      )}
      {attempts && attempts.length > 0 && <AttemptList attempts={attempts} />}
    </div>
  );
}

const RETRY_FIELD_LABEL_KEY = {
  attempts: 'pipeline.retry.attempts',
  pauseMinutes: 'pipeline.retry.pauseMinutes',
  pauseGrowth: 'pipeline.retry.pauseGrowth',
  pauseSpread: 'pipeline.retry.pauseSpread',
  tryingMinutes: 'pipeline.retry.tryingMinutes',
} as const satisfies Record<RetryField, string>;

function RetryFields({ nodeId, retry, onSetRetry }: { nodeId: string; retry: RetrySettings; onSetRetry: (nodeId: string, retry: RetrySettings) => void }) {
  const { t } = useTranslation();
  const set = (field: RetryField, raw: string) => onSetRetry(nodeId, { ...retry, [field]: raw === '' ? undefined : Number(raw) });
  return (
    <div className="mt-2 pt-2 border-t border-zinc-200 dark:border-zinc-700 flex flex-col gap-1">
      <div className="text-zinc-400">{t('pipeline.retry.heading')}</div>
      {RETRY_FIELDS.map((field) => (
        <label key={field} className="flex items-center gap-1">
          <span className="w-28 text-zinc-400">{t(RETRY_FIELD_LABEL_KEY[field])}</span>
          <input
            type="number"
            min={field === 'attempts' || field === 'pauseGrowth' ? 1 : 0}
            step={field === 'attempts' ? 1 : 'any'}
            aria-label={t(RETRY_FIELD_LABEL_KEY[field])}
            disabled={field !== 'attempts' && retry.attempts === undefined}
            value={retry[field] ?? ''}
            onChange={(e) => set(field, e.target.value)}
            className={`${FIELD} disabled:opacity-40`}
          />
        </label>
      ))}
      <p className="text-[11px] leading-snug text-zinc-500 dark:text-zinc-400">{t('pipeline.retry.whatIsTriedAgain')}</p>
    </div>
  );
}

const ON_ITEM_ERROR_LABEL_KEY = {
  fail: 'pipeline.items.stop',
  continue: 'pipeline.items.goOn',
} as const satisfies Record<OnItemError, string>;

interface ItemFieldsProperties {
  nodeId: string;
  settings: ItemSettings;
  onSetItemSettings: (nodeId: string, settings: ItemSettings) => void;
}

function ItemFields({ nodeId, settings, onSetItemSettings }: ItemFieldsProperties) {
  const { t } = useTranslation();
  return (
    <div className="mt-2 pt-2 border-t border-zinc-200 dark:border-zinc-700 flex flex-col gap-1">
      <div className="text-zinc-400">{t('pipeline.items.heading')}</div>
      <label className="flex items-center gap-1">
        <span className="w-28 text-zinc-400">{t('pipeline.items.onItemError')}</span>
        <select
          aria-label={t('pipeline.items.onItemError')}
          value={settings.onItemError ?? 'fail'}
          onChange={(e) => onSetItemSettings(nodeId, { onItemError: e.target.value as OnItemError })}
          className={FIELD}
        >
          {ON_ITEM_ERROR.map((choice) => <option key={choice} value={choice}>{t(ON_ITEM_ERROR_LABEL_KEY[choice])}</option>)}
        </select>
      </label>
      <label className="flex items-center gap-1">
        <span className="w-28 text-zinc-400">{t('pipeline.items.itemsAtOnce')}</span>
        <input
          type="number"
          min={1}
          step={1}
          aria-label={t('pipeline.items.itemsAtOnce')}
          value={settings.itemsAtOnce ?? ''}
          onChange={(e) => onSetItemSettings(nodeId, { itemsAtOnce: e.target.value === '' ? null : Number(e.target.value) })}
          className={FIELD}
        />
      </label>
      <p className="text-[11px] leading-snug text-zinc-500 dark:text-zinc-400">{t('pipeline.items.explained')}</p>
    </div>
  );
}

function FixedValues({ values, onRemove }: { values: Record<string, TypedValue>; onRemove: (name: string) => void }) {
  const { t } = useTranslation();
  const sent = Object.entries(values).filter(([name, { value }]) => name !== 'wording' && value !== null);
  if (sent.length === 0) return null;
  return (
    <div className="mt-2 pt-2 border-t border-zinc-200 dark:border-zinc-700">
      <div className="text-zinc-400">{t('pipeline.fixedValues.heading')}</div>
      <ul aria-label={t('pipeline.fixedValues.heading')}>
        {sent.map(([name, { value }]) => (
          <li key={name} className="flex items-center gap-1">
            <span className="text-zinc-600 dark:text-zinc-300">{name}</span>
            <span className="flex-1 break-words">{String(value)}</span>
            <button
              onClick={() => onRemove(name)}
              aria-label={t('pipeline.fixedValues.remove', { name })}
              className="text-zinc-400 hover:text-red-400 px-1"
            >×</button>
          </li>
        ))}
      </ul>
    </div>
  );
}

function FailureRuleList({ rules, nameOf }: { rules: FailureRuleInformation[]; nameOf: (thingId: string) => string }) {
  const { t } = useTranslation();
  return (
    <div className="mt-2 pt-2 border-t border-zinc-200 dark:border-zinc-700">
      <div className="text-zinc-400">{t('pipeline.failureRules.heading')}</div>
      <ul aria-label={t('pipeline.failureRules.heading')} className="flex flex-col gap-1">
        {rules.map((rule) => (
          <li key={rule.id}>
            {t('pipeline.failureRules.row', {
              kind: rule.kindOfFailureIds.map(nameOf).join(', ') || rule.name,
              attempts: String(rule.values.attempts?.value ?? ''),
              pause: String(rule.values.pauseSeconds?.value ?? 0),
              growth: String(rule.values.pauseGrowth?.value ?? 1),
            })}
          </li>
        ))}
      </ul>
    </div>
  );
}

function AttemptList({ attempts }: { attempts: AttemptInformation[] }) {
  const { t } = useTranslation();
  return (
    <div className="mt-2 pt-2 border-t border-zinc-200 dark:border-zinc-700">
      <div className="text-zinc-400">{t('pipeline.attempts.heading')}</div>
      <ul aria-label={t('pipeline.attempts.heading')} className="flex flex-col gap-1">
        {attempts.map((attempt) => (
          <li key={attempt.number} className="flex flex-col">
            <span>
              {t('pipeline.attempts.row', {
                number: attempt.number, status: attempt.status,
                started: attempt.startedUtc.slice(11, 19), finished: attempt.finishedUtc.slice(11, 19),
              })}
            </span>
            {attempt.error && <span className="text-rose-600 dark:text-rose-300 break-words">{attempt.error}</span>}
          </li>
        ))}
      </ul>
    </div>
  );
}

interface PassedOnProperties {
  nodeId: string;
  data: PipelineNodeData;
  standsForOptions: PipelineNamed[];
  nameOf: (thingId: string) => string;
  onSetStandsFor: (nodeId: string, thingId: string) => void;
  onSetPorts: (nodeId: string, ports: PortInformation[]) => void;
}

/** What a tell node tells or a follow-on node starts, and each value it passes on, named once for its in port and
 *  its out port. What it stands for stays listed after it stops being offered, because a select whose value is not
 *  among its options shows the first one instead. */
function PassedOn({ nodeId, data, standsForOptions, nameOf, onSetStandsFor, onSetPorts }: PassedOnProperties) {
  const { t } = useTranslation();
  const standing = data.standsForId;
  const listed = standing && !standsForOptions.some((option) => option.id === standing)
    ? [{ id: standing, name: nameOf(standing) }, ...standsForOptions]
    : standsForOptions;
  const taken = data.ports.filter((port) => port.direction === 'in');
  const standsForLabel = data.kind === 'tell' ? t('pipeline.tells') : t('pipeline.starts');

  return (
    <div className="flex flex-col gap-1">
      <div className="flex items-center gap-1">
        <span className="w-16 text-zinc-400">{standsForLabel}</span>
        <select aria-label={standsForLabel} value={standing ?? ''} onChange={(e) => onSetStandsFor(nodeId, e.target.value)} className={FIELD}>
          {listed.map((option) => <option key={option.id} value={option.id}>{option.name}</option>)}
        </select>
      </div>
      <div className="text-zinc-400 mt-2">{t('pipeline.passesOn')}</div>
      {taken.map((port, index) => (
        <div key={port.portId} className="flex items-center gap-1">
          <input
            aria-label={t('pipeline.portName', { index: index + 1 })}
            value={port.portName}
            onChange={(e) => onSetPorts(nodeId, renamePassedOn(data.ports, port.portId, e.target.value))}
            className={FIELD}
          />
          <button
            onClick={() => onSetPorts(nodeId, removePassedOn(data.ports, port.portId))}
            aria-label={t('pipeline.removePort', { name: port.portName })}
            className="text-zinc-400 hover:text-red-400 px-1"
          >×</button>
        </div>
      ))}
      <button
        onClick={() => onSetPorts(nodeId, [...data.ports, ...passedOn(`port${taken.length + 1}`)])}
        className="mt-1 text-blue-500 hover:text-blue-600 text-start"
      >{t('pipeline.addPort')}</button>
    </div>
  );
}

interface WaitSettingsProperties {
  nodeId: string;
  data: PipelineNodeData;
  choices: WaitChoices;
  nameOf: (thingId: string) => string;
  onSetWait: (nodeId: string, wait: WaitSetting) => void;
}

/** The state a wait box waits for, grouped by the kind each state judges, and the predicate it follows once the
 *  state is entered. The predicate followed stays listed when another state's kind offers it no longer, because a
 *  select whose value is not among its options shows the first one instead. */
function WaitSettings({ nodeId, data, choices, nameOf, onSetWait }: WaitSettingsProperties) {
  const { t } = useTranslation();
  const kinds = [...new Set(choices.states.map((state) => state.judgedKindName))];
  const judged = choices.states.find((state) => state.id === data.waitsFor)?.judgedKindId;
  const offered = choices.predicatesFrom(judged);
  const following = data.follows;
  const predicates = following && !offered.some((predicate) => predicate.Id === following)
    ? [{ Id: following, Name: nameOf(following), Properties: {} }, ...offered]
    : offered;

  return (
    <div className="flex flex-col gap-1">
      <label className="flex items-center gap-1">
        <span className="w-16 text-zinc-400">{t('pipeline.waitsFor')}</span>
        <select
          aria-label={t('pipeline.waitsFor')}
          value={data.waitsFor ?? ''}
          onChange={(e) => onSetWait(nodeId, { waitsFor: e.target.value || undefined, follows: following })}
          className={FIELD}
        >
          <option value="">{t('pipeline.nothingChosen')}</option>
          {kinds.map((kind) => (
            <optgroup key={kind} label={kind || t('pipeline.judgesNoKind')}>
              {choices.states.filter((state) => state.judgedKindName === kind)
                .map((state) => <option key={state.id} value={state.id}>{state.name}</option>)}
            </optgroup>
          ))}
        </select>
      </label>
      <label className="flex items-center gap-1">
        <span className="w-16 text-zinc-400">{t('pipeline.followsAlong')}</span>
        <select
          aria-label={t('pipeline.followsAlong')}
          value={following ?? ''}
          onChange={(e) => onSetWait(nodeId, { waitsFor: data.waitsFor, follows: e.target.value || undefined })}
          className={FIELD}
        >
          <option value="">{t('pipeline.nothingChosen')}</option>
          {predicates.map((predicate) => <option key={predicate.Id} value={predicate.Id}>{nameOf(predicate.Id)}</option>)}
        </select>
      </label>
      <WaitLimitField nodeId={nodeId} data={data} onSetWait={onSetWait} />
    </div>
  );
}

interface RelateSettingsProperties {
  nodeId: string;
  data: PipelineNodeData;
  choices: RelateChoices;
  onSetStandsFor: (nodeId: string, thingId: string) => void;
  onSetWait: (nodeId: string, wait: WaitSetting) => void;
}

/** A loaded box standing for something the orchestrator would refuse keeps it listed, so nothing changes until the person chooses. */
function RelateSettings({ nodeId, data, choices, onSetStandsFor, onSetWait }: RelateSettingsProperties) {
  const { t } = useTranslation();
  const standing = data.standsForId;
  const reading = standing ? choices.readingOf(standing) : undefined;
  const listed = standing && reading && !choices.predicates.some((predicate) => predicate.id === standing)
    ? [{ id: standing, name: reading.name }, ...choices.predicates]
    : choices.predicates;

  return (
    <div className="flex flex-col gap-1">
      <label className="flex items-center gap-1">
        <span className="w-16 text-zinc-400">{t('pipeline.relatesAlong')}</span>
        <select
          aria-label={t('pipeline.relatesAlong')}
          value={standing ?? ''}
          onChange={(e) => onSetStandsFor(nodeId, e.target.value)}
          className={FIELD}
        >
          <option value="">{t('pipeline.nothingChosen')}</option>
          {listed.map((predicate) => <option key={predicate.id} value={predicate.id}>{predicate.name}</option>)}
        </select>
      </label>
      {choices.predicates.length === 0 && <div className="text-zinc-400">{t('pipeline.noRelatablePredicate')}</div>}
      {reading?.refusal && <div role="alert" className="text-amber-600 dark:text-amber-400">{reading.refusal}</div>}
      {reading?.state && (
        <div className="flex items-center gap-1">
          <span className="w-16 text-zinc-400">{t('pipeline.waitsFor')}</span>
          <span>{reading.state}</span>
        </div>
      )}
      {reading?.service && (
        <div className="flex items-center gap-1">
          <span className="w-16 text-zinc-400">{t('pipeline.callsService')}</span>
          <span>{reading.service}</span>
        </div>
      )}
      <WaitLimitField nodeId={nodeId} data={data} onSetWait={onSetWait} />
    </div>
  );
}

type WaitClock = 'model' | 'real';

function WaitLimitField({ nodeId, data, onSetWait }: { nodeId: string; data: PipelineNodeData; onSetWait: (nodeId: string, wait: WaitSetting) => void }) {
  const { t } = useTranslation();
  const [chosenClock, setChosenClock] = useState<WaitClock>('model');
  const heldClock: WaitClock | undefined =
    data.waitsAtMostRealMinutes !== undefined ? 'real' : data.waitsAtMostMinutes !== undefined ? 'model' : undefined;
  const clock = heldClock ?? chosenClock;
  const minutes = clock === 'real' ? data.waitsAtMostRealMinutes : data.waitsAtMostMinutes;
  const label = t(clock === 'real' ? 'pipeline.waitsAtMostRealMinutes' : 'pipeline.waitsAtMostMinutes');

  const chooseClock = (chosen: WaitClock) => {
    setChosenClock(chosen);
    if (minutes !== undefined && chosen !== clock)
      onSetWait(nodeId, chosen === 'real'
        ? { waitsAtMostMinutes: undefined, waitsAtMostRealMinutes: minutes }
        : { waitsAtMostMinutes: minutes, waitsAtMostRealMinutes: undefined });
  };
  const setMinutes = (value: number | undefined) =>
    onSetWait(nodeId, clock === 'real' ? { waitsAtMostRealMinutes: value } : { waitsAtMostMinutes: value });

  return (
    <>
      <label className="flex items-center gap-1">
        <span className="w-16 text-zinc-400">{t('pipeline.waitClock')}</span>
        <select
          aria-label={t('pipeline.waitClock')}
          value={clock}
          onChange={(e) => chooseClock(e.target.value as WaitClock)}
          className={FIELD}
        >
          <option value="model">{t('pipeline.modelMinutes')}</option>
          <option value="real">{t('pipeline.realMinutes')}</option>
        </select>
      </label>
      <label className="flex items-center gap-1">
        <span className="w-16 text-zinc-400">{label}</span>
        <input
          type="number"
          min={1}
          step={1}
          aria-label={label}
          placeholder={t('pipeline.noTimeLimit')}
          value={minutes ?? ''}
          onChange={(e) => setMinutes(e.target.value === '' ? undefined : Number(e.target.value))}
          className={FIELD}
        />
      </label>
    </>
  );
}

interface ComparedThingsProperties {
  index: number;
  comparesWith: string[];
  offered: VosThing[];
  widerList: VosThing[];
  searching: boolean;
  onSearch: (searching: boolean) => void;
  nameOf: (thingId: string) => string;
  onChange: (comparesWith: string[]) => void;
}

/** Adding lists only what the node's in ports offer until the person turns on the search of every Thing of
 *  their kinds, which turns off after each addition. */
function ComparedThings({ index, comparesWith, offered, widerList, searching, onSearch, nameOf, onChange }: ComparedThingsProperties) {
  const { t } = useTranslation();
  const [additions, setAdditions] = useState(0);
  const offeredIds = new Set(offered.map((thing) => thing.Id));
  const listed = searching ? [...offered, ...widerList.filter((thing) => !offeredIds.has(thing.Id))] : offered;
  const addable = listed.filter((thing) => !comparesWith.includes(thing.Id));

  return (
    <div className="flex flex-col gap-0.5">
      <div className="text-zinc-400">{t('pipeline.comparesWithLabel')}</div>
      {comparesWith.map((thingId) => (
        <div key={thingId} className="flex items-center gap-1">
          <span className="flex-1 truncate">{nameOf(thingId)}</span>
          <button
            onClick={() => onChange(comparesWith.filter((compared) => compared !== thingId))}
            aria-label={t('pipeline.removeCompared', { name: nameOf(thingId) })}
            className="text-zinc-400 hover:text-red-400 px-1"
          >×</button>
        </div>
      ))}
      <ThingPicker
        key={additions}
        things={addable}
        value=""
        placeholder={t('pipeline.addCompared', { index })}
        onChange={(thingId) => {
          onChange([...comparesWith, thingId]);
          onSearch(false);
          setAdditions((count) => count + 1);
        }}
      />
      <label className="flex items-center gap-1 text-zinc-500">
        <input type="checkbox" checked={searching} onChange={(e) => onSearch(e.target.checked)} />
        {t('pipeline.searchOfferedKinds')}
      </label>
      {searching && (
        <div role="status" className="text-zinc-500">{t('pipeline.ofTheOfferedKinds', { count: widerList.length })}</div>
      )}
    </div>
  );
}
