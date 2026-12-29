# Authoring a VillageOS managed microservice

A **managed microservice** is an external handler that Mycelium (the VillageOS gateway) launches as a background process and calls when a relationship using the service's predicate is created. The entire contract is **HTTP and a single JWT, a signed JSON Web Token, signed on the P-256 elliptic curve** — so a handler can be written in *any* language with an HTTP server and a mainstream cryptography library.

This document is the contract, the same for every language. Working reference implementations live alongside it:

| Language | Project | Style | Verified |
|----------|---------|-------|----------|
| C# / .NET | [`vos.Service.CSharp.Echo`](../vos.Service.CSharp.Echo) | ASP.NET minimal API (the one the others follow) | ✓ build + tests |
| Go | [`vos.Service.Go.Echo`](../vos.Service.Go.Echo) | standard library, no dependencies | ✓ `go test` |
| Node / TypeScript | [`vos.Service.Node.Echo`](../vos.Service.Node.Echo) | built-ins, no runtime dependencies | ✓ compile + tests |
| Python | [`vos.Service.Python.Echo`](../vos.Service.Python.Echo) | FastAPI, on [`vos.Service.Python.Shared`](../vos.Service.Python.Shared) | ✓ pytest |
| Rust | [`vos.Service.Rust.Echo`](../vos.Service.Rust.Echo) | Axum | ✓ `cargo test` |

The last column is what the repository's build runs for each.

Each reference is an **echo handler**: `/handle` acknowledges the relationship and reflects the payload back. Swap that for your predicate logic.

A Python service does not reimplement the contract. [`vos.Service.Python.Shared`](../vos.Service.Python.Shared) (the package `vos_service`) carries the arguments, the check of each incoming token, registration, the standard endpoints and the write and subscribe calls, as the C# services get them from `vos.Service.Auth` and `vos.Service.Shared`. For a service that is a pipeline step it also carries the step's request and answer (`NodeService`, as C# steps get theirs from `DagNodeService`). A Python service installs it by path from its own `requirements.txt` and supplies only its handler and any routes of its own. Start from a copy of the Python echo folder.

## A note on `is`

`is` and `binds` are the two **built-in** predicates. Mycelium applies `is` inheritance itself, reads `binds` — along which a role Thing reaches the one Thing playing that role — itself too, and **never sends either to an external handler**. A relationship reaches an external service only when its predicate names a connection along the predicate the `NotifiedConnection` role binds (`notifies` in the shared site template), and that connection has the service. So you cannot write an external "is handler"; register your service for a custom predicate (or `consumes`/`produces`) instead.

## Things and relations, not strings

When something could be a Thing in the model or a string on one, make it a Thing. When a value names
another Thing, relate to it instead of copying its name into a string.

A string holds only its own text. Nothing can walk to it, nothing can hang a property off it, no range can judge
it, and no reader can ask what else is true of it. A Thing can be extended by editing the model; a
string can only be extended by editing a service and deploying it — in a platform whose whole point is
that the specifics live in the model rather than in code.

**A value that names a kind is a Thing.** If you would ever want to say something *about* the value —
what it means, what it maps to, who may use it — it is a Thing, not a word.

**A value that names another Thing is a relation.** If the model already holds what the value refers
to, write a relationship to it. A name copied into a property cannot be traversed, cannot be checked,
and goes stale the moment the Thing it names is renamed.

**A string is right for a scalar datum about one Thing** that nothing else needs to reason about: a
phone number, an email address, free prose a person wrote. The test is whether anything would ever ask
a question *of* the value. Nobody asks what a phone number means. Names from a standard a service reads
— the building-model type names, for instance — stay as they are; they are that standard's vocabulary,
not the model's.

Two examples of the rule applied:

| Where | What it does | What that buys |
|-------|--------------|----------------|
| `HazardAssessment` | Relates to the `DataSource` Thing that produced it, where it could have carried the source's name in a string | Two hazards read off one portal share one `DataSource`, the planner asserts what it covers, and discovery writes the date it was resolved onto that same Thing. A reader can walk from a hazard to what produced it |
| `SubmissionFragmentComposer` | Resolves a submitted boundary source against the vocabulary Things the land-intake template declares, each found by the mark its archetype carries, where it could have held the allowed words as a list in C# | A project adds a way of obtaining a boundary by adding a Thing to its model, and deploys nothing |

A string you find where a Thing belongs is not a reason to rewrite it on sight; put it right when the
work is already in that file.

## Lifecycle

```mermaid
sequenceDiagram
    participant M as Mycelium
    participant S as Your service
    M->>S: launch: app --port --myceliumUrl --issuer --audience --serviceCallLimitSeconds --passedOnRequestLimitSeconds (Token + VerificationKey in the environment)
    S->>M: POST /api/mycelium/register (Bearer Token) → 200
    Note over M,S: relationship with your predicate is created
    M->>S: POST /handle (Bearer mycelium_request JWT) → 200
    M->>S: GET /health (polled) → Healthy
    M->>S: SIGTERM / POST /shutdown
    Note over M,S: the liveness monitor removes a registration after repeated failed health checks, unless Mycelium supervises the service
```

## Command-line arguments

Mycelium launches your binary with `--key=value` flags. `--port`, `--myceliumUrl`, `--issuer` and `--audience` are required; the rest are optional.

| Flag | Required | Meaning |
|------|----------|---------|
| `--port` | ✓ | Port to listen on (1–65535) |
| `--myceliumUrl` | ✓ | Base URL of Mycelium, such as `https://localhost:7243` |
| `--issuer` | ✓ | JWT issuer to check against; must match what Mycelium signs. Startup fails without it |
| `--audience` | ✓ | **Your service's own name**, which an inbound token must carry as its recipient. Startup fails without it. There is no shared default: a token addressed to another service, or to a signed-in person's browser, must not be accepted here. Mycelium works the name out from the connection that calls you — treat it as opaque and check the value you were given |
| `--logDirectory` | | The folder to write your log file in. Without it, the C# host writes four folders above its build output |
| `--serviceCallLimitSeconds` | | How long Mycelium waits for your service to answer a service call, a positive whole number of seconds. Absent or unusable, read it as no limit; keep any wait of your own shorter |
| `--passedOnRequestLimitSeconds` | | The same for a request Mycelium passes on to your service from another. The shared Python package reads both into `Config.service_call_limit_seconds` and `Config.passed_on_request_limit_seconds`, `None` when absent or unusable, and hands a pipeline step's run the deadline it sets as `context.deadline` |
| `--registrationCheckSeconds` | | How often a service that registers itself checks that Mycelium still holds its registration, registering again when it does not. 60 when absent; an unusable value is read as 60 with a warning. The shared Python package reads it into `Config.registration_check_seconds` |

### Credentials

Read these from configuration or the environment, **never** from the command line. Mycelium sets
`Token` and `VerificationKey` on the environment of the service process it launches. A command line is readable
by every process on the host and is recorded by anything that logs the line a service was started with.

Launch a process of your own and the same rule applies to what you hand it: set the credential on the
child's environment, not in its arguments. Xylem hands the IFC ingest tool its `Token` that way.

| Setting | Meaning |
|---------|---------|
| `Token` | A service token issued beforehand, for the calls the service makes. It lasts 24 hours; a service that runs longer swaps it through the token exchange at `POST /oauth/token` before it expires: form fields `grant_type=urn:ietf:params:oauth:grant-type:token-exchange`, `subject_token` the token held and `subject_token_type=urn:ietf:params:oauth:token-type:access_token`, with no `Authorization` header |
| `ApiKey` | For a service Mycelium does not launch, in place of `Token`: a key exchanged at `POST /oauth/token`, in the `Authorization: Basic` header, for a short-lived JWT, and exchanged again shortly before that expires. Give `Token` or `ApiKey`, not both: a C# or Go service given the two refuses to start, and the Node, Python and Rust examples use the key and leave the token unused. The route refuses a call that carries no key, so a service holding neither setting should make no call for a token and say so |
| `VerificationKey` | Base64 of Mycelium's **public** signing key (its SubjectPublicKeyInfo encoding), for checking **inbound** requests. Always required: a service without it refuses to start |

`VerificationKey` checks a signature and cannot produce one. Mycelium keeps the private half and
never releases it, so no handler — yours included — can mint a token Mycelium would accept.

## Registration

On startup, obtain a bearer token then register.

1. **Token** — use the `Token` setting. A service holding an `ApiKey` in its place sends `POST {myceliumUrl}/oauth/token` with the form body `grant_type=client_credentials` and the header `Authorization: Basic <base64 of "<the key's first 17 characters>:<key>">` → `{ "access_token": "<jwt>", "token_type": "Bearer", "expires_in": <seconds> }`.
2. **Register** — `POST {myceliumUrl}/api/mycelium/register` with `Authorization: Bearer <token>` and body:

```json
{
  "handlerId": "<uuid generated at startup>",
  "serviceName": "YourService",
  "endpointUrl": "http://localhost:<port>",
  "startCommand": "endpoint-service",
  "stopEndpoint": "http://localhost:<port>/shutdown",
  "healthEndpoint": "http://localhost:<port>/health",
  "logFilePrefix": "yourservice-",
  "logDirectory": "/full/path/to/your/logs"
}
```

`logFilePrefix` is optional: lowercase letters, digits and hyphens, the prefix of the file the service
writes its own log under, so the broker's log routes can find the newest one. A service that writes
no log file leaves it out. `logDirectory` is optional too: the full path of the folder a service
started with `--logDirectory` writes in; one writing to its default folder sends none. The broker
refuses a folder outside the parent it allows. A 2xx means you're registered. While Mycelium starts it answers
`503`: ask again, as [`SERVICE_CONTRACT.md`](SERVICE_CONTRACT.md#registration) says.

## Endpoints to expose

| Method | Path | Token* | Purpose |
|--------|------|-------|---------|
| POST | `/handle` | ✓ | Process a relationship payload |
| GET | `/health` | — | Says the service is running (Mycelium asks repeatedly during startup; must answer quickly) |
| GET | `/stats` | — | What the service is and what it has done |
| POST | `/shutdown` | ✓ | Asks the service to finish and stop |
| POST | `/models` | ✓ | Optional. Hands the service a service token, as the request's own bearer token, for one more model that holds it, so it can do background work in that model; answer `204`, and `403` to a token that is not a service token. Mycelium sends it for each further model holding a running shared service; when a service does not answer it, Mycelium logs a warning and does not mark the service started in that model (C# services: `app.MapModelHandOver`) |

\* Each of these routes requires a signed token. `/shutdown` takes only a stop token, whose
`vos:token_type` is `service_stop`, and every other route refuses one with `403`.

**Timing guarantee.** When the trigger relationship arrives inside a `POST /api/model/fragment`
batch, `/handle` is called only after the whole fragment is applied — every Thing, relationship, and
property value in the batch is readable, and derived properties are recomputed. A handler never
observes a half-applied fragment. The services of several handled relationships in one fragment are
called in creation order.

**`POST /handle`** receives (camelCase JSON):

```json
{
  "relationshipId": "<uuid>",
  "subjectId": "<uuid>",
  "targetId": "<uuid>",
  "subjectName": "BuildingA",
  "targetName": "LandParcel1",
  "properties": { "...": "predicate-specific" }
}
```

Return any 2xx once the work is done. A reasonable body:

```json
{ "success": true, "service": "YourService", "relationshipId": "<uuid>", "status": "handled" }
```

**What your answer costs.** Mycelium reads what the handler says happened, not only the HTTP status:
a status outside 2xx, or a 2xx whose body says `"success": false`, records the call as **failed**,
and Mycelium sends it again later — so answer that way only when a retry could succeed, and keep the
work behind a claim per `relationshipId` (below) so the retry does not repeat it. A **`400`** is
different: it says you read the body and turned it down, the same body would earn the same answer,
so it is recorded as **refused** with your words and is never sent again. A 2xx with no `success`
field, or a body that is not JSON, counts as done — unless the connection finishes its calls on the
service's report.

**Reporting how a call went.** When a connection finishes its calls on the service's report, the call
your service is sent stays open after `/handle` answers. Your service tells the platform how the work
went by sending a report for the call record named in the request's `relationshipId`, at
`POST /api/relationships/{relationshipId}/report`:

- `received`: the service has the call. The platform stops sending it again; the call is still going.
- `completed`: the work is done. The call is finished.
- `failed`, with a reason: the work failed. The record keeps the reason, and this call is not sent
  again. If the connection calls again while its Thing stays in the state, a new call with its own
  `relationshipId` follows after the connection's wait. Otherwise a person can ask for it to be tried
  again.
- `stopped`, with a reason: a person stopped the work. The call waits until a person asks for it to be
  tried again.

From a C# service built on the services library:

```csharp
using vos.Service.Shared.ServiceCalls;

await client.ReportCallAsync(callRecordId, CallReport.Received);
// ... the work ...
await client.ReportCallAsync(callRecordId, CallReport.Completed);
// or, when it fails:
await client.ReportCallAsync(callRecordId, CallReport.Failed("the rainfall source answered nothing"));
```

A failed or stopped report cannot be made without its reason. If the call record is no longer waiting for that
report, for example because it has already finished, the call raises
`CallRecordNoLongerWaitingException`: stop sending that report.
[SERVICE_CONTRACT.md](SERVICE_CONTRACT.md) has what each answer to the report means.

Every call also carries a `Vos-Request-Id` header naming Mycelium's request-log entry for it, worth
quoting in your own log. It is new on every delivery. On an endpoint call the bearer token also names
the caller: `vos:caller`, and for a person `vos:caller_account` and `vos:caller_application_roles` (a
list); an anonymous call names nobody. Check the token's signature before trusting them.

**The same relationship can be delivered more than once.** When Mycelium
cannot confirm that a handler finished, it sends the relation again, and a handler that reconnects
after a break is sent what it missed while it was away. Each delivery is a separate call to your
`/handle`, and nothing in the payload says whether it is the first. `relationshipId` is the same on
every delivery of one relation, so it is the key to recognise a repeat by. Do the work once per
`relationshipId`, and answer 2xx to the repeat without doing it a second time.

C# handlers have a shared helper for this, `IdempotentExecution`:

```csharp
private readonly IdempotentExecution deliveries = new();

var ran = await deliveries.RunOnceAsync(request.RelationshipId, async () =>
{
    await WriteTheResultAsync(request);
});
```

The helper keeps a note against each `relationshipId` it has started work for — a **claim**, which is
the word its method names use. The first delivery takes the claim and runs your effect; a later one
finds it taken and does nothing, which is what makes `ran` false. An effect that throws gives its
claim back, so a delivery that failed is run again next time rather than being lost. (Not the
claims inside a JWT, further down this page — same word, different thing.)

Claims are kept in memory for one hour by default; pass a different window to the constructor. So
this guards against a burst of repeats, not against every repeat there will ever be: one delivered
after that window, or after the handler restarts, runs the work a second time. A record of what
completed that survives either belongs on the relation itself.

**`GET /health`** → `{ "status": "Healthy", "service": "YourService", "processId": <pid> }`, and anything else you
want to show, such as `requestsProcessed` — `processId` is what lets the platform measure a service it did not start
itself; the shared C# host answers these three for you.

**`GET /stats`** → `{ "service": "...", "version": "...", "requestsProcessed": <n>, "handlerId": "<uuid>", "myceliumUrl": "..." }`

**`POST /shutdown`** → `{ "message": "..." }`, then exit. Mycelium posts its stop to the
`stopEndpoint` you registered (to `/shutdown` on your port where you registered none), then checks your
`healthEndpoint` until it stops answering. A service still answering five seconds after accepting the
stop is reported as one that did not stop, so exit promptly once the answer is sent.

## Reading the model

A service reads the model by selector, through `vos.Service.Shared.Subscriptions.SubscriptionClient`
in C#. Pick the call by what the service does with the answer:

| The service | Call | Afterwards |
|---|---|---|
| needs the model once, for example to answer one `/handle` call about a catchment | `ReadSnapshotAsync(selector)` | nothing to release |
| keeps working from the model as it changes, for example recalculating a catchment when a flow meter changes | `SubscribeAsync(selector)`, then `StreamAsync` | `UnsubscribeAsync` when it stops |

Both take the same `SubscriptionSelector` and answer the same snapshot for it. Do not subscribe in
order to read once: the platform checks every open subscription on every write until it is closed.
The selector itself is described in [`SERVICE_CONTRACT.md`](SERVICE_CONTRACT.md) § "Selecting a slice".

## Inbound JWT validation

Validate the Bearer JWT on `/handle`, `/shutdown` and every other guarded route:

1. **Key** = `base64decode(VerificationKey)` → an elliptic-curve **public** key on the P-256 curve, in its SubjectPublicKeyInfo encoding. Most libraries read that directly; some want it wrapped in the `-----BEGIN PUBLIC KEY-----` envelope first.
2. **Algorithm** = ES256, and **name it**. Tell your library that ES256 is the only algorithm you accept rather than letting it honour whatever the token's header claims. See the warning below.
3. **Token claims** — check `iss` against the `--issuer` flag and `aud` against the `--audience` flag, and check `exp`/`nbf`, allowing **30 seconds** of clock difference.
4. **Token type** — `/shutdown` takes only a token whose `vos:token_type` is `service_stop`; every other guarded route refuses one with 403.

The header also carries `kid`, the name of the key that signed the token. A handler holds one key and can ignore it; it is there so Mycelium can accept a token signed by a previous key while a new one takes over.

**Name the algorithm, or the key you were given becomes a signing key.** Every handler holds the
verification key, and it is not a secret. A library that takes a raw key and trusts the token's own
`alg` header will check an `HS256` token using those same bytes as a shared secret — so
anyone holding the public key can mint a token that such a handler accepts. Several mainstream
libraries behave this way unless told otherwise. Name ES256 explicitly; a token claiming any other
algorithm, `none` included, must be refused.

Mycelium signs each `/handle` call with a short-lived (5-minute) service JWT carrying `iss`/`aud` and the request's `vos:model_id`; the platform validates this same token before the call, so your handler should apply the identical checks. Reject with 401 when any of the first three fails.

**Calling back into Mycelium.** If your handler writes back during `/handle` (Facts, Observations, relationships), authenticate those calls with the **inbound** request token, not the startup JWT from `Token` — otherwise a service process shared by several models writes to whichever model launched it. Handlers built on `MyceliumClientBase` need only one line for this: add `app.UseMyceliumModelToken()` after `UseAuthorization()`, and `GetTokenAsync()` prefers the bearer of the work in hand.

**Work that outlives the request.** A request bearer expires in 5 minutes, so anything you keep open past the call — a change subscription, most obviously — cannot use it. Exchange it through the token exchange at `POST /oauth/token` for one naming the same model with a full lifetime, and replace that before it expires; a subscription can sit quiet for longer than a token lives, and once it has lapsed there is no valid token left to ask with. `AddInputChangeRecompute` does all of this for you, including running each recompute under its own model's token so your handler writes back where the subject actually lives. Work a `/handle` call starts and that runs on after the answer — a simulation loop, a discovery run — takes `HeldModelToken.SwapFromTheCallAsync` while the call is still being answered and acts through its `ActAsync`; when Mycelium will not swap the token, answer `503` and start nothing, since the work would be refused partway through. Inside `ActAsync`, `HeldModelToken.Current` is the token the work in hand acts under, so work left to begin later, such as a queued run, can keep it.

## Deregistration & health

- Deregistering on shutdown is optional. A service may delete the registration it made itself at
  `DELETE /api/mycelium/services/{handlerId}`, and another service's is refused with `403`; without
  it, the broker's liveness monitor removes a registration after repeated failed health checks, unless
  the broker supervises the service.
- Keep `/health` fast and dependency-free — Mycelium uses it to decide a service started successfully.

## Authoring checklist

- [ ] Parse the `--key=value` flags; exit with a usage message if `--port` or `--myceliumUrl` is missing
- [ ] Refuse to start without a `VerificationKey`, `--issuer` or `--audience`
- [ ] Read `Token` (or `ApiKey`) and `VerificationKey` from configuration or the environment, not from the command line
- [ ] Generate a `handlerId` UUID at startup
- [ ] Get a token (the `Token` setting, or an `ApiKey` exchanged at `/oauth/token`) and `POST /api/mycelium/register`
- [ ] Swap the `Token` through the token exchange at `POST /oauth/token` before it expires (C# services: `builder.Services.AddLaunchToken`)
- [ ] Serve `/handle`, `/health`, `/stats`, `/shutdown`
- [ ] Serve `POST /models` if the service does background work in each model that holds it, and hold one token for each model
- [ ] Validate the inbound JWT on every guarded route (ES256 named explicitly, iss/aud/exp, 30 seconds of clock difference)
- [ ] Take only a stop token on `/shutdown`, and refuse one on every other guarded route
- [ ] Refuse a token whose recipient is not your own `--audience`, and one claiming any algorithm other than ES256
- [ ] Add `app.UseMyceliumModelToken()` so `/handle` callbacks use the request's model token
- [ ] Recognise a repeat delivery by its `relationshipId` and do the work only once
- [ ] Read the model once with `ReadSnapshotAsync`; subscribe only to follow changes, and unsubscribe when you stop
- [ ] Add tests for argument parsing and token checking (see any reference example)
