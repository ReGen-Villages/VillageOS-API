import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { ActionWidget, AskedValue } from '../types/dashboard';
import { asRows, relationshipTypeOf, type ResolveContext, type Row } from '../api/dashboardApi';
import { useBindings } from '../hooks/useBinding';
import { rostersForRow } from '../api/askedOptions';
import { useAskedOptions } from '../hooks/useAskedOptions';
import { useChangesSincePromotion } from '../hooks/useChangesSincePromotion';
import { useElementHeight } from '../hooks/useElementHeight';
import { shownText } from '../i18n/termWording';
import { tendrilWord } from '../i18n/words';
import type { DifferingLine, EndpointAnswer } from '../api/dashboardWrites';
import { statedForName } from '../wording/statedForName';
import { AskedFields } from './AskedFields';
import { ChangesOfARow } from './ChangesOfARow';
import { changesUnreadable } from './changeSentences';
import { choicesToSend, withChoices, type ChoiceOfALine, type Picked, type Side } from './differingLines';
import { correctionOf, sendChange } from './modelChange';
import { LinesKept, LinesToChoose } from './LinesToChoose';
import { ACTION_CLASS, MUTED_CLASS, QUIET_CLASS, REFUSAL_CLASS, SCROLL_BAR_CLASS, TEXT_CLASS } from './roleClasses';
import {
  asksOf, choiceLabelOf, complete, isOfferedOn, nameOf, offeredChoices, pressOf, sendPress, statesOfferedIn, type Entered, type OfferedChoice,
} from './writeRequest';

/* A row is a button's line and padding tall, with the gap between rows, in rem so the cap follows
   the font. A row whose asked fields wrap stands taller and the cap shows fewer of them, but never
   less than the whole first one: a minimum height wins over a maximum. */
const ROW_HEIGHT = '2rem';
const ROW_GAP = '0.75rem';

function capStyle(visibleRows: number | undefined, firstRowHeight: number) {
  if (!visibleRows) return undefined;
  return {
    maxHeight: `calc(${visibleRows} * ${ROW_HEIGHT} + ${visibleRows - 1} * ${ROW_GAP})`,
    minHeight: Math.ceil(firstRowHeight),
  };
}

const identifiersOf = (rows: Row[]) => rows.map((row) => String(row.id ?? ''));

/**
 * The one widget that acts on what it lists. Every other widget reports what the model holds;
 * this records what somebody decided about it.
 *
 * A press posts the row, the choice and whatever the row was asked for to the route the choice or
 * the specification names, relates the row to the Thing a choice the model offered stands for, or
 * corrects the row in the model, which is offered only to a person who may change the model.
 * It sends no actor: the session the request travels under is the only answer to who is asking,
 * and a body naming a person could name somebody else. What the write summons is not decided here
 * either: the write lays down a relationship or a Fact and the model decides what that wakes, which
 * is why nothing on this page knows a handler's name.
 */
export function ActionList({ widget, context }: { widget: ActionWidget; context: ResolveContext }) {
  const { i18n } = useTranslation();
  const [results, drawnResults, decidedResults, followedResults] = useBindings(
    [widget.rows, widget.writes.choicesFrom?.from, widget.decided?.rows, widget.changesSincePromotion?.follows],
    context,
  );
  const rows = asRows(results?.value);
  const drawn = asRows(drawnResults?.value);
  const decidedRows = asRows(decidedResults?.value);
  const changesAreAsked = widget.changesSincePromotion !== undefined && !results.loading && !followedResults.loading;
  const changes = useChangesSincePromotion(changesAreAsked ? identifiersOf(rows) : undefined, identifiersOf(asRows(followedResults?.value)), context);

  const mayChange = context.reads.changeModel !== undefined;
  const offered = useMemo(
    () => offeredChoices(widget, drawn, (row) => choiceLabelOf(row, i18n.language)).filter(({ choice }) => !choice.changes || mayChange),
    [widget, drawn, i18n.language, mayChange],
  );
  const states = useMemo(() => statesOfferedIn(widget, drawn, context.index), [widget, drawn, context.index]);
  const members = useBindings(states.map((offeredIn) => offeredIn.members), context).map((resolved) => asRows(resolved.value));
  const widgetAsks = useMemo(() => widget.asks ?? [], [widget.asks]);
  const widgetOptions = useAskedOptions(widgetAsks, context);

  const [refusal, setRefusal] = useState('');
  // Which row is mid-write. A second press before the first answers would record the decision
  // twice against the same row.
  const [writing, setWriting] = useState<string | null>(null);
  const [decided, setDecided] = useState<Record<string, string>>({});
  const [entered, setEntered] = useState<Record<string, Entered>>({});
  const [asking, setAsking] = useState<{ rowId: string; offered: OfferedChoice; rosters: Row[][]; unreadable: boolean } | null>(null);
  const [showingDecided, setShowingDecided] = useState(false);
  const [choosing, setChoosing] = useState<{ rowId: string; offered: OfferedChoice; lines: DifferingLine[]; picked: Picked; sent: ChoiceOfALine[] } | null>(null);
  const [kept, setKept] = useState<DifferingLine[]>([]);
  const [measureFirstRow, firstRowHeight] = useElementHeight();
  const firstRow = widget.visibleRows ? rows[0] ?? (showingDecided ? decidedRows[0] : undefined) : undefined;

  async function sent(row: Row, { choice, ...offeredAs }: OfferedChoice, choices: ChoiceOfALine[]): Promise<EndpointAnswer> {
    const thingId = String(row.id ?? '');
    const answers = entered[thingId] ?? {};
    if (choice.changes) {
      const { index, reads } = context;
      return sendChange(correctionOf({ changes: choice.changes, asked: asksOf(widget, choice), entered: answers, thingId, language: i18n.language, index }), reads);
    }
    const composed = pressOf(widget, row, { choice, ...offeredAs }, answers, (predicate) => relationshipTypeOf(predicate, context.index), (id) => context.index.byId.get(id)?.Name);
    return 'refusal' in composed
      ? { error: composed.refusal }
      : sendPress(withChoices(composed.writes, choices), context.reads, context.wordRefusal);
  }

  async function press(row: Row, choice: OfferedChoice, choices: ChoiceOfALine[] = []) {
    if (writing) return;
    const id = String(row.id ?? '');
    setWriting(id);
    setRefusal('');
    setKept([]);
    try {
      const answer = await sent(row, choice, choices);
      if (answer.toChoose?.length) {
        setAsking(null);
        setChoosing({ rowId: id, offered: choice, lines: answer.toChoose, picked: new Map(), sent: choices });
        return;
      }
      if (answer.error) {
        setRefusal(answer.error);
        return;
      }
      setDecided((was) => ({ ...was, [id]: answer.said ?? choice.choice.label }));
      setKept(answer.keptInTheProject ?? []);
      if (choice.choice.changes) setEntered((was) => ({ ...was, [id]: {} }));
      setAsking(null);
      setChoosing(null);
      context.wrote?.();
    } finally {
      setWriting(null);
    }
  }

  function pick(line: DifferingLine, side: Side) {
    setChoosing((was) => was && { ...was, picked: new Map(was.picked).set(line, side) });
  }

  function open(rowId: string, choice: OfferedChoice) {
    setAsking({ rowId, offered: choice, rosters: [], unreadable: false });
    const stillAsking = (was: typeof asking) => was?.rowId === rowId && was.offered === choice;
    rostersForRow(choice.choice.asks ?? [], context, rowId).then(
      (rosters) => setAsking((was) => (stillAsking(was) ? { ...was!, rosters } : was)),
      () => setAsking((was) => (stillAsking(was) ? { ...was!, unreadable: true } : was)),
    );
  }

  function fieldsFor(rowId: string, fields: AskedValue[], options: Row[][], byIdentifier = false) {
    return (
      <AskedFields
        fields={fields}
        options={options}
        entered={entered[rowId] ?? {}}
        onChange={(next) => setEntered((was) => ({ ...was, [rowId]: next }))}
        disabled={writing !== null}
        inline
        byIdentifier={byIdentifier}
      />
    );
  }

  const button = (key: string, label: string, disabled: boolean, onClick: () => void) => (
    <button
      key={key}
      type="button"
      disabled={disabled}
      onClick={onClick}
      className={`rounded px-3 py-1.5 text-sm ${ACTION_CLASS} disabled:opacity-50`}
    >
      {label}
    </button>
  );

  const cancelButton = (onClick: () => void) => (
    <button type="button" onClick={onClick} className={`rounded px-3 py-1.5 text-sm ${QUIET_CLASS}`}>
      {tendrilWord('cancel')}
    </button>
  );

  const shown = (row: Row) =>
    (widget.shows ?? [])
      .map((key) => statedForName(widget.reads?.[key], row[key]) ?? row[key])
      .filter((value) => value !== null && value !== undefined && value !== '')
      .map((value) => shownText(value, i18n.language))
      .join(' · ');
  const shownName = (row: Row) => shownText(nameOf(widget, row), i18n.language);

  return (
    <>
      {refusal && <p className={`mt-2 text-sm ${REFUSAL_CLASS}`}>{refusal}</p>}
      {kept.length > 0 && <LinesKept lines={kept} language={i18n.language} />}
      {changes.failure !== undefined && <p className={`mt-2 text-sm ${REFUSAL_CLASS}`}>{changesUnreadable(changes.failure)}</p>}
      {widget.decided && (
        <label className={`mt-2 flex items-center gap-2 text-sm ${QUIET_CLASS}`}>
          <input type="checkbox" checked={showingDecided} onChange={(event) => setShowingDecided(event.target.checked)} />
          {tendrilWord('showDecided')}
        </label>
      )}
      <div className={`mt-2 flex flex-col gap-3 ${widget.visibleRows ? `overflow-y-auto ${SCROLL_BAR_CLASS}` : ''}`} style={capStyle(widget.visibleRows, firstRow ? firstRowHeight : 0)}>
        {rows.map((row) => {
          const id = String(row.id ?? '');
          const already = decided[id];
          const changed = changes.byRecord.get(id);
          const asked = entered[id] ?? {};
          const pressable = !already || widget.writes.repeatable;
          const askingHere = asking?.rowId === id ? asking : null;
          const choosingHere = choosing?.rowId === id ? choosing : null;
          return (
            <div key={id} ref={row === firstRow ? measureFirstRow : undefined} className="flex flex-wrap items-center gap-2" data-decided={Boolean(already)}>
              <span className={`min-w-40 text-sm ${TEXT_CLASS}`}>{shownName(row)}</span>
              <span className={`flex-1 text-sm ${MUTED_CLASS}`}>{shown(row)}</span>
              {already && <span className={`text-sm ${MUTED_CLASS}`}>{already}</span>}
              {!already && changed && <ChangesOfARow record={changed} language={i18n.language} />}
              {pressable && askingHere && (
                <>
                  {fieldsFor(id, asksOf(widget, askingHere.offered.choice), askingHere.rosters, askingHere.offered.choice.changes !== undefined)}
                  {askingHere.unreadable && <span className={`text-sm ${REFUSAL_CLASS}`}>{tendrilWord('rosterUnreadable')}</span>}
                  {button('confirm', askingHere.offered.choice.label, writing !== null || askingHere.unreadable || !complete(asksOf(widget, askingHere.offered.choice), asked), () => void press(row, askingHere.offered))}
                  {cancelButton(() => setAsking(null))}
                </>
              )}
              {pressable && choosingHere && (
                <>
                  <LinesToChoose lines={choosingHere.lines} picked={choosingHere.picked} onPick={pick} disabled={writing !== null} language={i18n.language} />
                  {button('choose', choosingHere.offered.choice.label, writing !== null || choosingHere.picked.size < choosingHere.lines.length, () => void press(row, choosingHere.offered, choicesToSend(choosingHere.sent, choosingHere.picked)))}
                  {cancelButton(() => setChoosing(null))}
                </>
              )}
              {pressable && !askingHere && !choosingHere && (
                <>
                  {widgetAsks.length > 0 && offered.some(({ choice }) => !choice.changes) && fieldsFor(id, widgetAsks, widgetOptions)}
                  {offered.filter((choice) => isOfferedOn(id, choice, states, members)).map((choice) => {
                    const ownAsks = choice.choice.asks;
                    if (ownAsks) return button(choice.key, choice.choice.label, writing !== null, () => open(id, choice));
                    return button(choice.key, choice.choice.label, writing !== null || !complete(asksOf(widget, choice.choice), asked), () => void press(row, choice));
                  })}
                </>
              )}
            </div>
          );
        })}
        {showingDecided &&
          decidedRows.map((row) => (
            <div key={String(row.id ?? '')} ref={row === firstRow ? measureFirstRow : undefined} className="flex flex-wrap items-center gap-2" data-decided>
              <span className={`min-w-40 text-sm ${TEXT_CLASS}`}>{shownName(row)}</span>
              <span className={`flex-1 text-sm ${MUTED_CLASS}`}>{shown(row)}</span>
              <span className={`text-sm ${MUTED_CLASS}`}>{String(row[widget.decided!.decision] ?? '')}</span>
            </div>
          ))}
      </div>
    </>
  );
}
