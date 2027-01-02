import i18n from '../i18n';

/**
 * Every code the intake service names a refusal by. The service lists the same ones in
 * vos.Service.Intake/Models/Refusal.cs, and a test on that side fails when the two lists differ.
 */
export const REFUSAL_CODES = [
  'tooManyRequests', 'serviceUnavailable', 'codeSendingUnavailable', 'submissionsUnavailable', 'filesUnavailable',
  'positionMissing', 'noParcel', 'queryMissing', 'noSearch', 'noElevation', 'noPlots', 'noBasemap',
  'emailAddressMissing', 'codesExhausted', 'codeNotAccepted', 'ticketMissing', 'ticketExpired', 'addressNotVerified',
  'submissionTooLarge', 'submissionEmpty', 'submissionUnreadable', 'identifierInvalid', 'emailAddressMalformed',
  'fieldMissing', 'fieldTooLong', 'fieldTooMany', 'fieldOutOfRange', 'termUnknown', 'sharesDisagree',
  'hazardsDisagree', 'sourceDescribedTwice', 'boundaryTooFewCorners', 'modelRefused',
  'referenceAndAddressNeeded', 'pageNotOffered', 'editionNotOffered', 'notYourSubmission', 'reductionMalformed',
  'changesRefused', 'changeUnreadable', 'changeNotYours', 'changeNotAdjustable', 'changeOutOfRange',
  'changeOffStep', 'changeNotOffered', 'changesRaisedTogether', 'noBorder', 'entrancesTooMany',
  'zoneUnreadable', 'zonesTooMany', 'zoneOutsideTheSite', 'signInRequired', 'mayNotChange', 'siteNotSubmitted',
  'fileNotAForm', 'noFile', 'fileTooLarge', 'descriptionTooLong', 'filesNotTaken',
  'layerFileUnreadable', 'featuresUnreadable', 'featureNotInFile', 'documentNotShared',
] as const;

type RefusalCode = (typeof REFUSAL_CODES)[number];

/** A refusal from the intake service, worded in the reader's language where the pages know its code. */
class ServiceRefusal extends Error {
  readonly code: RefusalCode | null;
  readonly refusedChanges: readonly RefusedChange[];

  constructor(message: string, code: RefusalCode | null, refusedChanges: readonly RefusedChange[]) {
    super(message);
    this.name = 'ServiceRefusal';
    this.code = code;
    this.refusedChanges = refusedChanges;
  }
}

export interface RefusedChange {
  /** The change's place in the request. */
  index: number;
  message: string;
}

interface RefusalBody {
  code?: string;
  error?: string;
  values?: Record<string, unknown>;
  detail?: string;
  title?: string;
}

function known(code: string | undefined): RefusalCode | null {
  return (REFUSAL_CODES as readonly string[]).includes(code ?? '') ? (code as RefusalCode) : null;
}

/** What the service refused, in the reader's words where the code is known, else in the service's own,
 *  else by the status it answered with. */
export function refusalIn(body: RefusalBody | null, status: number): ServiceRefusal {
  const code = known(body?.code);
  const message = code
    ? i18n.t(`refusal.${code}`, body?.values ?? {})
    : body?.error ?? body?.detail ?? body?.title ?? i18n.t('intake.refusedWithStatus', { status });
  const refused = code === 'changesRefused' ? (body?.values?.changes as (RefusalBody & { index: number })[] | undefined) : undefined;
  return new ServiceRefusal(
    message, code, (refused ?? []).map((change) => ({ index: change.index, message: refusalIn(change, status).message })));
}

export function refusedChangesIn(error: unknown): readonly RefusedChange[] {
  return error instanceof ServiceRefusal ? error.refusedChanges : [];
}

export async function refusalFrom(response: Response): Promise<ServiceRefusal> {
  try {
    return refusalIn(await response.json(), response.status);
  } catch {
    return refusalIn(null, response.status);
  }
}

/** The ticket's refusal rather than the submission's, which a person fixes by confirming their address again. */
export function isTicketRefusal(error: unknown): boolean {
  return error instanceof ServiceRefusal && (error.code === 'ticketMissing' || error.code === 'ticketExpired');
}

/** Sending the file again cannot change this refusal, because the model declares no place for a file. */
export function hasNoPlaceForFiles(error: unknown): boolean {
  return error instanceof ServiceRefusal && error.code === 'filesNotTaken';
}

export function saysNoSubmissionProposesTheSite(error: unknown): boolean {
  return error instanceof ServiceRefusal && error.code === 'siteNotSubmitted';
}
