import { describe, it, expect, beforeEach } from 'vitest';
import { render, screen, fireEvent, within } from '@testing-library/react';
import { useTranslation } from 'react-i18next';
import i18n from '../../i18n';
import { LanguageSwitcher } from './LanguageSwitcher';

function NavigationLabel() {
  const { t } = useTranslation();
  return <span data-testid="nav-label">{t('navigation.logs')}</span>;
}

function openMenu() {
  fireEvent.click(screen.getByRole('button', { name: /select language/i }));
  return screen.getByRole('listbox');
}

describe('LanguageSwitcher', () => {
  beforeEach(async () => {
    localStorage.clear();
    await i18n.changeLanguage('en');
  });

  it('is a collapsed dropdown until opened', () => {
    render(<LanguageSwitcher />);
    expect(screen.queryByRole('listbox')).toBeNull();
    expect(screen.getByRole('button', { name: /select language/i })).toHaveAttribute(
      'aria-expanded',
      'false',
    );
  });

  it('opens to an option per supported language', () => {
    render(<LanguageSwitcher />);
    const names = within(openMenu())
      .getAllByRole('option')
      .map((option) => option.getAttribute('aria-label'));
    expect(names).toEqual([
      'English',
      'Deutsch',
      'Español',
      'Français',
      'Italiano',
      'Nederlands',
      'العربية (السعودية)',
      'العربية (الإمارات)',
    ]);
  });

  it('marks the active language as selected', () => {
    render(<LanguageSwitcher />);
    const menu = openMenu();
    expect(within(menu).getByRole('option', { name: 'English' })).toHaveAttribute('aria-selected', 'true');
    expect(within(menu).getByRole('option', { name: 'Español' })).toHaveAttribute('aria-selected', 'false');
  });

  it('choosing a language changes rendered text, closes the menu, and persists the choice', () => {
    render(
      <>
        <LanguageSwitcher />
        <NavigationLabel />
      </>,
    );

    expect(screen.getByTestId('nav-label').textContent).toBe('Logs');

    fireEvent.click(within(openMenu()).getByRole('option', { name: 'Español' }));

    expect(screen.getByTestId('nav-label').textContent).toBe('Registros');
    expect(localStorage.getItem('vos-language')).toBe('es');
    expect(screen.queryByRole('listbox')).toBeNull();
  });

  it('Bug 10872: opens the menu inward from the edge where a line ends, on whichever side the language puts it', () => {
    render(<LanguageSwitcher openDirection="down" align="end" />);
    const menu = openMenu();
    expect(menu).toHaveClass('end-0');
    expect(menu).not.toHaveClass('start-0');
  });

  it('offers both Arabic locales, sharing one translation', () => {
    render(
      <>
        <LanguageSwitcher />
        <NavigationLabel />
      </>,
    );

    fireEvent.click(within(openMenu()).getByRole('option', { name: 'العربية (الإمارات)' }));

    expect(screen.getByTestId('nav-label').textContent).toBe('السجلات');
    expect(localStorage.getItem('vos-language')).toBe('ar-AE');
  });
});
