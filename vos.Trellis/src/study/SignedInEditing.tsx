import { useEffect, useReducer, useState, type ReactNode } from 'react';
import { effectiveProperties, nullableNumber, thingIdBoundBy, type ModelIndex } from '@tendril-ui/tendril';
import { LAND_INTAKE_ROLE } from '../api/landIntakeRoles';
import { siteChangesApi } from '../api/siteChangesApi';
import { holdingEdits } from './heldEdits';
import { StudyEditingProvider } from './studyEditing';

interface Editing {
  siteId: string;
  index: ModelIndex;
  onWritten: () => void;
  children: ReactNode;
}

export function SignedInEditing({ mayEdit, scopeId, ...rest }: Omit<Editing, 'siteId'> & { mayEdit: boolean; scopeId: string | null }) {
  if (!mayEdit || scopeId === null) return <>{rest.children}</>;
  return <EditingOneSite key={scopeId} siteId={scopeId} {...rest} />;
}

function EditingOneSite({ siteId, index, onWritten, children }: Editing) {
  const [, drawAgain] = useReducer((times: number) => times + 1, 0);
  const [held] = useState(() =>
    holdingEdits({
      pauseMilliseconds: pauseStatedIn(index),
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

function pauseStatedIn(index: ModelIndex): number {
  const pause = index.byId.get(thingIdBoundBy(LAND_INTAKE_ROLE.PublicPagePostPause, index) ?? '');
  return (pause && nullableNumber(effectiveProperties(pause, index).pauseMilliseconds)) ?? 0;
}
