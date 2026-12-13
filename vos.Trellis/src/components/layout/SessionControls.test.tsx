import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';

const logout = vi.fn();
const switchModel = vi.fn();
vi.mock('../../hooks/useAuthentication', () => ({
  useAuthentication: () => ({ logout, switchModel }),
}));

import { SessionControls } from './SessionControls';

function renderControls(isCollapsed: boolean) {
  render(
    <MemoryRouter>
      <SessionControls isCollapsed={isCollapsed} />
    </MemoryRouter>,
  );
}

describe('SessionControls', () => {
  beforeEach(() => {
    logout.mockReset();
    switchModel.mockReset();
  });

  // The panel lives in the shared sidebar footer, so these controls are present on every page.
  it.each([true, false])('renders theme, switch-model, and log-out (collapsed=%s)', (isCollapsed) => {
    renderControls(isCollapsed);
    expect(screen.getByTestId('theme-toggle')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /switch model/i })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /log out/i })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /select language/i })).toBeInTheDocument();
  });

  it.each([true, false])('links to the connected applications page (collapsed=%s)', (isCollapsed) => {
    renderControls(isCollapsed);
    expect(screen.getByRole('link', { name: 'Connected applications' })).toHaveAttribute('href', '/connections');
  });

  it('invokes switchModel and logout on click', () => {
    renderControls(false);
    fireEvent.click(screen.getByRole('button', { name: /switch model/i }));
    fireEvent.click(screen.getByRole('button', { name: /log out/i }));
    expect(switchModel).toHaveBeenCalledTimes(1);
    expect(logout).toHaveBeenCalledTimes(1);
  });
});
