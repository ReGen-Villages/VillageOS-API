import '@testing-library/jest-dom/vitest';
import { configure } from '@testing-library/react';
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
