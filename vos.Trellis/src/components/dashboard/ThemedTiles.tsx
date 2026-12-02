/**
 * The model declares what a theme looks like, so the report a submitter sees is a grid of coloured cards and
 * adding one is a template edit. A card shows what the section's `card` declares, a click opens the section's
 * widgets, and a strip under the grid repeats each reading. A section naming no theme is not drawn here.
 */
import { useId, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ArrowLeft, Check, Maximize2 } from 'lucide-react';
import { DynamicIcon, iconNames, type IconName } from 'lucide-react/dynamic';
import type { ResolveContext } from '@tendril-ui/tendril';
import { useBindings } from '@tendril-ui/tendril';
import type { DashboardSection, DeclaredTheme, TermWording } from '@tendril-ui/tendril';
import { wordsInLanguage } from '@tendril-ui/tendril';
import { inkFor } from '../../utils/colors';
import { cardBindings, cardFigures, type CardFigures } from './cardFigures';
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
function nameOf(section: DashboardSection, wording: TermWording, language: string): string {
  return section.title ?? wordsInLanguage(wording[section.theme!], language) ?? section.theme!;
}

/** The themed sections in the order the themes declare; a section whose theme the model does not
 *  order, or does not declare, comes after every ordered one in the order the specification lists them. */
function tilesOf(sections: DashboardSection[], themes: DeclaredTheme[]): Tile[] {
  const byName = new Map(themes.map((theme) => [theme.name, theme]));
  return sections
    .filter((section) => section.theme !== undefined)
    .map((section) => ({ section, theme: byName.get(section.theme!) }))
    .sort((left, right) => (left.theme?.order ?? Infinity) - (right.theme?.order ?? Infinity));
}

/** Nothing while an answer is awaited, so a card does not read "not assessed" before the model has answered. */
function useCardFigures(section: DashboardSection, context: ResolveContext, translate: (text: string) => string): CardFigures | null {
  const { i18n } = useTranslation();
  const states = useBindings(cardBindings(section.card), context);
  if (states.some((state) => state.loading)) return null;
  return cardFigures(section.card, states.map((state) => state.value), translate, i18n.language);
}

export function ThemedTiles({
  sections,
  themes,
  wording,
  context,
  translate,
}: {
  sections: DashboardSection[];
  themes: DeclaredTheme[];
  wording: TermWording;
  context: ResolveContext;
  /** Words a card's unit, detail sentence and tick in the page language, from the specification's translations. */
  translate: (text: string) => string;
}) {
  const { t, i18n } = useTranslation();
  const tiles = useMemo(() => tilesOf(sections, themes), [sections, themes]);
  const [view, setView] = useState<View>({ kind: 'grid' });

  if (tiles.length === 0) return null;

  if (view.kind === 'grid') {
    return (
      <>
        <div className="mt-4 grid grid-cols-2 gap-4 sm:grid-cols-3 lg:grid-cols-5">
          {tiles.map((tile, at) => (
            <ThemeCard
              key={at}
              tile={tile}
              name={nameOf(tile.section, wording, i18n.language)}
              context={context}
              translate={translate}
              onOpen={() => setView({ kind: 'gallery', tile: at })}
            />
          ))}
        </div>
        <ul className="mt-4 grid grid-cols-2 gap-x-6 gap-y-2 text-sm sm:grid-cols-5">
          {tiles.map((tile, at) => (
            <StripEntry
              key={at}
              tile={tile}
              name={nameOf(tile.section, wording, i18n.language)}
              context={context}
              translate={translate}
            />
          ))}
        </ul>
      </>
    );
  }

  const { section } = tiles[view.tile];
  const gallery = section.widgets;
  const heading = nameOf(section, wording, i18n.language);

  if (view.kind === 'widget') {
    return (
      <div className="mt-4">
        <BackButton label={t('tiles.backToGallery')} onClick={() => setView({ kind: 'gallery', tile: view.tile })} />
        <h3 className="mb-3 text-base font-semibold text-zinc-900 dark:text-zinc-100">{heading}</h3>
        <WidgetRenderer widget={gallery[view.card]} context={context} />
      </div>
    );
  }

  return (
    <div className="mt-4">
      <BackButton label={t('tiles.backToTiles')} onClick={() => setView({ kind: 'grid' })} />
      <h3 className="mb-3 text-base font-semibold text-zinc-900 dark:text-zinc-100">{heading}</h3>
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
        {gallery.map((widget, at) => (
          <div key={at} className="relative">
            <WidgetRenderer widget={widget} context={context} />
            <button
              type="button"
              onClick={() => setView({ kind: 'widget', tile: view.tile, card: at })}
              aria-label={t('tiles.open', { title: widget.title ?? '' })}
              className="absolute top-3 right-3 rounded-md p-1.5 text-zinc-400 hover:bg-zinc-100 hover:text-zinc-700 dark:hover:bg-zinc-700 dark:hover:text-zinc-200"
            >
              <Maximize2 size={14} aria-hidden="true" />
            </button>
          </div>
        ))}
      </div>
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

function ThemeCard({
  tile,
  name,
  context,
  translate,
  onOpen,
}: {
  tile: Tile;
  name: string;
  context: ResolveContext;
  translate: (text: string) => string;
  onOpen: () => void;
}) {
  const { t } = useTranslation();
  const { section, theme } = tile;
  const figures = useCardFigures(section, context, translate);
  const figuresId = useId();
  const face = theme?.colour ?? NEUTRAL_FACE;
  const ink = inkFor(face) === 'dark' ? 'text-zinc-800' : 'text-white';
  const shape = `flex min-h-32 flex-col gap-2 rounded-2xl p-4 text-left ${ink}`;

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
              {figures.unit !== undefined && <span className="text-xs">{figures.unit}</span>}
            </span>
          )}
          {isNotAssessed(section, figures) && <span className="text-xs font-semibold">{t('tiles.notAssessed')}</span>}
          {figures.detail !== null && <span className="text-xs">{figures.detail}</span>}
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

function StripEntry({
  tile,
  name,
  context,
  translate,
}: {
  tile: Tile;
  name: string;
  context: ResolveContext;
  translate: (text: string) => string;
}) {
  const { t } = useTranslation();
  const figures = useCardFigures(tile.section, context, translate);

  return (
    <li className="flex items-baseline gap-2">
      <span
        aria-hidden="true"
        style={{ backgroundColor: tile.theme?.colour ?? NEUTRAL_FACE }}
        className="h-2 w-2 shrink-0 self-center rounded-full"
      />
      <span className="text-zinc-600 dark:text-zinc-400">{name}</span>
      {figures !== null && (
        <span className="ml-auto font-semibold tabular-nums text-zinc-900 dark:text-zinc-100">
          {isNotAssessed(tile.section, figures)
            ? t('tiles.notAssessed')
            : [figures.reading, figures.unit].filter((part) => part !== null && part !== undefined).join(' ')}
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
