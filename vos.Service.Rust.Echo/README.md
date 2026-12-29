# VillageOS managed microservice — Rust example

A complete VillageOS handler written in **Rust with Axum**. It implements the full managed-microservice contract documented in [docs/SERVICE_AUTHORING.md](../docs/SERVICE_AUTHORING.md): startup registration, the required endpoints, checking inbound JSON Web Tokens (JWTs, the signed tokens Mycelium issues, with `jsonwebtoken`), and graceful shutdown.

It's the Rust analogue of the canonical C# [`vos.Service.CSharp.Echo`](../vos.Service.CSharp.Echo) — an **echo handler**: `/handle` acknowledges the relationship and reflects the payload back. Replace `handle_relationship()` in `src/main.rs` with your own logic.

> `is` is **not** an external predicate — Mycelium handles it in-process. Register your service for a custom predicate (or `consumes`/`produces`). See the authoring doc.

## Run

```bash
ApiKey=<api-key> VerificationKey=<base64-public-key> \
  cargo run -- --port=5104 --myceliumUrl=https://localhost:7243 \
    --issuer=VillageOS --audience=rust-echo-handler
```

Mycelium hands a service it launches a `Token` in place of the `ApiKey`.

The service checks the platform's certificate against what the machine trusts. A Mycelium on the
same machine is reached once its development certificate is trusted (`dotnet dev-certs https
--trust`), and a file named in `SSL_CERT_FILE` is trusted in place of the machine's store. A platform
presenting a certificate the machine does not trust is refused before the key or token is sent.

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

- **Registration** — `register()` POSTs the registration envelope to `/api/mycelium/register` with a bearer token, spawned once the listener is bound. While Mycelium is not listening yet or still starting, the service asks again: after the `Retry-After` Mycelium names, otherwise after one second, doubling up to five minutes.
- **JWT validation** — `verified_token_type()` uses `jsonwebtoken` with `Validation::new(Algorithm::ES256)` — naming the one algorithm rather than honouring the token's own — against the public key read from `VerificationKey`, plus issuer, this service's own recipient name, and expiry, allowing 30 seconds of clock difference (matching `ServiceTokenValidator`).
- **Shutdown** — `POST /shutdown` stops the service once it has answered, and so does Ctrl-C; Axum's graceful-shutdown hook makes no call to the broker. It does not deregister, which a service may do for the registration it made itself with `DELETE /api/mycelium/services/{handler_id}`; the broker's liveness monitor removes a registration after repeated failed health checks, unless the broker supervises the service.

## Verify

```bash
cargo build
cargo test     # the service's tests
```

## Writing data back (Facts / Observations / Sediment)

A service's prototype must declare the kind of every Thing it writes, along `writesPropertiesOf`; a
deposit onto any other Thing is refused with `403`, like every other write.

Besides answering `/handle`, a service can write to the model. This example provides an async helper
for each write kind (`set_fact`, `record_observation`, `record_observations`, `deposit_sediment`) and
a runnable demo at `POST /demo/write-kinds { "thingId": "<existing>" }` that drives one of each.

```rust
let seq = set_fact(cfg, &http, thing_id, "status", json!("active")).await?;        // Fact → 201
record_observation(cfg, &http, thing_id, "temperature", json!(21.5), Some("2026-06-20T12:00:00Z")).await?;
let n = record_observations(cfg, &http, thing_id,
    &[ObservationSample { property: "temperature".into(), value: json!(21.7), observed_at: None }]).await?;
let res = deposit_sediment(cfg, &http,                                             // bulk → sealed Sapwood
    &[SedimentReading { object_id: thing_id.into(), property: "temperature".into(),
        value: json!(19.8), observed_at: "2026-06-19T12:00:00Z".into() }]).await?;
```

Full wire contract (routes, status codes, 405/404 gating): [`docs/SERVICE_CONTRACT.md`](../docs/SERVICE_CONTRACT.md) § "Writing data back".

## Selecting a slice (snapshot selector)

A handler is passed no object identifiers at launch: it subscribes with a selector describing the
slice it needs. This example provides `subscribe` / `unsubscribe` / `slice_by_type_and_traverse` and a
runnable demo at `POST /demo/subscribe { "type": "OpenDataSource", "predicate": "provides" }` — the
defaults, which the platform's shared templates declare, so the demo slices on any seeded model. A slice
the platform refuses is answered with the platform's own status and words.

```rust
let sub = subscribe(cfg, &http, &slice_by_type_and_traverse("OpenDataSource", "provides")).await?;
// sub.snapshot.things / sub.snapshot.relationships = exactly the requested closure
```

All selector fields and recipes: [`docs/SERVICE_CONTRACT.md`](../docs/SERVICE_CONTRACT.md) § "Selecting a slice".
