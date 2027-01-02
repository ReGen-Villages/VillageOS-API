import { useMemo, useState } from 'react';
import { buildModelIndex, type DetailSpecification } from '@tendril-ui/tendril';
import { useModelStore } from '../../stores/modelStore';
import { useDeclaredPropertyTypes } from '../../hooks/useDeclaredPropertyTypes';
import { EntityDetailWindow } from '../dashboard/detail/EntityDetailWindow';

const EVERYTHING_IT_STATES: DetailSpecification = {};

interface Props {
  serviceId: string;
  mayChangeData: boolean;
  onClose: () => void;
}

/** Rendered only while open, because indexing the model costs a pass over everything the page holds. */
export function ServiceDetails({ serviceId, mayChangeData, onClose }: Props) {
  const things = useModelStore((s) => s.things);
  const relationships = useModelStore((s) => s.relationships);
  const modelIndex = useMemo(() => buildModelIndex(things, relationships), [things, relationships]);
  const [shownId, setShownId] = useState(serviceId);
  const shownIds = useMemo(() => [shownId], [shownId]);
  const declaredTypes = useDeclaredPropertyTypes(true, shownIds);
  return (
    <EntityDetailWindow
      key={shownId}
      modelIndex={modelIndex}
      thingId={shownId}
      detail={EVERYTHING_IT_STATES}
      offset={0}
      index={0}
      total={1}
      spreadTick={0}
      zIndex={40}
      onClose={onClose}
      onFocus={() => {}}
      onSpread={() => {}}
      openDetail={setShownId}
      declaredTypes={declaredTypes}
      mayChangeData={mayChangeData}
    />
  );
}
