import { useMemo } from 'react';
import type { ModelReads, ResolveContext } from '@tendril-ui/tendril';
import { ApiError } from '../api/client';
import { modelApi } from '../api/modelApi';

const RELIED_ON_HAS_CHANGED = '/problems/fragment/relied-on-has-changed';

const changeModel: NonNullable<ModelReads['changeModel']> = async (change) => {
  try {
    await modelApi.applyFragment(JSON.stringify(change));
    return 'written';
  } catch (refused) {
    if (refused instanceof ApiError && refused.answer()?.type === RELIED_ON_HAS_CHANGED) return 'changedMeanwhile';
    throw refused;
  }
};

export function useChangeableContext(context: ResolveContext, mayChange: boolean): ResolveContext {
  return useMemo(
    () => (mayChange ? { ...context, reads: { ...context.reads, changeModel } } : context),
    [context, mayChange],
  );
}
