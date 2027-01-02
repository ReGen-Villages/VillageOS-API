/** Names no domain: it draws the model's own Dashboard Thing through the shared resolver, and shows guidance
 *  where a model has none. */
import { useCallback, useEffect, useMemo, useState } from 'react';
import { LayoutDashboard } from 'lucide-react';
import { Navigate, useParams } from 'react-router-dom';
import { useTranslation, Trans } from 'react-i18next';
import { useModelStore } from '../stores/modelStore';
import { useSse, useSubscription } from '../hooks/useSse';
import { useDashboards, useModelIndex, useResolveContext } from '../hooks/useDashboard';
import { useChangeableContext } from '../hooks/useChangeableContext';
import { DESKTOP_WIDTH, useIsWide } from '../hooks/useIsWide';
import { choiceLabelOf, compareNamesIn, effectiveProperties, scopeEntities as computeScopeEntities, thingIdBoundBy } from '@tendril-ui/tendril';
import { brokerModelReads } from '../api/brokerModelReads';
import { NAVIGATION_AND_SETTINGS, subscriptionForSpecification } from '../api/dashboardSubscription';
import { localizeSpecification } from '../api/dashboardLocalization';
import { discoverBasemapSources } from '../api/basemapApi';
import { LAND_INTAKE_ROLE } from '../api/landIntakeRoles';
import { openingEntity, rememberEntity, rememberedEntity, widgetNeedsOneEntity } from '../api/selectedEntity';
import { DashboardSections } from '../components/dashboard/DashboardSections';
import { MapSources } from '../components/dashboard/widgets/mapSources';
import { useDetailWindows } from '../components/dashboard/detail/DetailWindowManager';
import { ComposedPageControls } from '../components/dashboard/ComposedPageControls';
import { ConnectionMark } from '../components/common/ConnectionMark';
import { useAuthentication } from '../hooks/useAuthentication';
import { SignedInEditing } from '../study/SignedInEditing';
import { mayChangeData } from '../utils/mayChangeData';

const REFRESH_EVENTS = [
  'StatesChanged',
  'RelationshipStatesChanged',
  'PropertyChanged',
  'RelationshipPropertyChanged',
  'ModelChanged',
] as const;

/** A burst of live events makes one refresh, so widgets share one read per question and a reader is not shown
 *  a page put together from two moments. */
const REFRESH_DEBOUNCE_MILLISECONDS = 400;

export function OperationsPage() {
  const loaded = useModelStore((s) => s.loaded);
  const { on, connection } = useSse();
  const { role } = useAuthentication();

  const index = useModelIndex();
  const dashboards = useDashboards();
  const { dashboardKey } = useParams();
  const dashboard = dashboards.find((d) => d.routeKey === dashboardKey);
  const { t, i18n } = useTranslation();
  const specification = useMemo(
    () => (dashboard?.specification ? localizeSpecification(dashboard.specification, i18n.language) : undefined),
    [dashboard, i18n.language],
  );

  const entities = useMemo(() => {
    const language = i18n.language;
    return (specification ? computeScopeEntities(specification, index, language) : [])
      .map(({ id, name }) => ({ id, name: choiceLabelOf({ ...effectiveProperties(index.byId.get(id)!, index), name }, language) }))
      .sort((a, b) => compareNamesIn(language)(a.name, b.name));
  }, [specification, index, i18n.language]);

  const pageKey = dashboard?.routeKey ?? '';
  const holdsWidgetNeedingOne = useMemo(
    () => specification?.sections.some((section) => section.widgets.some(widgetNeedsOneEntity)) ?? false,
    [specification],
  );
  const remembered = useMemo(() => rememberedEntity(pageKey), [pageKey]);
  // A choice is held with the page it was made on, so another page opens on its own entity.
  const [chosen, setChosen] = useState<{ pageKey: string; entityId: string | null } | null>(null);
  const scopeId = chosen?.pageKey === pageKey
    ? chosen.entityId
    : openingEntity(entities.map((entity) => entity.id), holdsWidgetNeedingOne, remembered);
  const setScopeId = (entityId: string | null) => {
    setChosen({ pageKey, entityId });
    if (entityId !== null) rememberEntity(pageKey, entityId);
  };
  const entityToChoose = specification?.compare && scopeId === null && entities.length > 1 ? specification.compare.label : undefined;
  const [nonce, setNonce] = useState(0);
  const [serverRefresh, setServerRefresh] = useState(0);
  // A press on a writing widget starts a new round of broker reads, so what it changed is read back whether
  // or not the change came on the stream.
  const wrote = useCallback(() => setServerRefresh((n) => n + 1), []);
  const mayChange = mayChangeData(role);
  const context = useChangeableContext(
    useResolveContext(index, scopeId, specification?.compare?.archetype, brokerModelReads, nonce, serverRefresh, wrote),
    mayChange,
  );

  // What this page is about, said to the platform: it is sent the Things its widgets read and the
  // later changes to those, instead of every change in a model whose size it does not depend on.
  // Until a dashboard is chosen there is nothing to narrow to, so the shell's own declaration stands.
  useSubscription(
    useMemo(() => (specification ? subscriptionForSpecification(specification, scopeId) : NAVIGATION_AND_SETTINGS), [specification, scopeId]),
  );

  // A trailing-window widget slides with the clock, and the event that takes a Thing out of a state
  // names the states it still holds rather than the one it left, so a figure the broker answers falls back on
  // the refresh rate the specification states.
  const refreshSeconds = specification?.refreshSeconds ?? 0;

  // A live event starts a new round, and each widget decides what to do with it: a figure the broker answers
  // waits on the states it is made of, so property changes cost nothing. A page stating no refresh rate has no
  // other trigger, so there the event refreshes those figures too.
  useEffect(() => {
    let timer: ReturnType<typeof setTimeout> | null = null;
    const bump = () => {
      if (timer) return;
      timer = setTimeout(() => {
        timer = null;
        setNonce((n) => n + 1);
        if (refreshSeconds <= 0) setServerRefresh((n) => n + 1);
      }, REFRESH_DEBOUNCE_MILLISECONDS);
    };
    const unsubs = REFRESH_EVENTS.map((ev) => on(ev, bump));
    return () => { if (timer) clearTimeout(timer); unsubs.forEach((u) => u()); };
  }, [on, refreshSeconds]);

  useEffect(() => {
    if (refreshSeconds <= 0) return;
    const timer = setInterval(() => setServerRefresh((n) => n + 1), refreshSeconds * 1000);
    return () => clearInterval(timer);
  }, [refreshSeconds]);

  // A reloaded model re-asks every broker-answered figure at once.
  useEffect(() => on('ModelChanged', () => setServerRefresh((n) => n + 1)), [on]);

  const isWide = useIsWide(DESKTOP_WIDTH);
  const { openDetail, windows } = useDetailWindows(index, specification?.detail, nonce);
  const basemapSources = useMemo(() => discoverBasemapSources(index), [index]);

  if (!loaded) {
    return <Centered>{t('modelPage.loading')}</Centered>;
  }
  // An address naming no dashboard the model publishes — `/operations` itself, or a link to a
  // dashboard since renamed — settles on the first one, and says so in the address bar.
  if (!dashboard && dashboards.length > 0) {
    return <Navigate to={`/operations/${dashboards[0].routeKey}`} replace />;
  }
  // A Thing that declares itself a dashboard and carries a specification nothing can read. Named, so the
  // author knows which one to open, and told apart from a model that publishes no dashboard at all.
  if (dashboard && !dashboard.specification) {
    return (
      <Guidance title={t('operationsPage.unreadableSpecification', { name: dashboard.name })}>
        {t('operationsPage.unreadableSpecificationBody')}
      </Guidance>
    );
  }
  if (!specification) {
    return (
      <Guidance title={t('operationsPage.noDashboard')}>
        <Trans
          i18nKey="operationsPage.noDashboardBody"
          components={[
            <code className="font-mono text-xs" />,
            <code className="font-mono text-xs" />,
            <code className="font-mono text-xs" />,
          ]}
        />
      </Guidance>
    );
  }

  return (
    <div className="h-full flex flex-col bg-zinc-50 dark:bg-zinc-950">
      <header className="flex-shrink-0 flex items-center justify-between gap-4 flex-wrap px-6 pt-6 pb-4">
        <div className="flex items-center gap-3">
          <div className="w-9 h-9 rounded-lg grid place-items-center text-white font-extrabold bg-gradient-to-br from-blue-600 to-violet-500">
            {(specification.title[0] ?? 'D').toUpperCase()}
          </div>
          <div>
            <h2 className="text-xl font-bold text-zinc-900 dark:text-white leading-tight">{specification.title}</h2>
            {specification.subtitle && <div className="text-xs text-zinc-400 dark:text-zinc-500">{specification.subtitle}</div>}
          </div>
        </div>

        <div className="flex items-center gap-3">
          {specification.compare?.shownAs === 'list' && entities.length > 0 && (
            <select
              value={scopeId ?? ''}
              onChange={(event) => setScopeId(event.target.value || null)}
              aria-label={specification.compare.label}
              className="px-2 py-1 text-xs rounded border border-zinc-300 dark:border-zinc-600 bg-white dark:bg-zinc-800 text-zinc-900 dark:text-white"
            >
              {entities.length > 1 && <option value="">{t('operationsPage.all')}</option>}
              {entities.map((entity) => (
                <option key={entity.id} value={entity.id}>{entity.name}</option>
              ))}
            </select>
          )}
          {specification.compare && specification.compare.shownAs !== 'list' && entities.length > 0 && (
            <div className="inline-flex bg-white dark:bg-zinc-800 border border-zinc-200 dark:border-zinc-700 rounded-lg p-0.5">
              {entities.length > 1 && (
                <ScopeButton active={scopeId === null} onClick={() => setScopeId(null)}>
                  {t('operationsPage.all')}
                </ScopeButton>
              )}
              {entities.map((e) => (
                <ScopeButton key={e.id} active={scopeId === e.id} onClick={() => setScopeId(e.id)}>
                  {e.name}
                </ScopeButton>
              ))}
            </div>
          )}
          {dashboard && <ComposedPageControls dashboard={dashboard} index={index} />}
          <div className="text-[11px] text-zinc-400 dark:text-zinc-500 inline-flex items-center gap-1.5">
            <ConnectionMark state={connection} />
            {t(`connection.${connection}`)}
          </div>
        </div>
      </header>

      <div className="flex-1 overflow-auto px-6 pb-10">
        <MapSources.Provider value={basemapSources}>
          <SignedInEditing
            mayEdit={mayChange}
            scopeId={scopeId}
            index={index}
            asksForPlaces={dashboard?.id === thingIdBoundBy(LAND_INTAKE_ROLE.SubmitterProLayoutPage, index)}
            onWritten={wrote}
          >
            <DashboardSections
              sections={specification.sections}
              context={context}
              isWide={isWide}
              openDetail={openDetail}
              entityToChoose={entityToChoose}
              whenEmpty={<Centered>{t('operationsPage.emptyView')}</Centered>}
            />
          </SignedInEditing>
        </MapSources.Provider>
      </div>
      {windows}
    </div>
  );
}

function ScopeButton({ active, onClick, children }: { active: boolean; onClick: () => void; children: React.ReactNode }) {
  return (
    <button
      onClick={onClick}
      className={`text-xs font-semibold px-3 py-1.5 rounded-md transition-colors ${
        active ? 'bg-blue-600 text-white' : 'text-zinc-500 dark:text-zinc-400 hover:text-zinc-800 dark:hover:text-zinc-200'
      }`}
    >
      {children}
    </button>
  );
}

function Centered({ children }: { children: React.ReactNode }) {
  return <div className="h-full flex items-center justify-center p-8 text-sm text-zinc-500 dark:text-zinc-400">{children}</div>;
}

function Guidance({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <Centered>
      <div className="max-w-md text-center">
        <LayoutDashboard className="mx-auto mb-3 text-zinc-300 dark:text-zinc-600" size={40} />
        <h2 className="text-lg font-bold text-zinc-800 dark:text-zinc-100 mb-1">{title}</h2>
        <p className="text-sm text-zinc-500 dark:text-zinc-400">{children}</p>
      </div>
    </Centered>
  );
}
