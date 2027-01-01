# Metabolism Microservice

## What It Does

The Metabolism service is a persistent daemon that simulates continuous resource flows in a VillageOS graph. It serves two predicates — `consumes` and `produces` — from a single program, told apart by a `--mode` command-line argument.

When a relationship like `Cottage-01 --[consumes]--> VillageElectricityPool` is created, Mycelium notifies the Metabolism service. The handler then runs a continuous loop: every N seconds, it decrements (or increments, for `produces`) a numeric property on the target thing. This turns VillageOS's static graph into a live simulation where resource quantities change over time.

**In concrete terms**: if a village has 5 homes that each `consumes` electricity from a shared pool, the Metabolism service runs 5 independent loops, each decrementing the pool's `quantity` property at its own rate. The pool's value drops in real-time, and any ranges defined on it (such as "Low Power Alert" when `quantity < 50`) evaluate automatically.

## Why This Architecture

### One program, two predicates

`consumes` and `produces` are mirror images — one decrements, the other increments. Rather than maintain two nearly-identical projects, a single `Metabolism` program accepts `--mode=consumes` or `--mode=produces`. The Service each predicate's connection `has` names its launch settings along `launchedWith`, and their `ServiceArguments` property tells Mycelium which mode to pass:

```json
{ "ServiceArguments": "--mode=consumes" }
```

> `ServiceArguments` is plain command-line text passed as written to the daemon at launch. A handler that
> needs startup context subscribes for it — see [`SERVICE_CONTRACT.md`](SERVICE_CONTRACT.md);
> no identifiers are passed to it at launch.

This means there are two running processes (on ports 7102 and 7103), but built from the same source.

### Daemon mode, not request-response

The handler doesn't do one thing and exit. It stays alive, running simulation loops for every relationship registered with it. This avoids the cost of starting a .NET process for each call, which is slow, and lets it maintain in-memory state about all active simulations.

### Live updates over the change stream

When someone changes a relationship property in the console (say, increasing `frequencySeconds` from 30 to 60), the handler hears about it as it happens over a subscription's change stream, sent as server-sent events (`SubscriptionClient`). It cancels the running simulation loop and restarts it with the new settings. No Mycelium round-trip, no re-invocation needed. The handler holds one subscription and keeps its membership in step with its simulations — adding the relationship's subject with an outgoing relationship rule when a simulation registers, because the broker resolves `ids` against Things only, and removing the relationship when it cancels, with the subject too when no running simulation shares it — so it streams exactly the changes it cares about. The stream reconnects by itself and resumes from `Last-Event-ID`, so no change is missed across a dropped connection. Where the broker no longer holds the subscription, as after a broker restart, the handler opens another and takes the edited values from its snapshot; a value a simulation already holds does not restart it.

### Staggered ticks

When a seed loads with 20 `consumes` relationships, all 20 get registered within milliseconds. If they all fired their first tick simultaneously, Mycelium would receive 20 API calls at once. The handler staggers initial ticks: each simulation waits `(registration_order * 200ms) + random_jitter` before its first tick, except one whose `startUtc` is still to come, which starts at that time. After that, each runs on its own independent timer.

## How It Works

### Startup sequence

```text
1. Parse the launch settings (--port, --myceliumUrl, --issuer, --audience and --mode from the command line; Token or ApiKey, and VerificationKey, from configuration)
2. Use the service JSON Web Token (JWT) from the Token setting, or the one exchanged for the ApiKey, for Mycelium authentication
3. Start ASP.NET minimal API on the given port (with Mycelium token validation via vos.Service.Auth)
4. Open a subscription to Mycelium for relationship property-change events
5. Wait for /handle requests from Mycelium (validated via Mycelium-signed request tokens)
```

The handler does **not** register itself with Mycelium: Mycelium launched it, tracks its process under the connection that binds it, and reaches it by calling `/handle` and `/health`.

### The `/handle` request

When a relationship using the `consumes` or `produces` predicate is created (or re-loaded from a seed), Mycelium POSTs to `/handle`:

```json
{
  "relationshipId": "abc-123",
  "subjectId": "cottage-guid",
  "targetId": "electricity-pool-guid",
  "subjectName": "Cottage-01",
  "targetName": "VillageElectricityPool",
  "properties": {
    "quantity": 0.5,
    "unit": "kWh",
    "frequencySeconds": 30,
    "propertyPath": "quantity"
  }
}
```

The `properties` field contains the relationship's own properties, sent inline so the handler doesn't need to call back to Mycelium to read them.

### Simulation lifecycle

Each `/handle` request creates one simulation loop in the `Metabolism` engine, except when Mycelium
will not swap the call's token for a longer-lived one: then it answers `503` and creates none. Each
tick writes under the swapped token, so a loop outlives the five-minute token the call arrived with.

```mermaid
stateDiagram-v2
    [*] --> delayed
    delayed --> waiting: delay elapsed
    waiting --> active: startUtc reached
    active --> active: tick every frequencySeconds
    active --> completed: endUtc reached
    delayed --> cancelled: re-registered / stopped
    waiting --> cancelled: re-registered / stopped
    active --> cancelled: re-registered / stopped
    delayed --> failed: the loop breaks
    waiting --> failed: the loop breaks
    active --> failed: the loop breaks
    completed --> [*]
    cancelled --> [*]
    failed --> [*]
    note right of delayed
      delayed is skipped when startDelaySeconds = 0;
      waiting is skipped when startUtc is not in the future.
    end note
```

**delayed**: If `startDelaySeconds > 0`, the loop sleeps for that duration first. Used to stagger different stages of a process (such as a greenhouse's water draw starts 10 seconds after its pump comes on).

**waiting**: If `startUtc` is in the future, the loop sleeps until that time.

**active**: The main loop. On each tick:

1. Send Mycelium one `POST /api/adjustments` with two entries: `quantity` is taken from the target's property (or added to it, for `produces`), and added to `total_consumed` (or `total_produced`) on the relationship. Mycelium writes both in one commit or refuses both, so the two always agree. A refused tick is logged, and its reason stands as `lastError` until a tick succeeds
2. Sleep for `frequencySeconds`

A `quantity` of zero pauses the flow: it still ticks, but sends nothing. Under zero, `/handle` answers `400`.

**completed**: A simulation reads `completed` only when its end time is reached.

**cancelled**: A simulation that is stopped, cancelled or registered again reads `cancelled`, wherever in its run the stop arrived.

**failed**: A simulation whose loop breaks, such as on a wait longer than the platform can count, reads `failed`. The reason stands as `lastError` and in the log. A refused tick does not break the loop. A change to one of its settings, or registering the relationship again, starts it again.

A wait of months or years is waited in steps of at most a day.

If a relationship is registered again (such as on seed reload), the previous simulation is cancelled and replaced.

### Changes while a simulation runs

The handler receives `RelationshipPropertyChanged` events over its Mycelium subscription. When a tracked property changes:

| Property | Effect |
|----------|--------|
| `quantity` | Changes the amount applied per tick; a change to under zero is refused and logged, and the amount is kept |
| `frequencySeconds` | Changes the tick interval; a change under one second is refused and logged, and the interval is kept |
| `unit` | Updates the unit label |
| `propertyPath` | Changes which property on the target is modified |
| `startDelaySeconds` | Changes the initial delay |

A change to `startUtc` or `endUtc` does not reach a running simulation. It counts when the relationship is registered again.

The `Metabolism.UpdateProperty` method takes a lock, so that properties changed in quick succession do not overwrite each other's change (such as a user updating both `quantity` and `frequencySeconds` in the console). Each change cancels the current loop and starts a fresh one with the updated settings.

## Code Structure

```text
vos.Service.Metabolism/
├── Program.cs                          # Entry point, wiring
├── Configuration/
│   ├── MetabolismLaunchSettings.cs     # the shared launch settings plus --mode
│   └── ResourceDirection.cs            # what consuming and producing each mean
├── Models/
│   ├── HandleRequest.cs                # /handle request payload
│   └── SimulationConfig.cs             # Simulation loop parameters
├── Services/
│   ├── MyceliumClient.cs                 # HTTP write calls to Mycelium (quantity/increment)
│   ├── MetabolismSubscriptionService.cs  # the subscription: streams changes and keeps what it follows
│   ├── Metabolism.cs                   # Simulation loop engine
│   └── HandleRequestProcessor.cs       # Request validation + config extraction
├── Helpers/
│   └── JsonValueUnwrapper.cs           # Reads a value out of the platform's typed envelope
└── Endpoints/
    └── EndpointMapper.cs               # HTTP endpoint definitions
```

### Key classes

**`Metabolism`** — The simulation engine. Holds a `ConcurrentDictionary<string, SimulationEntry>` keyed by relationship ID. Each entry has its own async loop running in a `Task`. Handles registration, cancellation, property changes while running, and an orderly shutdown.

**`MyceliumClient`** — HTTP communication with Mycelium: the service token from the `Token` startup setting, or the one exchanged for an `ApiKey`, and the quantity increment and decrement calls.

**`MetabolismSubscriptionService`** — Hosted service owning the subscription: streams `RelationshipPropertyChanged` events into the engine and keeps the subscription's membership in step with registered simulations: on Register it adds the relationship's subject with an outgoing relationship rule; on Cancel it removes the relationship, and the subject when no running simulation shares it.

**`HandleRequestProcessor`** — Pure extraction logic. Takes a `HandleRequest`, extracts a `SimulationConfig` with the defaults listed under Relationship Properties, and registers it with Metabolism. The `ExtractConfig` method is `internal static` and side-effect-free, making it testable.

**`SimulationEntry`** — Runtime state for one simulation: the config, a `CancellationTokenSource`, tick count, last tick time, status string, and last error message.

## HTTP Endpoints

| Endpoint | Method | Purpose |
|----------|--------|---------|
| `/handle` | POST | Register a relationship for simulation |
| `/simulations` | GET | List all simulations with status and tick counts |
| `/simulations/{relationshipId}` | DELETE | Cancel a specific simulation |
| `/health` | GET | Health check (active/total simulation counts) |
| `/stats` | GET | Service metadata (handler ID, Mycelium URL, version) |
| `/shutdown` | POST | Stop all simulations, exit |

`/handle` and both `/simulations` routes need a token addressed to the service.

## Relationship Properties

These are set on the relationship (not the things) and control the simulation:

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `quantity` | number | 1.0 | Amount per tick |
| `propertyPath` | string | `"quantity"` | Which property on the target thing to modify |
| `unit` | string | `""` | Unit label (for logging and display) |
| `frequencySeconds` | number | 60 | Seconds between ticks: at least 1, fractions allowed. Under 1, `/handle` answers `400` |
| `startDelaySeconds` | number | 0 | Delay before simulation begins |
| `startUtc` | ISO 8601 | now | When to start ticking |
| `endUtc` | ISO 8601 | 2099-12-31 | When to stop |

A date with an offset is converted to UTC, and one without an offset is read as UTC. A date that cannot
be read is refused: `/handle` answers `400` and names the property.

> **Typed envelopes, everywhere**: every property value the platform reads — in a seed, a fragment or a write route, on a Thing or a relationship — is a typed envelope, `{"typeInfo": "vos.Decimal", "value": 5.0}`; a bare value is refused. Use `vos.Decimal` for `quantity`, `frequencySeconds` and `startDelaySeconds`, since an integer type truncates a decimal increment to nothing. The platform Field Guide's seed chapter has the envelope in full.

## How to Use

### 1. Define the connections and their services in your seed

Each predicate names a connection, and the connection `has` a Service. The platform calls a connection
for a relationship only when the relationship's predicate names that connection along the predicate the
`NotifiedConnection` role binds (`notifies` in the platform template); a predicate that names no
connection calls nothing, even when it is a connection itself. The services share one prototype and hold
only their own ports. The program stands on the prototype's launch settings, and each service's mode on
launch settings of its own beneath them:

```json
{ "Name": "consumes", "Properties": { } }
{ "Name": "produces", "Properties": { } }
{ "Name": "consumes connection", "Properties": { } }
{ "Name": "produces connection", "Properties": { } }

{ "Name": "Metabolism prototype", "IsArchetype": true, "Properties": { } }
{ "Name": "consumes service", "Properties": {
    "ServicePort": { "typeInfo": "vos.LongInteger", "value": 7102 },
    "AutoStart":   { "typeInfo": "vos.Boolean", "value": true } } }
{ "Name": "produces service", "Properties": {
    "ServicePort": { "typeInfo": "vos.LongInteger", "value": 7103 },
    "AutoStart":   { "typeInfo": "vos.Boolean", "value": true } } }

{
  "Name": "Metabolism launch settings",
  "IsArchetype": true,
  "Properties": {
    "ServiceAssembly": { "typeInfo": "vos.String", "value": "vos.Service.Metabolism" }
  }
}
{ "Name": "consumes launch settings", "Properties": {
    "ServiceArguments": { "typeInfo": "vos.String", "value": "--mode=consumes" } } }
{ "Name": "produces launch settings", "Properties": {
    "ServiceArguments": { "typeInfo": "vos.String", "value": "--mode=produces" } } }
```

Relationships wire them: `consumes notifies "consumes connection"`, `"consumes connection" is
PlatformServiceConnection`, `"consumes connection" triggeredBy graph`, `"consumes connection" has
"consumes service"`, `"consumes service" is "Metabolism prototype"`, `"Metabolism prototype" is Service`,
`"Metabolism prototype" launchedWith "Metabolism launch settings"`, `"Metabolism launch settings" is
LaunchSettings`, `"consumes service" launchedWith "consumes launch settings"`, `"consumes launch settings"
is "Metabolism launch settings"` — and the same for `produces`. The prototype also declares what the program writes: it relates along
the predicate the `writesPropertiesOf` role binds to each kind whose `quantity` it changes, and along
the predicate the `writesRelationship` role binds to two Things of the kind the `RelationshipWrite`
role binds, one for `consumes` and one for `produces`. Each of those names its predicate (`along`), the
kinds the relationship starts at (`from`) and the kinds it ends at (`reaching`). Mycelium refuses the
service's writes to any other kind, along any other predicate and between any other kinds. The `LaunchSettings` archetype carries the
`ExecutablePathTemplate` that turns `ServiceAssembly` into a path. The `Service` archetype relates to the `daemon` run
mode; the trigger and the run mode are Things the seed declares, never words on a connection. The full shape, and the roles the platform finds the archetypes through, are in
[`RELATIONSHIP_SERVICES.md`](RELATIONSHIP_SERVICES.md#platformserviceconnection--service-configuration).

`AutoStart: true` is important: when a seed is loaded, Mycelium starts the service and calls its handler for every relationship the seed already holds. A service that sets `SentItsRelationshipsAtLoad` to false is started but not sent them. Since simulation state is in-memory (not serialized), simulations must be re-started on every load.

### 2. Create a resource pool

```json
POST /api/things
{
  "Name": "VillageElectricityPool",
  "Properties": {
    "quantity": { "typeInfo": "vos.Decimal", "value": 1000.0 },
    "unit":     { "typeInfo": "vos.String",  "value": "kWh" }
  }
}
```

Then relate the pool along `is` to a kind the prototype declares its writes for, and the consumer to a kind
the prototype's `consumes` write starts at. Mycelium refuses the service's writes to any other Thing.

### 3. Create a consumer

```json
POST /api/relationships
{
  "SubjectId": "{home-id}",
  "PredicateId": "{consumes-predicate-id}",
  "TargetId": "{electricity-pool-id}",
  "Properties": {
    "quantity":         { "typeInfo": "vos.Decimal", "value": 0.5 },
    "unit":             { "typeInfo": "vos.String",  "value": "kWh" },
    "frequencySeconds": { "typeInfo": "vos.Decimal", "value": 10 }
  }
}
```

Mycelium will auto-start the Metabolism service (if not already running), call `/handle`, and the simulation begins. Every 10 seconds, the pool's `quantity` drops by 0.5.

### 4. Run manually (for development/debugging)

```bash
ApiKey=vos_sk_... VerificationKey=<base64-public-key> dotnet run --project vos.Service.Metabolism -- \
  --port=7102 --myceliumUrl=https://localhost:7243 \
  --issuer=VillageOS --audience=<recipient-name> --mode=consumes
```

A handler started by hand needs a credential of its own to call Mycelium: an API key with the
`service` role, as [`SERVICES.md` §12](SERVICES.md) creates one. It refuses to start without the
`VerificationKey`, which [`RELATIONSHIP_SERVICES.md`](RELATIONSHIP_SERVICES.md#obtaining-verificationkey)
says how to obtain. Then check status:

```bash
curl http://localhost:7102/health
curl -H "Authorization: Bearer <token>" http://localhost:7102/simulations
```

### 5. Monitor and adjust live

Change one of the properties listed under [Changes while a simulation runs](#changes-while-a-simulation-runs) in the console or through the API — the handler picks it up over its subscription and adjusts immediately. No restart needed.

## Shutdown

On `ApplicationStopping`:

1. All simulation loops are cancelled via their `CancellationTokenSource`
2. `Task.WhenAll` waits for all loops to finish
3. The subscription is cancelled and unsubscribed

The handler has no registration to withdraw. Mycelium tracks it under the
connection that binds it, and shows it as stopped while its process is not
running.

Mycelium can also trigger shutdown by POSTing to `/shutdown`, which follows the same sequence.

## Logging

Logs go to `logs/metabolism-{mode}-YYYYMMDD.log` (rolling daily), in the folder `--logDirectory` names or four folders above the build output. Every line also goes to the console, in every environment, because whatever started the service captures its standard output.
