export interface SharePart {
  id: string;
  /** In percent, as the model holds it. */
  share: number;
  /** The most the model leaves for this part beside the others it holds; null where it is not known. */
  most: number | null;
  step: number;
  /** Laid over the other parts, so it takes no room from them. */
  laidOver: boolean;
}

export interface MovedShare {
  share: number;
  /** The most the part could take, where the move went past it. */
  stoppedAt?: number;
}

export function movedShare(part: SharePart, asked: number, parts: readonly SharePart[], unsaved: ReadonlyMap<string, number>): MovedShare {
  const wanted = Math.max(0, withoutNoise(asked));
  if (part.most === null) return { share: wanted };

  const room = withoutNoise(part.laidOver ? part.most : part.most - takenButNotSaved(part, parts, unsaved));
  return wanted > room ? { share: Math.max(0, room), stoppedAt: Math.max(0, room) } : { share: wanted };
}

function takenButNotSaved(part: SharePart, parts: readonly SharePart[], unsaved: ReadonlyMap<string, number>): number {
  return parts
    .filter((other) => other.id !== part.id && !other.laidOver)
    .reduce((taken, other) => taken + (unsaved.get(other.id) ?? other.share) - other.share, 0);
}

const withoutNoise = (percent: number): number => Math.round(percent * 100) / 100;
