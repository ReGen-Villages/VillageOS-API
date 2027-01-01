/**
 * The model declares what a theme looks like, so the report a submitter sees is a grid of coloured cards and
 * adding one is a template edit. A card shows what the section's `card` declares, a click opens the section's
 * widgets, and a strip under the grid repeats each reading. A section naming no theme is not drawn here.
 */
import { useCallback, useEffect, useId, useMemo, useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ArrowLeft, Check, Maximize2 } from 'lucide-react';
import { DynamicIcon, iconNames, type IconName } from 'lucide-react/dynamic';
import type { PageSource, ResolveContext, SourcesSpecification } from '@tendril-ui/tendril';
import { creditsFor, pageSourcesOf, propertiesShownBy, sourcesWaitedFor, useBindings } from '@tendril-ui/tendril';
import type { DashboardSection, DeclaredTheme, TermWording, Widget } from '@tendril-ui/tendril';
import { unitIn, wordsInLanguage } from '@tendril-ui/tendril';
import { DESKTOP_WIDTH, useIsWide } from '../../hooks/useIsWide';
import { inkFor } from '../../utils/colors';
import { Bulletin } from './Bulletin';
import { answersOf, cardBindings, cardFigures, listed, type CardFigures } from './cardFigures';
import { DRAWN_AS_SMALL_PICTURES, SmallPicture, type Answers } from './widgets/smallPicture';
import { TableInPlace } from './widgets/tableInPlace';
import { WidgetRenderer } from './widgets/WidgetRenderer';

/* Membership is asked once per tile on every render, against every name the icon set ships — a scan
   of the list would repeat that walk each time. */
const ICON_NAMES: ReadonlySet<string> = new Set(iconNames);

/** The face a tile takes where the model names a theme it does not declare, or declares no colour. */
const NEUTRAL_FACE = '#d4d4d8';

type View =
  | { kind: 'grid' }
  | { kind: 'gallery'; tile: number }
  | { kind: 'widget'; tile: number; card: number };

interface Tile {
  section: DashboardSection;
  theme: DeclaredTheme | undefined;
}

/** A section's own title is the page author's choice and wins; otherwise the theme's words in the page
 *  language, otherwise the theme's name. */
function nameOf({ section, theme }: Tile, wording: TermWording, language: string): string {
  return section.title ?? (theme && (wordsInLanguage(wording[theme.name], language) ?? theme.name)) ?? section.theme!;
}

/** The themed sections in the order the themes declare; a section whose theme the model does not
 *  order, or does not declare, comes after every ordered one in the order the specification lists them. */
function tilesOf(sections: DashboardSection[], themes: DeclaredTheme[]): Tile[] {
  const byId = new Map(themes.map((theme) => [theme.id, theme]));
  return sections
    .filter((section) => section.theme !== undefined)
    .map((section) => ({ section, theme: byId.get(section.theme!) }))
    .sort((left, right) => (left.theme?.order ?? Infinity) - (right.theme?.order ?? Infinity));
}

/** Every card's bindings are asked in one call, so a card and its strip entry read the same answers. */
function useCardFigures(tiles: Tile[], context: ResolveContext, translate: (text: string) => string): (CardFigures | null)[] {
  const { i18n } = useTranslation();
  const asked = tiles.map((tile) => cardBindings(tile.section.card));
  const answers = answersOf(useBindings(asked.flat(), context));
  return tiles.map((tile, at) => {
    if (answers === null) return null;
    const from = asked.slice(0, at).reduce((before, bindings) => before + bindings.length, 0);
    return cardFigures(tile.section.card, answers.slice(from, from + asked[at].length), translate, i18n.language);
  });
}

export type FactsLayout = 'row' | 'list';

export function ThemedTiles({
  sections,
  themes,
  wording,
  context,
  translate,
  facts,
  sources,
}: {
  sections: DashboardSection[];
  themes: DeclaredTheme[];
  wording: TermWording;
  context: ResolveContext;
  /** Words a card's unit, detail sentence and tick in the page language, from the specification's translations. */
  translate: (text: string) => string;
  /** The page's facts, drawn as a row over the cards and over an opened topic, and as a list beside the heading of a chart opened full width. */
  facts?: (layout: FactsLayout) => ReactNode;
  sources?: SourcesSpecification;
}) {
  const { t, i18n } = useTranslation();
  const tiles = useMemo(() => tilesOf(sections, themes), [sections, themes]);
  const figures = useCardFigures(tiles, context, translate);
  const pageSources = useMemo(
    () => pageSourcesOf(sources, context.scopeId, context.index, i18n.language),
    [sources, context.scopeId, context.index, i18n.language],
  );
  const [view, setView] = useState<View>({ kind: 'grid' });
  const isWide = useIsWide(DESKTOP_WIDTH);

  useEffect(() => {
    if (view.kind === 'grid') return;
    const stepBack = (event: KeyboardEvent) => {
      if (event.key !== 'Escape' || event.defaultPrevented) return;
      setView(view.kind === 'widget' ? { kind: 'gallery', tile: view.tile } : { kind: 'grid' });
    };
    window.addEventListener('keydown', stepBack);
    return () => window.removeEventListener('keydown', stepBack);
  }, [view]);

  if (tiles.length === 0) return null;

  if (view.kind === 'grid') {
    return (
      <>
        {facts?.('row')}
        <div className="mt-4 grid grid-cols-2 gap-4 sm:grid-cols-3 lg:grid-cols-5">
          {tiles.map((tile, at) => (
            <ThemeCard
              key={at}
              tile={tile}
              name={nameOf(tile, wording, i18n.language)}
              figures={figures[at]}
              onOpen={() => setView({ kind: 'gallery', tile: at })}
            />
          ))}
        </div>
        <ul className="mt-4 grid grid-cols-2 gap-x-6 gap-y-2 text-sm sm:grid-cols-5">
          {tiles.map((tile, at) => (
            <StripEntry
              key={at}
              tile={tile}
              name={nameOf(tile, wording, i18n.language)}
              figures={figures[at]}
            />
          ))}
        </ul>
      </>
    );
  }

  const { section } = tiles[view.tile];
  const gallery = section.widgets;
  const heading = nameOf(tiles[view.tile], wording, i18n.language);

  if (view.kind === 'widget') {
    return (
      <div className="mt-4">
        <div className="flex flex-wrap gap-x-4">
          <BackButton label={t('tiles.allCharts', { topic: heading })} onClick={() => setView({ kind: 'gallery', tile: view.tile })} />
          <BackButton label={t('tiles.backToTopics')} onClick={() => setView({ kind: 'grid' })} />
        </div>
        <div className="mb-3 flex flex-wrap items-start justify-between gap-4">
          <TopicHeading name={heading} section={section} figures={figures[view.tile]} />
          {facts?.('list')}
        </div>
        <ChartOrItsTable>
          <WidgetRenderer widget={gallery[view.card]} context={context} />
        </ChartOrItsTable>
      </div>
    );
  }

  const openedTopic = (
    <div className="mt-4">
      <BackButton label={t('tiles.backToTopics')} onClick={() => setView({ kind: 'grid' })} />
      <div className="mb-3">
        <TopicHeading name={heading} section={section} figures={figures[view.tile]} />
      </div>
      {section.layout === 'bulletin' ? (
        <Bulletin key={view.tile} section={section} context={context} isWide={isWide} />
      ) : (
        <>
          <div className="grid grid-cols-2 gap-4 sm:grid-cols-3 lg:grid-cols-5">
            {gallery.map((widget, at) => DRAWN_AS_SMALL_PICTURES.has(widget.type) && (
              <ChartTile
                key={at}
                widget={widget}
                context={context}
                pageSources={pageSources}
                onOpen={() => setView({ kind: 'widget', tile: view.tile, card: at })}
              />
            ))}
          </div>
          <div className="mt-4 grid grid-cols-1 gap-4 sm:grid-cols-2">
            {gallery.map((widget, at) => !DRAWN_AS_SMALL_PICTURES.has(widget.type) && (
              <div key={at} className="relative">
                <WidgetRenderer widget={widget} context={context} />
                <button
                  type="button"
                  onClick={() => setView({ kind: 'widget', tile: view.tile, card: at })}
                  aria-label={t('tiles.open', { title: widget.title ?? '' })}
                  className="absolute top-3 end-3 rounded-md p-1.5 text-zinc-400 hover:bg-zinc-100 hover:text-zinc-700 dark:hover:bg-zinc-700 dark:hover:text-zinc-200"
                >
                  <Maximize2 size={14} aria-hidden="true" />
                </button>
              </div>
            ))}
          </div>
        </>
      )}
      <Credit credits={creditsFor(pageSources, propertiesShownBy(gallery))} />
    </div>
  );

  return (
    <>
      {facts?.('row')}
      {openedTopic}
    </>
  );
}

function ChartOrItsTable({ children }: { children: ReactNode }) {
  const [shown, setShown] = useState(false);
  return <TableInPlace.Provider value={{ shown, setShown }}>{children}</TableInPlace.Provider>;
}

function Credit({ credits }: { credits: string[] }) {
  const { t, i18n } = useTranslation();
  if (credits.length === 0) return null;
  return <p className="mt-4 text-xs text-zinc-500 dark:text-zinc-400">{t('tiles.credit', { credits: listed(credits, i18n.language) })}</p>;
}

function ChartTile({
  widget,
  context,
  pageSources,
  onOpen,
}: {
  widget: Widget;
  context: ResolveContext;
  pageSources: PageSource[];
  onOpen: () => void;
}) {
  const { t, i18n } = useTranslation();
  const waitedFor = useMemo(() => sourcesWaitedFor(pageSources, propertiesShownBy([widget])), [pageSources, widget]);
  const [answers, setAnswers] = useState<Answers>('waiting');
  const [failure, setFailure] = useState<string>();
  const [drawsNothing, setDrawsNothing] = useState(false);
  const [timesAsked, setTimesAsked] = useState(1);
  const report = useCallback((reported: Answers, words?: string) => {
    setAnswers(reported);
    setFailure(words);
  }, []);
  const picture = useMemo(
    () => ({ answers, report, drawsNothing, reportDrawsNothing: setDrawsNothing }),
    [answers, report, drawsNothing],
  );
  const press = () => {
    if (answers !== 'failed') return onOpen();
    setAnswers('waiting');
    setDrawsNothing(false);
    setTimesAsked((times) => times + 1);
  };

  return (
    <div
      role="button"
      tabIndex={0}
      aria-label={widget.title ?? ''}
      onClick={press}
      onKeyDown={(event) => {
        if (event.key !== 'Enter' && event.key !== ' ') return;
        event.preventDefault();
        press();
      }}
      className="cursor-pointer rounded-lg border border-zinc-200 bg-white p-3 text-start hover:border-zinc-400 focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500 dark:border-zinc-700 dark:bg-zinc-800"
    >
      <SmallPicture.Provider value={picture}>
        <WidgetRenderer key={timesAsked} widget={widget} context={context} />
      </SmallPicture.Provider>
      {answers === 'waiting' && (
        <p className="mt-1 text-xs text-zinc-500 dark:text-zinc-400">
          {waitedFor.length > 0 ? t('tiles.waitingFor', { sources: listed(waitedFor, i18n.language) }) : t('tiles.waiting')}
        </p>
      )}
      {answers === 'arrived' && drawsNothing && (
        <p className="mt-1 text-xs text-zinc-500 dark:text-zinc-400">{t('tiles.notAssessed')}</p>
      )}
      {answers === 'failed' && failure && <p className="mt-1 text-xs text-red-700 dark:text-red-400">{failure}</p>}
      {answers === 'failed' && <p className="mt-1 text-xs text-red-700 dark:text-red-400">{failure ? t('tiles.askAgain') : t('tiles.failed')}</p>}
    </div>
  );
}

function BackButton({ label, onClick }: { label: string; onClick: () => void }) {
  return (
    <button
      type="button"
      onClick={onClick}
      className="mb-3 inline-flex items-center gap-1.5 text-sm text-zinc-500 hover:text-zinc-900 dark:text-zinc-400 dark:hover:text-zinc-100"
    >
      <ArrowLeft size={14} aria-hidden="true" />
      {label}
    </button>
  );
}

/** A section that declares no reading is not assessed only when it also holds no widget. */
function isNotAssessed(section: DashboardSection, figures: CardFigures): boolean {
  return figures.reading === null && (section.card?.reading !== undefined || section.widgets.length === 0);
}

type AbsentReading = 'tiles.waitingForItsReading' | 'tiles.notAssessed';

function absentReading(section: DashboardSection, figures: CardFigures): AbsentReading | null {
  if (!isNotAssessed(section, figures)) return null;
  return figures.waiting ? 'tiles.waitingForItsReading' : 'tiles.notAssessed';
}

function ThemeCard({
  tile,
  name,
  figures,
  onOpen,
}: {
  tile: Tile;
  name: string;
  figures: CardFigures | null;
  onOpen: () => void;
}) {
  const { t } = useTranslation();
  const { section, theme } = tile;
  const figuresId = useId();
  const absent = figures === null ? null : absentReading(section, figures);
  const face = theme?.colour ?? NEUTRAL_FACE;
  const ink = inkFor(face) === 'dark' ? 'text-zinc-800' : 'text-white';
  const shape = `flex min-h-32 flex-col gap-2 rounded-2xl p-4 text-start ${ink}`;

  const content = (
    <>
      <span className="flex items-center gap-2">
        <ThemeIcon name={theme?.icon ?? null} />
        <span className="flex-1 text-sm font-semibold">{name}</span>
        {figures?.ticked && (
          <span role="img" aria-label={figures.tickWords || undefined}>
            <Check size={16} aria-hidden="true" />
          </span>
        )}
      </span>
      {figures !== null && (
        <span id={figuresId} className="flex flex-col gap-1">
          {figures.reading !== null && (
            <span className="flex items-baseline gap-1.5">
              <span className="text-2xl font-bold tabular-nums">{figures.reading}</span>
              {figures.unit !== undefined && <span className="text-xs"><bdi>{figures.unit}</bdi></span>}
            </span>
          )}
          {absent !== null && <span className="text-xs font-semibold">{t(absent)}</span>}
          {figures.detail !== null && <span className="text-xs">{figures.detail}</span>}
          {figures.secondDetail !== null && <span className="text-xs">{figures.secondDetail}</span>}
        </span>
      )}
    </>
  );

  if (section.widgets.length === 0) {
    return (
      <div role="group" aria-label={name} style={{ backgroundColor: face }} className={shape}>
        {content}
      </div>
    );
  }

  return (
    <button
      type="button"
      aria-label={name}
      aria-describedby={figuresId}
      onClick={onOpen}
      style={{ backgroundColor: face }}
      className={`${shape} cursor-pointer transition-transform hover:scale-[1.02] focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500 focus-visible:ring-offset-2 dark:focus-visible:ring-offset-zinc-950`}
    >
      {content}
    </button>
  );
}

function readingWords(section: DashboardSection, figures: CardFigures, language: string, words: (absent: AbsentReading) => string): string {
  const absent = absentReading(section, figures);
  if (absent !== null) return words(absent);
  return [figures.reading, figures.unit && unitIn(figures.unit, language)].filter(Boolean).join(' ');
}

function TopicHeading({ name, section, figures }: { name: string; section: DashboardSection; figures: CardFigures | null }) {
  const { t, i18n } = useTranslation();
  return (
    <h3 className="flex items-baseline gap-3 text-base font-semibold text-zinc-900 dark:text-zinc-100">
      <span>{name}</span>
      {figures !== null && (
        <span className="text-sm font-normal tabular-nums text-zinc-600 dark:text-zinc-400">
          {readingWords(section, figures, i18n.language, (absent) => t(absent))}
        </span>
      )}
    </h3>
  );
}

function StripEntry({ tile, name, figures }: { tile: Tile; name: string; figures: CardFigures | null }) {
  const { t, i18n } = useTranslation();

  return (
    <li className="flex items-start gap-2">
      <span
        aria-hidden="true"
        style={{ backgroundColor: tile.theme?.colour ?? NEUTRAL_FACE }}
        className="mt-1.5 h-2 w-2 shrink-0 rounded-full"
      />
      <span className="text-zinc-600 dark:text-zinc-400">{name}</span>
      {figures !== null && (
        <span className="ms-auto font-semibold tabular-nums text-zinc-900 dark:text-zinc-100">
          {readingWords(tile.section, figures, i18n.language, (absent) => t(absent))}
        </span>
      )}
    </li>
  );
}

/** The icon the theme names, loaded on demand the way the navigation loads a dashboard's. A name the
 *  set does not have, or none at all, draws nothing: the tile's face and label are what name it. */
function ThemeIcon({ name }: { name: string | null }) {
  if (!name || !ICON_NAMES.has(name)) return null;
  return <DynamicIcon name={name as IconName} className="h-6 w-6 shrink-0" strokeWidth={1.5} aria-hidden="true" />;
}
