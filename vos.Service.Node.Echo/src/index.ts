// VillageOS managed-microservice example — Node.js + TypeScript (built-ins only).
//
// A managed microservice is a handler that Mycelium (the VillageOS gateway)
// launches as a daemon and calls when a relationship with the service's
// predicate is created. The whole contract is HTTP + a single JWT signed on the
// P-256 elliptic curve (ES256). The key a handler holds checks a signature and
// cannot produce one.
//
// `is` is NOT an external predicate — Mycelium handles `is` inheritance
// in-process and never calls it. Register for a custom predicate instead.

import { createServer, IncomingMessage, Server, ServerResponse } from "node:http";
import { createPublicKey, randomUUID, verify, type KeyObject } from "node:crypto";
import { pathToFileURL } from "node:url";

const SERVICE_NAME = "Node";

export interface Config {
  port: number;
  myceliumUrl: string;
  /** Exchanged with Mycelium for a short-lived JWT, and exchanged again before that runs out. */
  apiKey?: string;
  /** A pre-minted service JWT, used when no key is given. */
  token?: string;
  verificationKey?: string;
  issuer: string;
  /** This service's own name. A token addressed to anything else is refused. */
  audience: string;
}

export const USAGE = `Usage: node index.js --port=<port> --myceliumUrl=<url> [--issuer=<iss>] [--audience=<aud>]
  --port        Port to listen on (1-65535)
  --myceliumUrl Base URL of the VillageOS Mycelium gateway
  --issuer      JWT issuer Mycelium signs with; required with a VerificationKey
  --audience    This service's own name, which an inbound token must carry; required with a VerificationKey

Credentials come from the environment, never the command line:
  ApiKey           API key, exchanged with Mycelium for a short-lived JWT and exchanged again before that runs out
  Token            Service JWT for authenticating to Mycelium, used when no ApiKey is set
  VerificationKey  Base64 of Mycelium's public signing key, for checking inbound /handle requests; the service refuses to start without it

With neither ApiKey nor Token the service answers its own routes and makes no call to Mycelium.`;

// A credential is read from the environment alone. A command line is visible to every process on
// the host and is recorded by anything that logs the line a service was started with.
export function parseArgs(argv: string[], environment: NodeJS.ProcessEnv = process.env): Config | null {
  const map = new Map<string, string>();
  for (const a of argv) {
    const eq = a.indexOf("=");
    if (a.startsWith("--") && eq > 0) map.set(a.slice(0, eq), a.slice(eq + 1));
  }
  const portStr = map.get("--port");
  const myceliumUrl = map.get("--myceliumUrl");
  if (!portStr || !myceliumUrl) return null;
  const port = Number(portStr);
  if (!Number.isInteger(port) || port < 1 || port > 65535) return null;
  const verificationKey = environment.VerificationKey;
  const issuer = map.get("--issuer");
  const audience = map.get("--audience");
  // No default issuer or recipient name to fall back on. Each handler is addressed by its own name,
  // so a shared default could not be correct for anyone and would refuse every call.
  if (verificationKey && (!issuer || !audience)) return null;
  return {
    port,
    myceliumUrl: myceliumUrl.replace(/\/+$/, ""),
    apiKey: environment.ApiKey,
    token: environment.Token,
    verificationKey,
    // Read only when a verification key was given, and that case is refused above without them.
    issuer: issuer ?? "",
    audience: audience ?? "",
  };
}

const handlerId = randomUUID();
let requestsProcessed = 0;

const NO_CREDENTIAL = "neither ApiKey nor Token is set";

// How long before a held token runs out it is replaced, so a call in flight never carries one that
// expires on the way.
const REPLACEMENT_LEAD_MILLISECONDS = 30_000;

const KEY_PREFIX_LENGTH = 17;

const heldTokens = new WeakMap<Config, { token: string; expiresAtMilliseconds: number }>();

// A key is presented before a token given beside it: a token runs out and the key can replace it.
export async function getToken(cfg: Config): Promise<string> {
  if (cfg.apiKey) return tokenFromTheKey(cfg, cfg.apiKey);
  if (cfg.token) return cfg.token;
  throw new Error(NO_CREDENTIAL);
}

async function tokenFromTheKey(cfg: Config, apiKey: string): Promise<string> {
  const held = heldTokens.get(cfg);
  if (held && Date.now() < held.expiresAtMilliseconds - REPLACEMENT_LEAD_MILLISECONDS) return held.token;

  const credentials = Buffer.from(`${apiKey.slice(0, KEY_PREFIX_LENGTH)}:${apiKey}`).toString("base64");
  const res = await fetch(`${cfg.myceliumUrl}/oauth/token`, {
    method: "POST",
    headers: { "Content-Type": "application/x-www-form-urlencoded", Authorization: `Basic ${credentials}` },
    body: new URLSearchParams({ grant_type: "client_credentials" }).toString(),
  });
  if (!res.ok) throw notTakenBy(res, `mycelium refused to exchange the API key (${res.status})`);
  const { access_token: token, expires_in: expiresInSeconds } = (await res.json()) as { access_token?: unknown; expires_in?: unknown };
  if (typeof token !== "string" || token === "") throw new Error("mycelium answered the API key with no token");
  if (typeof expiresInSeconds !== "number") {
    throw new Error("mycelium answered the API key with a token that states no lifetime, so it cannot be held");
  }
  heldTokens.set(cfg, { token, expiresAtMilliseconds: Date.now() + expiresInSeconds * 1000 });
  return token;
}

const CERTIFICATE_REFUSALS = new Set([
  "DEPTH_ZERO_SELF_SIGNED_CERT",
  "SELF_SIGNED_CERT_IN_CHAIN",
  "UNABLE_TO_VERIFY_LEAF_SIGNATURE",
  "UNABLE_TO_GET_ISSUER_CERT_LOCALLY",
]);

// Node checks a certificate against the list it ships with, and its switch for the machine's own
// store does not find the development certificate a local Mycelium presents.
export function reasonACallFailed(error: unknown): string {
  const code = ((error as { cause?: { code?: unknown } } | null)?.cause ?? {}).code;
  if (typeof code === "string" && CERTIFICATE_REFUSALS.has(code)) {
    return `Node does not trust the certificate Mycelium presented (${code}); start this service with NODE_EXTRA_CA_CERTS naming a file that holds that certificate in PEM form`;
  }
  return error instanceof Error ? error.message : String(error);
}

const pauseFor = (milliseconds: number) => new Promise<void>((resolve) => setTimeout(resolve, milliseconds));

const FIRST_PAUSE_MILLISECONDS = 1000;
// Capped, so a broker that names an hour is asked again within minutes of being ready.
const LONGEST_PAUSE_MILLISECONDS = 5 * 60_000;

class NotTaken extends Error {
  constructor(
    message: string,
    readonly status: number,
    readonly retryAfterMilliseconds: number | undefined,
  ) {
    super(message);
  }
}

function notTakenBy(res: Response, message: string): NotTaken {
  const named = res.headers.get("Retry-After") ?? "";
  return new NotTaken(message, res.status, /^\d+$/.test(named) ? Number(named) * 1000 : undefined);
}

// 408 and 429 say the same call may be taken later and a refused connection is a broker not yet
// listening; every other 4xx, a certificate or a name fails the same way when asked again.
function asksAgain(error: unknown): boolean {
  if (error instanceof NotTaken) return error.status < 400 || error.status >= 500 || error.status === 408 || error.status === 429;
  return ((error as { cause?: { code?: unknown } } | null)?.cause ?? {}).code === "ECONNREFUSED";
}

function pauseAfter(failuresInARow: number, retryAfterMilliseconds: number | undefined): number {
  if (retryAfterMilliseconds !== undefined) return Math.min(retryAfterMilliseconds, LONGEST_PAUSE_MILLISECONDS);
  return Math.min(LONGEST_PAUSE_MILLISECONDS, FIRST_PAUSE_MILLISECONDS * 2 ** Math.min(failuresInARow - 1, 30));
}

/** Registers with Mycelium and says what happened. A call carrying no credential is always refused, so with none the service makes no call. */
export async function registration(cfg: Config, wait: (milliseconds: number) => Promise<void> = pauseFor): Promise<string> {
  if (!cfg.apiKey && !cfg.token) return `${NO_CREDENTIAL}, so this service has not registered with mycelium`;
  for (let asks = 1; ; asks++) {
    try {
      await register(cfg);
      return `registered with mycelium as ${handlerId}`;
    } catch (error) {
      if (!asksAgain(error)) return `registration failed: ${reasonACallFailed(error)}`;
      if (asks === 1) {
        console.error(`mycelium has not taken the registration (${reasonACallFailed(error)}); it is asked again, each pause longer, until it does`);
      }
      await wait(pauseAfter(asks, error instanceof NotTaken ? error.retryAfterMilliseconds : undefined));
    }
  }
}

async function register(cfg: Config): Promise<void> {
  const token = await getToken(cfg);
  const base = `http://localhost:${cfg.port}`;
  const res = await fetch(`${cfg.myceliumUrl}/api/mycelium/register`, {
    method: "POST",
    headers: { "Content-Type": "application/json", Authorization: `Bearer ${token}` },
    body: JSON.stringify({
      handlerId,
      serviceName: SERVICE_NAME,
      endpointUrl: base,
      startCommand: "endpoint-service",
      stopEndpoint: `${base}/shutdown`,
      healthEndpoint: `${base}/health`,
    }),
  });
  if (!res.ok) throw notTakenBy(res, `register returned ${res.status}`);
}

// Write kinds — Facts, Observations, Sediment. docs/SERVICE_CONTRACT.md § "Writing data back".

export interface ObservationSample {
  property: string;
  value: unknown;
  observedAt?: string; // ISO-8601; omit to let Mycelium stamp now
}

export interface SedimentReading {
  objectId: string;
  property: string;
  value: unknown;
  observedAt: string; // required — sediment is historical
}

export interface SedimentResult {
  batchId: string;
  series: number;
  buckets: number;
  samples: number;
}

async function authedPost(cfg: Config, path: string, body: unknown): Promise<Response> {
  const token = await getToken(cfg);
  return fetch(`${cfg.myceliumUrl}${path}`, {
    method: "POST",
    headers: { "Content-Type": "application/json", Authorization: `Bearer ${token}` },
    body: JSON.stringify(body),
  });
}

/** Assert a structural Fact; returns the commit sequence number (405 if ObservationOnly). */
export async function setFact(cfg: Config, thingId: string, property: string, value: unknown): Promise<number> {
  const res = await authedPost(cfg, `/api/things/${thingId}/properties/${encodeURIComponent(property)}/facts`, { value });
  if (res.status !== 201) throw new Error(`fact write returned ${res.status}`);
  const body = (await res.json()) as { sequenceNumber?: number };
  return body.sequenceNumber ?? 0;
}

/** Record one Observation (202); pass observedAt for late samples, omit for now (405 if FactOnly). */
export async function recordObservation(
  cfg: Config,
  thingId: string,
  property: string,
  value: unknown,
  observedAt?: string,
): Promise<void> {
  const body: Record<string, unknown> = { value };
  if (observedAt) body.observedAt = observedAt;
  const res = await authedPost(cfg, `/api/things/${thingId}/properties/${encodeURIComponent(property)}/observations`, body);
  if (!res.ok) throw new Error(`observation write returned ${res.status}`);
}

/** Record many samples across an entity's properties in one batch (202). Returns accepted count. */
export async function recordObservations(cfg: Config, thingId: string, samples: ObservationSample[]): Promise<number> {
  if (samples.length === 0) return 0;
  const res = await authedPost(cfg, `/api/things/${thingId}/observations`, samples);
  if (!res.ok) throw new Error(`observation batch returned ${res.status}`);
  const body = (await res.json()) as { accepted?: number };
  return body.accepted ?? samples.length;
}

/** Bulk-load historical readings to sealed Sapwood (202); entities must already exist. */
export async function depositSediment(cfg: Config, readings: SedimentReading[]): Promise<SedimentResult> {
  if (readings.length === 0) throw new Error("at least one reading is required");
  const res = await authedPost(cfg, `/api/sediment`, readings);
  if (!res.ok) throw new Error(`sediment deposit returned ${res.status}`);
  return (await res.json()) as SedimentResult;
}

export interface WriteKindsDemoResult {
  factSequence: number;
  observationsAccepted: number;
  sedimentBatchId: string;
  sedimentSamples: number;
}

/** Drive one of each write kind against an existing Thing. */
export async function demoWriteKinds(cfg: Config, thingId: string, now: Date = new Date()): Promise<WriteKindsDemoResult> {
  const iso = (d: Date) => d.toISOString();
  const factSequence = await setFact(cfg, thingId, "status", "active");
  await recordObservation(cfg, thingId, "temperature", 21.5, iso(now));
  const accepted = await recordObservations(cfg, thingId, [
    { property: "temperature", value: 21.7 },
    { property: "flow", value: 3.1 },
  ]);
  const dayAgo = new Date(now.getTime() - 86_400_000);
  const deposit = await depositSediment(cfg, [
    { objectId: thingId, property: "temperature", value: 19.8, observedAt: iso(dayAgo) },
    { objectId: thingId, property: "temperature", value: 20.4, observedAt: iso(new Date(dayAgo.getTime() + 3_600_000)) },
  ]);
  return {
    factSequence,
    observationsAccepted: accepted + 1,
    sedimentBatchId: deposit.batchId,
    sedimentSamples: deposit.samples,
  };
}

// Snapshot selector — subscribe to a slice. docs/SERVICE_CONTRACT.md § "Selecting a slice".

export interface TraverseRule {
  predicate: string;
  direction?: "outgoing" | "incoming" | "both";
  depth?: number;
}

export interface Selector {
  all?: boolean;
  ids?: string[];
  names?: string[];
  types?: string[];
  traverse?: TraverseRule[];
}

export interface SubscribeResult {
  subscriptionId: string;
  watermark: number;
  // Mycelium answers each Thing and relationship with capitalised field names.
  snapshot: { things: { Id: string; Name?: string | null }[]; relationships: { Id: string }[] };
}

/** A representative slice selector: every Thing of `type` plus its depth-1 `predicate` neighbours. */
export function sliceByTypeAndTraverse(type: string, predicate: string): Selector {
  return { types: [type], traverse: [{ predicate, direction: "outgoing", depth: 1 }] };
}

/** The platform's own status and words for a slice it refused, so a demo can pass the refusal on as given. */
export class PlatformRefusal extends Error {
  constructor(readonly status: number, readonly body: string) {
    super(`the platform refused the subscription with ${status}: ${body}`);
  }
}

/** POST the selector to /api/subscriptions and return the resolved snapshot closure. */
export async function subscribe(cfg: Config, selector: Selector): Promise<SubscribeResult> {
  const res = await authedPost(cfg, "/api/subscriptions", selector);
  if (!res.ok) throw new PlatformRefusal(res.status, await res.text());
  return (await res.json()) as SubscribeResult;
}

// Declared by the shared site templates, so the demo slices on any seeded model.
export const DEFAULT_SLICE_TYPE = "OpenDataSource";
export const DEFAULT_SLICE_PREDICATE = "provides";

/** What a demo route answers: a refusal as the platform gave it, any other failure as this service's own. */
export function demoAnswerFor(failure: unknown): { status: number; body: string } {
  if (failure instanceof PlatformRefusal) return { status: failure.status, body: failure.body };
  return { status: 500, body: JSON.stringify({ error: reasonACallFailed(failure) }) };
}

/** Release a subscription (best-effort). */
export async function unsubscribe(cfg: Config, subscriptionId: string): Promise<void> {
  const token = await getToken(cfg);
  await fetch(`${cfg.myceliumUrl}/api/subscriptions/${subscriptionId}`, {
    method: "DELETE",
    headers: { Authorization: `Bearer ${token}` },
  });
}

export interface SelectorDemoResult {
  subscriptionId: string;
  watermark: number;
  things: number;
  relationships: number;
  thingNames: string[];
}

/** Runnable worked example: subscribe for a by-type+traverse slice, report the closure, unsubscribe. */
export async function demoSubscribe(cfg: Config, type = DEFAULT_SLICE_TYPE, predicate = DEFAULT_SLICE_PREDICATE): Promise<SelectorDemoResult> {
  const sub = await subscribe(cfg, sliceByTypeAndTraverse(type, predicate));
  const names = sub.snapshot.things.map((t) => t.Name ?? t.Id);
  await unsubscribe(cfg, sub.subscriptionId); // demo: release rather than stream
  return {
    subscriptionId: sub.subscriptionId,
    watermark: sub.watermark,
    things: sub.snapshot.things.length,
    relationships: sub.snapshot.relationships.length,
    thingNames: names,
  };
}

function b64urlToBuf(s: string): Buffer {
  return Buffer.from(s, "base64url");
}

/** Reads the base64 SubjectPublicKeyInfo encoding Mycelium hands out. */
export function verificationKeyFrom(base64Key: string): KeyObject {
  return createPublicKey({ key: Buffer.from(base64Key, "base64"), format: "der", type: "spki" });
}

// 30s clock skew matches ServiceTokenValidator on the .NET side.
//
// The algorithm is checked against the one name accepted rather than honoured from the token. A
// checker that trusted the token's own claim would accept a token signed with this public key used
// as a plain shared secret, which is a value every handler holds.
export function verifyJwt(token: string, key: KeyObject, issuer: string, audience: string): boolean {
  const parts = token.split(".");
  if (parts.length !== 3) return false;
  const [h, p, sig] = parts;

  let algorithm: string | undefined;
  try {
    algorithm = JSON.parse(b64urlToBuf(h).toString("utf8")).alg;
  } catch {
    return false;
  }
  if (algorithm !== "ES256") return false;

  const signature = b64urlToBuf(sig);
  if (signature.length !== 64) return false;
  const signed = verify(
    "sha256", Buffer.from(`${h}.${p}`), { key, dsaEncoding: "ieee-p1363" }, signature);
  if (!signed) return false;

  let claims: { iss?: string; aud?: string | string[]; exp?: number; nbf?: number };
  try {
    claims = JSON.parse(b64urlToBuf(p).toString("utf8"));
  } catch {
    return false;
  }
  const now = Math.floor(Date.now() / 1000);
  const skew = 30;
  if (typeof claims.exp === "number" && now > claims.exp + skew) return false;
  if (typeof claims.nbf === "number" && now < claims.nbf - skew) return false;
  if (claims.iss !== issuer) return false;
  const aud = claims.aud;
  const audOk = Array.isArray(aud) ? aud.includes(audience) : aud === audience;
  return audOk;
}

function sendJson(res: ServerResponse, status: number, body: unknown): void {
  const json = JSON.stringify(body);
  res.writeHead(status, { "Content-Type": "application/json" });
  res.end(json);
}

function readBody(req: IncomingMessage): Promise<string> {
  return new Promise((resolve, reject) => {
    const chunks: Buffer[] = [];
    req.on("data", (c) => chunks.push(c as Buffer));
    req.on("end", () => resolve(Buffer.concat(chunks).toString("utf8")));
    req.on("error", reject);
  });
}

const STOP_TOKEN_TYPE = "service_stop";

const UNSIGNED = { status: 401, error: "unauthorized" };
const WRONG_KIND_OF_TOKEN = { status: 403, error: "this route does not take this kind of token" };

function refusal(
  req: IncomingMessage,
  cfg: Config,
  key: KeyObject,
  forTheStopRoute: boolean,
): { status: number; error: string } | null {
  const auth = req.headers["authorization"];
  if (typeof auth !== "string" || !auth.startsWith("Bearer ")) return UNSIGNED;
  const token = auth.slice("Bearer ".length);
  if (!verifyJwt(token, key, cfg.issuer, cfg.audience)) return UNSIGNED;
  const tokenType = JSON.parse(b64urlToBuf(token.split(".")[1]).toString("utf8"))["vos:token_type"];
  return (tokenType === STOP_TOKEN_TYPE) === forTheStopRoute ? null : WRONG_KIND_OF_TOKEN;
}

export function refusalToStart(cfg: Config): string | null {
  if (cfg.verificationKey) return null;
  return `${SERVICE_NAME} could not start: no VerificationKey is set. ` +
    "Give the service Mycelium's public signing key so it can check each call's token.";
}

function main(): void {
  const cfg = parseArgs(process.argv.slice(2));
  if (!cfg) {
    console.error(USAGE);
    process.exit(1);
  }
  const refusal = refusalToStart(cfg);
  if (refusal !== null) {
    console.error(refusal);
    process.exit(1);
  }
  const key = verificationKeyFrom(cfg.verificationKey!);
  console.log(`VillageOS ${SERVICE_NAME} microservice — port ${cfg.port}, mycelium ${cfg.myceliumUrl}`);

  const exitAfterShutdown = () => void shutdown(server).then(() => process.exit(0));
  const server = createServer(requestHandler(cfg, key, exitAfterShutdown));

  server.listen(cfg.port, "localhost", () => {
    void registration(cfg).then((said) => console.log(said));
  });

  process.on("SIGINT", exitAfterShutdown);
  process.on("SIGTERM", exitAfterShutdown);
}

export function requestHandler(cfg: Config, key: KeyObject, onShutdown: () => void) {
  return async (req: IncomingMessage, res: ServerResponse) => {
    const url = req.url ?? "";
    const method = req.method ?? "GET";

    if (method === "GET" && url === "/health") {
      return sendJson(res, 200, { status: "Healthy", service: SERVICE_NAME, requestsProcessed, processId: process.pid });
    }
    if (method === "GET" && url === "/stats") {
      return sendJson(res, 200, {
        service: SERVICE_NAME,
        version: "1.0.0",
        requestsProcessed,
        handlerId,
        myceliumUrl: cfg.myceliumUrl,
      });
    }
    if (method === "POST" && url === "/handle") {
      const refused = refusal(req, cfg, key, false);
      if (refused) return sendJson(res, refused.status, { error: refused.error });
      const raw = await readBody(req);
      const n = ++requestsProcessed;
      let payload: Record<string, unknown> = {};
      try {
        payload = JSON.parse(raw);
      } catch {
        return sendJson(res, 400, { success: false, error: "invalid json" });
      }
      console.log(`handle #${n}: relationship ${payload["relationshipId"] ?? "?"}`);
      return sendJson(res, 200, {
        success: true,
        service: SERVICE_NAME,
        requestNumber: n,
        relationshipId: payload["relationshipId"] ?? null,
        status: "handled",
        echo: payload,
      });
    }
    if (method === "POST" && url === "/demo/write-kinds") {
      const refused = refusal(req, cfg, key, false);
      if (refused) return sendJson(res, refused.status, { error: refused.error });
      const raw = await readBody(req);
      let payload: { thingId?: string } = {};
      try {
        payload = JSON.parse(raw);
      } catch {
        return sendJson(res, 400, { error: "invalid json" });
      }
      if (!payload.thingId) return sendJson(res, 400, { error: "thingId is required" });
      try {
        return sendJson(res, 200, await demoWriteKinds(cfg, payload.thingId));
      } catch (err) {
        return sendJson(res, 500, { error: reasonACallFailed(err) });
      }
    }
    if (method === "POST" && url === "/demo/subscribe") {
      const refused = refusal(req, cfg, key, false);
      if (refused) return sendJson(res, refused.status, { error: refused.error });
      let body: { type?: string; predicate?: string } = {};
      try {
        body = JSON.parse((await readBody(req)) || "{}");
      } catch {
        return sendJson(res, 400, { error: "invalid json" });
      }
      try {
        return sendJson(res, 200, await demoSubscribe(cfg, body.type ?? DEFAULT_SLICE_TYPE, body.predicate ?? DEFAULT_SLICE_PREDICATE));
      } catch (err) {
        const answer = demoAnswerFor(err);
        res.writeHead(answer.status, { "Content-Type": "application/json" });
        return res.end(answer.body);
      }
    }
    if (method === "POST" && url === "/shutdown") {
      const refused = refusal(req, cfg, key, true);
      if (refused) return sendJson(res, refused.status, { error: refused.error });
      sendJson(res, 200, { message: `Shutting down ${SERVICE_NAME} microservice` });
      setTimeout(onShutdown, 300);
      return;
    }
    sendJson(res, 404, { error: "not found" });
  };
}

export async function shutdown(server: Server): Promise<void> {
  console.log(`shutting down — processed ${requestsProcessed} request(s)`);
  await new Promise<void>((resolve) => server.close(() => resolve()));
}

// Only boot the server when run directly, so tests can import the pure helpers.
if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  main();
}
