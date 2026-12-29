import { useEffect, useRef, useState } from 'react';

export type Asking = 'asking' | 'answered' | 'refused';

export function usePlacesAskedFor(ask: () => Promise<void>, writes: number): Asking {
  const [outcome, setOutcome] = useState<{ after: number; asking: Asking } | null>(null);
  const latestAsk = useRef(ask);
  useEffect(() => {
    latestAsk.current = ask;
  });

  const askedAfter = useRef<number | null>(null);
  useEffect(() => {
    // Strict mode runs an effect twice, and each request starts a run of the pipeline.
    if (askedAfter.current === writes) return;
    askedAfter.current = writes;
    const ended = (asking: Asking) => () =>
      setOutcome((held) => (held !== null && held.after > writes ? held : { after: writes, asking }));
    latestAsk.current().then(ended('answered'), ended('refused'));
  }, [writes]);

  return outcome?.after === writes ? outcome.asking : 'asking';
}
