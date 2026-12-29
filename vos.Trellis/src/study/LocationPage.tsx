import { lazy, Suspense, useEffect, useId, useMemo, useRef, useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { asRows, useBinding, useTermWords, type TableWidget } from '@tendril-ui/tendril';
import { localizeSpecification } from '../api/dashboardLocalization';
import { askedUnderTicket, type HeldTicket } from '../api/heldTicket';
import { intakeApi, type FormOptions, type ImportedArea, type RegisteredPlot, type ViewBox } from '../api/intakeApi';
import { LAND_INTAKE_ROLE } from '../api/landIntakeRoles';
import { hasNoPlaceForFiles } from '../api/refusals';
import { useResolveContext } from '../hooks/useDashboard';
import type { Findings } from '../publicPages/answeredFindings';
import type { BorderEdit } from '../components/map/borderEdit';
import { enclosesLand, type BoundaryPoint } from '../utils/parcelGeometry';
import { ActionButton } from './ActionButton';
import { AddDataLayerWindow } from './AddDataLayerWindow';
import {
  applyBorderEdit,
  finishDrawing,
  finishEditing,
  startDrawing,
  startEditing,
  undoCorner,
  type BorderDrawing,
  type DrawingStep,
} from './borderDrawing';
import {
  borderCleared,
  borderDrawn,
  borderImported,
  fileAreaChosen,
  plotChosen,
  type ConfirmedSite,
  siteArea,
  siteConfirmable,
  siteDocument,
  siteFound,
  type LocationSite,
} from './locationSite';
import { searchOnSubmit } from './placeSearch';
import type { StudySession } from './SignIn';
import { coordinatesText, elevationText, hectaresText, searchBoxText, type Elevation } from './siteFacts';
import { BottomSheet } from './BottomSheet';
import { afterReadingAgain, type DrawnFindings } from './drawnFindings';
import { LayerDrawer } from './LayerDrawer';
import {
  awaitsFigures,
  featuresByKind,
  featuresShown,
  kindsByTheme,
  withKindShown,
  type KindFeatures,
} from './layerKindsAndFeatures';
import { readPageFindings } from './pageFindings';
import { SourcesDialog } from './SourcesDialog';
import { basemapsCredited, lookupsCalled, withCall, type CalledLookup } from './sourcesAndCredits';
import { useReadAgain } from './useReadAgain';

const MapView = lazy(() => import('../components/map/MapView').then((module) => ({ default: module.MapView })));

const STUDY_BORDER_COLOURS = { outline: '#a9413d', fill: '#f08a24', fillOpacity: 0.45 };
const OPENING_VIEW: BoundaryPoint = { latitude: 24, longitude: 47 };
const FIGURES_WAIT_MILLISECONDS = 600_000;
const OPENING_ZOOM = 5;
const SITE_ZOOM = 15;
/** Register plots are small enough that farther out they would cover the map. */
const PLOTS_FROM_ZOOM = 15;
const PLOTS_AFTER_REST_MILLISECONDS = 250;
const PARCEL_FILE_TYPES = '.kml,.kmz,.geojson,.json,.gpx';

interface SiteSending {
  /** Kept between attempts, so a post whose answer was lost writes the same submission again. */
  readonly submissionId: string;
  posted: boolean;
  complete: boolean;
}

type ElevationLookup = { readonly kind: 'loading' } | { readonly kind: 'found'; readonly elevation: Elevation } | { readonly kind: 'none' };

export function LocationPage({
  session,
  ticket,
  readForm,
  submissionId,
  site,
  onSiteChange,
  onConfirmed,
}: {
  session: StudySession;
  /** Renewed from every answer the intake gives, so each request carries the newest, on this step and the next. */
  ticket: HeldTicket;
  readForm: () => Promise<FormOptions>;
  /** Null until the site is confirmed, since the findings are read from, and a data layer is sent to, the submission the confirmation posted. */
  submissionId: string | null;
  site: LocationSite | null;
  onSiteChange: (site: LocationSite) => void;
  onConfirmed: (sites: readonly ConfirmedSite[]) => void;
}) {
  const { t, i18n } = useTranslation();
  const [form, setForm] = useState<FormOptions | null>(null);
  const [refusal, setRefusal] = useState<string | null>(null);

  useEffect(() => {
    let live = true;
    readForm().then(
      (loaded) => live && setForm(loaded),
      (error: unknown) => live && setRefusal(messageOf(error)),
    );
    return () => {
      live = false;
    };
  }, [readForm]);

  const [query, setQuery] = useState('');
  const [searchNotice, setSearchNotice] = useState<string | null>(null);
  const lastSearchAt = useRef<number | null>(null);
  const [drawing, setDrawing] = useState<BorderDrawing | null>(null);
  const [crossingRefused, setCrossingRefused] = useState(false);
  const [fileNotice, setFileNotice] = useState<string | null>(null);
  const [importedFile, setImportedFile] = useState<File | null>(null);
  const [fileAreas, setFileAreas] = useState<readonly ImportedArea[]>([]);
  const [chosenFileAreas, setChosenFileAreas] = useState<readonly number[]>([]);
  const sendings = useRef(new Map<LocationSite | ImportedArea, SiteSending>());
  const fileSitesId = useId();
  const fileInput = useRef<HTMLInputElement | null>(null);
  const [choosingPlot, setChoosingPlot] = useState(false);
  const [plots, setPlots] = useState<readonly RegisteredPlot[]>([]);
  const [noPlotRegister, setNoPlotRegister] = useState(false);
  const [calledLookups, setCalledLookups] = useState<readonly CalledLookup[]>([]);
  const [sourcesOpen, setSourcesOpen] = useState(false);

  const [locationFindings, setLocationFindings] = useState<DrawnFindings | null>(null);
  const [layerFeatures, setLayerFeatures] = useState<readonly KindFeatures[]>([]);
  const [hiddenKinds, setHiddenKinds] = useState<ReadonlySet<string>>(new Set());
  const [hoveredKind, setHoveredKind] = useState<string | null>(null);
  const [readingAgainRefused, setReadingAgainRefused] = useState(false);
  // Strict mode runs an effect twice; the second run waits on the first read, so the page is read once.
  const reading = useRef<{ submissionId: string; answer: Promise<DrawnFindings> } | null>(null);
  useEffect(() => {
    if (submissionId === null) return;
    let live = true;
    if (reading.current?.submissionId !== submissionId) {
      reading.current = {
        submissionId,
        answer: readPageFindings(LAND_INTAKE_ROLE.SubmitterLocationPage, session, submissionId, ticket),
      };
    }
    reading.current.answer.then(
      (answer) => live && setLocationFindings(answer),
      () => live && setReadingAgainRefused(true),
    );
    return () => {
      live = false;
    };
  }, [session, submissionId, ticket]);
  const shownFindings = submissionId === null ? null : locationFindings;
  const waitsForFigures = awaitsFigures(layerFeatures);
  const [figuresWait, setFiguresWait] = useState({ round: 0, over: false });
  useEffect(() => {
    if (!waitsForFigures) return;
    const timer = setTimeout(() => setFiguresWait((wait) => ({ ...wait, over: true })), FIGURES_WAIT_MILLISECONDS);
    return () => clearTimeout(timer);
  }, [waitsForFigures, figuresWait.round]);
  const submissionWithoutFigures = waitsForFigures && figuresWait.over ? submissionId : null;
  const takeReadAgain = (read: DrawnFindings) =>
    setLocationFindings((current) => (current === null ? read : afterReadingAgain(current, read)));
  useReadAgain(
    shownFindings !== null &&
      !readingAgainRefused &&
      ((shownFindings.awaitsDiscovery && !shownFindings.discoveryStopped) || (waitsForFigures && !figuresWait.over)),
    () => readPageFindings(LAND_INTAKE_ROLE.SubmitterLocationPage, session, submissionId ?? '', ticket),
    takeReadAgain,
    () => setReadingAgainRefused(true),
  );
  const readAgainNow = (confirmedSubmissionId: string) => {
    setFiguresWait((wait) => ({ round: wait.round + 1, over: false }));
    readPageFindings(LAND_INTAKE_ROLE.SubmitterLocationPage, session, confirmedSubmissionId, ticket).then(takeReadAgain, () =>
      setReadingAgainRefused(true),
    );
  };
  const layerKinds = form?.layerKinds;
  const drawnLayerFeatures = useMemo(
    () => (shownFindings === null ? undefined : featuresShown(layerFeatures, layerKinds ?? [], hiddenKinds, hoveredKind)),
    [shownFindings, layerFeatures, layerKinds, hiddenKinds, hoveredKind],
  );

  const lastView = useRef<{ view: ViewBox; zoom: number } | null>(null);
  const plotsTimer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);
  const [confirming, setConfirming] = useState(false);
  const [layersOpen, setLayersOpen] = useState(false);

  useEffect(() => () => clearTimeout(plotsTimer.current), []);

  function choose(chosen: LocationSite) {
    setDrawing(null);
    setChoosingPlot(false);
    setPlots([]);
    if (chosen.address !== null) setQuery(chosen.address);
    onSiteChange(chosen);
  }

  async function find() {
    const decision = searchOnSubmit({
      text: query,
      now: Date.now(),
      lastSearchAt: lastSearchAt.current,
      currentSiteText: site === null ? null : searchBoxText(site),
    });
    if (decision.kind === 'empty') return setSearchNotice(t('study.location.searchEmpty'));
    if (decision.kind === 'unchanged') return;
    if (decision.kind === 'position') {
      setSearchNotice(null);
      return choose(siteFound(null, { latitude: decision.latitude, longitude: decision.longitude }));
    }
    setSearchNotice(t('study.location.searching'));
    await new Promise((resolve) => setTimeout(resolve, decision.afterMilliseconds));
    lastSearchAt.current = Date.now();
    try {
      const { places, attribution, ticket: renewed } = await askedUnderTicket(ticket, (current) =>
        intakeApi.searchPlaces(decision.query, current),
      );
      ticket.current = renewed;
      setCalledLookups((earlier) => withCall(earlier, LAND_INTAKE_ROLE.PlaceSearch, [attribution]));
      const first = places[0];
      if (first === undefined) return setSearchNotice(t('study.location.searchNoMatch'));
      setSearchNotice(null);
      choose(siteFound(first.name, { latitude: first.latitude, longitude: first.longitude }));
    } catch {
      setSearchNotice(t('study.location.searchUnavailable'));
    }
  }

  function step(result: DrawingStep) {
    if (result.kind === 'tooFewCorners') return;
    setCrossingRefused(result.kind === 'crosses');
    if (result.kind === 'crosses') return;
    if (result.drawing.mode === 'done') finish(result.drawing);
    else setDrawing(result.drawing);
  }

  function finish(done: BorderDrawing) {
    setDrawing(null);
    if (site !== null && done.corners !== site.border) onSiteChange(borderDrawn(site, done.corners));
  }

  function done() {
    if (drawing === null) return;
    if (drawing.mode === 'drawing') step(finishDrawing(drawing));
    else finish(finishEditing(drawing));
  }

  function undo() {
    if (drawing?.mode !== 'drawing') return;
    setCrossingRefused(false);
    setDrawing(undoCorner(drawing));
  }

  useEffect(() => {
    if (drawing === null) return;
    const keyed = (event: KeyboardEvent) => {
      if (event.target instanceof HTMLInputElement) return;
      if (event.key === 'Backspace') undo();
      else if (event.key === 'Enter') done();
      else if (event.key === 'Escape') {
        if (drawing.mode === 'drawing') setDrawing(null);
        else done();
      }
    };
    window.addEventListener('keydown', keyed);
    return () => window.removeEventListener('keydown', keyed);
  });

  async function importFile(file: File) {
    setFileNotice(null);
    try {
      const { areas, ticket: renewed } = await askedUnderTicket(ticket, (current) =>
        intakeApi.readFile(file, session.emailAddress, current),
      );
      ticket.current = renewed;
      if (areas.length === 0) return setFileNotice(t('study.location.noPolygon'));
      setImportedFile(file);
      setFileAreas(areas);
      setChosenFileAreas([0]);
      const imported = borderImported(site, areas[0]);
      choose(imported);
      setQuery(searchBoxText(imported));
    } catch (error) {
      setFileNotice(t('study.location.fileUnreadable', { reason: messageOf(error) }));
    }
  }

  function askForPlots(view: ViewBox, zoom: number) {
    clearTimeout(plotsTimer.current);
    if (zoom < PLOTS_FROM_ZOOM) return setPlots([]);
    plotsTimer.current = setTimeout(async () => {
      try {
        const answered = await askedUnderTicket(ticket, (current) => intakeApi.plotsInView(view, zoom, current));
        ticket.current = answered.ticket;
        if (answered.plots === null) {
          setNoPlotRegister(true);
          setChoosingPlot(false);
          return;
        }
        setCalledLookups((earlier) => withCall(earlier, LAND_INTAKE_ROLE.PlotsInViewLookup, answered.attributions));
        setPlots(answered.plots);
      } catch (error) {
        setRefusal(messageOf(error));
      }
    }, PLOTS_AFTER_REST_MILLISECONDS);
  }

  function viewSettled(view: ViewBox, zoom: number) {
    lastView.current = { view, zoom };
    if (choosingPlot) askForPlots(view, zoom);
  }

  function startChoosingPlot() {
    setChoosingPlot(true);
    if (lastView.current !== null) askForPlots(lastView.current.view, lastView.current.zoom);
  }

  const [elevation, setElevation] = useState<{ border: readonly BoundaryPoint[]; lookup: ElevationLookup } | null>(null);
  const border = site?.border;
  useEffect(() => {
    if (border === undefined || !enclosesLand(border)) return;
    let live = true;
    askedUnderTicket(ticket, (current) => intakeApi.borderElevation(border, current)).then(
      ({ elevation: found, ticket: renewed }) => {
        ticket.current = renewed;
        if (found !== null) {
          setCalledLookups((earlier) => withCall(earlier, LAND_INTAKE_ROLE.BorderElevation, [found.attribution]));
        }
        if (live) setElevation({ border, lookup: found === null ? { kind: 'none' } : { kind: 'found', elevation: found } });
      },
      () => live && setElevation({ border, lookup: { kind: 'none' } }),
    );
    return () => {
      live = false;
    };
  }, [border, ticket]);
  const elevationShown: ElevationLookup | null =
    border === undefined || !enclosesLand(border)
      ? null
      : elevation?.border === border
        ? elevation.lookup
        : { kind: 'loading' };

  function sendingOf(chosen: LocationSite | ImportedArea): SiteSending {
    const begun = sendings.current.get(chosen);
    if (begun !== undefined) return begun;
    const sending = { submissionId: crypto.randomUUID(), posted: false, complete: false };
    sendings.current.set(chosen, sending);
    return sending;
  }

  async function sendWhatIsMissing(posting: LocationSite, sending: SiteSending, options: FormOptions) {
    const { submissionId } = sending;
    if (!sending.posted) {
      const submission = siteDocument(posting, session, submissionId, options);
      const posted = await askedUnderTicket(ticket, (current) => intakeApi.submitWithTicket(submission, current));
      ticket.current = posted.ticket;
      sending.posted = true;
    }
    if (importedFile !== null) {
      try {
        const sent = await askedUnderTicket(ticket, (current) => intakeApi.sendDocument(submissionId, importedFile, current));
        ticket.current = sent.ticket;
      } catch (error) {
        if (!hasNoPlaceForFiles(error)) throw error;
        setFileNotice(t('study.location.fileNotKept'));
      }
    }
    sending.complete = true;
  }

  async function confirm() {
    if (site === null || !siteConfirmable(site)) return;
    setConfirming(true);
    setRefusal(null);
    const studied = fileAreasOffered
      ? [...chosenFileAreas]
          .sort((first, second) => first - second)
          .map((index) => fileAreas[index])
          .map((area) => ({ site: fileAreaChosen(site, area), name: fileAreaName(area), sending: sendingOf(area) }))
      : [{ site, name: site.parcelName ?? '', sending: sendingOf(site) }];
    try {
      const options = form ?? (await readForm());
      setForm(options);
      for (const { site: posting, sending } of studied) if (!sending.complete) await sendWhatIsMissing(posting, sending, options);
      sendings.current.clear();
      onConfirmed(studied.map(({ sending, name }) => ({ submissionId: sending.submissionId, name })));
    } catch (error) {
      const count = studied.filter(({ sending }) => sending.complete).length;
      const words = messageOf(error);
      setRefusal(count === 0 ? words : `${words} ${t('study.location.sitesSent', { count, total: studied.length })}`);
    } finally {
      setConfirming(false);
    }
  }

  const shownBorder = drawing?.corners ?? site?.border;
  const measured = site !== null && drawing !== null && drawing.corners !== site.border ? borderDrawn(site, drawing.corners) : site;
  const centre = site?.position ?? OPENING_VIEW;
  const hasBorder = site !== null && enclosesLand(site.border);
  const plotsOffered = form?.parcelLookup === true && !noPlotRegister;
  const registerPlotsShown = choosingPlot && plots.length > 0;
  const shownFileArea = site === null ? -1 : fileAreas.findIndex((area) => area.boundary === site.border);
  const fileAreasOffered = fileAreas.length > 1 && shownFileArea >= 0 && drawing === null;
  const mostSites = form?.mostSitesStudiedTogether ?? 1;
  const sitesChosen = fileAreasOffered ? chosenFileAreas.length : 1;

  function fileAreaPressed(index: number) {
    if (site === null) return;
    if (!chosenFileAreas.includes(index)) {
      setChosenFileAreas([...chosenFileAreas, index]);
      return choose(fileAreaChosen(site, fileAreas[index]));
    }
    if (chosenFileAreas.length === 1) return;
    const remaining = chosenFileAreas.filter((chosen) => chosen !== index);
    setChosenFileAreas(remaining);
    if (index === shownFileArea) choose(fileAreaChosen(site, fileAreas[remaining[remaining.length - 1]]));
  }

  function pressedOnMap(index: number) {
    if (registerPlotsShown) choose(plotChosen(site, plots[index]));
    else fileAreaPressed(index);
  }

  function fileAreaName(area: ImportedArea): string {
    const name = area.name ?? t('study.location.unnamedArea');
    return area.part === null ? name : t('study.location.filePart', { name, part: area.part });
  }

  function fileAreaLabel(area: ImportedArea): string {
    return t('study.location.borderLabel', { name: fileAreaName(area), hectares: hectaresText(area.hectares) });
  }
  const layerWindow =
    submissionId !== null && form !== null && form.layerKinds.length > 0
      ? { submissionId, layerKinds: form.layerKinds, wording: form.wording }
      : null;

  return (
    <div className="relative h-full min-h-[32rem] flex-1">
      <div className="absolute inset-0">
        <Suspense fallback={null}>
          <MapView
            latitude={centre.latitude}
            longitude={centre.longitude}
            sources={form?.basemapSources ?? []}
            initialZoom={OPENING_ZOOM}
            focusZoom={SITE_ZOOM}
            boundary={shownBorder}
            boundaryLabel={drawing === null && site !== null ? borderLabel(site) : undefined}
            borderColours={STUDY_BORDER_COLOURS}
            borderEditing={
              drawing === null
                ? undefined
                : {
                    placesCorners: drawing.mode === 'drawing',
                    movesCorners: drawing.mode === 'editing',
                    onEdit: (edit: BorderEdit) => step(applyBorderEdit(drawing, edit)),
                  }
            }
            plots={
              registerPlotsShown
                ? plots.map((plot) => plot.boundary)
                : fileAreasOffered
                  ? fileAreas.map((area) => area.boundary)
                  : undefined
            }
            chosenPlots={!registerPlotsShown && fileAreasOffered ? chosenFileAreas : undefined}
            onPlotPress={pressedOnMap}
            onViewSettle={viewSettled}
            showMarker={site !== null && !enclosesLand(shownBorder ?? [])}
            layerFeatures={drawnLayerFeatures}
          />
        </Suspense>
      </div>

      <BottomSheet onSourcesOpen={() => setSourcesOpen(true)}>
        <h1 className="text-lg font-bold">{t('study.locationHeading')}</h1>
        {site === null && <p className="mt-1">{t('study.location.findSentence')}</p>}

        <form
          role="search"
          className="mt-2 flex gap-2"
          onSubmit={(event) => {
            event.preventDefault();
            void find();
          }}
        >
          <input
            type="search"
            aria-label={t('study.location.searchLabel')}
            placeholder={t('study.location.searchPlaceholder')}
            value={query}
            onChange={(event) => {
              setQuery(event.target.value);
              setSearchNotice(null);
            }}
            className="min-w-0 flex-1 rounded-md border border-zinc-300 px-2 py-1 dark:border-zinc-700 dark:bg-zinc-800"
          />
          <button type="submit" className="rounded-md bg-zinc-800 px-3 py-1 text-white">
            {t('study.location.find')}
          </button>
        </form>
        {searchNotice !== null && (
          <p role="status" className="mt-1 text-zinc-600 dark:text-zinc-300">
            {searchNotice}
          </p>
        )}

        <input
          ref={fileInput}
          type="file"
          accept={PARCEL_FILE_TYPES}
          aria-label={t('study.location.parcelFile')}
          className="sr-only"
          onChange={(event) => {
            const file = event.target.files?.[0];
            event.target.value = '';
            if (file !== undefined) void importFile(file);
          }}
        />
        {site === null && (
          <p className="mt-3 flex items-center gap-2">
            {t('study.location.startFromFile')}
            <ActionButton onClick={() => fileInput.current?.click()}>{t('study.location.importFile')}</ActionButton>
          </p>
        )}
        {fileNotice !== null && (
          <p role="status" className="mt-1 text-red-700 dark:text-red-400">
            {fileNotice}
          </p>
        )}
        {fileAreasOffered && (
          <>
            <p id={fileSitesId} className="mt-3 text-zinc-600 dark:text-zinc-300">
              {t('study.location.fileSites')}
            </p>
            <ul aria-labelledby={fileSitesId} className="mt-1 flex flex-col gap-1">
              {fileAreas.map((area, index) => (
                <li key={index}>
                  <label className="flex items-center gap-2">
                    <input
                      type="checkbox"
                      checked={chosenFileAreas.includes(index)}
                      onChange={() => fileAreaPressed(index)}
                      className="accent-emerald-600"
                    />
                    {fileAreaLabel(area)}
                  </label>
                </li>
              ))}
            </ul>
            {fileAreas.length > mostSites ? (
              <p className="mt-1 text-zinc-600 dark:text-zinc-300">{t('study.location.mostSites', { count: fileAreas.length, most: mostSites })}</p>
            ) : (
              <div className="mt-2">
                <ActionButton onClick={() => setChosenFileAreas(fileAreas.map((_, index) => index))}>
                  {t('study.location.chooseAll')}
                </ActionButton>
              </div>
            )}
          </>
        )}

        {measured !== null && (
          <dl className="mt-3 grid grid-cols-2 gap-x-6 gap-y-1 sm:grid-cols-4">
            <Fact label={t('study.location.address')}>{measured.address ?? t('study.location.none')}</Fact>
            <Fact label={t('study.location.siteArea')}>{areaText(measured)}</Fact>
            <Fact label={t('study.location.coordinates')}>{coordinatesText(measured.position)}</Fact>
            <Fact label={t('study.location.elevation')}>{elevationWording(elevationShown)}</Fact>
          </dl>
        )}

        {drawing !== null && (
          <div className="mt-3 flex flex-wrap items-center gap-2">
            <span className="text-zinc-600 dark:text-zinc-300">
              {drawing.mode === 'drawing' ? t('study.location.drawingHint') : t('study.location.editingHint')}
            </span>
            {drawing.mode === 'drawing' && <ActionButton onClick={undo}>{t('study.location.undoCorner')}</ActionButton>}
            <ActionButton disabled={drawing.mode === 'drawing' && !enclosesLand(drawing.corners)} onClick={done}>
              {t('study.location.done')}
            </ActionButton>
          </div>
        )}
        {crossingRefused && (
          <p role="alert" className="mt-1 text-red-700 dark:text-red-400">
            {t('study.location.bordersCannotCross')}
          </p>
        )}

        {site !== null && drawing === null && (
          <div className="mt-3 flex flex-wrap gap-2">
            {hasBorder ? (
              <>
                <ActionButton onClick={() => setDrawing(startDrawing())}>{t('study.location.redraw')}</ActionButton>
                <ActionButton onClick={() => setDrawing(startEditing({ mode: 'done', corners: site.border }))}>
                  {t('study.location.editBorder')}
                </ActionButton>
                <ActionButton onClick={() => onSiteChange(borderCleared(site))}>{t('study.location.clear')}</ActionButton>
              </>
            ) : (
              <ActionButton onClick={() => setDrawing(startDrawing())}>{t('study.location.drawBorder')}</ActionButton>
            )}
            <ActionButton
              disabled={!plotsOffered}
              title={plotsOffered ? undefined : t('study.location.plotsComingSoon')}
              onClick={startChoosingPlot}
            >
              {t('study.location.choosePlot')}
            </ActionButton>
            <ActionButton onClick={() => fileInput.current?.click()}>{t('study.location.importFile')}</ActionButton>
            <ActionButton disabled={!hasBorder || confirming || sitesChosen > mostSites} onClick={() => void confirm()}>
              {sitesChosen > 1 ? t('study.location.confirmSites', { count: sitesChosen }) : t('study.location.confirmSite')}
            </ActionButton>
            {layerWindow !== null && <ActionButton onClick={() => setLayersOpen(true)}>{t('study.layers.title')}</ActionButton>}
          </div>
        )}
        {refusal !== null && (
          <p role="alert" className="mt-2 text-red-700 dark:text-red-400">
            {refusal}
          </p>
        )}
        {submissionWithoutFigures !== null && (
          <p role="status" className="mt-2 text-sm text-zinc-500 dark:text-zinc-400">
            <span>{t('study.location.figuresNotArrived')}</span>{' '}
            <button type="button" className="underline" onClick={() => readAgainNow(submissionWithoutFigures)}>
              {t('study.location.lookAgain')}
            </button>
          </p>
        )}
      </BottomSheet>

      {form !== null && shownFindings !== null && (
        <div className="pointer-events-none absolute right-2 top-2 flex max-h-[55%]">
          <LocationLayers
            findings={shownFindings.findings}
            form={form}
            hiddenKinds={hiddenKinds}
            onKindShown={(kind, shown) => setHiddenKinds((hidden) => withKindShown(hidden, kind, shown))}
            onKindHovered={setHoveredKind}
            onFeatures={setLayerFeatures}
          />
        </div>
      )}

      {sourcesOpen && (
        <SourcesDialog
          sources={[]}
          lookups={lookupsCalled(calledLookups, form?.lookups ?? [], i18n.language)}
          basemaps={basemapsCredited(form?.basemapSources ?? [])}
          onClose={() => setSourcesOpen(false)}
        />
      )}

      {layerWindow !== null && (
        <AddDataLayerWindow
          key={layerWindow.submissionId}
          session={session}
          ticket={ticket}
          submissionId={layerWindow.submissionId}
          layerKinds={layerWindow.layerKinds}
          wording={layerWindow.wording}
          open={layersOpen}
          onClose={() => setLayersOpen(false)}
          onLayersChanged={() => readAgainNow(layerWindow.submissionId)}
        />
      )}
    </div>
  );

  function areaText(shown: LocationSite): string {
    const area = siteArea(shown, form?.areaMethod ?? null);
    if (area.kind === 'unknown') return t('study.location.none');
    const hectares = hectaresText(area.hectares);
    if (area.kind === 'register') return t('study.location.areaFromRegister', { hectares, label: area.label ?? t('study.location.plot') });
    return t(area.kind === 'drawn' ? 'study.location.areaDrawn' : 'study.location.areaFromFile', { hectares });
  }

  function borderLabel(shown: LocationSite): string {
    const name = shown.parcelName ?? shown.plotLabel ?? t('study.location.siteLabel');
    const area = siteArea(shown, form?.areaMethod ?? null);
    return area.kind === 'unknown' ? name : t('study.location.borderLabel', { name, hectares: hectaresText(area.hectares) });
  }

  function elevationWording(lookup: ElevationLookup | null): string {
    if (lookup === null || lookup.kind === 'none') return t('study.location.none');
    if (lookup.kind === 'loading') return t('study.location.loading');
    const { site: siteMetres, range } = elevationText(lookup.elevation);
    return range === null
      ? t('study.location.elevationMetres', { metres: siteMetres })
      : t('study.location.elevationWithRange', { metres: siteMetres, range });
  }
}

function Fact({ label, children }: { label: string; children: ReactNode }) {
  const id = useId();
  return (
    <div>
      <dt id={id} className="text-xs text-zinc-600 dark:text-zinc-300">
        {label}
      </dt>
      <dd aria-labelledby={id}>{children}</dd>
    </div>
  );
}

function messageOf(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}

function LocationLayers({
  findings,
  form,
  hiddenKinds,
  onKindShown,
  onKindHovered,
  onFeatures,
}: {
  findings: Findings;
  form: FormOptions;
  hiddenKinds: ReadonlySet<string>;
  onKindShown: (kind: string, shown: boolean) => void;
  onKindHovered: (kind: string | null) => void;
  onFeatures: (features: readonly KindFeatures[]) => void;
}) {
  const { i18n } = useTranslation();
  const specification = useMemo(
    () => localizeSpecification(findings.specification, i18n.language),
    [findings.specification, i18n.language],
  );
  const context = useResolveContext(findings.index, findings.scopeId, specification.compare?.archetype, () => findings.reads);
  const table = specification.sections
    .flatMap((section) => section.widgets)
    .find((widget): widget is TableWidget => widget.type === 'table');
  const rows = useBinding(table?.rows, context);
  const features = useMemo(() => featuresByKind(asRows(rows.value), table?.columns ?? []), [rows.value, table]);
  useEffect(() => onFeatures(features), [features, onFeatures]);
  const kindLabel = useTermWords(form.wording);

  return (
    <LayerDrawer
      title={specification.title}
      subtitle={specification.subtitle ?? null}
      themes={kindsByTheme(form.layerKinds, form.themes)}
      features={features}
      hiddenKinds={hiddenKinds}
      onKindShown={onKindShown}
      onKindHovered={onKindHovered}
      kindLabel={kindLabel}
    />
  );
}
