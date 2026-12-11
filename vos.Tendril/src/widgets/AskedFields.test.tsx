import { afterEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen } from '@testing-library/react';
import i18next from 'i18next';
import type { AskedValue } from '../types/dashboard';
import type { Row } from '../api/dashboardApi';
import { AskedFields } from './AskedFields';

const PREDICATES: Row[] = [
  { id: 'p1', name: 'has', wording: JSON.stringify({ en: 'contains', de: 'enthält' }), detail: 'a part' },
  { id: 'p2', name: 'isIn' },
];

const CHOICE: AskedValue = { key: 'predicate', label: 'Predicate', kind: 'choice' };
const MULTICHOICE: AskedValue = { key: 'predicates', label: 'Predicates', kind: 'multichoice', shows: ['detail'] };

function optionTexts(field: AskedValue): string[] {
  const { unmount } = render(<AskedFields fields={[field]} options={[PREDICATES]} entered={{}} onChange={() => {}} />);
  const texts = screen.getAllByRole('option').map((option) => option.textContent ?? '');
  unmount();
  return texts;
}

describe('AskedFields', () => {
  afterEach(async () => {
    await i18next.changeLanguage('en');
  });

  it("labels a choice option by its wording in the reader's language", async () => {
    await i18next.changeLanguage('de');

    expect(optionTexts(CHOICE)).toEqual(['—', 'enthält', 'isIn']);
  });

  it('falls back to the primary subtag, then the base language, then the name', async () => {
    await i18next.changeLanguage('de-AT');
    expect(optionTexts(CHOICE)).toEqual(['—', 'enthält', 'isIn']);

    await i18next.changeLanguage('fr');
    expect(optionTexts(CHOICE)).toEqual(['—', 'contains', 'isIn']);
  });

  it('labels a multichoice option by its wording followed by its detail', async () => {
    await i18next.changeLanguage('de');

    expect(optionTexts(MULTICHOICE)).toEqual(['enthält · a part', 'isIn']);
  });

  it('draws a field taking lines as a box of several lines and hands on what is typed, line breaks kept', () => {
    const onChange = vi.fn();
    const lines: AskedValue = { key: 'returnAddresses', label: 'Return addresses', kind: 'lines' };
    const { unmount } = render(<AskedFields fields={[lines]} options={[[]]} entered={{}} onChange={onChange} />);

    const box = screen.getByRole('textbox', { name: 'Return addresses' });
    fireEvent.change(box, { target: { value: 'https://one.test/back\nhttps://two.test/back' } });

    expect(box.tagName).toBe('TEXTAREA');
    expect(onChange).toHaveBeenCalledWith({ returnAddresses: 'https://one.test/back\nhttps://two.test/back' });
    unmount();
  });

  it('sends the name of the option chosen, whatever it reads as', async () => {
    await i18next.changeLanguage('de');
    const onChange = vi.fn();
    const { unmount } = render(<AskedFields fields={[CHOICE]} options={[PREDICATES]} entered={{}} onChange={onChange} />);

    fireEvent.change(screen.getByRole('combobox'), { target: { value: 'has' } });

    expect(onChange).toHaveBeenCalledWith({ predicate: 'has' });
    unmount();
  });
});
