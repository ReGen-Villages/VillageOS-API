import { useEffect } from 'react';
import type { Binding } from '@tendril-ui/tendril';
import type { BindingResult } from '@tendril-ui/tendril';

export const values = new Map<string, BindingResult>();
export const unanswered = new Set<string>();
/** A failed question, with the words the service refused it in where it gave any. */
export const failed = new Map<string, string | undefined>();

/** One entry each time a component that asks is drawn afresh, which is when the real hook sends its questions. */
export const asked: string[] = [];

function useBindings(bindings: (Binding | undefined)[]) {
  const keys = JSON.stringify(bindings);
  useEffect(() => {
    asked.push(keys);
  }, [keys]);
  return bindings.map((binding) => {
    const key = binding ? JSON.stringify(binding) : '';
    const arrived = !unanswered.has(key) && !failed.has(key);
    return {
      loading: unanswered.has(key),
      error: failed.has(key),
      value: binding && arrived ? (values.get(key) ?? null) : null,
      ...(failed.get(key) ? { failure: failed.get(key) } : {}),
    };
  });
}

/** vi.mock is hoisted above a test file's imports, so a test reaches this through an import inside its factory. */
export async function withAnsweredBindings(importOriginal: () => Promise<typeof import('@tendril-ui/tendril')>) {
  return { ...(await importOriginal()), useBindings };
}
