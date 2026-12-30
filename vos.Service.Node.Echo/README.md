# VillageOS managed microservice — Node.js example

A complete, runnable VillageOS handler written in **TypeScript on Node.js using only built-in modules** (`node:http`, `node:crypto`, global `fetch`) — no runtime dependencies. It implements the full managed-microservice contract documented in [docs/SERVICE_AUTHORING.md](../docs/SERVICE_AUTHORING.md), including checking inbound JSON Web Tokens (JWTs), the signed tokens Mycelium issues.

It's the Node analogue of the canonical C# [`vos.Service.CSharp.Echo`](../vos.Service.CSharp.Echo) — an **echo handler**: `/handle` acknowledges the relationship and reflects the payload back. Replace the `/handle` block in `src/index.ts` with your own logic.

> `is` is **not** an external predicate — Mycelium handles it in-process. Register your service for a custom predicate (or `consumes`/`produces`). See the authoring doc.

## Run

```bash
npm install            # dev-only deps: typescript + @types/node
npm run build          # compile src → dist
ApiKey=<api-key> VerificationKey=<base64-public-key> NODE_EXTRA_CA_CERTS=<certificate.pem> \
  node dist/index.js --port=5102 --myceliumUrl=https://localhost:7243 \
    --issuer=VillageOS --audience=node-echo-handler
```

Mycelium hands a service it launches a `Token` in place of the `ApiKey`.

**Trusting a local Mycelium.** Node does not trust the development certificate a local Mycelium
presents, and `--use-system-ca` does not change that on macOS. Start the service with
`NODE_EXTRA_CA_CERTS` naming a file that holds the certificate in PEM form.
`dotnet dev-certs https --export-path <file>.pem --format PEM --no-password` writes one, with a key
file beside it that is not needed and should be deleted.

## CLI arguments

| Flag | Required | Meaning |
|------|----------|---------|
| `--port` | ✓ | Port to listen on (1–65535) |
| `--myceliumUrl` | ✓ | Base URL of the Mycelium gateway |
| `--issuer` | ✓ | JWT issuer to check against |
| `--audience` | ✓ | This service's own recipient name, which an inbound token must carry. There is no default |

## Credentials

All come from the environment and are never flags. A command line is readable by every process on the host and is recorded by anything that logs the line a service was started with, so a `--token=` or `--verificationKey=` argument is ignored.

| Variable | Meaning |
|----------|---------|
| `ApiKey` | An API key, presented in the `Authorization: Basic` header of `POST /oauth/token` for a token. The token is held and exchanged again thirty seconds before it runs out. A key is used before a `Token` given beside it. A run by hand uses this |
| `Token` | A service JWT, used when no `ApiKey` is set; Mycelium hands one to a service it launches. With neither set, the service makes no call to Mycelium, says so in one line, and still answers its own routes |
| `VerificationKey` | Base64 of Mycelium's public signing key, which checks each inbound token. The service refuses to start without it. It checks a signature and cannot make one |

## Endpoints

| Method | Path | Auth | Purpose |
|--------|------|------|---------|
| POST | `/handle` | JWT* | Process a relationship payload from Mycelium |
| POST | `/demo/write-kinds` | JWT* | Demo: write one of each write kind back to Mycelium |
| POST | `/demo/subscribe` | JWT* | Demo: subscribe for a slice, report its snapshot, and unsubscribe |
| GET | `/health` | — | Liveness probe |
| GET | `/stats` | — | Service metadata |
| POST | `/shutdown` | JWT* | Graceful shutdown |

\* A valid Mycelium-signed JWT addressed to this service. `/shutdown` takes only a stop token, and the other routes refuse one with `403`.

## How it maps to the contract

- **Registration** — `register()` POSTs `{handlerId, serviceName, endpointUrl, startCommand, stopEndpoint, healthEndpoint}` to `/api/mycelium/register` with a bearer token. While Mycelium is not listening yet or still starting, `registration()` asks again: after the `Retry-After` Mycelium names, otherwise after one second, doubling up to five minutes.
- **JWT validation** — `verifyJwt()` refuses any header naming an algorithm other than ES256, checks the elliptic-curve signature against the public key read from `VerificationKey`, then checks issuer, this service's own recipient name, and expiry, allowing 30 seconds of clock difference (matching `ServiceTokenValidator`).
- **Shutdown** — `shutdown()` stops the listener on SIGINT/SIGTERM and `/shutdown`. It does not deregister, which a service may do for the registration it made itself with `DELETE /api/mycelium/services/{handlerId}`; the broker's liveness monitor removes a registration after repeated failed health checks, unless the broker supervises the service.

## Verify

```bash
npm run typecheck   # tsc --noEmit
npm test            # builds, then runs the tests with Node's built-in runner
```

## Writing data back (Facts / Observations / Sediment)

Besides answering `/handle`, a service can write to the model. This example exports a helper for each
write kind (`setFact`, `recordObservation`, `recordObservations`, `depositSediment`) and a runnable
demo at `POST /demo/write-kinds { "thingId": "<existing>" }` that drives one of each.

```ts
const seq = await setFact(cfg, thingId, "status", "active");                       // Fact → 201
await recordObservation(cfg, thingId, "temperature", 21.5, new Date().toISOString()); // 202
const n = await recordObservations(cfg, thingId, [{ property: "temperature", value: 21.7 }]);
const res = await depositSediment(cfg, [                                           // bulk → sealed Sapwood
  { objectId: thingId, property: "temperature", value: 19.8, observedAt: "2026-06-19T12:00:00Z" },
]);
```

Full wire contract (routes, status codes, 405/404 gating): [`docs/SERVICE_CONTRACT.md`](../docs/SERVICE_CONTRACT.md) § "Writing data back".

## Selecting a slice (snapshot selector)

A handler is passed no object identifiers at launch: it subscribes with a selector describing the
slice it needs. This example exports `subscribe` / `unsubscribe` / `sliceByTypeAndTraverse` / `demoSubscribe`
and a runnable demo at `POST /demo/subscribe { "type": "OpenDataSource", "predicate": "provides" }` — the
defaults, which the platform's shared templates declare, so the demo slices on any seeded model. A slice
the platform refuses is answered with the platform's own status and words.

```ts
const sub = await subscribe(cfg, sliceByTypeAndTraverse("OpenDataSource", "provides"));
// sub.snapshot.things / sub.snapshot.relationships = exactly the requested closure
```

All selector fields and recipes: [`docs/SERVICE_CONTRACT.md`](../docs/SERVICE_CONTRACT.md) § "Selecting a slice".
