import '@testing-library/jest-dom/vitest';
import { cleanup } from '@testing-library/react';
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
  const [message, ...values] = parts;
  let next = 0;
  const text = String(message).replace(/%[sdo]/g, () => String(values[next++]));
  if (text.includes('not wrapped in act')) actWarnings.push(text.split('\n')[0]);
  printError(...parts);
};

// A test that fails here would otherwise leave its components drawn for the next test.
afterEach(() => {
  cleanup();
  const warnings = actWarnings.splice(0);
  if (warnings.length > 0) {
    throw new Error(`React updated after the test stopped waiting, so it asserted too early:\n${warnings.join('\n')}`);
  }
});
