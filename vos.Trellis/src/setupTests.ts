import '@testing-library/jest-dom/vitest';
import { cleanup, configure } from '@testing-library/react';
import { afterEach, beforeEach } from 'vitest';
// Shims must run before any module that reads localStorage at import time.
import './testShims';
// Without it, `useTranslation` answers raw keys rather than the English sentences.
import './i18n';
import { waitLimitWithin } from './testWaitLimit';

beforeEach(({ task }) => {
  configure({ asyncUtilTimeout: waitLimitWithin(task.timeout) });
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
