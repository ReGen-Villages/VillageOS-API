// Node's built-in test runner, so the tests need no extra dependency. Run with `npm test`.
import { test } from "node:test";
import assert from "node:assert/strict";
import { createHmac, generateKeyPairSync, sign, type KeyObject } from "node:crypto";
import { parseArgs, refusalToStart, verificationKeyFrom, verifyJwt } from "./index.js";

const THIS_HANDLER = "node-echo-handler";

// Stands in for the pair Mycelium generates.
const MYCELIUM = generateKeyPairSync("ec", { namedCurve: "prime256v1" });

/** The public half, encoded the way Mycelium hands it to a daemon. */
function verificationKey(): string {
  return MYCELIUM.publicKey.export({ format: "der", type: "spki" }).toString("base64");
}

const PUBLIC_KEY: KeyObject = verificationKeyFrom(verificationKey());

function b64url(obj: unknown): string {
  return Buffer.from(JSON.stringify(obj)).toString("base64url");
}

function claimsWith(overrides: Record<string, unknown> = {}): Record<string, unknown> {
  const now = Math.floor(Date.now() / 1000);
  return {
    iss: "VillageOS",
    aud: THIS_HANDLER,
    sub: "mycelium",
    "vos:token_type": "mycelium_request",
    iat: now,
    nbf: now,
    exp: now + 60,
    ...overrides,
  };
}

/** Signs the way Mycelium does. */
function makeToken(overrides: Record<string, unknown> = {}): string {
  const signing = `${b64url({ alg: "ES256", typ: "JWT" })}.${b64url(claimsWith(overrides))}`;
  const signature = sign("sha256", Buffer.from(signing), {
    key: MYCELIUM.privateKey,
    dsaEncoding: "ieee-p1363",
  });
  return `${signing}.${signature.toString("base64url")}`;
}

/** What someone who reads the verification key off a daemon can produce. */
function forgedFromTheVerificationKey(): string {
  const signing = `${b64url({ alg: "HS256", typ: "JWT" })}.${b64url(claimsWith())}`;
  const sig = createHmac("sha256", Buffer.from(verificationKey(), "base64"))
    .update(signing)
    .digest("base64url");
  return `${signing}.${sig}`;
}

test("parseArgs: valid required flags, and nothing defaulted", () => {
  const cfg = parseArgs(["--port=5102", "--myceliumUrl=https://localhost:7243/"], {});
  assert.ok(cfg);
  assert.equal(cfg.port, 5102);
  assert.equal(cfg.myceliumUrl, "https://localhost:7243");
  assert.equal(cfg.issuer, "");
  assert.equal(cfg.audience, "");
});

test("parseArgs: missing required flags returns null", () => {
  assert.equal(parseArgs(["--port=5102"], {}), null);
  assert.equal(parseArgs(["--myceliumUrl=x"], {}), null);
  assert.equal(parseArgs(["--port=0", "--myceliumUrl=x"], {}), null);
});

// Each handler is addressed by its own name, so there is no shared default left that could be right.
test("parseArgs: a verification key with no issuer or recipient name is refused", () => {
  const environment = { VerificationKey: "ZW52aXJvbm1lbnQta2V5" };
  assert.equal(
    parseArgs(["--port=5102", "--myceliumUrl=https://x", "--issuer=VillageOS"], environment), null);
  assert.equal(
    parseArgs(["--port=5102", "--myceliumUrl=https://x", `--audience=${THIS_HANDLER}`], environment), null);
});

test("refusalToStart: a service given no verification key refuses to start and names the setting", () => {
  for (const environment of [{}, { VerificationKey: "" }]) {
    const cfg = parseArgs(["--port=5102", "--myceliumUrl=https://x"], environment);
    assert.ok(cfg);
    assert.match(refusalToStart(cfg) ?? "", /VerificationKey/);
  }
});

test("refusalToStart: a service given its verification key starts", () => {
  const cfg = parseArgs(
    ["--port=5102", "--myceliumUrl=https://x", "--issuer=VillageOS", `--audience=${THIS_HANDLER}`],
    { VerificationKey: verificationKey() });
  assert.ok(cfg);
  assert.equal(refusalToStart(cfg), null);
});

test("parseArgs: credentials come from the environment", () => {
  const cfg = parseArgs(
    ["--port=5102", "--myceliumUrl=https://localhost:7243", "--issuer=VillageOS", `--audience=${THIS_HANDLER}`],
    { Token: "environment-token", VerificationKey: "ZW52aXJvbm1lbnQta2V5" },
  );
  assert.ok(cfg);
  assert.equal(cfg.token, "environment-token");
  assert.equal(cfg.verificationKey, "ZW52aXJvbm1lbnQta2V5");
});

test("parseArgs: a credential given as a flag is ignored", () => {
  const cfg = parseArgs(
    ["--port=5102", "--myceliumUrl=https://localhost:7243", "--token=flag-token", "--verificationKey=flag-key"],
    {},
  );
  assert.ok(cfg);
  assert.equal(cfg.token, undefined);
  assert.equal(cfg.verificationKey, undefined);
});

test("verifyJwt: accepts a valid token", () => {
  assert.equal(verifyJwt(makeToken(), PUBLIC_KEY, "VillageOS", THIS_HANDLER), true);
});

test("verifyJwt: rejects tampered signature", () => {
  assert.equal(verifyJwt(makeToken() + "x", PUBLIC_KEY, "VillageOS", THIS_HANDLER), false);
});

test("verifyJwt: rejects a token signed by another Mycelium", () => {
  const stranger = generateKeyPairSync("ec", { namedCurve: "prime256v1" });
  const other = verificationKeyFrom(
    stranger.publicKey.export({ format: "der", type: "spki" }).toString("base64"));
  assert.equal(verifyJwt(makeToken(), other, "VillageOS", THIS_HANDLER), false);
});

// Every handler holds the verification key. A checker that honoured the algorithm the token names
// would let any of them sign one.
test("verifyJwt: rejects the verification key used as a shared secret", () => {
  assert.equal(
    verifyJwt(forgedFromTheVerificationKey(), PUBLIC_KEY, "VillageOS", THIS_HANDLER), false);
});

test("verifyJwt: rejects a token carrying no signature", () => {
  const unsigned = `${b64url({ alg: "none", typ: "JWT" })}.${b64url(claimsWith())}.`;
  assert.equal(verifyJwt(unsigned, PUBLIC_KEY, "VillageOS", THIS_HANDLER), false);
});

test("verifyJwt: rejects expired token", () => {
  const tok = makeToken({ exp: Math.floor(Date.now() / 1000) - 120 });
  assert.equal(verifyJwt(tok, PUBLIC_KEY, "VillageOS", THIS_HANDLER), false);
});

test("verifyJwt: rejects a wrong issuer, another service's name, and a person's browser token", () => {
  assert.equal(verifyJwt(makeToken({ iss: "Attacker" }), PUBLIC_KEY, "VillageOS", THIS_HANDLER), false);
  assert.equal(verifyJwt(makeToken({ aud: "spring-handler" }), PUBLIC_KEY, "VillageOS", THIS_HANDLER), false);
  assert.equal(verifyJwt(makeToken({ aud: "VosClients" }), PUBLIC_KEY, "VillageOS", THIS_HANDLER), false);
});

test("verifyJwt: rejects malformed token", () => {
  assert.equal(verifyJwt("not-a-jwt", PUBLIC_KEY, "VillageOS", THIS_HANDLER), false);
});

import {
  setFact,
  recordObservation,
  recordObservations,
  depositSediment,
  type Config,
} from "./index.js";

const CFG: Config = {
  port: 5102,
  myceliumUrl: "http://mycelium.test",
  token: "tok",
  issuer: "VillageOS",
  audience: THIS_HANDLER,
};

interface Captured {
  url: string;
  method: string;
  auth: string | undefined;
  body: string;
}

function stubFetch(reply: (url: string) => { status: number; json?: unknown }): {
  calls: Captured[];
  restore: () => void;
} {
  const calls: Captured[] = [];
  const original = globalThis.fetch;
  globalThis.fetch = (async (input: unknown, init?: RequestInit): Promise<Response> => {
    const url = String(input);
    const headers = (init?.headers ?? {}) as Record<string, string>;
    calls.push({ url, method: init?.method ?? "GET", auth: headers["Authorization"], body: String(init?.body ?? "") });
    const r = reply(url);
    return new Response(r.json !== undefined ? JSON.stringify(r.json) : null, {
      status: r.status,
      headers: { "Content-Type": "application/json" },
    });
  }) as typeof fetch;
  return { calls, restore: () => void (globalThis.fetch = original) };
}

test("setFact: POSTs value to /facts and returns sequence", async () => {
  const s = stubFetch((url) => (url.endsWith("/facts") ? { status: 201, json: { sequenceNumber: 42 } } : { status: 404 }));
  try {
    const seq = await setFact(CFG, "t1", "status", "active");
    assert.equal(seq, 42);
    assert.equal(s.calls.length, 1);
    assert.ok(s.calls[0].url.endsWith("/api/things/t1/properties/status/facts"));
    assert.equal(s.calls[0].auth, "Bearer tok");
    assert.equal(JSON.parse(s.calls[0].body).value, "active");
  } finally {
    s.restore();
  }
});

test("setFact: 405 (ObservationOnly) throws", async () => {
  const s = stubFetch(() => ({ status: 405 }));
  try {
    await assert.rejects(setFact(CFG, "t1", "temperature", 1), /405/);
  } finally {
    s.restore();
  }
});

test("recordObservation: posts value + observedAt (202)", async () => {
  const s = stubFetch(() => ({ status: 202 }));
  try {
    await recordObservation(CFG, "t1", "temperature", 21.5, "2026-06-20T14:00:00Z");
    assert.ok(s.calls[0].url.endsWith("/api/things/t1/properties/temperature/observations"));
    const body = JSON.parse(s.calls[0].body);
    assert.equal(body.value, 21.5);
    assert.equal(body.observedAt, "2026-06-20T14:00:00Z");
  } finally {
    s.restore();
  }
});

test("recordObservation: omits observedAt when not given", async () => {
  const s = stubFetch(() => ({ status: 202 }));
  try {
    await recordObservation(CFG, "t1", "temperature", 21.5);
    assert.equal(JSON.parse(s.calls[0].body).observedAt, undefined);
  } finally {
    s.restore();
  }
});

test("recordObservations: batch posts array and returns accepted", async () => {
  const s = stubFetch(() => ({ status: 202, json: { accepted: 2 } }));
  try {
    const n = await recordObservations(CFG, "t1", [
      { property: "temperature", value: 21.7 },
      { property: "flow", value: 3.1, observedAt: "2026-06-20T14:00:00Z" },
    ]);
    assert.equal(n, 2);
    assert.ok(s.calls[0].url.endsWith("/api/things/t1/observations"));
    assert.ok(Array.isArray(JSON.parse(s.calls[0].body)));
  } finally {
    s.restore();
  }
});

test("recordObservations: empty batch makes no call", async () => {
  const s = stubFetch(() => ({ status: 500 }));
  try {
    assert.equal(await recordObservations(CFG, "t1", []), 0);
    assert.equal(s.calls.length, 0);
  } finally {
    s.restore();
  }
});

test("depositSediment: posts readings and returns summary", async () => {
  const s = stubFetch(() => ({ status: 202, json: { batchId: "b-1", series: 1, buckets: 3, samples: 10 } }));
  try {
    const r = await depositSediment(CFG, [{ objectId: "t1", property: "flow", value: 1.0, observedAt: "2026-06-19T00:00:00Z" }]);
    assert.equal(r.batchId, "b-1");
    assert.equal(r.samples, 10);
    assert.ok(s.calls[0].url.endsWith("/api/sediment"));
    assert.ok(s.calls[0].body.includes("observedAt"));
    assert.equal(JSON.parse(s.calls[0].body)[0].objectId, "t1", "the sediment route reads the Thing from objectId");
  } finally {
    s.restore();
  }
});

test("depositSediment: empty batch throws", async () => {
  await assert.rejects(depositSediment(CFG, []), /at least one reading/);
});

import { subscribe, unsubscribe, sliceByTypeAndTraverse, demoSubscribe, demoAnswerFor, PlatformRefusal, type Selector } from "./index.js";

function stubSelectorFetch(): { calls: Captured[]; restore: () => void } {
  const calls: Captured[] = [];
  const original = globalThis.fetch;
  globalThis.fetch = (async (input: unknown, init?: RequestInit): Promise<Response> => {
    const url = String(input);
    const headers = (init?.headers ?? {}) as Record<string, string>;
    calls.push({ url, method: init?.method ?? "GET", auth: headers["Authorization"], body: String(init?.body ?? "") });
    if (url.endsWith("/api/subscriptions") && init?.method === "POST") {
      return new Response(
        JSON.stringify({
          subscriptionId: "s-1",
          watermark: 42,
          snapshot: {
            things: [{ Id: "t1", Name: "Battery-1" }, { Id: "t2", Name: "Inverter-7" }],
            relationships: [{ Id: "r1" }],
          },
        }),
        { status: 200, headers: { "Content-Type": "application/json" } },
      );
    }
    return new Response(null, { status: 200 }); // DELETE unsubscribe
  }) as typeof fetch;
  return { calls, restore: () => void (globalThis.fetch = original) };
}

test("sliceByTypeAndTraverse builds a type+traverse selector", () => {
  const sel = sliceByTypeAndTraverse("Battery", "powers");
  assert.deepEqual(sel.types, ["Battery"]);
  assert.equal(sel.traverse?.[0].predicate, "powers");
  assert.equal(sel.traverse?.[0].direction, "outgoing");
});

test("subscribe posts the selector and returns the closure", async () => {
  const s = stubSelectorFetch();
  try {
    const sub = await subscribe(CFG, sliceByTypeAndTraverse("Battery", "powers"));
    assert.equal(sub.subscriptionId, "s-1");
    assert.equal(sub.snapshot.things.length, 2);
    assert.equal(sub.snapshot.relationships.length, 1);
    assert.ok(s.calls[0].url.endsWith("/api/subscriptions"));
    assert.equal(s.calls[0].auth, "Bearer tok");
    assert.ok(s.calls[0].body.includes('"types"') && s.calls[0].body.includes("Battery") && s.calls[0].body.includes("powers"));
  } finally {
    s.restore();
  }
});

test("demoSubscribe summarises the closure and unsubscribes", async () => {
  const s = stubSelectorFetch();
  try {
    const result = await demoSubscribe(CFG, "Battery", "powers");
    assert.equal(result.things, 2);
    assert.equal(result.relationships, 1);
    assert.deepEqual(result.thingNames, ["Battery-1", "Inverter-7"]);
    assert.equal(s.calls[0].method, "POST");
    assert.equal(s.calls[1].method, "DELETE");
    assert.ok(s.calls[1].url.includes("/api/subscriptions/s-1"));
  } finally {
    s.restore();
  }
});

// Declared by the shared site templates, so the demo slices on any seeded model.
test("demoSubscribe defaults to a kind and a relationship every seeded model declares", async () => {
  const s = stubSelectorFetch();
  try {
    await demoSubscribe(CFG);
    const asked = JSON.parse(s.calls[0].body) as Selector;
    assert.deepEqual(asked.types, ["OpenDataSource"]);
    assert.equal(asked.traverse?.[0].predicate, "provides");
  } finally {
    s.restore();
  }
});

test("a slice the platform refuses is raised with the platform's status and words", async () => {
  const s = stubFetch(() => ({ status: 400, json: { error: "no Thing is named Battery" } }));
  try {
    await assert.rejects(
      subscribe(CFG, sliceByTypeAndTraverse("Battery", "powers")),
      (refused: unknown) => refused instanceof PlatformRefusal && refused.status === 400 && refused.body.includes("Battery"),
    );
  } finally {
    s.restore();
  }
});

// A refused slice is answered as the platform gave it; any other failure is the service's own 500.
test("the demo answers a refusal as the platform gave it and any other failure as its own", () => {
  assert.deepEqual(demoAnswerFor(new PlatformRefusal(400, '{"error":"no Thing is named Battery"}')), {
    status: 400,
    body: '{"error":"no Thing is named Battery"}',
  });
  assert.deepEqual(demoAnswerFor(new Error("connect ECONNREFUSED")), {
    status: 500,
    body: JSON.stringify({ error: "connect ECONNREFUSED" }),
  });
});

test("unsubscribe issues a DELETE", async () => {
  const s = stubSelectorFetch();
  try {
    await unsubscribe(CFG, "s-9");
    assert.equal(s.calls[0].method, "DELETE");
    assert.ok(s.calls[0].url.endsWith("/api/subscriptions/s-9"));
  } finally {
    s.restore();
  }
});

import { shutdown } from "./index.js";
import { createServer } from "node:http";

// The broker's liveness monitor removes a registration after repeated failed health checks, unless the broker supervises the service.
test("shutdown does not ask the broker to withdraw", async () => {
  const s = stubFetch(() => ({ status: 200 }));
  const server = createServer();
  await new Promise<void>((resolve) => server.listen(0, "localhost", resolve));
  try {
    await shutdown(server);
    assert.deepEqual(s.calls, [], "a service cannot deregister itself, so shutdown must not try");
  } finally {
    s.restore();
  }
});

import { mock } from "node:test";
import { getToken, registration, reasonACallFailed, USAGE } from "./index.js";

const A_MOMENT = Date.parse("2026-10-02T12:00:00Z");
const FIVE_MINUTES = 5 * 60_000;

function tokenExpiringAt(milliseconds: number): string {
  const claims = { sub: "a-service", exp: Math.floor(milliseconds / 1000) };
  return `${b64url({ alg: "ES256" })}.${b64url(claims)}.not-a-signature`;
}

const A_KEY_PREFIX = "vos_sk_0123456789";
const A_KEY = A_KEY_PREFIX + "abcdefghijklmnop";

function withAKey(overrides: Partial<Config> = {}): Config {
  return { port: 5102, myceliumUrl: "http://mycelium.test", apiKey: A_KEY, issuer: "", audience: "", ...overrides };
}

interface PresentedExchange {
  method?: string;
  contentType?: string;
  authorization?: string;
  form: Record<string, string>;
}

/** Stands in for the route that exchanges a key, and records what each call presented. An answer
 * with no expiresIn states no lifetime. */
function stubKeyExchange(answer: () => { status: number; token?: string; expiresIn?: number }): { presented: PresentedExchange[]; restore: () => void } {
  const presented: PresentedExchange[] = [];
  const original = globalThis.fetch;
  globalThis.fetch = (async (input: unknown, init?: RequestInit): Promise<Response> => {
    assert.ok(String(input).endsWith("/oauth/token"), `unexpected call to ${String(input)}`);
    const headers = (init?.headers ?? {}) as Record<string, string>;
    presented.push({
      method: init?.method,
      contentType: headers["Content-Type"],
      authorization: headers["Authorization"],
      form: Object.fromEntries(new URLSearchParams(String(init?.body ?? ""))),
    });
    const { status, token, expiresIn } = answer();
    const body = status === 200
      ? { access_token: token, token_type: "Bearer", expires_in: expiresIn }
      : { error: "invalid_client", error_description: "The key is not known." };
    return new Response(JSON.stringify(body), { status });
  }) as typeof fetch;
  return { presented, restore: () => void (globalThis.fetch = original) };
}

test("parseArgs: an API key is read from the environment and never from a flag", () => {
  const flags = ["--port=5102", "--myceliumUrl=https://localhost:7243", "--apiKey=flag-key"];
  assert.equal(parseArgs(flags, { ApiKey: "environment-key" })?.apiKey, "environment-key");
  assert.equal(parseArgs(flags, {})?.apiKey, undefined);
});

test("a key is the client of the client_credentials grant, and the token is held", async () => {
  mock.timers.enable({ apis: ["Date"], now: A_MOMENT });
  const exchange = stubKeyExchange(() => ({ status: 200, token: "a-token", expiresIn: 300 }));
  try {
    const cfg = withAKey();
    for (let call = 0; call < 3; call++) assert.equal(await getToken(cfg), "a-token");
    assert.deepEqual(exchange.presented, [{
      method: "POST",
      contentType: "application/x-www-form-urlencoded",
      authorization: `Basic ${Buffer.from(`${A_KEY_PREFIX}:${A_KEY}`).toString("base64")}`,
      form: { grant_type: "client_credentials" },
    }]);
  } finally {
    exchange.restore();
    mock.timers.reset();
  }
});

test("a held token is exchanged again shortly before it runs out", async () => {
  mock.timers.enable({ apis: ["Date"], now: A_MOMENT });
  const exchange = stubKeyExchange(() => ({ status: 200, token: "a-token", expiresIn: 300 }));
  try {
    const cfg = withAKey();
    for (let call = 0; call < 3; call++) {
      await getToken(cfg);
      mock.timers.setTime(Date.now() + FIVE_MINUTES - 20_000);
    }
    assert.equal(
      exchange.presented.length, 3,
      "twenty seconds from running out is inside the half minute a token is replaced in");
  } finally {
    exchange.restore();
    mock.timers.reset();
  }
});

for (const expiresIn of [120, 600]) {
  test(`the token is held for the lifetime the answer states, not the one it carries (${expiresIn} seconds)`, async () => {
    mock.timers.enable({ apis: ["Date"], now: A_MOMENT });
    const carriesFiveMinutes = tokenExpiringAt(A_MOMENT + FIVE_MINUTES);
    const exchange = stubKeyExchange(() => ({ status: 200, token: carriesFiveMinutes, expiresIn }));
    try {
      const cfg = withAKey();
      await getToken(cfg);
      mock.timers.setTime(A_MOMENT + (expiresIn - 31) * 1000);
      await getToken(cfg);
      const heldUntilShortlyBefore = exchange.presented.length;
      mock.timers.setTime(A_MOMENT + (expiresIn - 30) * 1000);
      await getToken(cfg);
      assert.deepEqual([heldUntilShortlyBefore, exchange.presented.length], [1, 2]);
    } finally {
      exchange.restore();
      mock.timers.reset();
    }
  });
}

test("an answer that states no lifetime is not held", async () => {
  const exchange = stubKeyExchange(() => ({ status: 200, token: "a-token" }));
  try {
    await assert.rejects(getToken(withAKey()), /no lifetime/);
  } finally {
    exchange.restore();
  }
});

test("a refused key says what the platform answered", async () => {
  const exchange = stubKeyExchange(() => ({ status: 401 }));
  try {
    await assert.rejects(getToken(withAKey()), /refused to exchange the API key \(401\)/);
  } finally {
    exchange.restore();
  }
});

test("an answer carrying no token is not held", async () => {
  const exchange = stubKeyExchange(() => ({ status: 200, expiresIn: 300 }));
  try {
    await assert.rejects(getToken(withAKey()), /no token/);
  } finally {
    exchange.restore();
  }
});

test("with neither a key nor a token there is nothing to present", async () => {
  await assert.rejects(getToken(withAKey({ apiKey: undefined })), /neither ApiKey nor Token is set/);
});

test("a key is presented before a token given beside it", async () => {
  mock.timers.enable({ apis: ["Date"], now: A_MOMENT });
  const exchange = stubKeyExchange(() => ({ status: 200, token: "a-token", expiresIn: 300 }));
  try {
    assert.equal(await getToken(withAKey({ token: "a-launch-token" })), "a-token");
  } finally {
    exchange.restore();
    mock.timers.reset();
  }
});

test("with neither a key nor a token no call is made and the service says so", async () => {
  const s = stubFetch(() => ({ status: 401 }));
  try {
    const said = await registration(withAKey({ apiKey: undefined }));
    assert.deepEqual(s.calls, [], "a call carrying no credential is always refused");
    assert.match(said, /ApiKey/);
    assert.match(said, /Token/);
  } finally {
    s.restore();
  }
});

test("the usage text names the key among the credentials", () => {
  assert.match(USAGE, /ApiKey/);
});

// Node's built-in fetch reports a refused certificate as "fetch failed" and names the reason only on the cause.
test("a certificate Node does not trust is reported with the setting that makes Node trust it", () => {
  const refused = new TypeError("fetch failed", { cause: Object.assign(new Error("self-signed certificate"), { code: "DEPTH_ZERO_SELF_SIGNED_CERT" }) });
  assert.match(reasonACallFailed(refused), /NODE_EXTRA_CA_CERTS/);
  assert.equal(reasonACallFailed(new Error("register returned 403")), "register returned 403");
});

test("a call that fails on the certificate is the reason registration gives", async () => {
  const original = globalThis.fetch;
  globalThis.fetch = (async () => {
    throw new TypeError("fetch failed", { cause: Object.assign(new Error("self-signed certificate"), { code: "DEPTH_ZERO_SELF_SIGNED_CERT" }) });
  }) as typeof fetch;
  try {
    assert.match(await registration(CFG), /registration failed.*NODE_EXTRA_CA_CERTS/);
  } finally {
    globalThis.fetch = original;
  }
});

import type { AddressInfo } from "node:net";
import { requestHandler } from "./index.js";

async function postWithTokenType(route: string, tokenType: string): Promise<{ status: number; error: unknown }> {
  const cfg: Config = { ...CFG, myceliumUrl: "http://127.0.0.1:1" };
  const server = createServer(requestHandler(cfg, PUBLIC_KEY, () => {}));
  await new Promise<void>((resolve) => server.listen(0, "127.0.0.1", resolve));
  try {
    const { port } = server.address() as AddressInfo;
    const answer = await fetch(`http://127.0.0.1:${port}${route}`, {
      method: "POST",
      headers: { authorization: `Bearer ${makeToken({ "vos:token_type": tokenType })}` },
      body: "{}",
    });
    return { status: answer.status, error: ((await answer.json()) as { error?: unknown }).error };
  } finally {
    server.closeAllConnections();
    await new Promise<void>((resolve) => server.close(() => resolve()));
  }
}

const WRONG_KIND_OF_TOKEN = { status: 403, error: "this route does not take this kind of token" };

test("the stop route refuses a call token", async () => {
  assert.deepEqual(await postWithTokenType("/shutdown", "service"), WRONG_KIND_OF_TOKEN);
});

test("each other guarded route refuses a stop token", async () => {
  for (const route of ["/handle", "/demo/write-kinds", "/demo/subscribe"]) {
    assert.deepEqual(await postWithTokenType(route, "service_stop"), WRONG_KIND_OF_TOKEN, route);
  }
});

test("the stop route accepts a stop token", async () => {
  assert.equal((await postWithTokenType("/shutdown", "service_stop")).status, 200);
});

/** Answers the calls whose address ends with path with the refusals in turn, and takes every call after them. */
function brokerRefusing(path: string, ...refusals: { status: number; retryAfter?: string }[]): { asked: string[]; restore: () => void } {
  const asked: string[] = [];
  const original = globalThis.fetch;
  globalThis.fetch = (async (input: unknown): Promise<Response> => {
    const url = String(input);
    if (url.endsWith(path)) {
      asked.push(url);
      const refusal = refusals[asked.length - 1];
      if (refusal) {
        return new Response(null, { status: refusal.status, headers: refusal.retryAfter ? { "Retry-After": refusal.retryAfter } : {} });
      }
    }
    if (url.endsWith("/oauth/token")) {
      return new Response(JSON.stringify({ access_token: "a-token", token_type: "Bearer", expires_in: 300 }), {
        status: 200,
        headers: { "Content-Type": "application/json" },
      });
    }
    return new Response(null, { status: 200 });
  }) as typeof fetch;
  return { asked, restore: () => void (globalThis.fetch = original) };
}

function failingFirst(failure: Error): () => void {
  const then = globalThis.fetch;
  let failed = false;
  globalThis.fetch = (async (input: string | URL | Request, init?: RequestInit): Promise<Response> => {
    if (failed) return then(input, init);
    failed = true;
    throw failure;
  }) as typeof fetch;
  return () => void (globalThis.fetch = then);
}

function recordingWaits(): { waited: number[]; wait: (milliseconds: number) => Promise<void> } {
  const waited: number[] = [];
  return { waited, wait: async (milliseconds) => void waited.push(milliseconds) };
}

const REGISTER_ROUTE = "/api/mycelium/register";

test("bug 8768: a registration refused with 503 is asked again and the second is taken", async () => {
  const broker = brokerRefusing(REGISTER_ROUTE, { status: 503 });
  const { waited, wait } = recordingWaits();
  try {
    const said = await registration(CFG, wait);
    assert.equal(broker.asked.length, 2);
    assert.match(said, /^registered with mycelium/);
    assert.deepEqual(waited, [1000]);
  } finally {
    broker.restore();
  }
});

test("bug 8768: the wait is the Retry-After the broker names, capped at five minutes", async () => {
  const broker = brokerRefusing(REGISTER_ROUTE, { status: 503, retryAfter: "7" }, { status: 503, retryAfter: "3600" });
  const { waited, wait } = recordingWaits();
  try {
    await registration(CFG, wait);
    assert.deepEqual(waited, [7000, FIVE_MINUTES]);
  } finally {
    broker.restore();
  }
});

test("bug 8768: with no Retry-After the wait doubles from one second up to five minutes", async () => {
  const broker = brokerRefusing(REGISTER_ROUTE, ...Array.from({ length: 10 }, () => ({ status: 503 })));
  const { waited, wait } = recordingWaits();
  try {
    await registration(CFG, wait);
    assert.deepEqual(waited, [1, 2, 4, 8, 16, 32, 64, 128, 256, 300].map((seconds) => seconds * 1000));
  } finally {
    broker.restore();
  }
});

for (const status of [408, 429, 502]) {
  test(`bug 8768: a ${status} is asked again like a 503`, async () => {
    const broker = brokerRefusing(REGISTER_ROUTE, { status });
    const { wait } = recordingWaits();
    try {
      const said = await registration(CFG, wait);
      assert.equal(broker.asked.length, 2);
      assert.match(said, /^registered with mycelium/);
    } finally {
      broker.restore();
    }
  });
}

test("bug 8768: a key exchange refused with 503 is asked again", async () => {
  const broker = brokerRefusing("/oauth/token", { status: 503 });
  const { wait } = recordingWaits();
  try {
    const said = await registration(withAKey(), wait);
    assert.equal(broker.asked.length, 2);
    assert.match(said, /^registered with mycelium/);
  } finally {
    broker.restore();
  }
});

test("bug 8768: a refused connection is asked again", async () => {
  const broker = brokerRefusing(REGISTER_ROUTE);
  const restoreFailure = failingFirst(new TypeError("fetch failed", { cause: Object.assign(new Error("connect ECONNREFUSED 127.0.0.1:7243"), { code: "ECONNREFUSED" }) }));
  const { wait } = recordingWaits();
  try {
    const said = await registration(CFG, wait);
    assert.equal(broker.asked.length, 1);
    assert.match(said, /^registered with mycelium/);
  } finally {
    restoreFailure();
    broker.restore();
  }
});

for (const status of [400, 401, 403, 404]) {
  test(`bug 8768: a ${status}, which the broker would give again, is reported and not asked again`, async () => {
    const broker = brokerRefusing(REGISTER_ROUTE, { status });
    const { waited, wait } = recordingWaits();
    try {
      const said = await registration(CFG, wait);
      assert.equal(broker.asked.length, 1);
      assert.match(said, /^registration failed/);
      assert.deepEqual(waited, []);
    } finally {
      broker.restore();
    }
  });
}

test("bug 8768: a refused certificate is reported and not asked again", async () => {
  const broker = brokerRefusing(REGISTER_ROUTE);
  const restoreFailure = failingFirst(new TypeError("fetch failed", { cause: Object.assign(new Error("self-signed certificate"), { code: "DEPTH_ZERO_SELF_SIGNED_CERT" }) }));
  const { waited, wait } = recordingWaits();
  try {
    const said = await registration(CFG, wait);
    assert.equal(broker.asked.length, 0);
    assert.match(said, /registration failed.*NODE_EXTRA_CA_CERTS/);
    assert.deepEqual(waited, []);
  } finally {
    restoreFailure();
    broker.restore();
  }
});
