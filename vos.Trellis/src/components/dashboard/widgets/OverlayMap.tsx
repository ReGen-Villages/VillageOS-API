import { lazy, Suspense, useContext, useEffect, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { OverlayMapWidget, ResolveContext } from '@tendril-ui/tendril';
import type { BasemapSource } from '../../../types/basemap';
import { modelMonthNamer } from '../widgetWords';
import { BulletinMonth } from './bulletinMonth';
import { extentOf, mercator, outerRingsOf } from './gridGeometry';
import { MapSources } from './mapSources';
import { colourReader, paintOverlay } from './overlayCanvas';
import { pageClock } from './overlayGeometry';
import { overlayPlan, overlayYear } from './overlayPlan';
import { bearingWordsByMonth, overlayTagLines } from './overlayTag';
import { useChartBindings } from './useChartBindings';

const MapView = lazy(() => import('../../map/MapView').then((module) => ({ default: module.MapView })));

const MAP_ZOOM = 14;
const GROUND_MARGIN = 0.1;

type BoundaryPoint = { latitude: number; longitude: number };

function longMonthName(month: number, language: string): string {
  return new Intl.DateTimeFormat(language, { month: 'long', timeZone: 'UTC' }).format(new Date(Date.UTC(2001, month - 1, 1)));
}

export function OverlayMap({ widget, context }: { widget: OverlayMapWidget; context: ResolveContext }) {
  const { i18n } = useTranslation();
  const shown = useContext(BulletinMonth);
  const sources = useContext(MapSources);
  const month = shown?.month ?? 1;
  const moving = shown?.moving ?? false;
  const sentences = shown?.page.overlayTag ?? [];

  const classBounds = (widget.classTint?.classes ?? []).flatMap((entry) => [entry.from, entry.to]);
  const tagFigures = sentences.flatMap((sentence) => sentence.figures.map((figure) => figure.value));
  const [outline, tint, speed, bearing, drops, disc, arc, monthWords, ...rest] = useChartBindings(
    [
      widget.outline,
      widget.classTint?.value,
      widget.bearingLines?.speed,
      widget.bearingLines?.bearing.rows,
      widget.leaningDrops?.value,
      widget.arcDisc?.value,
      widget.arcDisc?.arc.rows,
      widget.monthWords?.rows,
      ...classBounds,
      ...tagFigures,
    ],
    context,
  );
  const bounds = rest.slice(0, classBounds.length);
  const tagAnswers = rest.slice(classBounds.length);

  const year = overlayYear(widget, { tint, speed, bearing, drops, disc, arc }, bounds);
  const yearKey = JSON.stringify(year);
  const overlays = shown?.page.overlays;
  const overlaysKey = JSON.stringify(overlays ?? []);

  const language = i18n.language;
  const monthName = (widget.monthWords ? modelMonthNamer(widget.monthWords, monthWords.value, language)(month) : undefined) ?? longMonthName(month, language);
  const bearingName = widget.bearingLines
    ? bearingWordsByMonth(widget.bearingLines.bearing, bearing.value, language).get(String(month)) ?? null
    : null;
  const firstFigureOf = sentences.map((_, at) => sentences.slice(0, at).reduce((count, sentence) => count + sentence.figures.length, 0));
  const answersBySentence = sentences.map((sentence, at) =>
    tagAnswers.slice(firstFigureOf[at], firstFigureOf[at] + sentence.figures.length).map((answer) => answer.value));
  const tagLines = overlayTagLines(sentences, answersBySentence, month, { month: monthName, bearing: bearingName }, language);

  const ring = outerRingsOf(outline.value)[0] ?? [];
  const border = ring.map(([longitude, latitude]): BoundaryPoint => ({ latitude, longitude }));

  return (
    <div role="group" aria-label={widget.title ?? ''} className="relative h-full w-full overflow-hidden rounded-lg bg-zinc-100 dark:bg-zinc-800">
      {sources.length > 0 && border.length >= 3
        ? <MapOfTheBorder border={border} sources={[...sources]} />
        : <PlainGround border={border} />}
      <OverlayCanvas overlaysKey={overlaysKey} yearKey={yearKey} month={month} moving={moving} page={shown?.page} />
      {tagLines.length > 0 && (
        <div className="absolute left-3 top-3 max-w-[70%] rounded-md bg-white/85 px-2.5 py-1.5 text-[12px] text-zinc-700 shadow dark:bg-zinc-900/85 dark:text-zinc-200">
          {tagLines.map((line) => <p key={line}>{line}</p>)}
        </div>
      )}
    </div>
  );
}

function MapOfTheBorder({ border, sources }: { border: BoundaryPoint[]; sources: BasemapSource[] }) {
  const latitude = border.reduce((sum, point) => sum + point.latitude, 0) / border.length;
  const longitude = border.reduce((sum, point) => sum + point.longitude, 0) / border.length;
  return (
    <div className="absolute inset-0">
      <Suspense fallback={null}>
        <MapView latitude={latitude} longitude={longitude} sources={sources} initialZoom={MAP_ZOOM} boundary={border} showMarker={false} />
      </Suspense>
    </div>
  );
}

function PlainGround({ border }: { border: BoundaryPoint[] }) {
  const points = border.map((point) => mercator(point.latitude, point.longitude));
  const across = extentOf(points.map((point) => point.x));
  const down = extentOf(points.map((point) => point.y));
  if (points.length < 3 || !across || !down) return null;
  const span = Math.max(across.highest - across.lowest, down.highest - down.lowest) || 1;
  const place = (point: { x: number; y: number }) =>
    `${(GROUND_MARGIN + ((point.x - across.lowest) / span) * (1 - 2 * GROUND_MARGIN)) * 100},${(GROUND_MARGIN + ((point.y - down.lowest) / span) * (1 - 2 * GROUND_MARGIN)) * 100}`;
  return (
    <svg className="absolute inset-0 h-full w-full" viewBox="0 0 100 100" preserveAspectRatio="xMidYMid meet" aria-hidden="true">
      <polygon points={points.map(place).join(' ')} fill="none" stroke="var(--chart-ink-muted)" strokeWidth={0.6} vectorEffect="non-scaling-stroke" />
    </svg>
  );
}

function OverlayCanvas({ overlaysKey, yearKey, month, moving, page }: { overlaysKey: string; yearKey: string; month: number; moving: boolean; page: unknown }) {
  // The year is built afresh on every render, so the plan is kept by what the year holds.
  const plan = useMemo(() => overlayPlan(JSON.parse(overlaysKey), JSON.parse(yearKey), month), [overlaysKey, yearKey, month]);
  const canvasReference = useRef<HTMLCanvasElement>(null);
  const [clock] = useState(pageClock);

  useEffect(() => {
    const canvas = canvasReference.current;
    const pen = canvas?.getContext('2d');
    if (!canvas || !pen) return;
    const colourOf = colourReader((name) => getComputedStyle(canvas).getPropertyValue(name));
    let frame = 0;
    const draw = (now: number) => {
      const ratio = window.devicePixelRatio || 1;
      const { clientWidth: width, clientHeight: height } = canvas;
      if (canvas.width !== Math.round(width * ratio) || canvas.height !== Math.round(height * ratio)) {
        canvas.width = Math.round(width * ratio);
        canvas.height = Math.round(height * ratio);
      }
      pen.setTransform(ratio, 0, 0, ratio, 0, 0);
      const secondsOnPage = clock(page, now);
      paintOverlay(pen, plan, colourOf, width, height, moving ? secondsOnPage : null);
      if (moving) frame = requestAnimationFrame(draw);
    };
    frame = requestAnimationFrame(draw);
    const resized = typeof ResizeObserver === 'undefined' || moving ? undefined : new ResizeObserver(() => draw(performance.now()));
    resized?.observe(canvas);
    return () => {
      cancelAnimationFrame(frame);
      resized?.disconnect();
    };
  }, [plan, moving, page, clock]);

  return <canvas ref={canvasReference} className="pointer-events-none absolute inset-0 h-full w-full" aria-hidden="true" />;
}
