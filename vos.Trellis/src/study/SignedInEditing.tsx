import { useEffect, useReducer, useState, type ReactNode } from 'react';
import { effectiveProperties, nullableNumber, thingIdBoundBy, type ModelIndex } from '@tendril-ui/tendril';
import { LAND_INTAKE_ROLE } from '../api/landIntakeRoles';
import { siteChangesApi } from '../api/siteChangesApi';
import { holdingEdits } from './heldEdits';
import { StudyEditingProvider } from './studyEditing';

interface Editing {
  siteId: string;
  pauseMilliseconds: number;
  index: ModelIndex;
  onWritten: () => void;
  children: ReactNode;
}

export function SignedInEditing({
  mayEdit,
  scopeId,
  ...rest
}: Omit<Editing, 'siteId' | 'pauseMilliseconds'> & { mayEdit: boolean; scopeId: string | null }) {
  const pauseMilliseconds = pauseStatedIn(rest.index);
  if (!mayEdit || scopeId === null || pauseMilliseconds === null) return <>{rest.children}</>;
  return <EditingOneSite key={scopeId} siteId={scopeId} pauseMilliseconds={pauseMilliseconds} {...rest} />;
}

function EditingOneSite({ siteId, pauseMilliseconds, index, onWritten, children }: Editing) {
  const [, drawAgain] = useReducer((times: number) => times + 1, 0);
  const [held] = useState(() =>
    holdingEdits({
      pauseMilliseconds,
      send: (edits) => siteChangesApi.send(siteId, edits),
      onWritten,
      onChanged: drawAgain,
    }),
  );

  // The live stream brings a written change into the index, so a new index carries what was written before it.
  useEffect(() => held.readStarted()(), [held, index]);
  useEffect(() => () => held.sendNow(), [held]);

  return (
    <StudyEditingProvider value={{ edit: held.edit, dropUnsent: held.dropUnsent, unsaved: held.unsaved, refusal: held.refusal }}>
      {children}
    </StudyEditingProvider>
  );
}

function pauseStatedIn(index: ModelIndex): number | null {
  const pause = index.byId.get(thingIdBoundBy(LAND_INTAKE_ROLE.PublicPagePostPause, index) ?? '');
  return pause ? nullableNumber(effectiveProperties(pause, index).pauseMilliseconds) : null;
}
