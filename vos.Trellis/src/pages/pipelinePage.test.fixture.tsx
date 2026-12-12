import { act, render } from '@testing-library/react';
import { MemoryRouter, Route, Routes, useLocation, useNavigate, type NavigateFunction } from 'react-router-dom';
import { PIPELINE_TRACE_ROUTE, PIPELINES_ROUTE } from '../pipeline/address';
import { PipelinePage } from './PipelinePage';

export function renderPipelinePage(address = '/pipelines') {
  let shown = address;
  let navigate: NavigateFunction = () => {};
  function Address() {
    shown = useLocation().pathname;
    navigate = useNavigate();
    return null;
  }
  render(
    <MemoryRouter initialEntries={[address]}>
      <Routes>
        <Route path={PIPELINES_ROUTE} element={<PipelinePage />} />
        <Route path={PIPELINE_TRACE_ROUTE} element={<PipelinePage />} />
      </Routes>
      <Address />
    </MemoryRouter>,
  );
  return {
    address: () => shown,
    goBack: () => act(() => { void navigate(-1); }),
  };
}
