import { useEffect, useReducer, useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { effectiveProperties, nullableNumber, thingIdBoundBy, type ModelIndex } from '@tendril-ui/tendril';
import { LAND_INTAKE_ROLE } from '../api/landIntakeRoles';
import { saysNoSubmissionProposesTheSite } from '../api/refusals';
import { siteChangesApi } from '../api/siteChangesApi';
import { EntranceChangesProvider, type EntranceChange } from './entranceChanges';
import { holdingEdits } from './heldEdits';
import { StudyEditingProvider } from './studyEditing';
import { usePlacesAskedFor } from './usePlacesAskedFor';
import { ZoneChangesProvider, type ZoneChange } from './zoneChanges';

interface Editing {
  siteId: string;
  pauseMilliseconds: number;
  index: ModelIndex;
  asksForPlaces: boolean;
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

function EditingOneSite({ siteId, pauseMilliseconds, index, asksForPlaces, onWritten, children }: Editing) {
  const [, drawAgain] = useReducer((times: number) => times + 1, 0);
  const [writes, countAWrite] = useReducer((times: number) => times + 1, 0);
  const written = () => {
    onWritten();
    countAWrite();
  };
  const [held] = useState(() =>
    holdingEdits({
      pauseMilliseconds,
      send: (edits) => siteChangesApi.send(siteId, edits),
      onWritten: written,
      onChanged: drawAgain,
    }),
  );
  const changeEntrance = async (change: EntranceChange) => {
    const entrance = await siteChangesApi.changeEntrance(siteId, change);
    written();
    return entrance;
  };
  const changeZone = async (change: ZoneChange) => {
    const zone = await siteChangesApi.changeZone(siteId, change);
    written();
    return zone;
  };

  // The live stream brings a written change into the index, so a new index carries what was written before it.
  useEffect(() => held.readStarted()(), [held, index]);
  useEffect(() => () => held.sendNow(), [held]);

  return (
    <StudyEditingProvider value={{ edit: held.edit, dropUnsent: held.dropUnsent, unsaved: held.unsaved, refusal: held.refusal }}>
      {asksForPlaces && <PlacesAskedFor siteId={siteId} writes={writes} />}
      <EntranceChangesProvider value={changeEntrance}>
        <ZoneChangesProvider value={changeZone}>{children}</ZoneChangesProvider>
      </EntranceChangesProvider>
    </StudyEditingProvider>
  );
}

function PlacesAskedFor({ siteId, writes }: { siteId: string; writes: number }) {
  const { t } = useTranslation();
  const asking = usePlacesAskedFor(
    () =>
      siteChangesApi.askForPlaces(siteId).catch((error: unknown) => {
        if (!saysNoSubmissionProposesTheSite(error)) throw error;
      }),
    writes,
  );
  return asking === 'refused' ? (
    <p role="alert" className="mt-1 text-sm text-red-700 dark:text-red-400">
      {t('study.layout.notWorkedOut')}
    </p>
  ) : null;
}

function pauseStatedIn(index: ModelIndex): number | null {
  const pause = index.byId.get(thingIdBoundBy(LAND_INTAKE_ROLE.PublicPagePostPause, index) ?? '');
  return pause ? nullableNumber(effectiveProperties(pause, index).pauseMilliseconds) : null;
}
