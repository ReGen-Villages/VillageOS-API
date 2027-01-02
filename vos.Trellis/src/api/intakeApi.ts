import type { BoundaryWay, SubmissionDocument, Term } from '../intake/submissionDraft';
import { BOUNDARY_WAY_ROLES } from './landIntakeRoles';
import type { BasemapSource, DeclaredBasemapSource } from '../types/basemap';
import type { DeclaredTheme } from '@tendril-ui/tendril';
import { basemapSourcesFrom } from '../utils/basemapSources';
import type { TermWording } from '@tendril-ui/tendril';
import type { StudySources } from '../study/AssumptionsRegister';
import type { StudyChangeStep } from '../study/changeLog';
import type { StudyEdit } from '../study/editsPerPause';
import type { EntranceChange, MarkedEntrance } from '../study/entranceChanges';
import type { ZoneChange } from '../study/zoneChanges';
import type { AreaMethod } from '../utils/borderArea';
import type { BoundaryPoint } from '../utils/borderGeometry';
import i18n from '../i18n';
import { refusalFrom } from './refusals';

/** Only a reference to quote, because the route is anonymous and a stranger is not told the shape of the
 *  model they submitted into. */
export interface SubmissionAccepted {
  reference: string;
}

/**
 * The intake service is not reached through the broker's endpoint forward, because that forward reads its
 * target from the model, so anything the model named would be in reach of any caller. Intake holds its own
 * credential, which lets it take a submission from someone who holds none. Its address is configuration
 * because one deployment runs it beside the broker and another elsewhere.
 */
const intakeUrl = () => (import.meta.env.VITE_INTAKE_URL as string | undefined) || '';

/** The ticket is signed against the address it was issued for, so a submission naming another address
 *  carries no ticket of its own. */
const TICKET_HEADER = 'X-Submission-Ticket';

/** A page with no credential cannot read the model, so the service reads it for the form. Which sources
 *  are usable is judged here by the same rule the planner's page uses. */
export interface FormOptions {
  allocationCategories: Term[];
  basemapSources: BasemapSource[];
  /** The model's own, so a form cannot offer a term a submission is then refused for. Empty where a
   *  deployment declares no hazards, which draws one step fewer rather than refusing to answer. */
  hazardTypes: Term[];
  hazardLevels: Term[];
  /** Offered before anybody states a programme, by each category's identifier. Empty where the model
   *  states no defaults, which starts a page with nothing chosen. */
  defaultProgramme: { category: string; sharePercent: number }[];
  /** The boundary source the model binds to each way's role. A way the model binds no source to is absent. */
  boundarySources: Partial<Record<BoundaryWay, string>>;
  /** So a page draws no search box for a model with no gazetteer, and asks no register that is absent. */
  parcelLookup: boolean;
  placeSearch: boolean;
  /** The themes a report section may name, which give it a tile. Empty where the model declares none, which
   *  draws every section as a list. */
  themes: DeclaredTheme[];
  /** The kinds a planner may give each named shape of a layer file. Empty where the model declares no site layer. */
  layerKinds: { id: string; name: string; colour: string | null; themes: string[] }[];
  /** Keyed by the names the lists above offer. A term the model words in no language is absent and shown by its name. */
  wording: TermWording;
  /** Null where the service names a method this page does not measure with, so the page shows no area rather than
   *  one the submission would then disagree with. */
  areaMethod: AreaMethod | null;
  /** Each Thing the model binds to a lookup role, with the licences it needs, so a page credits each lookup it called. */
  lookups: DeclaredLookup[];
  /** The most sites of one imported file a person may study together. One where the service names none. */
  mostSitesStudiedTogether: number;
  /** How long a page waits after the last edit before it sends one. None where the service names none. */
  editPauseMilliseconds: number;
}

export interface DeclaredLookup {
  role: string;
  id: string;
  name: string;
  licences: DeclaredLicence[];
}

export interface DeclaredLicence {
  id: string;
  name: string;
  wordingByLanguage: Record<string, string>;
  creditLine: string | null;
  termsAddress: string | null;
  commercialUseAllowed: boolean | null;
  creditRequired: boolean | null;
}

const AREA_METHODS: readonly AreaMethod[] = ['meanSphereAreaMethod', 'wgs84EllipsoidAreaMethod'];

function boundarySourcesByWay(served: readonly { role: string; id: string }[]): Partial<Record<BoundaryWay, string>> {
  const byWay: Partial<Record<BoundaryWay, string>> = {};
  for (const [way, role] of Object.entries(BOUNDARY_WAY_ROLES) as [BoundaryWay, string][]) {
    const bound = served.filter((source) => source.role === role);
    if (bound.length === 1) byWay[way] = bound[0].id;
  }
  return byWay;
}

export interface ViewBox {
  southLatitude: number;
  westLongitude: number;
  northLatitude: number;
  eastLongitude: number;
}

export interface RegisteredPlot {
  boundary: BoundaryPoint[];
  identifier: string | null;
  areaHectares: number | null;
}

export interface BorderElevation {
  siteMetres: number;
  lowestMetres: number | null;
  highestMetres: number | null;
  attribution: string | null;
}

/** `part` is null unless the polygon's shape holds several. */
export interface ImportedArea {
  name: string | null;
  part: number | null;
  boundary: BoundaryPoint[];
  hectares: number;
}

/** The register's credit is shown wherever the boundary is drawn, as a basemap's credit is. */
interface FetchedParcel {
  boundary: { latitude: number; longitude: number }[];
  attribution: string | null;
}

export interface FoundPlace {
  name: string;
  latitude: number;
  longitude: number;
}

export const intakeApi = {
  /** Decides whether the wizard is offered, because one that collects a submission it cannot post is worse than none. */
  configured: () => intakeUrl().length > 0,

  formOptions: async (ticket: string): Promise<FormOptions> => {
    const response = await intakeRequest('/submissions/form', { ticket });
    const answered = (await response.json()) as {
      allocationCategories?: Term[];
      basemapSources?: DeclaredBasemapSource[];
      hazardTypes?: Term[];
      hazardLevels?: Term[];
      defaultProgramme?: { category: string; sharePercent: number }[];
      boundarySources?: { role: string; id: string }[];
      parcelLookup?: boolean;
      placeSearch?: boolean;
      themes?: Partial<DeclaredTheme>[];
      layerKinds?: { id?: string; name?: string; colour?: string | null; themes?: string[] }[];
      wording?: TermWording;
      areaMethod?: string;
      lookups?: {
        role?: string;
        id?: string;
        name?: string;
        licences?: {
          id?: string;
          name?: string;
          wording?: Record<string, string>;
          creditLine?: string | null;
          termsAddress?: string | null;
          commercialUseAllowed?: boolean | null;
          creditRequired?: boolean | null;
        }[];
      }[];
      mostSitesStudiedTogether?: number;
      editPauseMilliseconds?: number;
    };
    return {
      allocationCategories: answered.allocationCategories ?? [],
      basemapSources: basemapSourcesFrom(answered.basemapSources ?? []).map(servedByTheService),
      hazardTypes: answered.hazardTypes ?? [],
      hazardLevels: answered.hazardLevels ?? [],
      defaultProgramme: answered.defaultProgramme ?? [],
      boundarySources: boundarySourcesByWay(answered.boundarySources ?? []),
      parcelLookup: answered.parcelLookup ?? false,
      placeSearch: answered.placeSearch ?? false,
      wording: answered.wording ?? {},
      themes: (answered.themes ?? []).map((theme) => ({
        id: theme.id ?? '',
        name: theme.name ?? '',
        colour: theme.colour ?? null,
        icon: theme.icon ?? null,
        order: theme.order ?? null,
      })),
      layerKinds: (answered.layerKinds ?? []).map((kind) => ({
        id: kind.id ?? '',
        name: kind.name ?? '',
        colour: kind.colour ?? null,
        themes: kind.themes ?? [],
      })),
      areaMethod: AREA_METHODS.find((method) => method === answered.areaMethod) ?? null,
      lookups: (answered.lookups ?? []).map((lookup) => ({
        role: lookup.role ?? '',
        id: lookup.id ?? '',
        name: lookup.name ?? '',
        licences: (lookup.licences ?? []).map((licence) => ({
          id: licence.id ?? '',
          name: licence.name ?? '',
          wordingByLanguage: licence.wording ?? {},
          creditLine: licence.creditLine ?? null,
          termsAddress: licence.termsAddress ?? null,
          commercialUseAllowed: licence.commercialUseAllowed ?? null,
          creditRequired: licence.creditRequired ?? null,
        })),
      })),
      mostSitesStudiedTogether: answered.mostSitesStudiedTogether ?? 1,
      editPauseMilliseconds: answered.editPauseMilliseconds ?? 0,
    };
  },

  /** No plots where the model has no register for the view, which the page shows as a step it cannot take yet. */
  plotsInView: async (
    view: ViewBox,
    zoom: number,
    ticket: string,
  ): Promise<{ plots: RegisteredPlot[] | null; attributions: string[]; ticket: string }> => {
    const response = await intakeRequest('/submissions/plots-in-view', { body: { ...view, zoom }, ticket, passNotFound: true });
    if (response.status === 404) return { plots: null, attributions: [], ticket };
    const answered = (await response.json()) as { plots: RegisteredPlot[]; attributions: string[] };
    return { plots: answered.plots, attributions: answered.attributions, ticket: renewedTicket(response, ticket) };
  },

  borderElevation: async (
    boundary: readonly BoundaryPoint[],
    ticket: string,
  ): Promise<{ elevation: BorderElevation | null; ticket: string }> => {
    const response = await intakeRequest('/submissions/border-elevation', { body: { boundary }, ticket, passNotFound: true });
    if (response.status === 404) return { elevation: null, ticket };
    const answered = (await response.json()) as {
      elevationMetres: number;
      elevationMinimumMetres: number | null;
      elevationMaximumMetres: number | null;
      attribution: string | null;
    };
    return {
      elevation: {
        siteMetres: answered.elevationMetres,
        lowestMetres: answered.elevationMinimumMetres,
        highestMetres: answered.elevationMaximumMetres,
        attribution: answered.attribution,
      },
      ticket: renewedTicket(response, ticket),
    };
  },

  /** The service reads the file, names each shape and measures each polygon with the model's method, largest first,
   *  so the page reads no file format itself. The address is sent because a ticket is renewed against one. */
  readFile: async (
    file: File,
    emailAddress: string,
    ticket: string,
  ): Promise<{ areas: ImportedArea[]; shapeNames: (string | null)[]; ticket: string }> => {
    const form = new FormData();
    form.append('file', file);
    form.append('emailAddress', emailAddress);
    const response = await intakeRequest('/submissions/read-file', { body: form, ticket });
    const answered = (await response.json()) as {
      shapes: { name: string | null }[];
      areas: { shape: number; part: number | null; boundary: BoundaryPoint[]; hectares: number }[];
    };
    return {
      areas: answered.areas.map(({ shape, part, boundary, hectares }) => ({
        name: answered.shapes[shape].name,
        part,
        boundary,
        hectares,
      })),
      shapeNames: answered.shapes.map((shape) => shape.name),
      ticket: renewedTicket(response, ticket),
    };
  },

  /** With kinds, the service also keeps each named feature as a layer feature of the kind, by the kind's identifier. */
  sendDocument: async (
    submissionId: string,
    file: File,
    ticket: string,
    chosenKinds?: Readonly<Record<string, string>>,
  ): Promise<{ documentId: string; ticket: string }> => {
    const form = new FormData();
    form.append('file', file);
    if (chosenKinds !== undefined) form.append('features', JSON.stringify(chosenKinds));
    const response = await intakeRequest(`/submissions/${encodeURIComponent(submissionId)}/documents`, { body: form, ticket });
    const answered = (await response.json()) as { id: string };
    return { documentId: answered.id, ticket: renewedTicket(response, ticket) };
  },

  /** Removing a document also removes the layer features it brought. */
  removeDocument: async (submissionId: string, documentId: string, ticket: string): Promise<string> => {
    const response = await intakeRequest(
      `/submissions/${encodeURIComponent(submissionId)}/documents/${encodeURIComponent(documentId)}`,
      { method: 'DELETE', ticket },
    );
    return renewedTicket(response, ticket);
  },

  /** Null for no register, a position outside every register, or no parcel there, because in each case the
   *  page does the same thing and lets the person draw. */
  parcelAt: async (latitude: number, longitude: number, ticket: string): Promise<FetchedParcel | null> => {
    const response = await intakeRequest('/submissions/parcel-at-position', {
      body: { latitude, longitude },
      ticket,
      passNotFound: true,
    });
    if (response.status === 404) return null;
    const answered = (await response.json()) as FetchedParcel;
    return { boundary: answered.boundary ?? [], attribution: answered.attribution ?? null };
  },

  /** None where the model registers no gazetteer. */
  searchPlaces: async (
    query: string,
    ticket: string,
  ): Promise<{ places: FoundPlace[]; attribution: string | null; ticket: string }> => {
    const response = await intakeRequest('/submissions/place-search', { body: { query }, ticket, passNotFound: true });
    if (response.status === 404) return { places: [], attribution: null, ticket };
    const answered = (await response.json()) as { places?: FoundPlace[]; attribution?: string | null };
    return { places: answered.places ?? [], attribution: answered.attribution ?? null, ticket: renewedTicket(response, ticket) };
  },

  /** The code proves somebody reads what is sent to the address. */
  askForCode: async (emailAddress: string): Promise<void> => {
    await intakeRequest('/submissions/verification', { body: { emailAddress } });
  },

  /** In one call, because a ticket lasts minutes and is no use beyond the post it was got for. */
  submit: async (submission: SubmissionDocument, code: string): Promise<SubmissionAccepted> => {
    const ticket = await intakeApi.exchangeTicket(submission.contact.emailAddress, code);
    return (await intakeApi.submitWithTicket(submission, ticket)).accepted;
  },

  /** Apart from submitting, because a page that posts again and again exchanges one code and then uses the
   *  renewed tickets. */
  exchangeTicket: async (emailAddress: string, code: string): Promise<string> => {
    const exchanged = await intakeRequest('/submissions/ticket', { body: { emailAddress, code } });
    return (await exchanged.json()).ticket;
  },

  /** Each accepted post answers with a fresh ticket for the caller's next one, so a page adjusting sliders
   *  keeps going while an abandoned ticket still expires at its own age. */
  submitWithTicket: async (
    submission: SubmissionDocument,
    ticket: string,
  ): Promise<{ accepted: SubmissionAccepted; ticket: string }> => {
    const response = await intakeRequest('/submissions', { body: submission, ticket });
    return { accepted: await response.json(), ticket: renewedTicket(response, ticket) };
  },

  changeStudy: async (
    submissionId: string,
    emailAddress: string,
    changes: readonly StudyEdit[],
    ticket: string,
  ): Promise<{ returnedToReview: boolean; ticket: string }> => {
    const response = await intakeRequest('/submissions/changes', { body: { submissionId, emailAddress, changes }, ticket });
    const answered = (await response.json()) as { returnedToReview: boolean };
    return { returnedToReview: answered.returnedToReview, ticket: renewedTicket(response, ticket) };
  },

  changeEntrance: async (
    submissionId: string,
    emailAddress: string,
    entrance: EntranceChange,
    ticket: string,
  ): Promise<{ entrance: MarkedEntrance | null; ticket: string }> => {
    const response = await intakeRequest('/submissions/entrances', { body: { submissionId, emailAddress, entrance }, ticket });
    const answered = (await response.json()) as { entrance: MarkedEntrance | null };
    return { entrance: answered.entrance, ticket: renewedTicket(response, ticket) };
  },

  changeZone: async (
    submissionId: string,
    emailAddress: string,
    zone: ZoneChange,
    ticket: string,
  ): Promise<{ zone: string | null; ticket: string }> => {
    const response = await intakeRequest('/submissions/zones', { body: { submissionId, emailAddress, zone }, ticket });
    const answered = (await response.json()) as { zone: string | null };
    return { zone: answered.zone, ticket: renewedTicket(response, ticket) };
  },

  /** Answers with the renewed ticket. */
  askForPlaces: async (submissionId: string, emailAddress: string, ticket: string): Promise<string> =>
    renewedTicket(await intakeRequest('/submissions/layout-request', { body: { submissionId, emailAddress }, ticket }), ticket),

  /** `more` says that changes older than the first step were left out. */
  studyHistory: async (
    submissionId: string,
    emailAddress: string,
    ticket: string,
  ): Promise<{ more: boolean; steps: StudyChangeStep[]; ticket: string }> => {
    const response = await intakeRequest('/submissions/changes/history', { body: { submissionId, emailAddress }, ticket });
    const answered = (await response.json()) as { more: boolean; steps: StudyChangeStep[] };
    return { more: answered.more, steps: answered.steps, ticket: renewedTicket(response, ticket) };
  },

  studySources: async (
    submissionId: string,
    emailAddress: string,
    language: string,
    ticket: string,
  ): Promise<StudySources & { ticket: string }> => {
    const response = await intakeRequest('/submissions/sources', { body: { submissionId, emailAddress, language }, ticket });
    const answered = (await response.json()) as StudySources;
    return { groups: answered.groups, dataRequests: answered.dataRequests, ticket: renewedTicket(response, ticket) };
  },
};

/** A tile path is the intake service's route to imagery it passes on, so a page holds no provider address;
 *  the public pages are served from another site, so the path is resolved against the service. */
function servedByTheService(source: BasemapSource): BasemapSource {
  return source.kind === 'raster' && source.tileUrl.startsWith('/')
    ? { ...source, tileUrl: `${intakeServiceAddress()}${source.tileUrl}` }
    : source;
}

export async function intakeRequest(
  path: string,
  {
    body,
    ticket,
    passNotFound = false,
    method,
  }: { body?: unknown; ticket?: string; passNotFound?: boolean; method?: 'DELETE' } = {},
): Promise<Response> {
  // A form sets its own content type, with the boundary between its parts.
  const isForm = body instanceof FormData;
  const response = await fetch(`${intakeServiceAddress()}${path}`, {
    method: method ?? (body === undefined ? 'GET' : 'POST'),
    headers: {
      ...(body === undefined || isForm ? {} : { 'Content-Type': 'application/json' }),
      ...(ticket === undefined ? {} : { [TICKET_HEADER]: ticket }),
    },
    ...(body === undefined ? {} : { body: isForm ? body : JSON.stringify(body) }),
  });
  if (passNotFound && response.status === 404) return response;
  if (!response.ok) throw await refusalFrom(response);
  return response;
}

/** The service sends a new ticket with each request it accepts; when it sends none, the held ticket is still good. */
export function renewedTicket(response: Response, held: string): string {
  return response.headers.get(TICKET_HEADER) ?? held;
}

function intakeServiceAddress(): string {
  const base = intakeUrl().replace(/\/$/, '');
  if (!base) throw new Error(i18n.t('intake.serviceNotConfigured', { setting: 'VITE_INTAKE_URL' }));
  return base;
}

