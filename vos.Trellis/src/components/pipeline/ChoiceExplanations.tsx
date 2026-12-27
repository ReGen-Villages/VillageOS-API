import { useTranslation } from 'react-i18next';
import type { VosThing } from '@tendril-ui/tendril';
import { CHOICE_TEXTS, type ChoiceTexts } from '../../pipeline/model';

interface AppliesTo {
  /** Only the first few, and of those only the ones the page holds, so there can be fewer than `count`. */
  names: string[];
  count: number;
}

export interface ChoiceExplanations {
  service: ChoiceTexts;
  textsOf: (thingId: string) => ChoiceTexts;
  /** Keyed by the offered Thing's identifier, without those that apply to nothing. */
  appliesTo: Record<string, AppliesTo>;
}

const TEXT_LABEL_KEY = {
  explanation: 'pipeline.explained.whatItDoes',
  whenToUse: 'pipeline.explained.whenToUse',
  example: 'pipeline.explained.example',
} as const satisfies Record<keyof ChoiceTexts, string>;

export function ExplanationTexts({ label, texts }: { label: string; texts: ChoiceTexts }) {
  const { t } = useTranslation();
  const stated = CHOICE_TEXTS.filter((text) => texts[text]);
  if (stated.length === 0) return null;
  return (
    <dl aria-label={label} className="flex flex-col gap-1 my-1 leading-snug">
      {stated.map((text) => (
        <div key={text}>
          <dt className="text-zinc-400">{t(TEXT_LABEL_KEY[text])}</dt>
          <dd className="text-zinc-600 dark:text-zinc-300 break-words">{texts[text]}</dd>
        </div>
      ))}
    </dl>
  );
}

interface OfferedChoicesProperties {
  offered: VosThing[];
  chosenId: string | undefined;
  explanations: ChoiceExplanations;
  nameOf: (thingId: string) => string;
}

export function OfferedChoices({ offered, chosenId, explanations, nameOf }: OfferedChoicesProperties) {
  const { t } = useTranslation();
  const { textsOf, appliesTo } = explanations;
  const explained = offered
    .map((thing) => ({ id: thing.Id, texts: textsOf(thing.Id) }))
    .filter(({ texts }) => Object.keys(texts).length > 0);
  const applying = offered.filter((thing) => appliesTo[thing.Id]);
  const listed = ({ names, count }: AppliesTo) => {
    const together = names.join(', ');
    if (names.length === count) return together;
    if (names.length === 0) return t('pipeline.explained.inAll', { total: count });
    return t('pipeline.explained.firstOfAll', { names: together, total: count });
  };
  return (
    <>
      {chosenId && <ExplanationTexts label={t('pipeline.explained.of', { name: nameOf(chosenId) })} texts={textsOf(chosenId)} />}
      {explained.length > 0 && (
        <details>
          <summary className="cursor-pointer text-blue-500 hover:text-blue-600">{t('pipeline.explained.explainAll')}</summary>
          {explained.map(({ id, texts }) => (
            <div key={id} className="mt-1 border-l-2 border-zinc-200 dark:border-zinc-700 pl-1">
              <div className="font-medium">{nameOf(id)}</div>
              <ExplanationTexts label={nameOf(id)} texts={texts} />
            </div>
          ))}
        </details>
      )}
      {applying.length > 0 && (
        <>
          <div className="text-zinc-400 mt-1">{t('pipeline.explained.appliesTo')}</div>
          <dl aria-label={t('pipeline.explained.appliesTo')} className="flex flex-col gap-1 leading-snug">
            {applying.map((thing) => (
              <div key={thing.Id}>
                <dt className="font-medium">{nameOf(thing.Id)}</dt>
                <dd className="text-zinc-600 dark:text-zinc-300 break-words">{listed(appliesTo[thing.Id])}</dd>
              </div>
            ))}
          </dl>
        </>
      )}
    </>
  );
}
