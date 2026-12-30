import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { ResolveContext, ShareBoxPart, SharePart, ShareBoxesWidget } from '@tendril-ui/tendril';
import { asRows, movedShare, nullableNumber, shareBoxParts, shareOfHundred, useBindings } from '@tendril-ui/tendril';
import { useStudyEditing, type StudyEditing } from '../../../study/studyEditing';
import { usePopUps } from '../popUps';
import { formatNumber } from './format';
import { Refusal } from './InputControl';
import { WidgetCard } from './WidgetCard';

interface Box extends SharePart {
  isKnown: boolean;
  label: string;
  colour: string;
  amount: number | null;
  popUp: string | null;
  inputId: string | null;
  unsaved: number | null;
}

export function ShareBoxes({ widget, context }: { widget: ShareBoxesWidget; context: ResolveContext }) {
  const { t, i18n } = useTranslation();
  const editing = useStudyEditing();
  const popUps = usePopUps();
  const [stopped, setStopped] = useState<{ id: string; at: number } | null>(null);
  const [rows] = useBindings([widget.rows], context);

  const boxes = shareBoxParts(asRows(rows.value), widget, context.index, i18n.language).map((part) => boxOf(part, widget, editing));
  const unsaved = new Map(boxes.flatMap((box) => (box.unsaved === null ? [] : [[box.id, box.unsaved] as const])));

  const percent = (share: number | null) => formatNumber(shareOfHundred(share), 'percent1');
  const shareShown = (box: Box) => box.unsaved ?? box.share;

  function move(box: Box, inputId: string, by: number) {
    const shown = shareShown(box);
    const { share, stoppedAt } = movedShare(box, shown + by, boxes, unsaved);
    setStopped(stoppedAt === undefined ? null : { id: box.id, at: stoppedAt });
    if (share !== shown)
      editing?.edit({ thingId: box.id, inputId, value: share }, share > Math.min(box.share, shown) ? 'taken' : 'given');
  }

  return (
    <WidgetCard title={widget.title} hint={widget.hint}>
      <div className="mt-2 flex flex-wrap gap-3">
        {boxes.map((box) => {
          const { inputId, popUp } = box;
          const refusal = inputId === null ? undefined : editing?.refusal(box.id, inputId);
          const isOpen = popUp !== null && popUps?.opened === popUp;
          return (
            <div
              key={box.id}
              role="group"
              aria-label={box.label}
              aria-busy={box.unsaved !== null}
              className={`relative min-w-40 flex-1 rounded-md border-2 p-3 ${isOpen ? '' : 'border-zinc-200 dark:border-zinc-800'}`}
              style={isOpen ? { borderColor: box.colour } : undefined}
            >
              <div className="flex items-center gap-1.5 text-sm font-semibold">
                <i className="inline-block h-2.5 w-2.5 rounded-sm" style={{ background: box.colour }} aria-hidden="true" />
                {popUp !== null && popUps ? (
                  <button
                    type="button"
                    aria-pressed={isOpen}
                    onClick={() => popUps.open(popUp, box.label)}
                    className="after:absolute after:inset-0"
                  >
                    {box.label}
                  </button>
                ) : (
                  <span>{box.label}</span>
                )}
              </div>
              <div className="mt-1 flex items-center gap-2 tabular-nums">
                {inputId !== null && (
                  <MoveButton name={t('widgets.shareBoxes.less', { part: box.label })} sign="−" onPress={() => move(box, inputId, -box.step)} />
                )}
                <span className="text-lg font-bold">{percent(box.isKnown || box.unsaved !== null ? shareShown(box) : null)}</span>
                {inputId !== null && (
                  <MoveButton name={t('widgets.shareBoxes.more', { part: box.label })} sign="+" onPress={() => move(box, inputId, box.step)} />
                )}
              </div>
              {box.amount !== null && (
                <span className={`text-xs text-zinc-500 dark:text-zinc-400 ${box.unsaved === null ? '' : 'opacity-50'}`}>
                  {[formatNumber(box.amount, widget.format), widget.unit].filter(Boolean).join(' ')}
                </span>
              )}
              {stopped?.id === box.id && (
                <p role="status" className="mt-1 text-xs">{t('widgets.shareBoxes.most', { share: percent(stopped.at) })}</p>
              )}
              {refusal && <Refusal reason={refusal} />}
            </div>
          );
        })}
      </div>
    </WidgetCard>
  );
}

function MoveButton({ name, sign, onPress }: { name: string; sign: string; onPress: () => void }) {
  return (
    <button
      type="button"
      aria-label={name}
      onClick={onPress}
      className="relative z-10 h-7 w-7 rounded-md border border-zinc-300 text-base leading-none dark:border-zinc-700"
    >
      {sign}
    </button>
  );
}

function boxOf({ row, input, id, label, percent, amount }: ShareBoxPart, widget: ShareBoxesWidget, editing: StudyEditing | null): Box {
  const inputId = editing && input.isEditable && input.inputId ? input.inputId : null;
  const popUp = widget.popUpKey === undefined ? null : row[widget.popUpKey];
  const laidOver = widget.laidOverKey === undefined ? null : nullableNumber(row[widget.laidOverKey]);
  return {
    id,
    label,
    colour: String(row[widget.colourKey] ?? ''),
    share: percent ?? 0,
    isKnown: percent !== null,
    most: input.highest ?? null,
    step: input.step ?? 1,
    laidOver: (laidOver ?? 0) > 0,
    amount,
    popUp: popUp ? String(popUp) : null,
    inputId,
    unsaved: inputId === null ? null : nullableNumber(editing?.unsaved(id, inputId)?.value),
  };
}
