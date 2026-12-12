import type { TermWording } from '@tendril-ui/tendril';
import type { FormOptions } from '../api/intakeApi';
import type { StudySession } from './SignIn';

export function AddDataLayerWindow(_props: {
  session: StudySession;
  ticket: { current: string };
  submissionId: string;
  layerKinds: FormOptions['layerKinds'];
  wording: TermWording;
  open: boolean;
  onClose: () => void;
}): never {
  throw new Error('Not built yet.');
}
