import { useEffect, useState } from 'react';

const REDUCED_MOTION = '(prefers-reduced-motion: reduce)';

/** Where the browser cannot be asked, the answer is no. */
export function useReducedMotion(): boolean {
  const supported = typeof window !== 'undefined' && typeof window.matchMedia === 'function';
  const [reduced, setReduced] = useState(() => supported && window.matchMedia(REDUCED_MOTION).matches);
  useEffect(() => {
    if (!supported) return;
    const mediaQuery = window.matchMedia(REDUCED_MOTION);
    const follow = () => setReduced(mediaQuery.matches);
    mediaQuery.addEventListener('change', follow);
    return () => mediaQuery.removeEventListener('change', follow);
  }, [supported]);
  return reduced;
}
