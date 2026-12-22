import type { ModelReads } from './modelReads';
import { tendrilWord } from '../i18n/words';

/** One property of a Thing, or what it reaches along one predicate, that the project and a submission
 *  hold differently. A side reached along a predicate is a Thing. */
export interface DifferingLine {
  thing: string;
  thingName: string | null;
  property: string | null;
  predicate: { id: string; name: string | null } | null;
  lastCopied: unknown;
  project: unknown;
  submission: unknown;
}

/** What an endpoint answers a press with: a refusal in its own words, or what it said on taking
 *  the press — where it says anything. A refusal with `toChoose` is taken once the same press is
 *  sent again with a side chosen for each line. */
export interface EndpointAnswer {
  error?: string;
  said?: string;
  toChoose?: DifferingLine[];
  keptInTheProject?: DifferingLine[];
}

/**
 * The post a writing widget makes: the body to the route the specification names, through the
 * application's `press`. A page that supplies no `press` cannot press, and is refused in Tendril's
 * words without anything being sent.
 *
 * A refusal reaches the widget whichever way the endpoint refuses — with a refusing status, whose
 * body the client already reads the error out of, or with an answer carrying `error` — in the
 * application's words where it gives some for that answer, and otherwise in the endpoint's own.
 */
export async function postToEndpoint(
  reads: ModelReads,
  via: string,
  body: Record<string, unknown>,
  wordRefusal?: (answer: Record<string, unknown>) => string | undefined,
): Promise<EndpointAnswer> {
  if (!reads.press) return { error: tendrilWord('cannotPress') };
  let answer: Record<string, unknown>;
  try {
    answer = ((await reads.press(routeOf(via), body)) as Record<string, unknown> | null) ?? {};
  } catch (refusal) {
    answer = { error: refusal instanceof Error ? refusal.message : String(refusal) };
  }
  // Where it went, never what was in it: a form's body is what a person typed about themselves.
  reads.recordAction?.(`send a form to ${via}`, answer.error === undefined);
  if (answer.error === undefined) return answer;
  return { ...answer, error: wordRefusal?.(answer) ?? String(answer.error) };
}

/** Where a `via` posts: a route on the platform itself where the specification wrote one by its path, and
 *  otherwise the endpoint the forwarder resolves by that name. */
function routeOf(via: string): string {
  return isPlatformRoute(via) ? via : `/api/endpoints/${via}`;
}

export function isPlatformRoute(via: string): boolean {
  return via.startsWith('/');
}
