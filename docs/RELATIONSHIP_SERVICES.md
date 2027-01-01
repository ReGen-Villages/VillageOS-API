# VillageOS Relationship Services

## Overview

A predicate can name a connection, and a connection is bound to a service. When a relationship is created through a predicate that names one, Mycelium launches (or contacts) a long-running service process that performs the predicate's behavior. A predicate that names a connection is a **handled predicate**, and the connection's service is its **handler**.

All handlers run in the **`daemon`** run mode: a process that stays running between relationships, rather than one started for each. That saves the start-up time on every call and lets a service keep working between calls, as resource simulation does. Mycelium starts a handler the first time it is needed, checks its health, and asks it to stop at shutdown.

The relationship services the shipped village seed declares are:

| Predicate | Handler | Behavior |
|-----------|---------|----------|
| `consumes` | `vos.Service.Metabolism --mode=consumes` | Continuous resource decrement simulation |
| `produces` | `vos.Service.Metabolism --mode=produces` | Continuous resource increment simulation |

> **Built-in: `is`.** Type inheritance (property + range **resolution**) is handled by Mycelium itself, not by a microservice: it is a walk over the graph Mycelium holds in memory, and a call to a service would only add time. See [Built-in `is` inheritance](#built-in-is-inheritance) below.

Additionally, VillageOS has **passive (structural) predicates** that have no handler:

| Predicate | Behavior |
|-----------|----------|
| `contains` | Structural containment (such as IfcBuilding contains IfcStorey). No handler — relationships are purely structural. Used by the console to discover child elements for 3D rendering |
| `aggregates` | Structural aggregation (such as IfcSite aggregates IfcBuilding). Same as `contains` — no handler, purely structural |

Passive predicates are created as regular predicate things that name no connection. They participate in graph queries and console rendering but do not trigger any microservice behavior.

### PlatformServiceConnection / Service model

A predicate that calls a service names a **connection** along the predicate the `NotifiedConnection` role binds (`notifies` in the platform template). The connection is a **PlatformServiceConnection** that **has** a **Service**; the Service or its prototype names the **launch settings** it is started with. All four are ordinary model Things related by predicates — Mycelium resolves them by walking the `is`-chain and never hardcodes type names: the connection archetype is the Thing the `Connection` role binds, the service archetype the Thing the `Service` role binds, so a model may call them what it likes. A predicate that names no connection calls nothing, even when it is a connection itself.

```text
notifiedConnection role ─binds→ notifies
consumes ─notifies→ consumes connection      ← the predicate names its connection
produces ─notifies→ produces connection

connection role ─binds→ PlatformServiceConnection   ← archetype: a routed connection
  ← is ─ consumes connection ─has→ consumes service ─is→ Metabolism prototype
  ← is ─ produces connection ─has→ produces service ─is→ Metabolism prototype
  consumes connection ─triggeredBy→ graph    ← a ConnectionTrigger Thing: graph, http, or state
  produces connection ─triggeredBy→ graph

service role ─binds→ Service {ServicePort, AutoStart}               ← archetype: the process
  Service ─runsAs→ daemon               ← a ServiceRunMode Thing; daemon is the only mode implemented
  ← is ─ Metabolism prototype                                       ← shared definition (one program)
            ← is ─ consumes service {ServicePort, AutoStart}        ← per-instance overrides
            ← is ─ produces service {ServicePort, AutoStart}

launchSettings role ─binds→ LaunchSettings {ExecutablePathTemplate, ServiceArguments}   ← archetype: what is started
  LaunchSettings ─is→ ProtectedCategory
  ← is ─ Metabolism launch settings {ServiceAssembly}               ← the program
            ← is ─ consumes launch settings {ServiceArguments}      ← per-service arguments
            ← is ─ produces launch settings {ServiceArguments}

serviceLaunchSettings role ─binds→ launchedWith
  Metabolism prototype ─launchedWith→ Metabolism launch settings
  consumes service ─launchedWith→ consumes launch settings
  produces service ─launchedWith→ produces launch settings

is, binds                                   ← built in; in-process, name no connection
has, feeds, powers, ...                     ← passive predicates (name no connection)
```

- **PlatformServiceConnection** (archetype): a Thing that routes to a service. Its **trigger** is a Thing it relates to along the predicate the `Trigger` role binds (`triggeredBy` above), never a word on the connection — a seed that declares the `Trigger` role and still carries a `trigger` property is refused. The trigger is the Thing one of these roles binds, whatever it is named: `GraphTrigger` (`graph` above: fired when a relationship is created through a predicate that names the connection), `HttpTrigger` (`http`: a subdomain, reached via `POST /api/endpoints/{subdomain}`), or `StateTrigger` (`state`: fired when a Thing enters a state — the connection relates to the range Thing it watches along the predicate the `StateWatch` role binds, the range relates to the archetype it judges, and every Thing that `is` that archetype fires it). A connection with no trigger of its own takes the nearest one up its `is` chain. A predicate that calls a service, like `consumes`, names its connection along `notifies`. A service that needs to be told once about one Thing entering one state, rather than about every Thing of an archetype, writes a **watching Thing** instead — see [Being told once: a watching Thing](SERVICE_CONTRACT.md#being-told-once-a-watching-thing).
- **Service** (archetype): the microservice process. Carries `ServicePort` and `AutoStart`, and reaches its **run mode** along the predicate the `RunMode` role binds (`runsAs` above) — a Thing, not a word, and the one the platform implements is the Thing the `DaemonRunMode` role binds (`daemon` above).
- **LaunchSettings** (the archetype the `LaunchSettings` role binds): which program a service is started from, and with which arguments. Carries `ExecutablePathTemplate` (or a stated `ExecutablePath`), `ServiceAssembly` and `ServiceArguments`. A service, or the nearest Thing above it that names any, names its settings along the predicate the `ServiceLaunchSettings` role binds (`launchedWith` above). Settings may be beneath other settings, and each value is taken from the nearest that states it. The archetype `is` what the `ProtectedCategory` role binds, so only an administrator reads or changes launch settings. None of these values is stated on a service: a seed that does so is refused.
- **Shared prototype** (such as `Metabolism prototype`): a Service holding one program's shared values. It names the launch settings that state its `ServiceAssembly`, which the `ExecutablePathTemplate` composes into a path by replacing `{service}`, and relates along the predicates the `writesPropertiesOf`, `makesThingsOf` and `writesRelationship` roles bind to what the program writes; concrete services `is` it and override only per-instance values (`ServicePort`, `AutoStart`, and the arguments on launch settings of their own). So `consumes connection` and `produces connection` share one program definition but bind two distinct services.
- **PlatformServiceConnection `has` Service**: the predicate the `runsOn` role binds, `has` in every shipped template; the service is the Thing the connection reaches along it that is (transitively) a `Service`, never found by predicate name.
- **Built-in `is` and `binds`**: in-process (Mycelium's `is`-inheritance and the range engine; a role Thing reaching the one Thing playing it along `binds`); neither names a connection.
- **Passive predicates** (`contains`, `aggregates`, `has`, …): name no connection; no service.

At seed load, Mycelium discovers connections by transitive `is`-membership of the archetype the `Connection` role binds, and sends each relationship already in the model through a predicate naming a graph connection whose bound Service has `AutoStart: true`. At runtime, the service broker resolves the bound Service to build the daemon's settings.

---

## Architecture

### System Diagram

```mermaid
flowchart TB
    subgraph Mycelium["VillageOS Mycelium (https://localhost:7243)"]
        API[REST API + change streams]
        DSB[the service broker]
        DLM[the daemon lifecycle manager]
        DST[daemon state tracking]
        ESF[the endpoint forwarder]
    end

    subgraph Handlers["Relationship Service Daemons"]
        CONS["Metabolism\n--mode=consumes\n(port 7102)"]
        PROD["Metabolism\n--mode=produces\n(port 7103)"]
    end

    subgraph EndpointSvcs["Endpoint Service Daemons"]
        ECHO["Echo\n(port 7110)"]
    end

    Client([Client / console]) -->|"POST /api/relationships"| API
    Client -->|"POST /api/endpoints/{subdomain}"| API
    API -->|"is predicate: in-process"| VRS["is-resolution + range engine"]
    API -->|"other predicates"| DSB
    API -->|"endpoint request"| ESF
    DSB -->|"lazy-start + POST /handle"| DLM
    ESF -->|"lazy-start + forward"| DLM
    DLM -->|"health check + launch"| DST
    DST -->|"launch process"| CONS & PROD & ECHO
    DLM -->|"POST /handle"| CONS & PROD & ECHO

    CONS & PROD -->|"POST /api/adjustments"| API

    ECHO -->|"POST /api/mycelium/register"| API
```

### How Relationship Services Work

1. **PlatformServiceConnection + Service definition**: A predicate that calls a service names a connection along `notifies`. The connection `is PlatformServiceConnection`, is `triggeredBy` the `graph` trigger, and `has` a Service Thing. The service and the launch settings it names carry the handler configuration (typically through a shared prototype):
   - `ExecutablePathTemplate` -- on the `LaunchSettings` archetype, a path with a `{service}` placeholder that the `ServiceAssembly` on each program's launch settings fills; a stated `ExecutablePath` wins where both are present. `.dll` files are run via `dotnet`, and `.py` files via `python3`. A relative path resolves from the folder Mycelium runs in, not from the seed file, so a service built in another repository needs a path that climbs out of Mycelium's own; a composed path naming no file refuses the seed at load.
   - `ServicePort` -- on the service, the port for the daemon to listen on
   - `ServiceArguments` -- on the launch settings, extra command-line arguments (such as `--mode=consumes`) passed verbatim to the daemon.
   - the run mode -- a Thing reached through `runsAs`, declared on the `Service` archetype and inherited; `daemon` is the only one implemented
   - what the program writes -- on the shared prototype, relationships along the predicate the `writesPropertiesOf` role binds to each kind whose values the program writes, along the one the `makesThingsOf` role binds to each kind it gives a Thing, and along the one the `writesRelationship` role binds to a Thing for each relationship it writes. That Thing is of the kind the `RelationshipWrite` role binds; it names one predicate (`along`), the kinds the relationship may start at (`from`) and the kinds it may end at (`reaching`), and one such Thing must cover the predicate and both ends together. A kind beneath a named kind is covered. Mycelium judges every write made with the service's token against them and refuses anything else whole, with `403` and the reason; only the platform's own records, such as pipeline runs and service call completions, are open to every service. The service token carries no scope: it names the model and the service, and a handler cannot reach another model. A seed that leaves a `TokenScope` on a service is refused.
   - `AutoStart` -- boolean (default `false`). When `true`, Mycelium registers the handler at seed load and invokes it for all existing relationships using this connection. When `false` or absent, the handler is invoked lazily when new relationships are created at runtime

2. **Lazy Startup**: When a relationship using a handler predicate is created, the service broker delegates to the shared daemon lifecycle manager:
   - Attempts to POST to the daemon's `/handle` endpoint
   - If connection is refused, launches the daemon process automatically
   - Polls the `/health` endpoint, waiting longer between each poll, until healthy
   - Retries the original `/handle` call once the daemon is ready

3. **Handler Invocation**: Mycelium POSTs to `/handle` with relationship details:

   ```json
   {
     "relationshipId": "guid",
     "subjectId": "guid",
     "targetId": "guid",
     "subjectName": "Cottage-01",
     "targetName": "VillageElectricityPool",
     "properties": { "quantity": 0.01, "unit": "kWh", "frequencySeconds": 30 }
   }
   ```

   The `properties` field contains the relationship's `OwnProperties` so the handler does not need to call back to Mycelium during initial processing.

   When the relationship arrives inside a `POST /api/model/fragment` batch, invocation happens only after the whole fragment is applied — every Thing, relationship, and property value in the batch is readable, and derived properties are recomputed — and the services of several handled relationships in one fragment are called in creation order. A handler never observes a half-applied fragment.

4. **Health and registration**: Mycelium knows a handler the model declares from that declaration, launches it, and polls its `/health`. A service started outside Mycelium announces itself with a registration call, and the liveness monitor removes the registration of one that has stopped answering. Both are the same for all microservices and are documented in [`SERVICES.md` §5 and §8](SERVICES.md) and, on the platform side, in the *Services* chapter of the Field Guide — not repeated here.

### Handler startup context

`ServiceArguments` carries plain command-line flags (such as `--mode=consumes`) passed verbatim to the daemon.
A handler obtains the objects it operates on by **subscribing** — a snapshot, then the live change stream
(see [`SERVICE_CONTRACT.md`](SERVICE_CONTRACT.md) § Subscriptions). No identifiers are passed to
it at launch.

> **Handler lifecycle internals** — how Mycelium supervises the daemon and invokes the handler
> per relationship — live in the platform's Field Guide (the *Services* chapter), on the VillageOS repository's wiki.

## Built-in `is` inheritance

The `is` predicate is VillageOS's type system. Linking a thing to a type with an `is` relationship copies **nothing**: inheritance is **resolved on read** by walking the `is` chain inside Mycelium. No service, no HTTP call, and nothing duplicated in memory or on disk.

### How it resolves

- **Inherited properties are live defaults.** An inherited property the instance hasn't set resolves, on read, to the type's *current* value. Change a value on the type and every instance that hasn't set its own sees the new value immediately — there is nothing to re-copy.
- **The first write makes a per-instance override.** When an instance sets a value for an inherited property, VillageOS records a per-instance copy (an *override*) on that instance and leaves the type untouched. Reads then return the override; the type's default still flows to every other instance. This is **write isolation** — one instance can never change the value another instance sees.
- **Retracting the name gives the type's value back.** Deleting that property on the instance removes the override, and the instance resolves the type's live value again. The type is untouched either way.
- **Ranges resolve the same way.** A type's ranges apply to its instances by walking the `is` chain at evaluation time; they are not stored on the instance. When an inherited value changes, the affected ranges re-evaluate.
- **Transitive.** Resolution follows the whole chain (`Cottage-01 is Cottage is Dwelling`), and type-membership tests walk it too.
- **Classification.** The console uses `is` relationships to determine node types and colors.

### Reading properties: own, inherited, effective

Every property a thing exposes falls into one view. To a consumer a thing **has properties** — the distinction is provenance carried on each one, not a separate list:

- **Own** — stored directly on the thing.
- **Inherited** — resolved from an ancestor via the `is` chain; a live default the thing never set.
- **Override** — an inherited *name* the thing set its own value for. On read it wins and reads back as own; write isolation keeps the ancestor's default flowing to every other instance.
- **Effective** — the resolved set a read returns: own + inherited, own/overrides winning. This is what a consumer should read.

Two endpoints serve the resolved (effective) view. Both tag each property with `IsInherited` and `InheritedFrom` (the source id), and key inherited properties by qualified path (`Home.energy_rating`) so the lineage is visible:

| Endpoint | Scope | Use |
|----------|-------|-----|
| `GET /api/things/{id}/properties` | one thing | a selected thing's full resolved view (such as a detail panel) |
| `GET /api/things/properties?scope={effective\|own\|inherited}` | all things, one call | bulk read-only surfaces (property search) that need the full inherited view without a request per thing. `effective` (default) includes overrides as the winning value. Add `?ids=` with a comma-separated list to narrow the answer to those things. |

Do **not** reconstruct the effective view from a thing's raw stored own + overrides — that misses inherited defaults the instance never set. Read it from these endpoints, which resolve the `is` chain server-side.

`?ids=` pairs with a narrowed model load: a client that asked `GET /api/things` for only the properties it draws with fills in the rest for the things it is actually showing, rather than re-reading the whole model. An identifier matching no thing is absent from the answer rather than failing the call — the set usually comes from a selection, and one deleted thing should not lose the others.

### Naming rules (checked on write)

A name resolves to one property, so a few rules keep resolution unambiguous. A live API write that would break one is rejected:

- A property name may contain **letters, digits and underscore only**. Every other character is read as structure by the criteria language, so a name containing one would be stored where no criteria, derived property or reference path could name it. A dot is the sharpest case: it separates the parts of a qualified `Type.property` path, so a dotted name and a dotted path would be indistinguishable. Producers that build a name out of source data (the IFC importer, for one) sanitize it — `Dimensions` + `Area` is stored as `Dimensions_Area`.
- A thing may not **own** a property whose name it already **inherits** — set a value instead, which creates an override.
- Establishing `is` may not pull in an inherited property whose name the thing already owns.
- A property name may not equal the name of a type it inherits from (that would make a qualified `Type.property` path ambiguous).

### Example

```text
Cottage-01 --[is]--> Cottage
```

- `Cottage-01` immediately resolves `Cottage`'s property values and ranges — no copy is made.
- Setting a value on `Cottage-01` for one of those properties stores an override on `Cottage-01`; `Cottage` is unchanged, and its default still reaches every other cottage.
- `Cottage-01`'s ranges evaluate against its resolved values and re-evaluate when those values change.
- `Cottage-01` is classified as a `Cottage` in the console.

### Predicate configuration

```json
{ "Name": "is", "Properties": {} }
```

It names no connection — `is` is a plain thing; Mycelium recognizes its name and resolves inheritance in-process.

### Seed load

A seed stores only **overrides** in each thing's inherited-property set; unset defaults resolve through the `is` chain at read time. Loading a seed therefore wires the `is` relationships and applies any overrides — it does not copy defaults onto instances, and ranges likewise resolve from the chain.

---

## `consumes` / `produces` Handlers -- Resource Simulation

**Location**: `vos.Service.Metabolism/` (one handler for both predicates). Implementation details are in [`METABOLISM.md`](METABOLISM.md).
**Ports in the shipped village seed**: 7102 (`consumes`), 7103 (`produces`)

Both `consumes` and `produces` are handled by a single `Metabolism` program, differentiated by the `--mode=consumes` or `--mode=produces` command-line argument. The `ServiceArguments` on the service's launch settings pass this mode to Mycelium, which appends it when launching the daemon.

### Built-in Behaviors

- **Continuous Simulation**: Registers relationships for ongoing resource flow (not one-shot)
- **Configurable Frequency**: Each relationship ticks at its own interval
- **Staggered Startup**: Initial ticks are offset by `(registrationOrder * 200ms) + random(0..500ms)` so the loops do not all fire at once
- **Mode-based Operation**: `consumes` mode lowers the target property, `produces` mode raises it
- **Per-relationship Tracking**: The same request raises `total_consumed` or `total_produced` on the relationship itself. Mycelium writes both values in one commit or refuses both, so the running total always agrees with what the target gave or took. Both are durable `PropertyValueAsserted` Facts, so they survive a restart — see [Write model: everything is a Fact](#write-model-everything-is-a-fact).

### Relationship Properties

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `quantity` | number | 1.0 | Amount per tick. Zero pauses the flow. Under zero, `/handle` answers `400` |
| `propertyPath` | string | `"quantity"` | Property path to modify on the target |
| `unit` | string | `""` | Unit label for logging |
| `frequencySeconds` | number | 60 | Seconds between ticks: at least 1, fractions allowed. Under 1, `/handle` answers `400` |
| `startDelaySeconds` | number | 0 | Initial delay in seconds before `startUtc` is considered. The first tick will not fire until this delay has elapsed |
| `startUtc` | string (ISO 8601) | now | When to begin simulation (evaluated after `startDelaySeconds`) |
| `endUtc` | string (ISO 8601) | 2099-12-31 | When to stop simulation |

A date with an offset is converted to UTC, and one without an offset is read as UTC. A date that cannot be
read is refused: `/handle` answers `400` and names the property.

> **Typed envelopes, everywhere**: every property value the platform reads — in a seed, a fragment or a write route — is a typed envelope, `{"typeInfo": "vos.Decimal", "value": 5.0}`; a bare value is refused. Use `vos.Decimal` for `quantity`, `frequencySeconds` and `startDelaySeconds`, since an integer type truncates a decimal increment to nothing.

### PlatformServiceConnection + Service Configuration

Each predicate that calls a service names its own connection, a `PlatformServiceConnection` that is
`triggeredBy` the `graph` trigger and `has` a `Service`; the Service `is` a shared prototype whose launch
settings state the program. The predicates and the connections hold nothing of their own:

```json
{ "Name": "consumes", "Properties": { } }
{ "Name": "produces", "Properties": { } }
{ "Name": "consumes connection", "Properties": { } }
{ "Name": "produces connection", "Properties": { } }
{ "Name": "graph", "Properties": { } }
```

with `graph is ConnectionTrigger`, `"consumes connection" triggeredBy graph` and
`"produces connection" triggeredBy graph`, the `GraphTrigger` role binding `graph` and the `Trigger`
role binding `triggeredBy`. Both services `is` one shared prototype, whose launch settings name the program:

```json
{ "Name": "Metabolism prototype", "IsArchetype": true, "Properties": { } }
{
  "Name": "Metabolism launch settings",
  "IsArchetype": true,
  "Properties": {
    "ServiceAssembly": { "typeInfo": "vos.String", "value": "vos.Service.Metabolism" }
  }
}
```

The `LaunchSettings` archetype above those settings carries the `ExecutablePathTemplate` the assembly name
is composed into. The `Service` archetype relates through `runsAs` to the `daemon` run mode. Each concrete
service holds only per-instance overrides, and its arguments stand on launch settings of its own:

```json
{ "Name": "consumes service", "Properties": {
    "ServicePort": { "typeInfo": "vos.LongInteger", "value": 7102 },
    "AutoStart":   { "typeInfo": "vos.Boolean", "value": true } } }
{ "Name": "produces service", "Properties": {
    "ServicePort": { "typeInfo": "vos.LongInteger", "value": 7103 },
    "AutoStart":   { "typeInfo": "vos.Boolean", "value": true } } }
{ "Name": "consumes launch settings", "Properties": {
    "ServiceArguments": { "typeInfo": "vos.String", "value": "--mode=consumes" } } }
{ "Name": "produces launch settings", "Properties": {
    "ServiceArguments": { "typeInfo": "vos.String", "value": "--mode=produces" } } }
```

Relationships wire them (per predicate): `consumes notifies "consumes connection"`,
`"consumes connection" is PlatformServiceConnection`, `"consumes connection" has "consumes service"`,
`"consumes service" is "Metabolism prototype"`, `"Metabolism prototype" is Service`,
`"Metabolism prototype" launchedWith "Metabolism launch settings"`, `"Metabolism launch settings" is
LaunchSettings`, `"consumes service" launchedWith "consumes launch settings"`, `"consumes launch settings"
is "Metabolism launch settings"`. The prototype
also declares what the program writes, along the predicates the `writesPropertiesOf`, `makesThingsOf`
and `writesRelationship` roles bind; without them the service writes nothing but the platform's own records.

### Metabolism

The `Metabolism` class manages all active simulation loops using a `ConcurrentDictionary<string, SimulationEntry>`. Each registered relationship gets its own async loop:

1. **Start delay**: If `startDelaySeconds > 0`, the loop waits for that duration first (status: `delayed`). No ticks fire during this phase
2. **Wait for start time**: After the delay, if `startUtc` is still in the future, the loop delays until then (status: `waiting`)
3. **Stagger initial tick**: If `startUtc` is already past, waits `(order * 200ms) + jitter` to prevent all simulations from firing simultaneously
4. **Tick loop**: Calls `MyceliumClient.MoveQuantityAsync()` at the configured frequency (status: `active`)
5. **Ending**: The loop exits when `endUtc` is reached, and the simulation reads `completed`. A simulation that is stopped, cancelled or registered again reads `cancelled`, wherever in its run the stop arrived. One whose loop breaks reads `failed`, with the reason in `lastError` and in the log
6. **Re-registration**: If a relationship is registered again, the previous simulation is cancelled and replaced

Simulation states: `delayed` -> `waiting` -> `active` -> `completed`, or `cancelled` or `failed` from any of them. The `delayed` state is skipped when `startDelaySeconds` is 0.

### Live changes to a simulation's settings

The Metabolism service follows Mycelium's change stream
(`GET /api/subscriptions/{id}/stream`, server-sent events) for `RelationshipPropertyChanged` events — via
`MetabolismSubscriptionService`, built on the shared `Subscriptions.SubscriptionClient`. A change to a
simulation's settings therefore takes effect **without restarting the handler**:

1. **Connection**: the client opens a subscription with an `Authorization: Bearer` header and reconnects on its own, resuming from `Last-Event-ID` so no change is missed across a dropped connection. Where the broker no longer holds the subscription, as after a broker restart, Metabolism opens another and takes the edited values from its snapshot; a value a simulation already holds does not restart it
2. **Event subscription**: listens for `RelationshipPropertyChanged(relId, propertyName, newValue)` and raises a C# event
3. **Metabolism integration**: the engine subscribes to the event and updates running simulation loops when `quantity`, `frequencySeconds`, `startDelaySeconds`, `unit`, or `propertyPath` changes
4. **User workflow**: change a relationship property in the console (such as raising `frequencySeconds` from 30 to 60) → the handler picks up the change as it happens and adjusts the tick interval

### Handler Endpoints

| Endpoint | Method | Description |
|----------|--------|-------------|
| `/handle` | POST | Register a relationship for continuous simulation |
| `/simulations` | GET | List all simulations with tick counts and status |
| `/simulations/{relationshipId}` | DELETE | Cancel a specific simulation |
| `/health` | GET | Health check with active/total simulation counts |
| `/stats` | GET | Service statistics |
| `/shutdown` | POST | Stop all simulations and exit |

### Example

```text
Home-1 --[consumes quantity=0.01, frequencySeconds=30]--> VillageElectricityPool
```

When this relationship is registered:

1. Handler registers it as a continuous simulation
2. Every 30 seconds, one request lowers `VillageElectricityPool.quantity` by 0.01 and raises `total_consumed` on the relationship by 0.01
3. Simulation runs until `endUtc` or handler shutdown

---

## Usage Example: a home drawing on the village's electricity

The seed the platform ships declares the `consumes` and `produces` connections in the shape above,
so a worked example needs only the Things that take part and the relationships between them. Every
value is a typed envelope, because a bare value is refused on every route.

### Setup

1. **Create the pool and the home**:

```json
POST https://localhost:7243/api/things
{
  "Name": "VillageElectricityPool",
  "Properties": {
    "quantity": { "typeInfo": "vos.Decimal", "value": 1000.0 },
    "unit":     { "typeInfo": "vos.String",  "value": "kWh" }
  }
}

POST https://localhost:7243/api/things
{
  "Name": "Cottage-01",
  "Properties": {
    "requiredQuantity": { "typeInfo": "vos.Decimal", "value": 0.5 }
  }
}
```

2. **Create a solar array**:

```json
POST https://localhost:7243/api/things
{
  "Name": "SolarArray-South"
}
```

3. **Give each Thing its kind**, with an `is` relationship (`POST /api/relationships`): the pool
   `is ResourcePool`, and the home and the array each `is` a kind of `PhysicalThing`. Mycelium refuses the
   service's writes to a Thing of any kind its prototype does not declare, and the shipped seed's prototype
   declares these.

### Workflow Execution

1. **The home consumes from the pool**:

```json
POST https://localhost:7243/api/relationships
{
  "SubjectId": "{Cottage-01-Id}",
  "PredicateId": "{consumes-predicate-Id}",
  "TargetId": "{VillageElectricityPool-Id}",
  "Properties": {
    "quantity": { "typeInfo": "vos.Decimal", "value": 0.5 }
  }
}
```

**Result**: `VillageElectricityPool.quantity` decrements by 0.5 every 60 seconds (default frequency)

2. **The array produces into the pool**:

```json
POST https://localhost:7243/api/relationships
{
  "SubjectId": "{SolarArray-South-Id}",
  "PredicateId": "{produces-predicate-Id}",
  "TargetId": "{VillageElectricityPool-Id}",
  "Properties": {
    "quantity": { "typeInfo": "vos.Decimal", "value": 3.5 }
  }
}
```

**Result**: `VillageElectricityPool.quantity` increments by 3.5 every 60 seconds (default frequency)

### Query Results

```bash
GET https://localhost:7243/api/things/{VillageElectricityPool-Id}
# After one tick of each, the pool's quantity is 1003.0
```

---

## Integration with Ranges / Expected Values

Ranges can watch what a handler changes. Ranges evaluate criteria across the graph, and properties a handler changes take part in those evaluations like any other. A criterion is written in the criteria language — the platform Field Guide has the grammar on one page.

### Low Level Alert

```json
{
  "Name": "LowLevel",
  "Criteria": "levelPercent IS KNOWN AND levelPercent < lowLevelPercent"
}
```

On the reservoir, creates an alert state when its level drops below its low-level mark.

### Supply Check

```json
{
  "Name": "Supplied",
  "Criteria": "ALL [consumes].quantity >= requiredQuantity"
}
```

On a home, holds while every pool it draws on holds at least what the home requires.

### Failure Reaching Through a Chain

```json
{
  "Name": "FedByAFailedSource",
  "Criteria": "ANY [consumes].state HAS 'Depleted'"
}
```

On a home, holds while any pool it draws on is in the `Depleted` state a range on the pool produces.

### The order of evaluation

The evaluation engine reacts to a change in a fixed order (the Field Guide's chapter *The journey of one change, in order* has the whole of it):

1. **Derived values** are recomputed first, so a range judges settled figures
2. **Range criteria** evaluate until nothing changes any more, producing states
3. **Binding guards** evaluate, reading the states the step before produced

This prevents circular dependencies: a binding guard can reference a state produced by a range, but ranges cannot reference binding results.

---

## Adding New Relationship Services

Relationship behaviors are a **platform extension point**, not a fixed set. This section explains the platform-side machinery — why it exists and how Mycelium calls a handler. For the handler **authoring contract** (required endpoints, credentials, startup registration), see [`SERVICE_AUTHORING.md`](SERVICE_AUTHORING.md).

### Why the handled-predicate machinery exists

`is` and `binds` are the only predicates whose semantics are built into Mycelium in-process — inheritance (see [Built-in `is` inheritance](#built-in-is-inheritance)), and a role Thing reaching the one Thing playing it. Every other predicate that does something names a connection, and its behavior lives in an out-of-process microservice that Mycelium discovers and calls. This keeps the platform core minimal — Mycelium owns the graph, the registry, and the service-call contract, while behavior such as resource simulation ships independently as daemons. Adding a behavior is therefore a matter of authoring a handler, declaring a connection bound to it, and having a predicate name that connection; no change to Mycelium itself is required.

### How the platform calls a handler

The platform side of adding a relationship service is purely declarative — you register the behavior with the graph, and Mycelium does the rest:

1. **Declare the connection + service, and name the connection.** Create a connection that `is PlatformServiceConnection`, relate it to the `graph` trigger along the predicate the `Trigger` role binds, and give it a Service Thing through `has` carrying `ServicePort` and `AutoStart`. Its prototype declares what the program writes and names the launch settings with the `ServiceAssembly`; a service that needs `ServiceArguments` of its own names launch settings of its own beneath those. Then relate the predicate to the connection along `notifies`. See [How Relationship Services Work](#how-relationship-services-work) for each property's meaning. This is the entire contract the platform needs in order to find and launch the handler.
2. **Discovery.** At seed load, Mycelium discovers connections by walking the `is`-chain and registers them with the service broker; those whose Service has `AutoStart: true` are invoked for existing relationships immediately.
3. **The call.** When a relationship through the predicate is created, the service broker delegates to the shared daemon lifecycle manager, which lazily launches the daemon (if needed), waits for health, and POSTs the relationship to the handler's `/handle` endpoint.

The handler's own obligations — implementing `/handle`, `/health` and `/shutdown` — are the authoring contract in [`SERVICE_AUTHORING.md`](SERVICE_AUTHORING.md). Health polling and registration are in [`SERVICES.md` §5 and §8](SERVICES.md).

---

## Mycelium API for Handlers

### Authentication

Every call a handler makes to Mycelium carries a JWT as a bearer. Which one it presents is decided in this order:

1. **The bearer of the request in hand.** Mycelium signs each `/handle` call with a JWT that lasts five minutes and names the request's model. A handler calling back during that request presents the same token, so a daemon shared by several models writes to the model the request was about.
2. **The token exchanged for the service's API key**, where it holds one in the `ApiKey` setting. The key is exchanged at `POST /oauth/token` with `grant_type=client_credentials`, the key in the `Authorization: Basic` header (its first 17 characters as the client identifier, the whole key as the secret), for a JWT that lasts the answer's `expires_in`, five minutes, and exchanged again shortly before that expires.
3. **The `Token` setting.** Mycelium mints a service JWT that lasts a day and sets it on the environment of every daemon it launches, so a launched daemon can authenticate at once. A `Token` that is a service token is swapped two hours before it runs out; one that is not, such as a token minted for a key, is not renewed, and the service logs one information line saying so.

A service holds an `ApiKey` or a `Token`, not both: one given the two refuses to start.

A service started by hand with neither an `ApiKey` nor a `Token` has nothing to present, since `POST /oauth/token` answers `401` to a call that carries no key. It therefore makes no call for a token: its registration logs that neither setting is set, and a call that needs a token fails with that reason.

### Available Endpoints

| Endpoint | Method | Purpose |
|----------|--------|---------|
| `https://localhost:7243/oauth/token` | POST | Exchange an API key (`Authorization: Basic` header, `grant_type=client_credentials`) for a short-lived JWT |
| `https://localhost:7243/api/things/{id}` | GET | Get thing with all properties |
| `https://localhost:7243/api/adjustments` | POST | Raise and lower several numeric properties in one commit (used by `consumes` and `produces`) |
| `https://localhost:7243/api/things/{id}/properties/{propertyName}/increments` | POST | Increment a numeric property |
| `https://localhost:7243/api/things/{id}/properties/{propertyName}/decrements` | POST | Decrement a numeric property |
| `https://localhost:7243/api/things/{id}/properties/by-path/{path}` | GET | Get property by path |
| `https://localhost:7243/api/relationships/{id}/properties/{propertyName}/increments` | POST | Increment a relationship property |
| `https://localhost:7243/api/relationships/{id}/report` | POST | Report how a service call went — `received`, `completed`, or `failed` or `stopped` with a reason — where the connection finishes its calls on the service's report (see [`SERVICE_CONTRACT.md`](SERVICE_CONTRACT.md)) |
| `https://localhost:7243/api/mycelium/register` | POST | Register handler with Mycelium |
| `https://localhost:7243/api/mycelium/services/{handlerId}` | DELETE | Remove a handler's registration: the service's own, or any for an administrator |

### Payloads that move a quantity

`POST /api/adjustments` takes a list. Each entry names a Thing or a relationship, a property and an amount above zero; `decrement` says that the entry lowers the value. One refused entry refuses the whole list, and the answer gives its place as `entry`, counted from zero:

```json
{
  "entries": [
    { "thingId": "<target>", "propertyName": "quantity", "amount": 5.0, "decrement": true },
    { "relationshipId": "<relationship>", "propertyName": "total_consumed", "amount": 5.0 }
  ]
}
```

The single increments and decrements routes take `{ "amount": 5.0 }`. The property is carried in their URL, not the body. An amount of zero changes nothing, and one below zero is refused with `400`.

---

## Write model: everything is a Fact

Every model mutation is a durable, sequenced **Fact** in the model's own commit log — there are no ephemeral in-memory writes. This is what lets a handler's effects (and the rest of the model) survive a Mycelium restart and lets the snapshot/stream subscription replay deterministically.

| Mutation | Fact | Notes |
|----------|------|-------|
| Create / delete thing or relationship | `EntityCreated` / `RelationshipCreated` / `…Retracted` | via the commit coordinator |
| Set / add a property (thing or relationship) | `PropertyValueAsserted` | absolute value; replay applies the latest |
| **Increment / decrement** (`produces` / `consumes`, `total_*`) | `PropertyValueAsserted` (absolute) | **exactly-once**: the read-modify-write runs under the commit lock, so concurrent ticks never lose an update; a decrement that would go negative is rejected *before* any record is written |
| Retract a property | `PropertyValueRetracted` | |
| Add / remove a range | `RangeCreated` / `RangeRetracted` | thing or relationship |
| Clear the model | `ModelCleared` | replay drops all things/relationships |

On replay, the model's current value for a property is reconstructed from the **latest** `PropertyValueAsserted` for it, so a stream of increment Facts sums to the correct total. Observations remain a separate channel for readings — queued and written in batches, with the reaction to them coalesced — and are never used for cumulative deltas; a restart sets each observed property to its latest reading. The platform Field Guide's write-path chapter has the whole of it.

---

## Debugging and Troubleshooting

### Log Files

Handlers write to daily rolling log files in the folder `--logDirectory` names (or `LogDirectory` in configuration), and by default in a `logs/` directory four levels above the service's build output — the repository root, when the service runs from its own `bin/` folder. Every line also goes to the console:

- `consumes` handler: `logs/metabolism-consumes-YYYYMMDD.log`
- `produces` handler: `logs/metabolism-produces-YYYYMMDD.log`

`is` runs in-process inside Mycelium, so its diagnostics appear in Mycelium's own log stream rather than a separate handler log.

Log format: `{Timestamp} [{Level}] [{SourceContext}] {Message}`

### Manual Startup

Normally Mycelium auto-starts handler daemons via the daemon lifecycle manager. For development and debugging you can start them manually from the command line.

#### Command-line arguments

| Argument | Required | Description |
|----------|----------|-------------|
| `--port=<port>` | Yes | Port for the service to listen on |
| `--myceliumUrl=<url>` | Yes | URL of the VillageOS Mycelium (such as `https://localhost:7243`) |
| `--issuer=<issuer>` | Yes | JWT issuer Mycelium signs with, which an inbound token must carry |
| `--audience=<audience>` | Yes | This service's own recipient name, which an inbound token must carry |
| `--logDirectory=<folder>` | No | The folder the service writes its log file to; four levels above the build output by default |
| `--serviceCallLimitSeconds=<n>` | No | How long Mycelium waits for the service to answer a service call, in whole seconds; absent or unusable reads as no limit |
| `--passedOnRequestLimitSeconds=<n>` | No | The same for a request Mycelium passes on to the service |
| `--mode=<mode>` | Metabolism only | `consumes` or `produces` |

#### Credential settings

The credentials are **not** command-line arguments. An argument list is visible to every process on the host and is recorded by anything that logs the line a service was started with, so they are read from configuration — which includes environment variables — and nowhere else.

| Setting | Environment variable | Description |
|---------|----------------------|-------------|
| `Token` | `Token` | Service JWT for authenticating outbound requests to Mycelium |
| `ApiKey` | `ApiKey` | In place of `Token`: an API key the service exchanges for short-lived JWTs |
| `VerificationKey` | `VerificationKey` | Base64 of Mycelium's **public** signing key. Lets the service check inbound requests from Mycelium. It cannot produce a signature, only check one. A service without it refuses to start |

Mycelium sets `Token` and `VerificationKey` on the environment of every daemon it launches. A service started by hand needs a `VerificationKey` to start, and a `Token` or an `ApiKey` of its own to call Mycelium at all.

#### Obtaining `VerificationKey`

Mycelium's key pair is stored in `data/vos-signing-key.json`, which holds the **private** half. The
setting expects the **public** half, so derive it:

```bash
# Take the private half out of Mycelium's key file
python3 - <<'EOF'
import base64, json
open('/tmp/vos-signing-key.der', 'wb').write(
    base64.b64decode(json.load(open('data/vos-signing-key.json'))['PrivateKey']))
EOF

# Derive the public half (this is what VerificationKey expects)
export VerificationKey=$(openssl pkey -inform DER -in /tmp/vos-signing-key.der \
    -pubout -outform DER | base64 | tr -d '\n')
rm /tmp/vos-signing-key.der
```

With a master key set (`VOS_MASTER_KEY_FILE` names the file holding it), the key file is encrypted on disk and the first step will not read it —
take the value from a Mycelium started without a master key, or from the deployment's own key
material. If Mycelium was given its key through `Jwt__PrivateKey` or `Jwt:PrivateKey`, derive the
public half from that value instead.

You also need `--audience` set to this service's own recipient name, and `--issuer` set to what
Mycelium signs with. Mycelium passes both when it launches a service; starting one by hand means
supplying them, and a service without them refuses to start.

#### Obtaining a credential

Create an API key with the `service` role ([`SERVICES.md` §12](SERVICES.md) has the two calls) and hand it to the service as `ApiKey`. The service exchanges it for a short-lived JWT and renews that on its own:

```bash
export ApiKey=vos_sk_...
```

To hand over a `Token` instead, exchange the key yourself. The token lasts five minutes, and the
service does not renew it, because it is not a service token:

```bash
export Token=$(curl -s -X POST "https://localhost:7243/oauth/token" -u "<first 17 characters of the key>:vos_sk_..." \
  -d grant_type=client_credentials | python3 -c "import sys,json; print(json.load(sys.stdin)['access_token'])")
```

#### Example: Start Metabolism (consumes)

```bash
dotnet run --project vos.Service.Metabolism -- \
  --port=7102 \
  --myceliumUrl=https://localhost:7243 \
  --issuer=VillageOS \
  --audience=<recipient-name> \
  --mode=consumes
```

#### Example: Start Metabolism (produces)

```bash
dotnet run --project vos.Service.Metabolism -- \
  --port=7103 \
  --myceliumUrl=https://localhost:7243 \
  --issuer=VillageOS \
  --audience=<recipient-name> \
  --mode=produces
```

#### Example: Start Echo Endpoint Service

```bash
dotnet run --project vos.Service.CSharp.Echo -- \
  --port=7110 \
  --myceliumUrl=https://localhost:7243 \
  --issuer=VillageOS \
  --audience=<recipient-name>
```

Each example reads the `VerificationKey` and the `ApiKey` or `Token` exported above.

### Manual Testing

1. **Check health**:

   ```bash
   curl http://localhost:7102/health
   # {"status":"Healthy","service":"Metabolism-consumes","requestsProcessed":0,"activeSimulations":0,"totalSimulations":0,"uptime":"active"}
   ```

2. **List active simulations** (Metabolism):

   ```bash
   curl -H "Authorization: Bearer <token>" http://localhost:7102/simulations
   ```

3. **Cancel a simulation** (Metabolism):

   ```bash
   curl -X DELETE -H "Authorization: Bearer <token>" http://localhost:7102/simulations/{relationshipId}
   ```

Both simulation calls need a token addressed to the name the service was given as `--audience`, as
`/handle` does. A person's sign-in token and the token an API key is exchanged for are addressed to
Mycelium, so the service refuses them.

### Common Issues

| Problem | Cause | Fix |
|---------|-------|-----|
| Handler not starting | The Service the connection `has` names no launch settings, they give neither a `ServiceAssembly` nor an `ExecutablePath`, or the Service has no `ServicePort` | Add what is missing; a composed path naming no file refuses the seed at load, naming the service |
| "Connection refused" in Mycelium logs | Daemon not running and auto-start failed | Check the path the service's launch settings give; check `logs/` for startup errors |
| Mycelium stops trying to start a handler | It failed to start several times in a row (`DaemonLauncher:MaxStartupFailures`, three by default) | Wait out `DaemonLauncher:FailureCooldownMinutes` (five by default) or restart Mycelium; check handler logs |
| Simulations not ticking | `startUtc` is in the future | Check the relationship's `startUtc` property |
| Simulation stuck in "delayed" | `startDelaySeconds` is set | Wait for the delay to elapse, or set `startDelaySeconds` to 0 |
| Inherited property not resolving | The `is` relationship isn't wired | Check both subject and target things exist and the `is` relationship was created; check the Mycelium log for range-evaluation errors |
| Status events missing | The client is not on the operational stream | Connect to `GET /api/events/stream`; daemon status events are published there, not on a subscription's object stream |
| A handler's console output is nowhere to be found | Mycelium does not capture a daemon's standard output | Handler console output goes to Mycelium's own console, or nowhere if Mycelium has none; its error output is written into Mycelium's log, as one warning, when the daemon exits. **Use file-based logging (Serilog `WriteTo.File`) for reliable diagnostics** |

### Verifying Daemon State

Mycelium tracks daemon state internally via its daemon state tracking. Key fields per daemon:

- `Started` -- the process Mycelium started (null for an external daemon)
- `Port` -- the port the daemon listens on
- `IsExternal` -- true if the daemon was already running when Mycelium first contacted it
- `ConsecutiveFailures` -- failure count for cooldown logic
- `LastContactTime` -- last successful health check or handle response

---

## Performance Considerations

1. **Long-running handlers**: every handler stays running between calls, so no call waits for a process to start
2. **A service call is waited for**: Creating a relationship through a handled predicate waits for the handler's answer, for up to fifteen seconds. A handler answers quickly and does long work in the background, as Metabolism does by registering the simulation and returning
3. **Health probe timeout**: The probe before a launch waits `DaemonLauncher:HealthProbeTimeoutMs` (five seconds by default) for an answer
4. **Reused connections**: Handlers use `IHttpClientFactory`, so calls to Mycelium reuse open HTTP connections
5. **Staggered Simulation Ticks**: Resource handlers offset initial ticks by `(order * 200ms)` plus a random wait, so the loops do not all fire at once

---

## Security

1. **Authentication both ways**: Handler → Mycelium presents a JWT (see [Authentication](#authentication)); Mycelium → handler signs each `/handle` call with a short-lived, model-scoped service JWT carrying the request's `vos:model_id`, validated via `vos.Service.Auth`
2. **Per-request model scope**: Mycelium signs each `/handle` call with a 5-minute service JWT carrying the requesting user's `vos:model_id`. The handler reuses this inbound token for its callbacks into Mycelium (via the shared `UseMyceliumModelToken` middleware), so a daemon shared by several models acts on the model of the current request — never the model that first launched it. The startup JWT from the `Token` setting is used for the daemon's own registration, and as the model of last resort for work that begins outside any request.
3. **Localhost Only**: Handlers bind to `localhost:{port}` — over `https` when Mycelium runs with `Https:Only` — and are not exposed externally
4. **Checked callers**: A handler's `/handle` and `/shutdown` refuse a call that Mycelium did not sign for that service, and `/shutdown` takes only a stop token
5. **One launch at a time**: a lock per handler stops two launches of the same handler running at once

---

## Summary

- **Type system** (`is`): inheritance and classification, resolved by Mycelium itself on read
- **Resource management** (`consumes`, `produces`): continuous flows through one Metabolism service, with a running total on each relationship
- **Extensibility**: a new behavior is a service that implements `/handle`, `/health` and `/shutdown`, bound to a connection a predicate in the model names
- **Integration**: what a handler writes is judged by ranges and bindings and answered by temporal reads like any other value

This is what lets a village's energy, water and food be simulated as flows between the Things that
hold them, judged by the same ranges that judge real readings.
