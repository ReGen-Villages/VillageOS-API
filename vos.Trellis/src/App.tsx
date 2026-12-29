import { lazy, Suspense, useEffect } from 'react';
import { useTranslation } from 'react-i18next';
import { BrowserRouter, Routes, Route, Navigate } from 'react-router-dom';
import { directionFor } from './i18n/languages';
import { AppLayout } from './components/layout/AppLayout';
import { AuthenticationContext, useAuthenticationState, useAuthentication } from './hooks/useAuthentication';
import { useFeedbackPanel } from './hooks/useFeedbackPanel';
import { LoginForm } from './components/auth/LoginForm';
import { SeedLibrary } from './components/auth/SeedLibrary';
import { ChangePasswordForm } from './components/auth/ChangePasswordForm';
import { useModelData } from './hooks/useModelData';
import { useUiStore } from './stores/uiStore';
import { loadPlatformPages } from './api/platformPages';
import { useThemeStore, attachThemeMediaListener } from './stores/themeStore';
import { apiClient } from './api/client';
import { OwnServerRequestHeaders } from './components/map/ownServerRequests';

const signedInHeaders = () => apiClient.authorizationHeaders();

const GraphPage = lazy(() => import('./pages/GraphPage').then(m => ({ default: m.GraphPage })));
const DashboardPage = lazy(() => import('./pages/DashboardPage').then(m => ({ default: m.DashboardPage })));
const OperationsPage = lazy(() => import('./pages/OperationsPage').then(m => ({ default: m.OperationsPage })));
const ComposerPage = lazy(() => import('./pages/ComposerPage').then(m => ({ default: m.ComposerPage })));
const DesignPage = lazy(() => import('./pages/DesignPage').then(m => ({ default: m.DesignPage })));
const IntakeWizardPage = lazy(() => import('./pages/IntakeWizardPage').then(m => ({ default: m.IntakeWizardPage })));
const TemporalPage = lazy(() => import('./pages/TemporalPage').then(m => ({ default: m.TemporalPage })));
const PropertySearchPage = lazy(() => import('./pages/PropertySearchPage').then(m => ({ default: m.PropertySearchPage })));
const ThingSearchPage = lazy(() => import('./pages/ThingSearchPage').then(m => ({ default: m.ThingSearchPage })));
const ModelPage = lazy(() => import('./pages/ModelPage').then(m => ({ default: m.ModelPage })));
import { PIPELINE_TRACE_ROUTE, PIPELINES_ROUTE } from './pipeline/address';
const PipelinePage = lazy(() => import('./pages/PipelinePage').then(m => ({ default: m.PipelinePage })));
const LogPage = lazy(() => import('./pages/LogPage').then(m => ({ default: m.LogPage })));
const RequestsPage = lazy(() => import('./pages/RequestsPage').then(m => ({ default: m.RequestsPage })));
const ConsentPage = lazy(() => import('./pages/ConsentPage').then(m => ({ default: m.ConsentPage })));
const ConnectionsPage = lazy(() => import('./pages/ConnectionsPage').then(m => ({ default: m.ConnectionsPage })));

/** Loads the model above the routes, so every page opens on a filled store. */
function AuthenticatedApp() {
  useModelData();
  // The interface store keeps each model's settings under that model's own key in the browser's storage.
  const { modelId, user } = useAuthentication();
  const setCurrentModelId = useUiStore((s) => s.setCurrentModelId);
  useEffect(() => {
    setCurrentModelId(modelId);
  }, [modelId, setCurrentModelId]);
  // What the platform declares depends on who signed in, not on which model is open.
  const accountId = user?.Id ?? null;
  useEffect(() => {
    if (accountId) void loadPlatformPages(accountId);
  }, [accountId]);
  useFeedbackPanel(user !== null);

  return (
    <BrowserRouter>
      <Suspense fallback={null}>
        <Routes>
          <Route element={<AppLayout />}>
            <Route path="/" element={<DashboardPage />} />
            <Route path="/operations" element={<OperationsPage />} />
            <Route path="/operations/:dashboardKey" element={<OperationsPage />} />
            <Route path="/compose" element={<ComposerPage />} />
            <Route path="/design" element={<DesignPage />} />
            <Route path="/design/:dashboardKey" element={<DesignPage />} />
            <Route path="/intake" element={<IntakeWizardPage />} />
            <Route path="/graph" element={<GraphPage />} />
            <Route path="/temporal" element={<TemporalPage />} />
            <Route path="/properties" element={<PropertySearchPage />} />
            <Route path="/things" element={<ThingSearchPage />} />
            <Route path="/model" element={<ModelPage />} />
            <Route path={PIPELINES_ROUTE} element={<PipelinePage />} />
            <Route path={PIPELINE_TRACE_ROUTE} element={<PipelinePage />} />
            <Route path="/logs" element={<LogPage />} />
            <Route path="/requests" element={<RequestsPage />} />
            <Route path="/consent" element={<ConsentPage />} />
            <Route path="/connections" element={<ConnectionsPage />} />
            <Route path="*" element={<Navigate to="/" replace />} />
          </Route>
        </Routes>
      </Suspense>
    </BrowserRouter>
  );
}

export default function App() {
  const authentication = useAuthenticationState();
  const theme = useThemeStore((s) => s.theme);
  const { i18n } = useTranslation();

  // Tailwind's `dark:` classes read the class on <html>.
  useEffect(() => {
    const root = document.documentElement;
    if (theme === 'dark') root.classList.add('dark');
    else root.classList.remove('dark');
  }, [theme]);

  // `dir` on <html> is what lays Arabic out right to left.
  useEffect(() => {
    const root = document.documentElement;
    root.setAttribute('lang', i18n.language);
    root.setAttribute('dir', directionFor(i18n.language));
  }, [i18n.language]);

  useEffect(() => attachThemeMediaListener(), []);

  if (!authentication.isAuthenticated || authentication.availableModels) {
    return (
      <LoginForm
        onLogin={authentication.login}
        onSelectModel={authentication.selectModel}
        onCancel={authentication.closeChoice}
        error={authentication.error}
        loading={authentication.loading}
        availableModels={authentication.availableModels}
        startupProgress={authentication.startupProgress}
      />
    );
  }

  if (authentication.librarySeeds) {
    return (
      <SeedLibrary
        seeds={authentication.librarySeeds}
        onLoadSeed={authentication.loadSeed}
        onSaveSeed={authentication.saveSeed}
        onCancel={authentication.closeChoice}
        error={authentication.error}
        loading={authentication.loading}
      />
    );
  }

  if (authentication.mustChangePassword) {
    return (
      <ChangePasswordForm
        onChangePassword={authentication.changePassword}
        error={authentication.error}
        loading={authentication.loading}
        username={authentication.user?.Username ?? ''}
      />
    );
  }

  return (
    <AuthenticationContext.Provider value={authentication}>
      <OwnServerRequestHeaders.Provider value={signedInHeaders}>
        <AuthenticatedApp />
      </OwnServerRequestHeaders.Provider>
    </AuthenticationContext.Provider>
  );
}
