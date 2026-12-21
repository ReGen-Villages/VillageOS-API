import '@testing-library/jest-dom/vitest';
import i18next from 'i18next';
import { initReactI18next } from 'react-i18next';
import { afterEach } from 'vitest';
import { TENDRIL_NAMESPACE, TENDRIL_WORDS } from './i18n/words';

await i18next.use(initReactI18next).init({
  lng: 'en',
  resources: { en: { [TENDRIL_NAMESPACE]: TENDRIL_WORDS.en } },
  interpolation: { escapeValue: false },
});

const actWarnings: string[] = [];
const printError = console.error.bind(console);
console.error = (...parts: unknown[]) => {
  const text = parts.map(String).join(' ');
  if (text.includes('not wrapped in act')) actWarnings.push(text.split('\n')[0]);
  printError(...parts);
};

afterEach(() => {
  const warnings = actWarnings.splice(0);
  if (warnings.length > 0) {
    throw new Error(`React updated after the test stopped waiting, so it asserted too early:\n${warnings.join('\n')}`);
  }
});
