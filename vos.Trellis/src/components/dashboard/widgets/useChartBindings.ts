import { useContext, useEffect } from 'react';
import type { Binding, BindingState, ResolveContext } from '@tendril-ui/tendril';
import { useBindings } from '@tendril-ui/tendril';
import { SmallPicture, type Answers } from './smallPicture';

function arrivalOf(states: BindingState[]): Answers {
  if (states.some((state) => state.error)) return 'failed';
  return states.some((state) => state.loading) ? 'waiting' : 'arrived';
}

export function useChartBindings(bindings: (Binding | undefined)[], context: ResolveContext): BindingState[] {
  const states = useBindings(bindings, context);
  const report = useContext(SmallPicture)?.report;
  const arrival = arrivalOf(states);
  const failure = states.find((state) => state.failure)?.failure;
  useEffect(() => report?.(arrival, failure), [report, arrival, failure]);
  return states;
}
