import { useMemo } from 'react';
import type { ModelChange, ResolveContext } from '@tendril-ui/tendril';
import { modelApi } from '../api/modelApi';

const changeModel = async (change: ModelChange) => {
  await modelApi.applyFragment(JSON.stringify(change));
};

export function useChangeableContext(context: ResolveContext, mayChange: boolean): ResolveContext {
  return useMemo(
    () => (mayChange ? { ...context, reads: { ...context.reads, changeModel } } : context),
    [context, mayChange],
  );
}
