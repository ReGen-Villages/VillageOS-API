# Microservices

How to write a C# `Service` project. For what a service in any language sends and receives —
plain HTTP, plus Server-Sent Events (SSE), a long-lived HTTP response the server keeps writing
events into — with subscribe examples in Go, Node, Python and Rust, see
[`SERVICE_CONTRACT.md`](SERVICE_CONTRACT.md). For the simulation-specific behavior
of Metabolism, see [`METABOLISM.md`](METABOLISM.md).

## 1. What a microservice is in this repo

A `Service` is a small .NET 10 web program (`Microsoft.NET.Sdk.Web`)
that talks to the **VillageOS Mycelium** (separate repo, default
`https://localhost:7243`). It exposes a `/health` endpoint that Mycelium's
`LivenessMonitor` polls. A service the model declares is launched by Mycelium
from that declaration. A service started outside Mycelium announces itself with
a registration call (§5), and the monitor removes the registration of one that
has stopped answering (§8).

The handler contract is **HTTP + one JSON Web Token (JWT) signed on the P-256 elliptic curve**, so it is not tied to
.NET — a microservice can be written in any language. This doc is the C#
reference; for **what a service in any language must do** plus runnable reference
handlers in Go, Node/TypeScript, Python, and Rust, see
[`SERVICE_AUTHORING.md`](SERVICE_AUTHORING.md).

The .NET services:

| Service | What it does |
|---|---|
| `Echo` | The reference for the request shapes: it answers a graph or http body by reflecting it, and is the reference pipeline node (§16.2). |
| `Delta` | Endpoint registration. It checks each registration against the template tree the caller's model holds, read on every registration, and writes it (see [`DELTA.md`](DELTA.md)). |
| `Tributary` | The runtime fetch side of the same endpoint story (see [`TRIBUTARY.md`](TRIBUTARY.md)). |
| `Forage` | Answers the steps of the discovery drawing: it relates the site to the Places whose building rules reach it, plans each covering source's calls, records what they came to, relates each fetched vocabulary word to the Thing it names, and marks the site discovered (see [`FORAGE.md`](FORAGE.md)). |
| `Metabolism` | The consume/produce simulation behind the `consumes` and `produces` predicates (see [`METABOLISM.md`](METABOLISM.md)). |
| `EnergyBalance` | Works out the electricity of the SiteStudy on its `subject` input. It reads the site's hourly radiation, wind and temperature over the latest complete years, and sets what panels and turbines make in each hour against what the village uses in it, with a battery between them. It builds more panels and turbines until the share of demand left unserved is small enough or the most allowed is built. Panels go over the crops only in the part the study asks for, and panels the roofs cannot carry are not built. Panels and generators in a building model are counted as they stand, and nothing is sized. It also sizes the transformers and cables for the homes. It writes the village's totals and `energyBalanceWorkedOutAt` at the model's time on the study, and each size on the study's rooftop, crop, turbine and battery element, all in one fragment. A figure whose inputs are not all known is written as no value. A pipeline node only. |
| `WaterReserve` | A pipeline node only, with two steps chosen by `step` in `callParameters`. `reserve`, also the step of a box that names none, computes the emergency reserve, days of supply and share of annual consumption from its wired ports. `fill` works out for the SiteStudy on its `subject` input how many years rain needs to fill the reservoirs, with and without imported water: it reads the site's daily rain over the latest complete years, runs the curve-number method on each day, starts empty on the first day of each year of the record, and writes the figures and `reservoirFillWorkedOutAt` at the model's time in one fragment. A start that never fills ranks last, and a figure whose inputs are not all known is written as no value. |
| `Transect` | Measures the Parcel on its `subject` input with the area method the model configures, using `BorderArea` from `vos.Service.Shared` as the intake does, and writes `measuredAreaHectares` and `areaMeasuredWith` in one fragment that also removes the parcel's relationship to every other method. A pipeline node only. |
| `Stomata` | Works out the climate of the SiteStudy on its `subject` input from its site's hourly history: each hour's wind rose cell, humidity ratio, design-strategy group, snow as water, and windows open on the hour's air and on the day's, written through the bulk route, then the study's comfort and evaporative cooling outlines, each month's prevailing wind sector and the site's sun of each month, with `climateWorkedOutAt` at the model's time. A pipeline node only. |
| `Watershed` | Works out the ground of the site a SiteStudy on its `subject` input studies: heights over its border, slope, aspect, drainage, hollows, land cover and where the rain of a design storm runs. A second step, `basin`, works out the storage the storm water basin of the drawn village needs for the storm the study chose (see its README). A pipeline node only. |
| `Phyllotaxis` | Works out the first places on the ground of the SiteStudy on its `subject` input: the village core, the reservoirs and the wind turbines, from the site's height, slope, drainage and storm water grids, its shared layers, the wind and the study's placement assumptions. It writes each place with its position, height and slope, the place each reservoir stands on, how many wind turbines have a place (`windTurbinePlacesThatFit`, also where the study shows fewer), why something has no place, which ground it did not look at, and `placesWorkedOutAt` at the model's time, all in one fragment. A site without the storm water grids still gets places, from the rest, and the study then says that flooding was not looked at. It keeps off the ground inside a shared area and beside a shared line, both where one shape holds both, of each layer kind the model says the study keeps off. The model also says which ground each of those kinds leaves unknown until a layer of it is shared; the study says so, and says when a shared shape could not be read. It reads the planning zones of the site, drawn or shared. It gives a use no ground in a zone that does not allow it. Everything but parks keeps the distance to the border that the zone asks for, and a building of homes has room for the distance to the street; services do not keep that one yet. A street may cross every zone. Where something has no place and a zone limits its use, the study says so. Round the village core it then draws the village: blocks, streets, a plot for each house or apartment building, the services, parks and playgrounds, and sport grounds beside the village when they are chosen. How many homes and plots there are and how much land each takes comes from the study's own elements. The streets follow the layout the study chose: a grid, along the site's border, or organic, and lead to the entrances a person marked. The plants, the food buildings and the greenhouse bays take the free ground nearest to the village's blocks, wherever on the parcel it lies; the storm water basin takes the lowest near them, and a plant that smells stands downwind and away from every home. The village keeps the study's distance from the places its reservoirs stand on, and a street to an entrance crosses one only where there is no other way. A study that places the village first (`hasPlacingOrder`) gets the reservoirs after the village instead: on the ground its plots, streets and parks leave free, outside the circle of the built land where there is room, and before the food buildings and the greenhouses. Beside the village the mobility hubs choose first, then the parks and sport grounds, then the plants; a study can let the plants choose before the parks (`hasPlacingOrderBesideTheVillage`). The wind turbines get their places last: each keeps the study's distance from the edge of the parcel, from the circle of the built land and from the plot of every drawn home and every service in which people live, and a second distance (`windTurbineToWorkplacesMetres`) from every other plot, because people work or gather there. From streets, parks, playgrounds and the storm water basin it keeps no distance, but it does not stand on them. What does not fit, an entrance or a block no street reaches, and entrances too close together are given as reasons. The drawn Things, `layoutWorkedOutAt`, `overlappingPlots` and `drawnVillageSquareMetres` go in the same fragment as the places. The last is the land under the blocks, the streets, and the parks and sport grounds beside them, each piece of ground counted once. While the study's homes or services are not known no village is drawn, and the time, the overlap count and the land of an earlier one are cleared. A run that finds the same places and the same village writes only the two times. A place or a drawn Thing no longer used loses its `has` and stays in the model, and a drawn Thing is used again when the same number of the same element is drawn. A pipeline node only. |
| `Ecotone` | Checks the village drawn on the SiteStudy on its `subject` input: the ways of fire engines to every home, fire water and hydrants, a gravity sewer under the streets, the sensor network, the sky seen from the streets and the ring kept free of fuel. It writes the figures on the study and the hydrants, pipes, gateways and devices as Things the study holds, with `infrastructureCheckedAt` at the model's time, all in one fragment and only where they differ. A missing input leaves the figures of its own check unknown (see its README). A pipeline node only. |
| `ModelBridge` | A generic **bridge between the model and a pipeline**, as a node. With node param `mode:"read"` it outputs a Thing's property value; with `mode:"write"` it writes its `value` input onto a Thing's property as a Fact. The Thing and the property are named in the node params (`thingId`, `property`). With `mode:"copy"` it has the platform copy an answer another Thing already holds. With `mode:"save"` it saves, in one commit, what other steps calculated. See [`MODELBRIDGE.md`](MODELBRIDGE.md). |
| `Phloem` | The pipeline orchestrator (§16). |
| `Xylem` | Takes a building-model upload, runs the building-model import tool and applies the result to the model. |
| `Intake` | Takes a land-intake submission from the public (below). |
| `Feedback` | Files a report from a signed-in person's report panel as a work item (below). |

**What the site analysis asks of a service.** Only what a formula cannot work out: the climate (`Stomata`),
the ground and the storage of the storm water basin (`Watershed`), the years rain needs to fill the reservoirs
(`WaterReserve`), the first places on the ground and the drawn village (`Phyllotaxis`), and the checks of that village
that need shapes or routes (`Ecotone`). Every other figure is a formula or a total the shared study archetype declares, and every verdict is a
range on the study, so the model answers it for itself: the energy balance and its verdict, the water reserve figures, the food
balance, each allocation's area, a site's footprints, the rain a site captures in a year, and what
each water demand takes of that rain. The captured rain is one body of water, so each demand takes
the smaller of what it wants and what the demands before it left. Which demands there are and the
order they are served in are Things in the shared analysis template, so adding a demand is a template
edit and no service changes.

**`Intake` is the exception to most of this section.** It takes a land-intake **submission**, composes
the Site, Parcel and SiteStudy it becomes, and applies them as one fragment. It does **not**
register with Mycelium and is not reachable through the endpoint-forward route — that route resolves
where to forward from data in the model, so a submission path opened there would put whatever the model
happens to name within reach of whoever can call it. So it registers nothing, holds its own credential,
maps `/health` without the `/stats` that would describe a registration it does not keep, and caps the
request body, since it reads a submission into memory whole. It is also the one service that **checks no
inbound credential at all**: its submission route takes a submission from someone who holds none, and a
verified address, a per-source rate limit and bounds on every field stand where a token would. It is
also the one service that sends mail, and it will not start without somewhere to send it. The submission
document is in [`LAND_INTAKE.md`](LAND_INTAKE.md) §4 and what guards the route is in §9.

**`Feedback` registers nothing either.** It is reached at its own address through the reverse proxy,
maps `/health` alone, and checks its caller by presenting the caller's own token to Mycelium. The
Field Guide's chapter *Serving it to people* describes its settings.

**Built-in predicates and handled predicates.** Two predicates are built into Mycelium and
neither calls a service: `is`, which gives inheritance, and `binds`, along which a role Thing reaches
the one Thing playing that role; **every other predicate that does work is a *Handled Predicate***:
it names a connection along the predicate the `NotifiedConnection` role binds (`notifies` in the shared
site template), and the connection's microservice is called. A predicate that names no connection calls
nothing. This is how the platform takes on new work: a new capability — simulation, integration,
computation — ships as a microservice bound to a connection a predicate names, with no change to
Mycelium (Metabolism backs `consumes`/`produces`; a pipeline node and the `runs` predicate, which starts a
pipeline, work the same way). Keep the path through a connection even where one service uses it: a predicate tied
straight to a service inside Mycelium would make every new behaviour a change to Mycelium, and so would
a third built-in predicate beside `is` and `binds`. The full relationship-service handler model,
the Mycelium API handlers use, and worked examples are in
[`RELATIONSHIP_SERVICES.md`](RELATIONSHIP_SERVICES.md).

Project references: `vos.Service.Auth` (checks the token on each request) and
`vos.Service.Shared` (the base class for calling Mycelium, validators, and the
checks of request and answer shapes — see §9). A microservice does **not**
depend on `vos.Core` or `vos.Application`.

## 2. Quick start

```bash
# 1. Start Mycelium (in its own repo, separate clone)
cd ../VillageOS/vos.Mycelium
dotnet run                                  # binds https://localhost:7243

# 2. Start a microservice, holding a key to register with (§12 creates one)
cd vos.Service.CSharp.Echo
ApiKey=vos_sk_... dotnet run -- --port=7245 --myceliumUrl=https://localhost:7243

# 3. Verify health
curl http://localhost:7245/health           # {"status":"Healthy", ...}

# 4. Verify Mycelium registration
TOKEN=$(curl -s -X POST https://localhost:7243/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"username":"admin","password":"<from bootstrap-credentials.txt>"}' | jq -r '.token')
curl -H "Authorization: Bearer $TOKEN" https://localhost:7243/api/mycelium/services
```

**When Mycelium holds more than one model:** add
`"modelId":"<model id>"` to the login JSON body, or the form field `model=<model id>` on
`POST /oauth/token`.

## 3. Project shape

```text
vos.Service.<Name>/
├── Configuration/           ← only when the service has settings of its own
│   └── <Name>LaunchSettings.cs  ← wraps ServiceLaunchSettings, adds this service's settings
├── Services/
│   └── <Name>Node.cs        ← the service's own work
├── Helpers/                 ← optional: pure functions extracted from Program.cs
│   └── <Name>.cs            ← static class, no AspNetCore dependency, fully unit-tested
└── Program.cs               ← top-level statements: read settings → build app → map endpoints → run
```

A service with no settings beyond the standard ones has no `Configuration`
folder, and a service that only registers under its own name has no broker
client of its own. Both come from `vos.Service.Shared`.

## 4. Launch settings — the standard flags and the credentials

`vos.Service.Shared.Configuration.ServiceLaunchSettings` reads the settings
every service needs. There is one implementation; no service writes its own.

- **Required flags:** `--port`, `--myceliumUrl`
- **Optional flags:** `--issuer`, `--audience`, `--logDirectory` (the folder the service writes its
  log file to; four folders above the build output by default), `--serviceCallLimitSeconds` and
  `--passedOnRequestLimitSeconds` (how long Mycelium waits for the service to answer a service call,
  and a request it passes on). Each limit is a positive whole number of seconds; absent or unusable,
  it is read as no limit (`ServiceLaunchSettings.ServiceCallLimit` and `PassedOnRequestLimit` are
  `null`), and the service is free to keep a limit of its own or none. A service waiting on a request
  it sends through the broker waits `WaitForAPassedOnRequest`: the passed-on request limit, or 90
  seconds when none is given, plus 5 seconds, so the broker always gives up first and says why
- **Credentials, which are never flags:** `Token` (a service token issued in advance, for
  **outbound** Mycelium calls), `ApiKey` (a key exchanged for short-lived
  tokens, for a service Mycelium does not launch — §12) and
  `VerificationKey` (base64 of Mycelium's public signing key, for checking
  **inbound** Mycelium requests). A service holds `Token` or `ApiKey`, never both, and refuses to
  start given the two. A launch `Token` lasts 24 hours. The broker hands a running service a service
  token for each further model holding it through `POST /models`, and the service holds one token for
  each model, the launch token first. Each held service token is swapped through the token exchange at
  `POST /oauth/token` once two hours or less are left (`AddLaunchToken`, checked every 15 minutes). A
  refused swap (400, 401 or 403) or a token that runs out drops that model until the broker hands over
  a new token; a swap that is not answered is asked again at the next check. A launch token that is
  not a service token, such as a token issued for a key, is not renewed and the service logs one line
  saying so; it is not held for the model it names, so that model, once the broker hands it over, is
  served under the token handed over for it

Every flag can also come from configuration or the environment under its
Pascal-case name — `Port`, `MyceliumUrl` and so on — so a service can be
launched with no flags at all. A flag always wins over configuration.

The credentials are read from configuration alone. A command line is visible
to every process on the host and is recorded by anything that logs the line a
service was started with, so `--token=`, `--apiKey=` and `--verificationKey=`
are ignored if given. Mycelium sets `Token` and `VerificationKey` on the
environment of every service it launches.

The rule holds in the other direction too: a service that launches a process of
its own passes any credential on that child's environment, never in its
arguments. Xylem hands the building-model import tool its `Token` that way.

`Parse(args, configuration)` returns `null` when a required setting is missing
or the port is not a usable number, which is the signal to print
`UsageMessage` and stop. Flags are matched exactly: a flag name carrying an
invisible character is a different flag, not a near miss.

A service with settings of its own wraps the shared record rather than
reimplementing it, and builds its usage message with
`ServiceLaunchSettings.BuildUsageMessage`. Metabolism's
`--mode=consumes|produces` works this way in
`vos.Service.Metabolism/Configuration/MetabolismLaunchSettings.cs`; Forage,
Xylem, Intake and Feedback do the same for their own settings.

## 5. Talking to the broker

A service that only needs to register under its own name uses
`vos.Service.Shared.EndpointServiceMyceliumClient` and writes no client of its
own. A service that makes broker calls of its own, such as Delta, Tributary
or Phloem's gateway, derives from
`MyceliumClientBase` and adds those calls.

`vos.Service.Shared.MyceliumClientBase` holds the parts every service
shares:

- `HandlerId` (a new identifier each time the process starts)
- `MyceliumUrl`
- `GetTokenAsync()` — answers the token the service presents: the `Token`
  setting, or the one exchanged for its `ApiKey` (§12). A service holding
  neither gets no token, because the exchange route refuses a call with no key:
  it makes no call for one, its registration logs that neither `ApiKey` nor
  `Token` is set, and a call that needs a token fails with that reason
- `CreateAuthenticatedClientAsync(timeout?)` — returns an `HttpClient` that
  presents the bearer token. A service that holds a key the broker has not
  exchanged, as while the broker loads the model, gets an
  `HttpRequestException` with status `503`, so each caller answers it as it
  answers a broker it cannot reach
- `RegisterAsync(port, serviceName, startCommand)` — sends the registration
  once and answers a `RegistrationAnswer`: `Accepted`; `AskAgain`,
  with the `Retry-After` the broker named, after a `408`, a `429`, a `5xx`, no
  answer or no token; or `Refused`, for any other `4xx`, which the broker would
  give again, and for a service holding no credential
- `RegisterUntilSettledAsync(port, serviceName, startCommand, logFilePrefix,
  logDirectory, time, cancellationToken)` — asks again until the broker
  accepts or refuses for good, and answers whether it accepted. It waits as
  long as `Retry-After` says, at most five minutes, otherwise one second
  doubling up to five minutes (`AskingAgain.PauseAfter`, the schedule Phloem's
  call reports use too). It waits on the `time` it is given: real time, never
  the model clock, which a simulation runs faster
- `TryGetPropertyCaseInsensitive(element, name, out value)` — reads a field out
  of an answer. The broker serializes a Thing PascalCase (`Id`, `Name`) even
  though the body you send it is camelCase, so a client that asks for one casing
  reads the field as absent and the call as failed

### 5.1 Snapshot subscriptions — startup data + live stream (SSE)

`vos.Service.Shared.Subscriptions.SubscriptionClient` (also a
`MyceliumClientBase` subclass) is how a service gets the Things it works on **without
reading each one on its own**: once, with `ReadSnapshotAsync(selector)`, or as a subscription it follows afterward,
with `SubscribeAsync(selector)` and `StreamAsync`.

```csharp
var sub = new SubscriptionClient(httpFactory, logger, myceliumUrl, token);

// 1) One call at startup: full objects + a commit-sequence watermark.
var result = await sub.SubscribeAsync(new SubscriptionSelector
{
    Types = new() { "Pump" },
    Traverse = new() { new TraverseRule { Predicate = "produces", Direction = "outgoing", Depth = 1 } },
});
ApplySnapshot(result.Snapshot); // own + inherited properties are kept separate

// 2) Follow live changes; resumes from the watermark and auto-reconnects.
await foreach (var change in sub.StreamAsync(result.SubscriptionId, result.Watermark, ct))
    Apply(change); // change.Sequence is the commit order / Last-Event-ID
```

The stream tracks the last delivered `Sequence` and re-sends it as `Last-Event-ID`
on every reconnect, so delivery has no gap and no repeat across a dropped connection. The stream
ends when the broker no longer holds the subscription, as after a broker restart, or no longer keeps
the changes after its position, when the client closes the subscription first; a caller then
subscribes again after the loop, and takes what changed from the new snapshot. A stream refused
with 409, or ended with a `CommitLogDamaged` event, because the broker's commit log is damaged does not
end: the client logs the broker's reason as an error once until a stream opens again, and waits twice
as long after each attempt that opens no stream, from `ReconnectDelay` up to `LongestReconnectDelay`
(a minute), so a repaired commit log is picked up without a restart. Call
`UnsubscribeAsync(subscriptionId)` on shutdown. The stream's format and how it
resumes are described in [`SERVICE_CONTRACT.md`](SERVICE_CONTRACT.md) § Subscriptions.

**A service that reads once and never follows the stream does not subscribe.** It calls
`ReadSnapshotAsync(selector)`, which posts the same selector to `POST /api/snapshots`, answers a
`SnapshotReadResult` — the watermark and the snapshot — and registers nothing. Phloem reads every
drawing and run this way through its own gateway, and Intake every declaration and findings read;
other services' one-off reads, such as Delta's template read, and the console's detail card use the
same route. The broker checks every registered subscription on
every write until it is deleted, so a subscription opened only to be read once costs every writer
until somebody deletes it.

What a subscription watches can change without reconnecting:

```csharp
// Whole-model consumer (such as the console): one subscription, every change, future objects included.
var all = await sub.SubscribeAsync(new SubscriptionSelector { All = true });

// Widen / narrow a live subscription as needs change. Ids name Things only, so a relationship is
// reached from its subject with a relationship rule, and the subject comes with it:
var added = await sub.AddObjectsAsync(all.SubscriptionId, new SubscriptionSelector
{
    Ids = new() { subjectId },
    IncludeRelationships = true,
    Relationships = new() { new RelationshipRule { Direction = "outgoing" } },
});
ApplySnapshot(added.Snapshot); // incremental snapshot hydrates the newly-added objects
await sub.RemoveObjectsAsync(all.SubscriptionId, new[] { relationshipId, subjectId });
```

An addition made while the stream is open can be answered with something older than the stream has already
brought. A service that uses the values in the answer adds its objects before it opens the stream, as Metabolism
does, or calls `StreamAsync` again from `added.Watermark` after applying the answer. The console does the second.
[SERVICE_CONTRACT.md](SERVICE_CONTRACT.md) gives the rule under "Mutable membership".

A subclass adds the service's own calls (Metabolism's `MoveQuantityAsync`). A subclass
that registers also gives a `RegisterUntilSettledAsync(port, cancellationToken)`
overload that calls the base with its `(serviceName, startCommand)`. Phloem's
gateway is the example:

```csharp
public sealed class MyceliumGateway : MyceliumClientBase, IMyceliumGateway
{
    public MyceliumGateway(IHttpClientFactory httpClientFactory, ILogger<MyceliumGateway> logger, string myceliumUrl, TimeProvider clock,
        LaunchToken? launchToken = null, string? apiKey = null)
        : base(httpClientFactory, logger, myceliumUrl, launchToken, apiKey: apiKey) => _clock = clock;

    public Task<bool> RegisterUntilSettledAsync(int port, CancellationToken cancellationToken) =>
        RegisterUntilSettledAsync(port, "Phloem", "endpoint-service", null, null, TimeProvider.System, cancellationToken);

    // … the gateway's own calls
}
```

### Registration sequence

Registration is for a service started outside Mycelium. Echo, Phloem and
every pipeline node register on start. The other
services are launched by Mycelium from the model's declaration and make no
registration call.

```mermaid
sequenceDiagram
    participant MS as Service
    participant B  as VillageOS Mycelium

    Note over MS,B: The service has started
    MS->>B: POST /api/mycelium/register<br/>Authorization: Bearer {token}<br/>{ handlerId, serviceName, endpointUrl, logFilePrefix?, logDirectory?, ... }
    B-->>MS: 503 Service Unavailable, Retry-After: 5<br/>(the broker is still replaying its commit log)
    Note over MS: Serves meanwhile, and waits as long as Retry-After says
    MS->>B: POST /api/mycelium/register (asked again)
    B-->>MS: 200 OK

    Note over MS,B: Service runs
    B->>MS: GET /health, on the liveness interval
    MS-->>B: 200 OK

    Note over MS,B: The service stops
    B->>MS: GET /health
    Note over B: After repeated failures the monitor removes the registration,<br/>unless the broker supervises the service
```

The service serves while it asks. Phloem runs its start-up recovery once its registration is
accepted or refused for good. A run begins only once the recovery has listed the runs it carries on,
so the recovery never carries on a run this orchestrator began. The Python host
(`vos_service/hosting.py`) asks the same way, in a task of its own that stops when the service shuts
down.

The registration may carry `logFilePrefix` — lowercase letters, digits and hyphens, the prefix of the
file the service writes its own log under — so the broker's log routes can find that log by the
service's connection id or name. The shared host sends the prefix of the log file it configured, and
a service that writes no file sends none. A service started with `--logDirectory` also sends
`logDirectory`, that folder's full path; one writing to the default folder sends none. The broker
refuses a folder outside the parent it allows (its `ServiceLogs:ParentDirectory` setting).

A service may delete the registration it made itself, at `DELETE /api/mycelium/services/{id}`;
another service's is refused with `403`. The broker's health monitor still removes one after repeated failed
health checks, unless the broker supervises the service.

## 6. Helpers — pulling logic out of Program.cs

When `Program.cs` accumulates inline static helpers — JSON-element coercion,
dictionary lookups, file-loading with fallback paths, value-normalization
switches — extract them into `vos.Service.<Name>/Helpers/<Name>.cs`
as a static class. This pulls the testable surface off the
`WebApplicationFactory` integration-test path and onto fast unit tests.

Worked examples:

- `vos.Service.Delta/Helpers/JsonValueCoercion.cs` —
  `CoerceToString(object?)`, `TryGetPropertyValue(IDictionary, string, out object?)`,
  `TryGetStringProperty(IDictionary, string, out string?)`. Every
  `JsonValueKind` arm + case-insensitive lookup pinned in
  `Tests/.../Helpers/JsonValueCoercionTests.cs`.
- `vos.Service.Delta/Models/EndpointTemplateTree.cs` —
  `Locate(SnapshotDocument, string?)` finds the root the `Endpoint` role binds and the
  named template beneath it in one snapshot, and answers the refusal when it cannot,
  so tests hand it a built snapshot and never start a broker.
- `vos.Service.Metabolism/Helpers/JsonValueUnwrapper.cs` —
  `Unwrap(object?)` maps `JsonElement` to native CLR types with
  `int → long → decimal` width escalation.
- `vos.Service.Shared/EffectivePropertyResolver.cs` (used by Tributary and Delta) —
  `TryGetEffectiveProperty`, where an exact name wins over a suffix match, with a
  `conflicts` list when more than one suffix matches.

What stays in `Program.cs`: registering dependencies, middleware order, route mapping,
start and stop callbacks, and route handlers that only call through.
Composition, not logic. That is what makes the `coverage.runsettings` exclusion
of an entry point honest: nothing a test could reach sits behind it.

### 6.1 Read and write machine-to-machine values with the invariant culture

Any value that arrives from JSON, from Mycelium, or from a command line and becomes model
data must be parsed with `CultureInfo.InvariantCulture`, and any number rendered back into a
message body or a model property must be formatted with it. A regional format describes how
numbers are shown to a person; it must never decide how data is read or stored.

```csharp
double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
Convert.ToDecimal(value, CultureInfo.InvariantCulture)
formattable.ToString(null, CultureInfo.InvariantCulture)
```

`Convert.ToDecimal(object)` is the easy one to miss: it is culture-sensitive only when the
boxed value happens to be a string, so it behaves correctly right up until a property arrives
as text.

Leaving it to the machine's setting does not fail loudly — it returns the wrong number. Under
a comma-decimal region such as `nl-NL`, `double.TryParse("30.5", out var v)` yields **305**,
because the dot is read as a thousands separator. A timeout, a site parameter or a range
bound silently changes by a factor of ten with no error anywhere.

**Formatting for a person is the opposite case.** Taproot's own output should follow the
operator's region, so leave display formatting alone. Only values sent between programs or
stored in the model use the invariant culture.

Tests prove this with `TestCulture` from `vos.Tests.Shared`: `CommaDecimal` forces a
comma-decimal region around a parse so the test fails on any machine rather than only on one
already configured that way, and `Display` pins a rendering assertion to a named culture.

### 6.2 Stamp model values with the model's clock, not the machine's

An instant a service writes into the model — when a submission arrived, when a source answered —
comes from `ModelClock`, never from `DateTime.UtcNow` or `TimeProvider.System`. The platform's clock
can be anchored: a simulation runs a village day through in minutes, and everything the platform
writes carries the instant the model has reached. A service stamping its own wall clock puts a
different year on the same run, and a reading that compares the two is comparing two clocks.

```csharp
builder.Services.AddModelClock<IntakeMyceliumClient>("Intake");   // in Program.cs
public sealed class SubmissionIntakeService(…, ModelClock time)   // where a model value is stamped
```

`AddModelClock` registers the clock and a follower that opens the broker's system-events stream, reads
what time the model thinks it is, and how fast that runs against real time, once per connection, and
re-anchors on each `ModelClockChanged` event; a dropped stream is opened again after two seconds.
Between readings the clock needs
nothing: it maps elapsed real time through the rate it was given. Where the broker cannot be reached
it stays on the wall clock, which is what the model's clock is when nothing has simulated it. The
first reading is logged with the distance between the two clocks, so a run's logs say plainly which
year the service is stamping.

**A real duration a service measures for itself is not model time.** How long a verification code
stays good, when a token is due for replacement, how long a cached answer lives — these keep
`TimeProvider.System`, because a simulation running sixty times real speed must not expire a person's
code in ten seconds. That is why the model clock is its own registration rather than the injected
`TimeProvider`.

**A model-declared transform reads the same clock.** `$now()` and `$millis()` inside a JSONata
expression the model carries — a `responseTransform`, or either transform on a pipeline wire — are answered
from the model clock, because those instants are written by an expression the model holds rather than
by service code. `$now()` takes no arguments here: a transform wanting a formatted instant writes
`$fromMillis($millis(), picture)`, which reads the same clock.

## 7. Program.cs — the same steps, most of them shared

`Program.cs` is wiring. Anything that makes a decision belongs outside it, where
a test can reach it — code inside an entry point cannot be called from a test.

1. Calls `WebApplication.CreateBuilder(args)` first, so the settings reader can
   see configuration and the environment as well as the command line.
2. Reads the launch settings; `Console.WriteLine(<Settings>.UsageMessage)` and
   `Environment.Exit(1)` when `Parse` returns `null`.
3. Calls `ServiceHost.ConfigureLogging(serviceName, logFileName, settings.LogDirectory)`.
   Every line goes to the console, in every environment, because whatever started
   the service captures its standard output; it also goes to the file, in the
   `--logDirectory` folder or four folders above the build output. Pass
   `writeToFile: false` under the Testing environment: writing files from shared
   build agents invites flaky tests.
4. If a `VerificationKey` was supplied, calls
   `builder.AddMyceliumTokenAuth(verificationKey, issuer, audience)`. The
   recipient name is this service's own, so a token addressed anywhere else is
   refused before any handler code runs.
5. Registers the broker client and the service's own dependencies. A service
   that registers (§5) adds `builder.Services.AddMyceliumRegistration(serviceName, launchSettings)`.
6. With authentication enabled, calls `app.UseAuthentication()`, `app.UseAuthorization()`
   and `app.UseMyceliumModelToken()`. The last keeps the bearer a request
   arrived with, so the service's own calls back to Mycelium are made for the
   model that request was about.
7. Maps **POST `/handle`**, and calls `app.MapHealthAndStats(serviceName,
   myceliumUrl)` and `app.MapShutdown(serviceName)` for the rest. A service that
   keeps no registration calls `app.MapHealth(serviceName)` in place of the
   first.
8. `app.Run()`, inside a `try` whose `catch` returns
   `ServiceHost.FailedToStart(serviceName, error)`: it logs the failure, writes
   one line naming it to standard error and exits with code `1`, because whatever
   started the service reads its exit code and standard error, not its log file.

A service that is one pipeline node and nothing else takes all these steps from one call,
`DagNodeHost.Run(args, serviceName, logFileName, createNode)` in `vos.Service.Shared/DagNode`. That
call is the whole `Program.cs` of each such service. Echo, Delta,
Tributary, Forage, Metabolism, Phloem and Xylem map a `/health` of their own, and Echo and Phloem
make their own registration call on start; a new service uses the shared calls.

A service that validates its request against a JSON Schema adds three calls
(§9): `builder.Services.AddContractValidation()`, then `app.UseRouting()`
followed by `app.UseRequestContractValidation()` (after authentication when it
is enabled), and `.RequireContract<TRequest>()` on the route. The middleware reads
`ContractValidationMetadata` off the matched endpoint, so it must run after
`UseRouting` and before endpoint dispatch.

Registration is not a step in the request path: `AddMyceliumRegistration` runs
it off the startup path, so a broker that is slow or absent cannot stop the
service coming up; it is asked again until it takes the registration, and the
asking stops when the service does. Nothing is withdrawn on shutdown (§8).
Once the registration is taken, the service checks every `--registrationCheckSeconds`
(60 by default) that the broker still holds it, and registers again when the broker
answers 404: a broker that restarted, or whose health check removed the registration,
holds none until then. A value that is not a whole number of seconds above 0 is read
as 60, with a warning at start.

**What `/handle` receives.** A service is sent either a pipeline node
request or a graph relationship naming the Thing to act on.
`vos.Service.Shared.DagNode.HandleRequestRouter.Classify` makes that call and is
covered by its own tests, so the entry point only dispatches on the answer.
Forage's is the example; it answers pipeline steps alone, so it refuses a relationship:

```csharp
using var deadline = passedOnRequestLimit.StartDeadline(httpContext.RequestAborted);
using var reader = new StreamReader(httpContext.Request.Body);
var request = HandleRequestRouter.Classify(await reader.ReadToEndAsync());

return request.Kind switch
{
    HandleRequestKind.NodeEnvelope => Results.Ok(await steps.HandleNodeAsync(request.Json, deadline, httpContext.RequestAborted)),
    HandleRequestKind.RelationshipSubject => Results.BadRequest(new { success = false, error = ForageSteps.RelationshipCallRefusal }),
    _ => Results.BadRequest(new { error = HandleRequestRouter.DescribeExpectedShapes("Forage") }),
};
```

**The classifier is handed the body text, never a parsed body.** It reads the text itself
so that it can answer `Unrecognised` for a body that is empty or is not JSON at all —
the same answer it gives JSON that names no subject. A service that deserialised its own
body would raise on such text instead, and the caller would get a failed request where it
should have had a refusal — which the broker then calls again, posting the same unusable
body again. A guard in `vos.ContinuousIntegration.Tests` fails an entry point that
deserialises a request body itself.

**Staying current.** A service call about a relationship computes once. `InputChangeRecomputeService`
(`vos.Service.Shared.Subscriptions`) keeps the result current afterwards: `/handle` calls
`Watch(subjectId)` for the subject it just computed, and the service recomputes whenever one of its
**input** properties moves on a Thing it follows. The set of subjects grows from the calls the
service already receives, so it needs no rule of its own for finding them. One call sets it up, naming the handler
type that recomputes:

```csharp
builder.Services.AddInputChangeRecompute<StudyHandler>(
    "MyService", myceliumUrl, launchToken, handler => handler.InputProperties,
    (handler, studyId, ct) => handler.RecomputeAsync(studyId, ct));
```

Pass the handler's own `InputProperties`, which it derives from the list `Compute` reads, so the filter
cannot come to disagree with the inputs.

What makes it work:

- **Watching the subject is enough when every input is on it.** Mycelium publishes a derived value on the
  Thing that owns it, so a reduction whose members changed arrives as a property change on the subject,
  exactly like a setting someone edited. A handler that reads nothing else passes no second
  argument. The subscription holds each watched Thing and its type chain, so a default edited on an
  archetype recomputes every subject reading a Thing below it.
- **A service computing from other Things names them.** `Watch(subjectId, readsFrom)` also follows
  the Things the result is computed from, and a change on any of them recomputes **the subject**, never the
  Thing that changed. A reduction on the subject cannot always stand in for them: moving share between two
  members leaves a `Sum` over them unchanged while the split it stands for has changed. Re-registering
  replaces what a subject reads, so a service passes its current set on every recompute, and a Thing no
  subject reads leaves the subscription rather than arriving to be read and dropped.
- **Only inputs trigger it.** A compute service writes its outputs onto the same subject it watches, so
  reacting to every change there would recompute forever. Each handler exposes `InputProperties`, and the
  wiring passes that same set, so the filter cannot drift from what the handler reads.
- **An input that has not arrived is waited for, not failed.** A study built from a submission
  carries land and a programme and nothing about buildings, so a reservoir capacity is absent until a
  building model exists or somebody states one. `StudyInputs.WaitingFor` says which of a handler's inputs the study
  holds no number under — one it does not carry, and one carried with its number withheld — and a handler
  that finds any writes nothing, logs the names, and answers a `RecomputeAnswer` carrying them. The call
  is recorded completed and the watch above is what recomputes the study when the figure lands. A handler that
  threw instead would have its call recorded `__CallState=Failed` and called again each time
  the broker retries failed calls, for the life of the model, which reads in the log exactly like a service that is broken.
  Text where a number belongs is refused: that is a model to fix rather than a figure to wait for.
- **A reconnect recomputes.** `ISubscriptionClient.Reconnected` fires after any gap in the stream, on the same
  subscription or on one opened because the broker no longer held it. The stream of a new subscription
  carries nothing that changed before it, so every watched
  subject is recomputed — **each subject once**, however many Things it reads. A
  follower whose subscription is gone, or whose position the broker no longer keeps the changes after,
  opens another, adds its watched Things again and recomputes each subject once.
- **Each project is followed separately.** Mycelium binds a subscription to one model when it creates it, and
  a change event names no model — so one subscription cannot carry every project a shared service process serves. The
  service holds one per model instead. It learns which model a subject belongs to from the bearer on the
  `/handle` call that watched it, trades that bearer through the token exchange at `POST /oauth/token` for one that outlasts
  the subscription, and replaces it before it expires. Every recompute then runs under its own model's token,
  so a handler writes its results back into the project the subject lives in without knowing there is more
  than one. A project whose token cannot be extended does not take the others down with it.

The reference for the contract-validation wiring is
`vos.Service.Metabolism/Program.cs` with `Endpoints/EndpointMapper.cs`.

## 8. Health & lifecycle

Mycelium's `LivenessMonitor` polls `/health` every 15 seconds. Three
consecutive failures (a 45 s window) remove the registration of a service that
registered itself:

```text
00:00 - Service registers         (FailureCount = 0)
00:15 - GET /health → 200 OK     (FailureCount = 0)
00:30 - GET /health → 200 OK     (FailureCount = 0)
00:45 - GET /health → Timeout     (FailureCount = 1)
01:00 - GET /health → Timeout     (FailureCount = 2)
01:15 - GET /health → Timeout     (FailureCount = 3) → Auto-deregistered
```

A service removed this way registers again when it is next started, under a new
`HandlerId`: the identifier is made fresh in every process.

Only a service that registered itself is removed this way. A service the model
declares and Mycelium supervises is shown as stopped while its process is not
running, and stays listed so that
it can be started.

A service may delete the registration it made itself; another service's is
refused with `403`. A stopped service that did not stays listed until the
monitor removes it.

A service that holds a subscription stream open counts as alive while the
stream is active, even when one `/health` poll goes unanswered.

The `/health` body is not one shape across the services. `ServiceHost.MapHealth`
answers `status`, `service` and `processId`; Echo adds `requestsProcessed`, and
Metabolism answers its simulation counts. The monitor reads only two things: the
status code and, from a healthy answer, `processId` — the process a service the
platform did not start is running as, which is how the performance page measures
it. Nothing else in the body is relied on.

### Deregistration triggers

| What happens | How it is removed |
|---|---|
| A service that registered itself fails `/health` three times in a row | Mycelium removes the registration |
| An administrator, or the service itself for its own registration, removing the entry | `DELETE /api/mycelium/services/{handlerId}` |

A service that exits — on SIGTERM, on `POST /shutdown`, or stopped by Mycelium —
stays registered until the health monitor notices it is gone.

### A busy service is not a dead one

Before Mycelium launches a service it calls the service's `/health`, and reads the
answer one of these ways:

| Probe result | What it means | What Mycelium does |
|---|---|---|
| Success status | The service is up | Nothing — it is already running |
| Connection refused | Nothing is bound to the port | Launch the service |
| Timeout, or an error status | Something holds the port but will not answer | Leave it alone |

This matters when your handler is slow. A service saturated with work can miss
its probe deadline while still holding its port, and a second process launched
there could only fail to bind — while adding the load that makes the next probe
time out too. Your service will not be duplicated for being busy.

Note the difference from the removal table above: `LivenessMonitor` removes a
self-registered service that misses three polls in a row. The probe described
here only decides whether to *launch* a process, never whether to retire one.

### Launched services run with a memory ceiling

A service Mycelium launches gets a limit on the memory .NET manages for it — `DOTNET_GCHeapHardLimit`
in its environment, set from Mycelium's `DaemonLauncher:MemoryCeilingMegabytes`
(4096 by default, zero to switch it off). A service not on the .NET runtime
ignores it.

**What this means for you.** A handler that allocates without end raises an
out-of-memory error in your own process, with a stack trace pointing at the
allocation, instead of quietly growing until the host has nothing left for
anything else. If your service dies this way, the fix is in the handler, not the
ceiling. The usual cause is reading more of the model than the work needs — for
example fetching a whole entity type on every call when only a few things
are being acted on. Ask for the slice you need, keep reference data that rarely
changes between calls, and collapse a burst of triggers into one pass.

## 9. Contract validation

JSON Schema files, and the code that loads them and checks messages against them.
The schemas fix the shape of the messages between Mycelium and a microservice, so a
change to one shows in code review as a schema change rather than surprising anyone
when the code runs.

Schemas live under `vos.Service.Shared/Contracts/Schemas/` and are
embedded as resources in the shared assembly. The validator runtime lives in
`vos.Service.Shared/Contracts/Validation/`.

### 9.1 The schemas

| Schema | Producer → Consumer | Source of truth in code |
|---|---|---|
| `mycelium-register-request` | a registering microservice → Mycelium `POST /api/mycelium/register` | `MyceliumClientBase.RegisterAsync`, which sends the optional `logFilePrefix` when the host writes a log file, and `logDirectory` when the service was given a log folder |
| `token-response` | Mycelium `POST /oauth/token` → a microservice: `access_token`, `token_type`, `expires_in`, and `issued_token_type` for a token exchange | No client checks a reply against it now: the key exchange (`ApiKeyTokenSource`) reads the same reply without the schema check |
| `handle-request-metabolism` | Mycelium → Metabolism `POST /handle` | `vos.Service.Metabolism.Models.HandleRequest` |
| `adjustments-request` | Metabolism → Mycelium `POST /api/adjustments` | `vos.Service.Metabolism.Services.MyceliumClient.MoveQuantityAsync` |
| `fact-write-request`, `observation-write-request`, `observation-batch-request`, `sediment-deposit-request` | a microservice → Mycelium's write routes | The write helpers on `MyceliumClientBase` (§15) |

Each schema uses `additionalProperties: false` on every object subschema —
strict by default.

### 9.2 Public API

```csharp
var registry = new SchemaRegistry();
JsonSchema schema     = registry.Get("https://villageos/contracts/mycelium-register-request.schema.json");
JsonSchema sameSchema = registry.Get<MyceliumRegisterRequest>();   // via [ContractSchema]
```

`SchemaRegistry` eagerly loads every embedded schema and exposes them by
`$id`. One instance per process is sufficient. The constructor throws
`InvalidOperationException` at startup if any embedded schema is missing
`$id` or two schemas share an `$id` — a mistake made while writing a schema stops the service starting.

```csharp
[ContractSchema("https://villageos/contracts/mycelium-register-request.schema.json")]
public sealed record MyceliumRegisterRequest(/* ... */);
```

```csharp
var validator = new SchemaValidator();
ContractValidationResult result = validator.Validate(json, schema);

if (!result.IsValid)
    foreach (var e in result.Errors)
        log.LogWarning("contract violation {Path} [{Code}]: {Message}", e.Path, e.Code, e.Message);

validator.ValidateOrThrow(json, schema, schemaId);   // throws ContractValidationException
```

`ContractValidationError.Code` is one of a fixed set of public codes, independent
of NJsonSchema's own `ValidationErrorKind`:

| Code | Meaning |
|---|---|
| `Required` | A `required` property is missing. |
| `AdditionalProperties` | An unknown property is present (strict mode). |
| `Type` | The JSON type does not match `type` (string/integer/number/array/...). |
| `Format` | The value violates `format` (`uuid`, `uri`, `date-time`, …). |
| `ArrayLength` | `minItems` / `maxItems` violated. |
| (other) | The NJsonSchema `ValidationErrorKind` name, for anything not above. |

### 9.3 Adding a schema

1. Add a `.schema.json` file under
   `vos.Service.Shared/Contracts/Schemas/` with a unique `$id` of
   the form `https://villageos/contracts/<name>.schema.json`.
2. Set `additionalProperties: false` on every object subschema.
3. Add fixtures under
   `Tests/vos.Service.Shared.Contracts.Tests/Fixtures/<schema-folder>/`:
   - `valid.json` — at least one positive case.
   - `invalid-<reason>.json` — one or more negative cases.
4. Add the schema id to the positive/negative tables in
   `SchemaValidatorTests`. `SchemaSelfValidityTests` discovers it
   automatically.
5. Tag the C# request type with `[ContractSchema("<$id>")]` and add
   `.RequireContract<TRequest>()` to the route that accepts it.

Schemas are authored against Draft 2020-12.

### 9.4 Inbound middleware

`app.UseRequestContractValidation()` + `endpoint.RequireContract<T>()` check
the incoming `/handle` body. A body that breaks the schema is answered `400` with a
`{ schemaId, errors[] }` body before the handler runs. Each service opts in:
tag the request type with `[ContractSchema]` and add
`.RequireContract<T>()` to the route. Metabolism is the one service that
validates its `/handle` body this way.

### 9.5 Outbound validation in `MyceliumClientBase`

The `RegisterAsync` body and the body of every write helper (§15) are validated
on every call. What a violation does is set by
`SchemaViolationMode`:

- **Debug** builds throw `ContractValidationException`.
- **Release** builds emit a single `LogLevel.Warning` and let the call
  through.

Tests pin both paths regardless of build configuration through the virtual
`OutboundViolationMode` on `MyceliumClientBase`.

### 9.6 Metabolism's own call

`MoveQuantityAsync` validates its outbound body on every tick, through the
`protected` `ValidateOutbound` any subclass can call, under the same policy as
§9.5. Inbound
`RelationshipPropertyChanged` events arriving over the change stream are not
schema-validated — `MetabolismSubscriptionService` applies them directly.

### 9.7 Tests + coverage

`Tests/vos.Service.Shared.Contracts.Tests/` runs alongside the
rest of the solution under `dotnet test`. The test assembly is excluded from
coverage measurement by the `ModulePath` filter in `coverage.runsettings`; the
production code is measured as part of `vos.Service.Shared`.

`LoadEmbeddedRawSchemas`, which lists the embedded schema files, has branches
(the resource-name filter, and the throw for a missing file) that no test can
reach; the reading and registering it feeds *is* covered, through the
internal `SchemaRegistry` constructor that takes raw `(name, json)` pairs.

## 10. Testing patterns

Every microservice has a sibling test project at
`Tests/vos.Service.<Name>.Tests/`. It references what the service
references, and adds:

- `Microsoft.NET.Test.Sdk`, `xunit`, `xunit.runner.visualstudio`,
  `coverlet.collector`
- `FluentAssertions`, `Moq` (or NSubstitute)
- `Microsoft.AspNetCore.Mvc.Testing` if exercising endpoints via
  `WebApplicationFactory<Program>`
- Project references: the microservice + `vos.Tests.Shared`

Standard test files:

```text
Tests/vos.Service.<Name>.Tests/
├── <Name>LaunchSettingsTests.cs  ← only when the service has settings of its own
└── <Service>Tests.cs             ← the service's own work (handle endpoint, engine, and so on)
```

There is no per-service settings test or broker-client test for the standard
behaviour, because there is no per-service settings parser or broker client.
Both live in `vos.Service.Shared` and are covered once, thoroughly, in
`Tests/vos.Service.Shared.Tests`:

| Shared test file | What it pins |
|---|---|
| `Configuration/ServiceLaunchSettingsTests.cs` | Required settings, port bounds, every optional flag, configuration and environment fallback, a flag beating configuration, exact flag matching |
| `EndpointServiceMyceliumClientTests.cs` | Registration under each service's name, the endpoints Mycelium is given, a refusal returning false, holding no credential returning false without asking, a supplied token used without asking for one |
| `MyceliumRoutesTests.cs` | The routes every service builds its requests from, and that a property name which would otherwise change the path is escaped into one segment |
| `Hosting/ServiceHostTests.cs` | Health and statistics, shutdown answering before it stops, registration on startup, a starting broker asked again until it takes the registration, asking stopping when the service stops, no withdrawal asked of the broker on shutdown, a failing broker not stopping the service serving |
| `DagNode/HandleRequestRouterTests.cs` | Which shape a `/handle` body is, what an unusable one is answered with, and that text which is not JSON is answered rather than raising |

Copying a test is the same problem as copying the code. If a behaviour is the
same in every service, it belongs in the shared suite, not repeated per service.

**A test that waits, waits through `Settle`.** `vos.Tests.Shared.Settle` holds
the one clock a test may put on a wait for something to happen: `UntilAsync`
for a condition, `ForAsync` for a task, and `Ceiling` for a wait that needs the
duration itself. `BeforeAssertingAbsenceAsync(window)` is the pause before
asserting that something did not happen, and the only short wait a test keeps.
A shorter clock of a test's own fails correct code on a busy build agent, so
`TestWaitsKeepTheSharedCeilingTests` in `Tests/vos.ContinuousIntegration.Tests/`
fails a test file that writes one.

### 10.1 Testing a service's own settings

Only for a service that adds settings of its own. Cover the settings it adds and
that the shared ones reach the caller — not the shared behaviour again. See
`Tests/vos.Service.Metabolism.Tests/MetabolismLaunchSettingsTests.cs`.

### 10.2 Testing a service's own broker calls

Only for a service that makes broker calls of its own. Build it over
`vos.Tests.Shared.MockHttpMessageHandler` and
`vos.Tests.Shared.PerCallHttpClientFactory`:

```csharp
var handler = new MockHttpMessageHandler(respond);
var client = new MyceliumClient(
    new PerCallHttpClientFactory(handler),
    NullLogger<MyceliumClient>.Instance,
    "http://localhost:7243",
    serviceToken);
```

Use `PerCallHttpClientFactory`, not a single shared client. A client's timeout
cannot be set again once a request is in flight, so a subject that makes more
than one call fails on the second one for a reason that has nothing to do with
the code under test.

`Tests/vos.Service.Phloem.Tests/MyceliumGatewayTests.cs` is the fullest example.

**A stand-in answers what its author believed the broker answers.** That is the whole
of its value and the whole of its limit: a test written against one agrees with
whatever its author assumed, including an assumption that is wrong. A service that
posts a property with no type on it — a shape the broker refuses with a 400
carrying no body — passes every case written against a stand-in that answers 200
whatever the body is.

So make the stand-in refuse what the broker refuses, in the cases you care about,
and cover the shape of what you write in **10.2.1** as well.

### 10.2.1 Testing a service's broker calls against the real broker

`Tests/vos.BrokerContract.Tests` runs a service's own client against a **real
Mycelium started inside the test process** — real routes, real inheritance, real
writes, over no network. Nothing about a service has to change to be
tested this way: it reaches the broker over an `IHttpClientFactory` and a URL, and
the fixture supplies both.

```csharp
public class MyServiceWritesTests : IClassFixture<TheEngine>
{
    private readonly TheEngine _engine;
    public MyServiceWritesTests(TheEngine engine) => _engine = engine;

    private MyceliumClient Client() => new(
        _engine.ClientFactory, NullLogger<MyceliumClient>.Instance,
        TheEngine.Url, _engine.AdminToken);

    [FactAgainstTheEngine]
    public async Task What_it_writes_is_what_the_engine_holds()
    {
        var reservoir = await _engine.DeclareAsync($"Reservoir_{Guid.NewGuid():N}");

        await Client().RecordLevelAsync(reservoir, "waterStored", 12m);

        (await _engine.ValueOfAsync(reservoir, "waterStored")).Should().Be("12");
    }
}
```

`_engine.DeclareAsync(...)` and `_engine.RelateAsync(...)` arrange the model the way the engine takes
it, so an arrangement cannot be refused for the reason a case is looking for in the service, and
`_engine.ValueOfAsync(...)` reads back what the service wrote. A case in this project is marked `[FactAgainstTheEngine]` rather than
`[Fact]`: without an engine a plain `[Fact]` in that folder fails, saying to use the attribute.

It needs the platform's engine, which lives in the VillageOS repository, so it does
not run from a plain `dotnet test`. Stage one first:

```bash
./ci/stage-the-engine.sh            # from a VillageOS checkout beside this one
dotnet test Tests/vos.BrokerContract.Tests
```

With nothing staged every case still compiles and each is reported as skipped, saying no engine is
staged. The VillageOS pipeline runs it in every build, because that build has the engine to stage.

**Put a case here whenever a service writes to the model** — a Thing, a property, a
relationship. A write is where a service and the broker most easily come to disagree.

### 10.3 Service-specific endpoint tests

Services with substantial logic of their own — Metabolism's simulation engine,
Tributary's `ObservationIngestService` — get a `<Service>Tests.cs` exercising
that logic directly.

When the endpoint surface itself needs covering, use
`WebApplicationFactory<Program>` from `Microsoft.AspNetCore.Mvc.Testing` and
inject the settings through `UseSetting` on the host builder — the settings
reader falls back to those when no flags are present, which is always the case
under the test host. The `Program` class is `internal` by default with top-level
statements, so declare `public partial class Program { }` at the bottom of
`Program.cs` to make it reachable from the test factory.

### 10.4 Coverage expectations

Aim for **95% line coverage or better** on everything a service owns: its
settings record, its broker calls, and its business-logic classes.

A service entry point is excluded from coverage only when it holds nothing but
wiring — because what it decides lives in shared code and is covered there, or
its endpoints are driven end to end through the test host. An entry point that
handles requests itself stays counted, so the gap is visible rather than
hidden. Xylem's and Phloem's are counted for that reason.

When adding a service, add its `Program.cs` to the comma-separated
`<ExcludeByFile>` list in `coverage.runsettings` only when that is true of it.
`ServiceEntryPointsAreDecidedTests` fails the build for a service whose entry
point is neither excluded there nor named in the test as counted.

> The list is comma-separated on purpose: coverlet's XPlat data collector
> expects a single string there, and nested `<File>` elements are silently
> ignored.

## 11. Adding a new microservice

1. Copy `vos.Service.ModelBridge/` to `vos.Service.<Name>/` and rename the
   namespace and project file. Its entry point is the one `DagNodeHost.Run` call
   of §7 and nothing else. Change the service name and the log file name passed to it.
2. Add the new project to `VillageOS-API.sln`.
3. Copy `Tests/vos.Service.ModelBridge.Tests/` to
   `Tests/vos.Service.<Name>.Tests/` and update the project reference and
   namespace. Only copy tests for what the new service actually owns — the
   standard settings, registration and host behaviour are already covered in
   `Tests/vos.Service.Shared.Tests` and should not be repeated.
4. Add the test project to `VillageOS-API.sln`.
5. Run `dotnet test` from the repo root. The build hands the runner the
   solution, so step 4 is what puts the new tests into it — a test project left
   out of the solution still builds and still passes locally, and is never run
   on the build agent. `Tests/vos.ContinuousIntegration.Tests/` fails when a
   test project on disk is missing from the solution.
6. Add the new `Program.cs` to `<ExcludeByFile>` in `coverage.runsettings` only
   once it holds nothing but wiring. If it still handles requests itself, leave
   it counted and extract the handling instead.
7. Add a row for the service to the microservice table in `README.md`. That table
   is the first list of what this repository runs that anyone reads, and
   `Tests/vos.ContinuousIntegration.Tests/` fails when a service has no row. A
   project that is not a service anyone runs is named in
   `ReadmeListsEveryServiceTests.ListedElsewhere` with the reason instead.

Only add a `Configuration/` folder if the service has settings beyond the
standard ones, and only add a broker client if it makes broker calls of its own.

## 12. Pointers

Mycelium repo (`ReGenVillages/VillageOS`) holds the HTTP routes, the SSE change
streams, seed loading and the issuing of tokens. Where each call goes:

| Area | Endpoint (on Mycelium) | Method |
|---|---|---|
| Login | `/api/auth/login` | POST |
| API-key exchange, and a service token's swap | `/oauth/token` | POST (form body; a key in the `Authorization: Basic` header) |
| Session restore | `/api/auth/restore-session` | GET (HttpOnly cookie) |
| Stream token (for `?access_token=` on an SSE address) | `/api/auth/stream-token` | POST |
| Things | `/api/things` | GET, POST, DELETE |
| Properties | `/api/things/{id}/properties`, `…/properties/{name}` | GET, POST, PUT, DELETE |
| Relationships | `/api/relationships` | GET, POST, DELETE |
| Mycelium registry | `/api/mycelium/register`, `/api/mycelium/services/{id}` | POST, DELETE |
| A one-off read by selector | `/api/snapshots` | POST |
| Subscriptions (SSE) | `/api/subscriptions`, `/api/subscriptions/{id}/stream` | POST, GET (SSE) |
| System events (SSE) | `/api/events/stream` | GET (SSE) |

Full reference: the **Field Guide** on the VillageOS repository's wiki
(`ReGenVillages/VillageOS` → wiki → Field Guide), chapter *The API, route by route*. The route listing (Swagger) is at
`/swagger` when Mycelium is running (default
`https://localhost:7243/swagger`). Outside development only a signed-in administrator
can open it, and it sends no requests from the page.

### Giving a service an API key

Microservices sign in with a token issued in advance and supplied through the `Token`
setting (Mycelium issues it and sets it on the service's environment when it
launches the service, and the service swaps it before it expires, §4). A service
Mycelium does not launch — the public intake service most of all — holds an
**API key** instead, supplied through the `ApiKey` setting (configuration or
environment, never the command line). `ServiceCredential` exchanges it at
`POST /oauth/token` with `grant_type=client_credentials` and the key in the `Authorization: Basic`
header (its first 17 characters as the client identifier, the whole key as the secret), holds the token it is given, and
exchanges again shortly before it expires — never per call. A service holds one
of the two: given both `ApiKey` and `Token`, it refuses to start. A failed
exchange answers nothing rather than falling back to a broader credential.

Every service presents what `ServiceCredential` answers, whether it calls
through the shared client or builds the request itself, so a service written
either way honours `ApiKey`. Xylem, which reaches the broker directly to clear
a model and to launch the building-model import tool, asks the same thing.
Xylem runs with an administrator's credential: clearing a model is an administrator's route, and the
broker's service write check refuses every building-model write made under a service-role key, since
no template declares a prototype for Xylem.

Create a key like this:

```bash
TOKEN=$(curl -s -X POST https://localhost:7243/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"username":"admin","password":"<from bootstrap-credentials.txt>"}' | jq -r '.token')

curl -s -H "Authorization: Bearer $TOKEN" \
  -X POST https://localhost:7243/api/auth/keys \
  -H "Content-Type: application/json" \
  -d '{"name":"my-service-key","role":"service","modelId":"<model id>","serviceId":"<service Thing id>"}' | jq
```

A service key names its service's Thing in `serviceId` and that Thing's model in
`modelId`; one naming neither is refused with `400`, and start-up revokes an older
service key that names no service. The key's token carries that service's grants.
The response includes a `rawKey` field (such as `vos_sk_...`) — store it securely,
it is only shown once. Give it to a service through the `ApiKey` setting, or
exchange it yourself at `POST /oauth/token` (`grant_type=client_credentials`, the key in the
`Authorization: Basic` header) and
hand the short-lived token over through the `Token` setting. A key name stands
for one key in use: a name a key in use already has is refused with `409`, so a
second run of the example needs the first key revoked (`DELETE /api/auth/keys/{id}`,
or the API keys page) or another name. A revoked or expired key frees its name.

### Related docs

- [`METABOLISM.md`](METABOLISM.md) — Metabolism simulation lifecycle, one program in two
  modes (`--mode=consumes|produces`), tick logic.
- [`MODELBRIDGE.md`](MODELBRIDGE.md) — ModelBridge, the node that bridges the model and a pipeline: the
  `read`/`write` modes, the `thingId`/`property` param contract, and a worked example.
- [`DELTA.md`](DELTA.md) — Delta endpoint-registration service: how each registration is checked
  against the template tree the caller's model holds, and the `/handle` registration contract.

## 13. Common issues

### "Mycelium has not taken the registration (Connection refused …)"

Mycelium is not running or not accessible. The service keeps asking, so starting
Mycelium is enough; the service need not be restarted. Start it
(`cd ../VillageOS/vos.Mycelium && dotnet run`), verify with
`curl https://localhost:7243/api/mycelium/startup-status` (a route that
needs no credential), and check `--myceliumUrl` matches Mycelium's actual URL.

### Service shows as "Unreachable" in `/api/mycelium/services`

The `/health` endpoint is not responding. Test directly:
`curl http://localhost:<port>/health`. Check the port is bound
(`lsof -i :<port>` on macOS and Linux, `netstat -an | findstr :<port>` on Windows) and that the handler returns
`{ "status": "Healthy" }` with `200`.

### Service's registration was removed

Three consecutive `/health` failures (45 s window) on a service that registered
itself. Fix the health issue, then restart — the service registers again with a
new `HandlerId`.

### Port already in use

Stop whatever holds it — `kill $(lsof -t -i :<port>)` on macOS and Linux,
`Get-Process -Id (Get-NetTCPConnection -LocalPort <port>).OwningProcess | Stop-Process`
in PowerShell — then restart. Or pass `--port=<other>`.

### Schema validation rejecting valid-looking payloads

Schemas use `additionalProperties: false` strictly. Check that the request type's
field names use the schema's casing, that no extra fields are present, and that
nullable fields are typed correctly (`{ "type": ["string","null"] }` vs
plain `"string"`).

## 14. Endpoint services

In addition to relationship services (called when relationships are
created), Mycelium supports **endpoint services** — custom HTTP
microservices that expose their own API endpoints through
`POST /api/endpoints/{subdomain}`. They are found at seed load as connections
whose trigger is `http`, each carrying the `Subdomain` it is reached at, are
launched and supervised as relationship services are, and pass requests
through — Mycelium forwards request bodies as-is to the service's
`/handle` endpoint. Mycelium also exposes per-subdomain request figures (count,
average response time, errors), and a connection may carry
`AcceptsAnonymousCallers` to admit a caller with no credential, or `acceptsCallerKeys` to admit a
caller key, each as its own property. The token Mycelium forwards under also names the caller:
`vos:caller`, and for a person `vos:caller_account` and `vos:caller_application_roles`; an anonymous
call names nobody. A service checks the token's signature before trusting them.

Full implementation details: the *Services* chapter of the Field Guide on the
VillageOS repository's wiki.

### 14.1 Tributary token-exchange authentication and offset paging

Tributary is an endpoint service that works with any source: it has
**general** capabilities — signing in to a source by exchanging a token, and
reading a source page by page by offset — both driven entirely by the endpoint templates' settings. There is no
ArcGIS vocabulary in the code; ESRI is one configuration among others. No special
program, and no Delta change — the endpoint-template catalog already reads
templates several levels deep.

At the contract level: a template reaches the **kinds** it uses, through
`authenticatesBy`, `pagesBy` and `readsBodyAs`. A kind is a Thing in the seed,
not a word on the endpoint, and it declares the keys it requires — so an
endpoint that cannot satisfy its kind is refused before anything is called,
naming what is missing. `TokenExchangeAuthentication` gets a credential or reuses one;
`OffsetPaging` reads a source page by page and gathers every page before
reshaping the answer; `BinaryResponse` reads the body as bytes; `ZippedLinesResponse`
reads a zip archive and keeps the lines that hold a stated text.

Reaching no kind for a role is a valid answer meaning the plain behaviour — no
credential, no paging, a text body — and is what the root `Endpoint` template
does. A source-specific child template reaches the kinds it needs, and the
nearest declaration up the `is` chain wins, exactly as a narrowed key does.

Adding an endpoint that uses a kind the platform already implements is a seed
change with no release. Naming a kind nothing implements is refused saying both
what the model asked for and what this service can do.

The `EsriEndpoint` template, how a token is exchanged and kept, and how
offset paging works are in [`TRIBUTARY.md`](TRIBUTARY.md), the document for
the service that does them. So are the endpoint templates and how they relate,
the kinds of property a template holds, and why Tributary fetches and reshapes
but works out no figures, which Metabolism does.

## 15. Writing data back — Facts, Observations, Sediment

A handler usually reacts to model changes (via subscriptions, §5.1) and writes results back.
`MyceliumClientBase` ships a helper for each of the three write kinds, so every microservice's
`MyceliumClient` inherits them and no service writes its own. Each that sends a body validates it against
an embedded contract schema (§9) before the call. The first four surface failures as an
`HttpRequestException` carrying the `StatusCode`; the last two answer with a `BrokerAnswer` instead:
whether the broker accepted the request, the broker's words, whether the request can be tried again
(a status of 500 or more, or the broker not reached), and the broker's `Retry-After`. Tributary's own
client also states whether the broker had no room for the readings, in which case nothing was written.

| Helper | Write kind | Route | Returns |
|---|---|---|---|
| `SetFactAsync(thingId, property, value)` | **Fact** — a settled value, written before the call returns, never dropped | `POST …/properties/{p}/facts` → 201 | the change's `sequenceNumber` |
| `RecordObservationAsync(thingId, property, value, observedAt?)` | **Observation** (single) | `POST …/properties/{p}/observations` → 202 | — |
| `RecordObservationsAsync(thingId, samples)` | **Observation** (batch) | `POST …/{id}/observations` → 202 | accepted count |
| `DepositSedimentAsync(readings)` | **Sediment** — a load of history, written straight into Sapwood's finished history | `POST /api/sediment` → 202 | `SedimentDepositResult` |
| `DepositReadingsAsync(subjectId, readings)` | **Sediment**, for a service writing a long history: split into requests of at most 50,000 readings, each checked against `sediment-deposit-request` | `POST /api/sediment` → 202 per request | `BrokerAnswer` |
| `ReportHistoryChangedAsync(thingId)` | Asks the platform to judge a Thing's history again after a deposit | `POST /api/things/{id}/history/changed` | `BrokerAnswer` |

```csharp
long seq = await mycelium.SetFactAsync(thingId, "status", "active");
await mycelium.RecordObservationAsync(thingId, "temperature", 21.5m, DateTime.UtcNow);
int accepted = await mycelium.RecordObservationsAsync(thingId, new[]
{
    new ObservationSample("temperature", 21.7m),          // no time → Mycelium stamps the batch
    new ObservationSample("flow", 3.1m, DateTime.UtcNow), // or name the observed-time yourself
});
SedimentDepositResult deposit = await mycelium.DepositSedimentAsync(new[]
{
    new SedimentReading(thingId, "temperature", 19.8m, DateTime.UtcNow.AddDays(-1)), // observedAt required
});
```

**Pick by intent.** A *Fact* is a value that must be kept exactly (status, configuration, a corrected
value). An *Observation* is a sampled reading — sent often, queued, and merged when several arrive
together. *Sediment* is a one-off load of history that skips the live queue and writes Sapwood's
finished history directly;
its entities must already exist and every reading must carry an `observedAt`.

**Which kinds a property takes.** A property's `AllowedWriteKinds` (`Both` / `FactOnly` / `ObservationOnly`) decides what it
accepts; the wrong kind returns **405**, an unknown thing/property **404**.

**Reference.** The **Echo** service demonstrates all three in
`Services/WriteKindsDemo.cs`, wired to `POST /demo/write-kinds`. The contract and the per-language
(Go/Node/Python/Rust) snippets are in
[`SERVICE_CONTRACT.md`](SERVICE_CONTRACT.md) § "Writing data back". The schemas live in
`vos.Service.Shared/Contracts/Schemas/{fact-write,observation-write,observation-batch,sediment-deposit}-request.schema.json`
(§9.3). Tests: `MyceliumClientWriteKindsTests` (Shared) and `WriteKindsDemoTests` (Echo).

---

## 16. Pipelines and how they run

A **pipeline** is a graph with no loops whose **nodes are microservices**, joined by **typed
data-flow wires**. You build one visually in **Trellis → Pipelines** (see
[the Field Guide](FIELD_GUIDE.md#41-building-one-on-the-canvas), Part VI), and the **Phloem** orchestrator microservice runs it — working out
which node waits for which, calling each node through the same `/handle` every handler already serves,
and passing each node's outputs to the inputs of the nodes after it.

A pipeline is **Things + relationships** in the model, so the platform itself knows nothing
about any one pipeline. What is particular to pipelines sits in the model archetypes (seed), the Phloem
orchestrator and the Trellis editor.

### 16.1 The model

```mermaid
graph LR
  PIPE[Pipeline] -->|has| N1[node: Generate]
  PIPE -->|has| N2[node: Echo]
  N1 -->|"has a wire, carries to"| N2
  N1 -->|has| C1["Connection<br/>(Subdomain)"]
  C1 -->|has| S1[Service]
  S1 -->|is| PROTO[prototype]
  PROTO -->|has| PORT["Port<br/>(direction/type/required)"]
```

- **A pipeline's parts are joined along predicates that roles bind.** A pipeline reaches its nodes along
  the one `holdsBox` binds, a node its ports along `holdsPort`, its connection along `callsThrough`, its
  wires along `holdsWire` and its choices along `holdsPath`, and a connection its service along `runsOn`.
  Every shipped template binds `has` to each. Phloem follows the roles and never the name `has`, and a
  pipeline in a model that leaves one of them unbound is refused, naming the role.
- A **PipelineNode** binds a **Connection** (`node ‑callsThrough→ Connection ‑runsOn→ Service`). The
  Connection's `Subdomain` is the address Phloem forwards each node's call to.
- **Ports** are `Port` Things of their own on the service **prototype**, found by following the bound
  service's `is` chain (relationships are **not** inherited through `is`, so ports are found when read).
- A **wire** is a Thing of the wire archetype that its node holds. It reaches the node it feeds along
  `carries`, the predicate the `WirePredicate` role binds, and Phloem follows whichever relationship
  from the wire reaches a node. It reaches the out port it takes its value from along the predicate the
  `InputConnector` role binds, and the in port it delivers to along the one the `OutputConnector` role
  binds. It carries `fromPath`,
  `toPath`, `itemTransform` and `listTransform` and no port names. The item transform sees one item,
  which goes on by itself; the list transform sees every item at once, so the items meet on its wire. A
  wire drawn as a relationship between two nodes is refused. Two wires between one pair of nodes are two Things, so a pair may carry as many as its ports
  allow.
- The `carries` name is the model's to choose, and it is deliberately not `feeds`: that word already
  names matter moving between built things (a swale into a buffer, a compost station into a
  greenhouse), and a dashboard scope resolves a predicate **by name**.
- **A wire is taken on something.** It relates along the predicate the `TakenOn` role binds to the
  Thing the `Success` or `Fail` role binds, or to one of its node's choices, and carries only when the
  node's answer is what it is taken on. Every service node has the shared out port the `ErrorPort` role
  binds, which carries the node's error.
- **Every path ends at one Output node**, which stands for nothing and may carry a rule in `when` that
  decides how the run ends (§16.3).
- **Every role is a role Thing that binds the archetype playing it**, never a name. The role words are
  `pipeline`, `pipelineNode`, `connection`, `service`, `port`, `pipelineWire`, `wirePredicate`,
  `inputConnector`, `outputConnector`, `pipelineInput`, `pipelineOutput`, `pipelineRun`, `nodeRun`, `takenOn`, `success`,
  `fail`, `errorPort`, `decisionPath` and `comparesWith`; each role Thing has a fixed identifier (the standard
  version 5 identifier of its word) and reaches the one Thing playing it along `binds`. A model that
  leaves a drawing role unbound is refused, naming each unbound role, and a role that binds two Things is
  refused naming both. The names below are only what the seed tool happens to choose. Phloem asks for the
  bound archetypes through the subscription selector (`boundTypes` for a role's members, `predicateRole` on
  a traversal rule), and the Trellis pipeline editor reads the same bindings off the model it has loaded,
  so renaming any of them changes nothing on either side.
- The `seed-migrate` tool in the private VillageOS repo (`tools/seed-migrate/pipeline-enable.js`)
  adds the archetypes, the Phloem Connection, example Echo node services with typed Ports, a demo
  Pipeline, and a role Thing bound to each archetype and predicate playing a role. Its demo pipeline
  runs `Generate → Echo → Output`, every wire taken on `success`, once `Generate`'s `message` input is
  bound to a run parameter.

### 16.2 Making a microservice a node — the envelope

A node is a service that, in addition to its normal graph/http handling, recognises one extra `/handle`
request shape — the **node envelope** — and answers with **outputs**. It only adds to the
[Service Contract](SERVICE_CONTRACT.md): same `POST /handle`, same JWT, same registration.

```jsonc
// orchestrator → node                          // node → orchestrator
POST /handle                                     {
{                                                  "result": "success",             // or "fail"
  "runId":  "<guid>",                              "outputs": { "echo": "hello" },  // by OUTPUT-port name
  "nodeId": "<guid>",                              "error": null
  "params": { /* static node params */ },        }
  "inputs": {                  // by INPUT-port name
    "message": "hello",                           // in-band literal, or…
    "geometry": { "ref": { "thingId": "<guid>", "property": "mesh" } }  // …a graph reference
  }
}
```

A `fail` answer may also carry `"retry": {}`, optionally with `"afterSeconds": n`, to say the failure can
be tried again (§16.3), and with `"nothingSent": true` where the step only waited, for its turn at an
outside provider or for a call already under way; a C# node throws `FailureCanBeTriedAgainException` to answer so, and
`NodeFailedException` for a `fail` answer that carries outputs. Either exception may also name the `kind`
of the failure, one of `somethingChanged`, `notReached`, `refusedByARule` and `noRight` (`FailureKinds`), and
a node can have a rule of its own for each kind (§16.3).

A service whose kind carries `proposesWrites` writes nothing itself. Its answer holds a `proposal` beside
`outputs`, the platform signs it, and the orchestrator hands the signed part on as the output `proposal`. A
service whose kind carries `savesProposals` saves such parts, as ModelBridge does in its save mode
([`MODELBRIDGE.md`](MODELBRIDGE.md)).

A request is a node invocation **only when it carries both `runId` and `nodeId`**. Anything else is a
graph or http body the service handles as its own; the two never collide. A rehearsal adds
`"rehearsal": true`, sent only then. A service declares `rehearses` (on itself or a kind above it) when
its block writes nothing but its answer; only such a block is called in a rehearsal. It declares
`mayBeCalledAgain` the same way when it answers a repeated call for the same run, node and item with
its first answer, so a restart that caught the call may make it again (§16.3).

- **Reference inputs.** Large values are not sent in the request itself: an input may be `{ "ref": { "thingId",
  "property" } }`, which the node resolves via `GET /api/things/{id}/properties` before running.
  Return the same shape to hand a large value downstream. The referenced property may be a **derived
  property** — a value computed live from a reduction over related Things (such as the total panel
  area summed over every element that `is SolarArray`). It resolves as an ordinary effective property, so a
  compute node reads a model-wide reduction with no special handling. Such a property can be **null**: when a
  related Thing cannot contribute a number, the model decides whether the reduction skips it or yields no
  value at all, and yielding no value is the default. Handle a null reference input rather than assuming
  a number.
- **Parameter-bound inputs.** An input port can be filled from the **run's parameters** instead of a
  wire: a node's `parameterBindings` property maps an input port to a run-parameter key, and Phloem fills
  that input from the spawn's `parameters` before calling the node (an explicit wire into the same port
  wins). A source node can then take different values on each run without the drawing being changed; the editor's **Params** form supplies the values.
- **Settings a service sends with every call.** A service's `callParameters` property holds a JSON
  object in a `vos.String`. Phloem merges it under each box's own properties in every call that box
  makes to the service. A box setting a key the service's `callParameters` already set, or
  `callParameters` that are not a JSON object, is a problem listed when the drawing is built. Only an
  administrator writes `callParameters`.
- **Ports & `/manifest`.** A node advertises typed ports — `{ portName, direction: in|out, type, required }`,
  and `collection: true` on a collection port, left out when false (`PortDescriptor.Input(..., collection: true)`
  in C#), and `eachItemOnce: true` on a collection input that takes equal items once, left out likewise — so the editor can check that each wire joins ports of the same type; expose them at `GET /manifest`. A service whose `callParameters` choose its step answers one step's ports at `GET /manifest/{step}`; a node on the shared C# host overrides `PortsOfStep`. The manifest may also say
  `rehearses` (the service writes nothing but its answer, so a rehearsal may call it) and list `settings`,
  each `{ name, required, values, default }`: the values a node carries as properties and the service
  reads from `params`. `tools/pipeline-playground/declare_service.py` reads the manifest to declare the
  service, its connection, its ports and a published pipeline that runs it in a seed.
- **Explaining the service and its choices.** State `explanation`, `whenToUse` and `example` on the service
  Thing in the seed, each a `vos.String` holding a JSON object of words by language, and the Pipelines page
  shows them. A Thing an in port offers may state the same three, and may relate to each Thing it applies to
  along the predicate the `ChoiceAppliesTo` role binds. A service that writes those relationships declares the
  predicate and both ends on its prototype, through a `RelationshipWrite` Thing. The manifest carries none of
  these texts.
- **Collection inputs.** A port may be `collection: true`: when that input receives a **list**,
  Phloem runs the node **once per item**, hands every item the node's other inputs, and
  **gathers** each output port into a list for the nodes after it; an out port marked as a collection gathers every
  item's list into one flat list, without the items that left it empty. Several wires into one collection input are gathered as one list, in the
  order of the wires' identifiers, whatever order they were drawn in. A resumed run finds each item by its place in
  that list. A node into which several wires lead starts once, when every step wired into it has ended. A step that
  failed, or whose branch was not taken, has ended too: the node runs with what the other wires carried.
  An input marked `eachItemOnce: true` takes the first of several equal items and skips the others. Two items are
  equal when their JSON text is. Every item keeps its place, so the `index` of the items called can have gaps, and
  `total` counts the skipped ones. Without the mark each equal item is called for. Tributary's `historyChanged`
  input is marked, so a Thing on several wires has its history judged once in a run; a call that failed is tried
  again for that Thing alone. The node service still sees one item per call (a
  single value on the collection port, plus the item `index` in the envelope). The node property `onItemError`
  chooses `fail` (any item fails → the node fails, and its failed items take its fail wires) or
  `continue` (failed items take the fail wires, and are dropped where there are none → node `partial`).
  An **empty list** calls nothing: the node succeeds, its node run states a `total` of 0, and its success
  wires carry an empty list, reshaped by a list transform as any list is. A once-per-item node after it runs
  over no items too, as it does after a node that ran once and answered an empty list; a node that runs once
  is called with the empty list. Its fail wires and the wires of
  its choices carry nothing, so with no success wire the run fails.
  The node property `itemsAtOnce` is the most of its items called at once. It is a whole number of at
  least 1, and a box with none, or a blank one, uses the orchestrator's own limit; any other value
  refuses the drawing, naming the box and the value. It never raises that limit. An item
  that waits to be tried again gives its place up for the pause and takes a place again before its
  next attempt, so a pause holds up no other item. A
  pipeline's own `runsAtOnce`, a whole number of at least 1, is the most of its runs that go at once;
  a pipeline with none has no limit, and any other value refuses the drawing. A fresh start past the
  limit, a run started again included, is recorded queued with its `queueNumber` and begins in its
  turn. A run that waits for a state gives its place up, and resumed, carried-on and recovered runs
  go past the limit. A caller that waits for its run waits for its place too, and if it goes away
  while the run is queued, the run is recorded cancelled. A connection that states `done_within`
  counts the time in the queue against it, so the broker may send the call again.
- **Items that go on by themselves.** From a node set to `continue`, each item goes on to the next node
  as soon as it answers, rather than waiting to be gathered, along a wire with no list transform from a
  port answering one value per item into a once-per-item input that wire alone fills (no second wire,
  no parameter, no choice) and that is not marked `eachItemOnce`, which needs the whole list. An item transform reshapes each item, and the item still goes on by itself;
  one that fails fails that item without a call. There `index` is the item's place where the items were first spread out, and the
  item record's `total` is that first count. A stop starts no more items. Anywhere else the items meet
  and are gathered into a list as above.
- **Branching: success, fail and the node's choices.** An answer of `fail` follows the node's fail
  wires; with none, and no rule on the Output node saying otherwise, the run fails. A node holds its
  choices — Things of the kind the `DecisionPath` role binds. Each carries a rule in `when`, an
  expression in the language of wire transforms over `{inputs, outputs}`, and sees the Things it relates
  to along `comparesWith` as `$things`, a list of `{id, name}`. On a success the one choice whose rule
  holds is taken, or the one without a rule when none holds; two holding, none holding with no choice
  without a rule, or a rule answering anything but true or false fails the node. A node with no choices
  carries on along its success wires. A node every wire into which carried nothing is recorded
  `notTaken` and never called.
- **A choice of Thing on an in port.** An in port may offer Things along the predicate the `Choice` role
  binds, and the node names the one chosen along the same predicate, which fills the input unless a wire
  or a parameter does.
- **A produced Thing.** An out port may carry `produces`. A Thing the node answers under it — a value with
  an `id`, an identifier, or a list of either — is related from the node run along the predicate the
  `ProducedThing` role binds.

**.NET SDK base.** `DagNodeService` (`vos.Service.Shared`, namespace `…Shared.DagNode`) maps the
envelope onto business logic:

```csharp
public sealed class MyNode : DagNodeService
{
    public MyNode(IHttpClientFactory httpClientFactory, ILogger<MyNode> logger, string myceliumUrl,
        LaunchToken? launchToken = null, string? apiKey = null)
        : base(httpClientFactory, logger, myceliumUrl, launchToken, apiKey: apiKey) { }

    public override IReadOnlyList<PortDescriptor> Ports { get; } = new[]
    {
        PortDescriptor.Input("message", "string", required: true),
        PortDescriptor.Output("echo", "string"),
    };

    protected override Task<NodeResult> ExecuteNodeAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var message = context.Input("message")?.GetString() ?? throw new InvalidOperationException("message required");
        return Task.FromResult(NodeResult.Ok(("echo", message)));
    }
}

// A service that is this node and nothing else hands it to DagNodeHost.Run (§7), which maps this
// /handle with /manifest, /health, /stats and /shutdown. One that handles other requests too maps it:
var passedOnRequestLimit = new PassedOnRequestLimit(launchSettings.PassedOnRequestLimit, TimeProvider.System);
app.MapPost("/handle", async (HttpContext ctx, MyNode node) =>
{
    using var deadline = passedOnRequestLimit.StartDeadline(ctx.RequestAborted);
    using var reader = new StreamReader(ctx.Request.Body);
    var request = HandleRequestRouter.Classify(await reader.ReadToEndAsync());
    return request.Kind == HandleRequestKind.NodeEnvelope
        ? Results.Ok(await node.HandleNodeAsync(request.Json, deadline, ctx.RequestAborted))
        : Results.BadRequest(new { error = HandleRequestRouter.DescribeExpectedNodeEnvelope("MyNode") });
});
```

`HandleNodeAsync` parses the envelope, resolves `ref` inputs, runs `ExecuteNodeAsync`, and shapes
`{result,outputs,error}`. Each request is handed a deadline, which the step reads as `context.Deadline`: the
`--passedOnRequestLimitSeconds` less 2 seconds for the answer, counted from when the request arrived, and
`PassedOnRequestDeadline.None` when no limit was given. `Deadline.TimeLeft` tells a step whether work it is
about to wait for can finish before Mycelium gives up on the request. The deadline does not cancel the step's
work: the cancellation token stays the request's own. The shared Python package hands each run the same
deadline as `NodeContext.deadline`, whose `time_left()` answers the seconds left or `None`; where the limit
is 2 seconds or less it gives the whole limit and warns when the step is mounted. A throw becomes `{result:"fail",error:"…"}` — never an unhandled 500 — so the
orchestrator records the failure and follows the node's fail wires. **Echo** (`EchoNode`) is the reference node
(`message` → `echo`). Non-.NET services implement the same JSON envelope directly.

> **Node vs. spawner.** Being a node is one role; **spawning** a pipeline is a different one. Whatever
> creates the relationship or makes the call that starts a run is a spawner (§16.3), and need not be a
> node.

### 16.3 The orchestrator (Phloem)

Phloem is a service like any other; everything it does goes **through Mycelium**.

**Spawn — http, waiting for the result.** A caller spawns through Mycelium's endpoint route and **waits for the result**:

```jsonc
POST /api/endpoints/phloem   { "pipelineId": "<guid>", "parameters": { } }
// → { "runId", "pipelineId", "success", "nodes": [ { "nodeId","name","status","outputs","error" } ], "error" }
```

**Spawn — http, answered once the run is recorded.** The Trellis editor spawns with `"async": true` so it gets
the run id **before the pipeline runs** and shows the run's progress from the stream of model changes instead
of waiting for the result:

```jsonc
POST /api/endpoints/phloem   { "pipelineId": "<guid>", "parameters": { }, "async": true }
// → { "success": true, "accepted": true, "runId": "<guid>", "pipelineId": "<guid>" }
```

A run that cannot be recorded does not start, and is answered with the reason as `error`: `400` when the model
refuses the run, so that asking again cannot help, and `503` otherwise. A pipeline
Phloem refuses is still accepted, because its run is recorded as refused, with the reason.

**A subject in `parameters`.** Either spawn may name the run's subject as `parameters.subject`, an
identifier or `{id, name}`. It is read from the model before any run is created: the run carries
`{id, name}` with the model's name, and relates to the Thing along the predicate the `RunSubject` role
binds, as a run the model starts does. A subject that is not an identifier, or names no Thing the model
holds, is answered `400` naming the value; no run is created and no run identifier is returned.

Either body may also carry `"rehearsal": true`. **A pipeline without `published: true` is a draft**: the
model never starts it — a state, a relationship, a cadence or a follow-on node naming it is refused —
and a draft runs only as a rehearsal.

**Spawn — graph (`X runs Pipeline`, answered once the run is recorded).** A pipeline can also be spawned **from the model**,
like `consumes`/`produces` drive Metabolism: the `seed-migrate` tool declares a `runs` predicate that
names, along `notifies`, a **graph Connection** bound to the Phloem Service. Creating a `<X> runs <Pipeline>` relationship makes Mycelium
forward the relationship envelope (`{relationshipId, subjectId, targetId, properties}`) to the same
`/handle`; a body carrying `pipelineId` is an http spawn, and any other is resolved against the model
(`PipelineStart`): a pipeline runs itself, a connection runs the pipeline drawn from it (chosen as
*Which pipeline a start runs* below says) or the one it reaches along the predicate the
`PipelineStart` role binds, and anything else is refused with `400`; `properties` are the parameters.
So **any service can start a pipeline** by creating that relationship. Because Mycelium gives a
graph-triggered call only its service call limit (fifteen seconds by default),
Phloem answers once the run is recorded and runs the pipeline in the background, writing the
result to the `PipelineRun`. A run that cannot be recorded now is answered `503` with the reason, and
Mycelium sends the relationship again. A run the model refuses, such as one about a Thing deleted since,
is answered `400` with the reason and is not sent again.

**Spawn — graph (any other predicate naming a Phloem connection).** A relationship written along any
other predicate that names a Phloem connection along `notifies` starts a pipeline: one whose start node
stands for the predicate starts first, and otherwise the one whose start node stands for what the
relationship reaches. A connection written along directly is no starting point of its own. The
envelope names the relationship, and the orchestrator reads it by its id.

**Spawn — state (a Thing enters a watched state).** A **state Connection** bound to the Phloem Service
starts a pipeline drawn from it when a Thing enters the state it watches, with the entering Thing as
the run's `subject` — the name the Pipelines page gives a start node's port, carrying the Thing's id and
name, which a wire narrows by its from-path. The run relates to that Thing along the predicate the
`RunSubject` role binds.

**Which token a run acts under.** While a call is answered, Phloem swaps the call's token for one
that lasts a day, and the rest of the call acts under it: a start, a start its caller waits for, a
start again, a run carried on, the answer to a wait, and a stop. When Mycelium will not swap the
token, Phloem answers `503` and starts, resumes or stops nothing. A queued run keeps the token it was
queued under and begins under it. A run recovered after a restart, or when the broker hands Phloem a
further model, presents the token the service holds for the run's model, read when the run begins. A
queued run of a model dropped before the run begins presents the token that model was handed over with,
which Mycelium refuses once it expires; it never presents the service's own credential.

**A run a state entry starts reports how it went.** `PhloemPrototype` declares
`whenTheServiceReportsCompletion`, so the state entry's call stays open while the run goes. A state
entry is the call whose target is a connection; the request's `relationshipId` is then the call record,
and the run keeps it as its `callRecordId` property. The orchestrator reports `received` once the run is
recorded, then `completed` when the run succeeds, `failed` with the run's reason when it fails or is
refused at its start, or `stopped` when a person stopped it or the Thing it is about was deleted (the reason
reads `Run stopped: <why>`). The platform starts a failed run again while its Thing stays in the state, within the
connection's limits; a stopped one waits for a person's retry. A failed run
also records its reason in its `error` property. A run started by hand, by a `runs` relationship, by a
cadence or by another pipeline reports nothing, which is why `RunsPipelineConnection`, `StopsConnection` and
`ResumesRunConnection` each declare `whenTheServiceAnswers`. Reports for one call record go in order. A report that does not
reach the broker, or that the broker fails on with a `5xx`, is sent again after a pause that starts at
one second, doubles each time and stops growing at five minutes, until the broker takes it; a `409` or
`404` stops the sending, and any other `4xx` stops it with a warning, since the same report would be
refused again. A run with a call record stays held by the orchestrator until its last
report is taken, even when the run is refused at its start, and on start, before recovering waits and
unfinished runs, the orchestrator sends again what each such run owes: `received` for one still going,
its end for one that has ended.

**Spawn — cadence.** In each model it serves, the orchestrator holds every Thing of the archetype the
`Cadence` role binds from one subscription on that archetype, made under that model's token, which
carries each change and each cadence made later, and when that stream drops it subscribes under that
model's newest token and reads them again. It looks at what it holds once every second of real time, and starts the pipeline drawn from it (its start node stands for the cadence) for
each instant due since its `lastDue`, every `intervalMinutes` of model time, with the cadence as the
run's `subject` and the instant as the parameter `due`; it writes `lastDue` first. Instants a clock
jumped over, or that fell while the orchestrator was away, run once at the latest.

**Spawn — a follow-on node.** A node of the kind the `PipelineFollowOn` role binds stands for a pipeline
and starts a run of it on its own task, with what reached the node as the new run's parameters and the
subject carried over; the run that started it carries on without waiting. The new run relates to the
one that started it along the predicate the `StartingRun` role binds (`startedBy` in the shipped
template), and the node's output `startedRun` names the new run. A node standing for the pipeline it is
in is refused before the run.

**Which pipeline a start runs.** A start offers the Thing the relationship reaches, the states that
Thing watches, and the message kind and external system the arriving Thing relates to. A published
pipeline fits when everything its start node stands for is among those. Of the pipelines that fit, the
one whose start node stands for the most starts, whatever order the pipelines are read in. Two
published pipelines whose start nodes stand for exactly the same Things refuse the start, naming both,
and so do two that stand for as many different Things; the refusal is answered with `400`. A draft
never counts. When nothing fits, the start falls back to the pipeline the target reaches along the
predicate the `PipelineStart` role binds.

```mermaid
sequenceDiagram
  participant Caller
  participant Mycelium
  participant Phloem
  participant Node as Node service
  Caller->>Mycelium: POST /api/endpoints/phloem {pipelineId}
  Mycelium->>Phloem: lazy-start + forward
  Phloem->>Mycelium: load subgraph (POST /api/snapshots)
  Phloem->>Phloem: build the graph + validate (no cycle + port types)
  loop each node once every wire into it has a settled source
    Phloem->>Mycelium: POST /api/endpoints/<node-subdomain> {runId,nodeId,params,inputs,rehearsal?}
    Mycelium->>Node: lazy-start + forward
    Node-->>Phloem: {result, outputs, error}
  end
  Phloem-->>Caller: {runId, success, nodes[...]}
```

**What a run does:** (1) load every Thing the pipeline's drawing is made of in one read of `POST /api/snapshots`,
which registers nothing; (2) build the graph (each node's connection, its ports read along `is`, its
wires from `PipelineWire`); (3) check the drawing before anything runs — an ordering of the nodes by
what each depends on, which fails when the graph has a loop, a wire joining ports of different types, a list or
item transform that does not compile, an item transform on a wire from a node that runs once (no items
travel along it), a required input nothing fills (no wire, no choice, and no parameter binding
whose parameter the run was given), a node with more than one collection input, a pipeline without
exactly one Output node, a node that cannot reach the Output node, a choice no wire leaving its node is
taken on, more than one choice without a rule on one node, an Output node standing for a system or a
pipeline, a node standing for the pipeline it is in, and a rule on the Output node that does not
compile. Every problem is listed, each node's own among them, and a refused run is written once with
status `refused` and every reason in `error`, before any node is called; (4) **record the run**: the
run with its `is`, the relationship to its pipeline along the predicate the `runOf` role binds, the one
that holds it and those to its subject, to the run that started it and to the run it repeats are written
as one fragment. So is each node run with its `is`, the relationship its run holds it by (`holdsNodeRun`)
and the one to its node (`nodeRunOf`). A run the broker refuses to record does not start and leaves nothing in the model, and its
result carries the broker's reason;
(5) run — each node starts as soon as every node wired into it has finished; nodes that do not depend
on each other run at the same time, up to a limit, each called through Mycelium's endpoint route, with each wire that carries to the
input it feeds. A node every wire into which carried nothing is recorded `notTaken` and never called;
(6) **keep the run current** — the node run is created with `startedUtc` and declares `outputs`,
`finishedUtc` and `attempts`, and its final status writes `outputs` and `finishedUtc`, on **one
`NodeRun` Thing per node** (its identifier is worked out from the run and the node, so a page following the change stream sees a property
change, not duplicate Things), each change of state written as one fragment, and a node run whose first
write failed written whole with its next status and the time it started; a Thing answered under an
out port marked `produces` is related from the node run along the predicate the `ProducedThing` role
binds, all that one answer named in one fragment, so none is related when the broker refuses one; the
run itself keeps `parameters` as given, and the fragment that writes `finishedUtc` when it ends also
retracts the relationship that holds it, unless a report on it is still owed. No text the orchestrator
writes into the model holds a signed part: the number of Things and relationships it proposes stands in
its place, as `proposedThings` and `proposedRelationships`. A sentence that quotes one, such as the error
of a rule, says `(a signed part)` there.

**The broker retires finished runs.** The orchestrator reads no finished run and deletes none. The run
kind's template declares, along the predicate the `RetiringState` role binds, the state a run must be
in and for how many seconds of model time; the shared site template retires a run 30 model days after
it succeeded, was cancelled or was rehearsed, and 90 after it failed, was refused or could not be
rehearsed. The broker then retracts the run
with its node runs and their attempts, which it holds along `has`. A stop request the run's maker wrote
goes with it too; one a person wrote stays, with its reason, and only the relationship to it goes. A
run still queued, running, waiting or trying is in neither state and stays, and so does a run that a
Thing outside it holds along `has`. A read at an instant before the retirement still sees the run. The
orchestrator needs no deletion grant for any of this.

**How a run ends.** The Output node may carry a rule in its `when` property, in the same language as
wire transforms, read over `{inputs, failures}`: the values that reached the Output node, and one entry
for each fail wire that carried into it, naming the node it came from, the port and that node's error.
The rule alone decides whether the run passes: true passes the run; false or nothing fails it, with
"its rule does not hold"; any other answer, or an error while evaluating it, fails the run and says
why. Without a rule, any fail wire carrying into the Output node fails the run. A run carries `requestId`, the broker's
request-log entry that started it, read from the `Vos-Request-Id` header on `/handle`.

**Stopping a run.** A run is stopped by a stop request — a Thing of the kind the `StopRequest` role
binds, carrying `reason` — related to it along the predicate the `RunStopping` role binds (`stops` in
the shared template, which names the orchestrator's `StopsConnection` along `notifies`). Related to any other Thing, a stop request stops every run about that Thing
still queued, running, waiting or trying. A queued run is recorded `cancelled` at once and never
begins. A run under way stops at its next node, a pause between attempts
ends at once, and a waiting node run's two relationships are retracted in the write that records it
`cancelled`; each node not finished is recorded `cancelled` with
the reason, and the run `cancelled` with the reason as its `error`, related to the request along
`stoppedBy`. Once a stop has ended every run it names, Phloem writes `answeredUtc` onto the stop's
relationship; a delivery of a stop carrying it is answered `alreadyAnswered` and stops nothing, so a
stop sent again never stops a run started after it. A stop that did not finish carries no mark and is
carried out again on its next delivery.

**When the Thing a run is about is deleted.** After a call fails, Phloem reads the run's subject. When the
broker answers `404`, Phloem reads the subject's state history, `GET /api/things/{id}/state-transitions`: the
broker answers it for a deleted Thing, and answers `404` again for a Thing Phloem may not read. When the history is
answered, the run ends: no further item, attempt or node is called, and the run is recorded
`cancelled` with the deletion as its `error`, without a `stoppedBy`. A subject that cannot be read, or that
Phloem may no longer read, ends nothing. Nor does the deletion of a Thing Phloem may not read. A run whose
calls succeed does not read its subject again.

**A stop node.** A pipeline can stop runs itself. A node of the kind the `PipelineStop` role binds takes
`things` (one Thing or a list) and `reason`, and writes one stop request per Thing carrying the reason,
related along `requestedBy` to its own run and along the `runStopping` predicate to the Thing. It
answers `requested`, the number written, or fails naming the Things it could not write a request for,
and carries on. The run a request is `requestedBy` is never stopped by it.

**Retrying.** A node carrying `attempts` (with optional `pauseMinutes`,
`pauseGrowth`, `pauseSpread` and `tryingMinutes`) calls again while a call never reaches its service —
a transport failure, a timeout, a server error from the broker — and when the service answers `fail`
with `"retry": {}`, optionally `{ "afterSeconds": n }`; the wait asked for is taken in real time when
it is longer than the policy's pause, and counts against the trying time as it passes in real time. A wait, asked for or the
policy's own, that would end past the trying time ends trying, and the node takes the service's answer. Any other answer from the
service is final, a refusal among them. Each attempt is an `Attempt` Thing the node run holds, written with its
relationship as one fragment, its count on the node run's `attempts`, and the node run stands at
`trying` between them. The pause is in model minutes. A node that gives up fails like any other. An answer
whose `retry` says `"nothingSent": true` is no attempt: the step only waited, for its turn at an outside
provider or for a call already under way, so it is neither counted nor written. The node stands at `trying` and calls again after the wait
asked for, or after the policy's first pause when none was asked for, until the trying time ends. Such a call
counts against the trying time as it passes in real time too; calls that were sent and the policy's own pauses
count on the model clock. The trying
time is counted from the first start and is not written, so an orchestrator restarted before any attempt was
written starts it again, and one restarted later counts all the time since the first attempt on the model clock. A
written `attempts` that is not a whole number, or a written `pauseMinutes`, `pauseGrowth`,
`pauseSpread` or `tryingMinutes` that is not a number, refuses the drawing, naming the box, the setting
and the value; one left out or blank means no retries, or that setting's default.

**A rule for each kind of failure.** A node may hold rules along the predicate the `holdsFailureRule` role
binds. Each names one kind of failure along the predicate the `ofFailureKind` role binds, and carries
`attempts`, with optional `pauseSeconds` and `pauseGrowth`. A failure of a kind that has a rule is tried
again by that rule, whether or not the answer carried `retry`. A call that never reached its service, or a
server error, is of the kind `notReached`. Each rule counts only the attempts that failed as its kind, the
first one included, and its pause is taken in real seconds. The node's `tryingMinutes` holds for all kinds
together. A kind without a rule, and a failure that names no kind, follow the node's own policy. An attempt
that counted against a rule is related to its kind along the same predicate, so the count goes on after a
restart. A rule without `attempts`, one that names no kind the orchestrator knows, a second rule for one
kind, or a number out of range refuses the drawing.

**Calculating again.** When a save fails as `somethingChanged` and its rule for that kind has attempts left,
sending the same parts again cannot succeed. After the rule's pause, every step before the save that
proposes writes calculates again, with every step between it and the save, and then the save is called with
the new parts. A step whose path was not taken before is judged again too, because the new answers may take
it.

- A step between them that has answered and declares neither `proposesWrites` nor `mayBeCalledAgain` is not
  called twice. The save then fails with its own error, which names that step. A step between them that
  waits for a Thing ends it the same way.
- A save that runs once per item has nothing calculated again, because the steps before it calculated for
  every item.
- The attempts made before are kept, and the next ones are numbered after them. A step that succeeded and
  calculates again has all its attempts again.
- A step that proposes writes and has no policy keeps the number of times it was asked in its node run's
  `attempts`, so the record shows how often a run calculated.
- The save's failed attempt and every step and item that calculates again are written in one write, as
  `trying`, before anything is called. A restart therefore never hands the save an answer from before the
  change. Where that write fails, nothing calculates again and the save fails, saying so.
- An item the step is not handed again is recorded `notTaken`, and the save is not handed it either.
- Two saves can depend on one step. When the second finds that something changed while that step calculates
  again for the first, it waits for the step to answer before it has it calculate again.

**After a restart.** The orchestrator holds each run along the predicate the `holdsRun` role binds, from the Thing the
`Orchestrator` role binds, from its first write until it finishes, so on start, and when the broker hands it a
further model, it reads that model's runs under way rather than every run ever recorded. It carries a trying node run on, and each item of a once-per-item node
from its own record: an item that answered is not called again, a paused item's next attempt is
numbered after those recorded, and an item with no record is called. A node or item caught in the
middle of a call is called again when its service, or a kind above it, says `mayBeCalledAgain`;
otherwise the run fails, saying the call may have reached a service that does not say it may be called
again, and the caught node is recorded `interrupted`. A start or end node caught mid-step runs again; a
tell, follow-on or stop node caught mid-step fails the run, because what it does may already be done.
Because no record holds a signed part, a run whose save was not made yet calls the steps whose proposal is
missing once more, with every step between them and the save, under the rules of calculating again; where
one of those may not be called twice, the run fails and names it.
A run that already ended is left alone. Queued runs go back in the order of their `queueNumber`,
behind the runs carried on, and a queued run whose pipeline is deleted is recorded refused.

**When a pipeline or a node is deleted.** Its runs lose the relationship to it, and Phloem reads that as
deleted. A run caught in a call fails on the next start when its pipeline or that node is gone, and the
node run is recorded `interrupted`. A run waiting at a deleted node fails on the next start, or as soon as
the answer or the deadline comes. A run waiting in a deleted pipeline fails when its answer or its deadline
comes, not before. Such a run can be started again only while its pipeline exists. The Pipelines page still
lists the run and leaves the deleted node out of it.

**Starting again, or carrying on, a run a restart stopped.** Two more `/handle` shapes answer a run
the restart failed with a node `interrupted`. `{"startAgain": runId}` starts a fresh run of the same
pipeline with that run's parameters and answers its run id once the fresh run is recorded; the fresh
run relates to the run it repeats along the predicate the `RepeatedRun` role binds (`repeats` in the
shipped template). `{"carryOn": runId}` takes a person's word in place of `mayBeCalledAgain`: the
interrupted node or item is called again and everything that answered is kept. Both come through
`/api/endpoints/phloem`, which lets only a caller allowed to change data through. Both are refused for
a run no restart stopped part way through a call, and for a run another run already repeats, answering
"Run … was started again as run …".

**Rehearsing a draft.** A rehearsal ends `rehearsed`, or `cannotRehearse` at a node whose service does
not rehearse, or at a service node that waits; a tell, follow-on, stop, wait or relate node does
nothing and is recorded `rehearsed` with what it would have sent, started, stopped, waited for or
related as its outputs; the run carries `rehearsal`.

**A node may wait for a state.** A node that relates a range along `provenBy`, and the in port whose Thing
must enter that range along `awaitsThrough`, waits for that Thing to enter the range. A service node is
called and its answer recorded with status `waiting`, carrying its outputs before the wait. In the same
write the node run relates to the Thing it waits for along the predicate the `AwaitedThing` role binds
and to the range along the one the `StateWatch` role binds. The platform answers the node run itself,
through the connection its archetype names along `notifies` (the template declares
`NodeRun notifies ResumesRunConnection`); a call whose target is a node run resumes its run, and an answer that
arrives while the placing sweep still holds the run resumes it once that sweep ends. Resuming is one
write: the node run succeeds, both relationships are retracted and the run is running again. An answer
that carries `__CallFailedWith` says that the service call meant to bring the Thing into the range
failed for good: the node fails with that error, reads nothing along a predicate it follows, and takes
its fail wires or fails the run. Any other
status that ends the wait retracts both relationships in its own write. On start the orchestrator
ends the wait of a node run whose call record is `Completed` the same way, as a failure where the record
carries `__CallFailedWith`, leaves one the platform is still answering, and writes both relationships again for one missing either, reading the awaited Thing from its port
when the `awaits` relationship is gone; a wait whose Thing or range is gone fails, saying which.

**A wait may carry a limit.** A node that waits, a wait node or a relate node may hold
`waitsAtMostMinutes`, a whole number of model minutes above zero. Its node run records `waitsUntil`,
the model instant the wait fails at, in the write that places its watch; once that instant passes
without the Thing entering the state, the node fails with a reason naming the Thing, the state and the
minutes, and takes its fail wires or fails the run. A node waiting for work done outside the model holds
`waitsAtMostRealMinutes` instead, counted on the real clock; its node run records `waitsUntilRealTime`,
the real instant the wait fails at, and the reason says real minutes. A node holding both limits is
refused, since a wait counts on one clock. With none, or an empty one, the node waits without
limit; a limit is cleared by writing it empty, since a model fragment keeps a value it leaves out. A
restarted orchestrator reads `waitsUntil` or `waitsUntilRealTime` back and holds it on its own clock.

A node that waits runs once, so a collection port on it is refused, and so is a wait through a port
nothing fills.

**A wait node** — of the kind the `PipelineWait` role binds — calls no service. The run stands at
`waiting` as soon as it reaches the box, with the Thing on the awaited port as its output, and resumes
as a waiting service node does. A wait node may relate to a predicate along the predicate the
`ReachedAlong` role binds; when its wait ends it reads what the awaited Thing reaches along that
predicate and answers those Things, each with identifier and name, on its `reached` port, an empty list
when it reaches none. A read that fails fails the node, which takes its fail wires or fails the run. A
wait node naming no state, following two predicates, or with nothing wired into its port refuses the
run before anything runs.

**A relate node** — of the kind the `PipelineRelate` role binds — starts a service the way the model
does. It stands for a predicate along `standsFor`, reads the connection that predicate names along
`notifies`, and from it the service it runs on and the state it relates along `provenBy`. It relates the
Thing on its `thing` port along the predicate to that service, unless the relationship is there
already, so the platform calls the service; a write refused because another run's write landed first counts as already related. It then
waits for the connection's state as a wait node does, and gives the Thing on `thing` and, on
`written`, whether this run wrote the relationship. A restarted orchestrator may carry it on, because
running it again writes nothing new. A node standing for a connection, or for a predicate that names
no connection along `notifies`, a connection binding no service, a connection naming no state or two,
and a node with nothing wired into `thing` refuse the run before anything runs; a read or write the
broker refuses fails the node with the broker's reason and places no watch. The Pipelines page offers
and refuses relate boxes by the same rule as `PipelineDagBuilder.RelatingOf`, in the same order
(`PipelineModel.relatingOf` in `vos.Trellis/src/pipeline/model.ts`), so a change to either needs the
same change to the other.

**A tell node** — of the kind the `PipelineTell` role binds — stands for an external system and sends it
what reached the node: it writes a Thing under the archetype the `SentMessage` role binds, holding that
value, held on the run along the predicate the `holdsMessage` role binds and related to the system along the predicate the system is told
through (reached along the predicate the `ToldThrough` role binds), the message and its relationships as
one fragment. The broker delivers it once to the connection that predicate names along `notifies`, as it
does any relationship written along a predicate that names one. Only the told-through predicate's own
`notifies` is read, not one on a kind it `is`, because the drawing's snapshot reaches the predicate's
own connection and not a kind's; `PipelineDagBuilder.RelatingOf` reads a relate box's predicate the same
way. A system told through no predicate that names a connection refuses the run. The node answers success or fail, passes on what reached it, and
carries on towards the Output node.

*Internals:* `IMyceliumGateway` stands between the run logic and HTTP (so `PipelineExecutor` is
unit-tested without a network); `PipelineGraph` + `PipelineDagBuilder` build the `PipelineDag`,
`DagValidator` checks it, `MyceliumGateway` is the HTTP implementation. Which archetype plays which role
is read from the role Thing that binds it (`PipelineRoles`) and kept for each model until the cadence
subscription carries a role bound to another Thing, so Phloem takes no archetype name at launch
and a model may call its archetypes anything.

### 16.4 Creating & running a pipeline

1. **Enable a seed:** run the `seed-migrate` tool from the private VillageOS repo
   (`node tools/seed-migrate/pipeline-enable.js <seed.json> --write`), then reload the
   broker (clear `vos-data`).
2. **Author:** Trellis → **Pipelines** (the Field Guide, Part VI) — drag services from the palette, wire output→input
   ports (the editor checks port types), **Save**.
3. **Run:** click **Run** — the editor uses the spawn answered at once and **shows each node's status as it changes**
   (running → succeeded / failed / skipped / notTaken, and `waiting`, with a ring and colour of its own,
   while a node waits for a state; a node run may also stand at `trying` between attempts, or at
   `interrupted` when a restart caught it in the middle of a call); **Cancel**
   writes a stop request for the run, and is
   offered on a run that is queued, running, waiting or trying. Or create an `X runs Pipeline` relationship to
   start it from the model (answered once the run is recorded).

> **Scope.** Spawns that wait and spawns answered at once, nodes that run at the same time once their
> inputs are ready, **live run status and Cancel**, past runs shown again from the run history,
> **run parameters filling inputs**, and **collection inputs** (one collection input per
> node, several wires into it gathered as one list in the order of the wires' identifiers). Every run executes every node: nothing is cached between runs. A wire's two port types are checked
> for equality, with an empty or `any` type matching everything; whether a list is wired into a collection
> port is not checked before the run.
