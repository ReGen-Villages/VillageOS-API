import { LAND_INTAKE_ROLE } from '../api/landIntakeRoles';

export type Edition = 'lite' | 'pro';

export const EDITIONS: readonly Edition[] = ['lite', 'pro'];

export const EDITION_ROLE: Record<Edition, string> = {
  lite: LAND_INTAKE_ROLE.SubmitterLiteStudyEdition,
  pro: LAND_INTAKE_ROLE.SubmitterProStudyEdition,
};

const EDITION_KEY = 'studyEdition';

// A browser that keeps nothing, as in a private window, is given Lite, as the demo gives it.
export function editionChosen(storage: Storage): Edition {
  try {
    return storage.getItem(EDITION_KEY) === 'pro' ? 'pro' : 'lite';
  } catch {
    return 'lite';
  }
}

export function chooseEdition(storage: Storage, edition: Edition): void {
  try {
    storage.setItem(EDITION_KEY, edition);
  } catch {
    // The choice then lasts for this visit only.
  }
}
