import { useEffect, useRef, type RefObject } from 'react';
import type { ResolveContext } from '../api/dashboardApi';

/** The newest context, for an effect that must resolve against it without re-running whenever it
 *  is replaced. Written in an effect of its own, declared first, so it is current before any effect
 *  below it reads it. */
export function useLatest(context: ResolveContext): RefObject<ResolveContext> {
  const held = useRef(context);
  useEffect(() => {
    held.current = context;
  });
  return held;
}
