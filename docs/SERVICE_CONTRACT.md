# VillageOS Service Contract (HTTP and server-sent events)

The contract every managed microservice speaks, independent of language. It is plain HTTP, with
server-sent events (SSE: one long HTTP response the server keeps writing events into) for changes,
plus a single JSON Web Token (JWT) signed on the P-256 elliptic curve, so a service can be written in any language. The Go, Node, Python, and Rust services in this
repo are reference implementations of the handler side; the shared .NET `SubscriptionClient` and
Trellis are reference consumers of the subscription side.

A service plays one or both roles:

- **Handler** — exposes `POST /handle`, `GET /health`, `POST /shutdown`; registers with Mycelium
  and is called for each matching relationship. (Every reference service does this.)
- **Subscriber** — needs live model data, so it takes a snapshot and follows an SSE stream
  instead of polling. (Metabolism does this; the snippets below show it in each language.)

A handler may additionally act as a **pipeline node** by recognising one extra `/handle` request
shape (the node envelope) and replying with outputs — see the
[SERVICES.md §16.2 (node contract)](SERVICES.md). It adds to everything below and changes none of it.

## Startup

Mycelium starts a service with these flags (a service ignores ones it doesn't need):

| Flag | Meaning |
|------|---------|
| `--port` | Port the service listens on |
| `--myceliumUrl` | Mycelium base URL |
| `--issuer` / `--audience` | Expected JWT issuer/audience (validation must match what Mycelium signs) |
| `--serviceCallLimitSeconds` | How long Mycelium waits for the service to answer a service call, in whole seconds (15 by default), so a service can keep its own waits shorter |
| `--passedOnRequestLimitSeconds` | The same for a request Mycelium passes on to the service from another (90 by default). A service reads either limit as none when it is absent or unusable, and is free to keep a limit of its own or none |
| `--scheme=https` | Passed only when Mycelium runs with `Https:Only` on. It then addresses the service at `https://localhost:<port>`, so a service given this flag must answer `/handle`, `/health`, `/stats` and `/shutdown` over HTTPS; a self-registration naming an `http://` address is refused with `400`. The shared C# host does not act on the flag |

Plain service-specific flags (such as `--mode=consumes`) are passed through verbatim.

The two credentials are **not** flags. Mycelium sets them on the service's environment, and a service
reads them from configuration:

| Setting | Meaning |
|---------|---------|
| `Token` | A service token issued beforehand. A service holding an `ApiKey` in its place exchanges the key for one (see Authentication) |
| `VerificationKey` | Base64 of Mycelium's public signing key, for checking inbound `/handle` JWTs |

A command line is readable by every process on the host and is recorded by anything that logs the
line a service was started with, which is why neither credential travels there.

## Authentication

One JWT, signed on the P-256 elliptic curve (ES256). The service token (the `Token` setting) carries `vos:token_type=service` and no scope:
Mycelium holds each write to what the service's prototype declares the program writes, as
[`RELATIONSHIP_SERVICES.md`](RELATIONSHIP_SERVICES.md) § How Relationship Services Work describes.
Use it for the service's own registration. Inbound `/handle` calls are signed by
Mycelium with a short-lived service token carrying the request's `vos:model_id`; check them against
`VerificationKey` with the given issuer and this service's own recipient name, naming ES256 as the
only algorithm you accept, and reuse the inbound token for any callback so a service shared by several models acts on
the request's model. `VerificationKey` is the public half of Mycelium's pair: it checks a signature
and cannot make one. See [`SERVICE_AUTHORING.md`](SERVICE_AUTHORING.md) § Inbound JWT validation for
why naming the algorithm matters.

A service the broker launches is handed a `Token` that lasts 24 hours, and outlives it: a .NET service
swaps it through the token exchange at `POST /oauth/token` once two hours or less are left
(`AddLaunchToken`, checked every 15 minutes). A service the broker does not launch holds an **API key** (the
`ApiKey` setting) instead of a `Token`, not both: a C# or Go service given the two refuses to start, and the Node,
Python and Rust examples use the key and leave the token unused.
`ServiceCredential` exchanges it at `POST /oauth/token` with `grant_type=client_credentials` and the
key in the `Authorization: Basic` header, holds the minted token, and exchanges again shortly before it expires.
A key can be confined to one model, which is what confines the service. Ask `ServiceCredential` for
what to present rather than reading the `Token` setting, so a service that builds its own requests
honours a key as well as one calling through the shared client.

EventSource and other streaming clients that can't set headers pass `?access_token=<token>` on the SSE
stream URLs instead. That token is a **stream token** from `POST /api/auth/stream-token`, not the
sign-in JWT: an address is recorded (access logs, proxies, browser history) where a header is not, so
the platform mints one with the viewer role and a lifetime of minutes and refuses it on every route
that is not a stream. A service can set a header, so it never needs one.

## Handler endpoints (the service exposes)

| Method | Path | Body / result |
|--------|------|---------------|
| `POST` | `/handle` | Mycelium posts a relationship (`relationshipId`, `subjectId`, `targetId`, `properties`); reply `{ "success": true }` |
| `GET` | `/health` | `200` `{ "status": "Healthy", "processId": 4242 }` — `processId` is optional; with it, the platform reads the processor, memory and thread figures of a service it did not start itself, which it otherwise cannot reach |
| `POST` | `/shutdown` | Stop work and exit |

**Timing guarantee.** When the trigger relationship arrives inside a `POST /api/model/fragment`
batch, `/handle` is called only after the whole fragment is applied — every Thing, relationship, and
property value in the batch is readable, and derived properties are recomputed. A handler never
observes a half-applied fragment. The services of several handled relationships in one fragment are
called in creation order.

**A relation can arrive more than once.** Mycelium sends a relation again when it cannot confirm the handler
finished, and a handler that reconnects after a break is sent what it missed. `relationshipId` is the
same on every delivery of one relation, so a handler in any language recognises a repeat by that key,
does the work once, and answers 2xx to the repeat. C# handlers have a shared helper for this — see
[Authoring a service](SERVICE_AUTHORING.md).

**A failure answer is a service call to be sent again.** Mycelium judges the handler's outcome, not
the transport: a status outside 2xx, or a 2xx whose body carries `"success": false`, records the
call as failed and the platform calls again. A `400` alone is a refusal — the handler read the
body and turned it down, and the same body would earn the same answer — recorded once with the
handler's own words and never sent again. A 2xx with no `success` field, or with a body that is not
JSON, counts as done.

**A report, where the connection finishes its calls on one.** A connection that relates along
`completesWhen` to `whenTheServiceReportsCompletion` — itself, through its service, or through the
service's archetype — reads a 2xx from `/handle` as accepted, and the call stays open. The service then
reports on the call record named by `relationshipId`, with its own token:
`POST /api/relationships/{relationshipId}/report` with `{"report":"received"}` once it has the work,
then `{"report":"completed"}`, `{"report":"failed","reason":"…"}`, or `{"report":"stopped","reason":"…"}`
for work a person stopped. The answer is `200 { "state": … }`;
`400` for an unknown report, or a failed or stopped one without a reason; `403` for anyone but the service that was
called or an administrator; `409` for a record not waiting for that report; `404` for an unknown
relationship. `received` is taken on a `Sent` call finished by the done state or a report;
the other three on a `Sent` or `Received` call finished by a report. A received call is not
sent again whichever way it finishes. After a failed one, a connection that calls again makes a new
call, with its own `relationshipId`, once its wait has passed and while the Thing stays in the state;
on any other connection a person retries it. A stopped one always waits for a person's retry. Past the connection's `done_within`, a call still waiting for its report is failed with "no
completion reported". In C#, `MyceliumClientBase.ReportCallAsync(callRecordId, report)` posts the
report (`CallReport.Received`, `CallReport.Completed`, `CallReport.Failed(reason)`,
`CallReport.Stopped(reason)`, the last two refusing an empty reason before anything is sent); a `409` raises `CallRecordNoLongerWaitingException`, and any
other answer outside 2xx raises `HttpRequestException` carrying the status.

**Every call carries `Vos-Request-Id`**, naming the broker's request-log entry for that call, so a
service can quote it in its own log and an operator can find the request in the console's Requests
page. It is new on every delivery, so it is not a key for recognising a repeat; `relationshipId` is.

## Registration

- `POST /api/mycelium/register` (Bearer) — `{ handlerId, serviceName, endpointUrl, startCommand, stopEndpoint, healthEndpoint }`, and an optional `logFilePrefix`: lowercase letters, digits and hyphens, the prefix of the file the service writes its own log under, so the broker's log routes can find it. A service that writes no log file sends none; any other value is refused with `400`. An optional `logDirectory`, the full path of the folder a service started with `--logDirectory` writes in, is sent by such a service only; a folder outside the parent the broker allows is refused with `400`. It answers `{ Service, ModelTime }`: the registration, and the model clock as `GET /api/time` would answer it
- While the broker starts it answers the registration `503` with `Retry-After`. A service asks again after that, and after a `408`, a `429`, any other `5xx` or no answer at all, waiting as long as `Retry-After` says, at most five minutes, otherwise one second doubling up to five minutes. It stops on any other `4xx`, which the broker would give again.
- `DELETE /api/mycelium/services/{handlerId}` (Bearer) removes a registration: a service may remove the one it made itself, and another service's is refused with `403`. The broker removes a registration after repeated failed health checks, unless the broker supervises the service.

An open SSE stream also counts as a sign of life: a service that is actively streaming
is treated as healthy even if its `/health` is briefly unreachable.

## Subscriptions (live model data over SSE)

Take one snapshot, then follow the changes, rather than asking for the same objects again and again.

**Reading once registers nothing.** `POST /api/snapshots` (Bearer) takes the same selector as below and
answers `{ watermark, snapshot }`, the snapshot a subscription would answer, with the same read access
and refusals, and registers no subscription. Use it when you read and do not follow: the broker checks
every registered subscription on every write until it is deleted. `includeLaterMatches`,
`includeObservations`, `observationCadences` and `includeSnapshot` belong to a subscription only.

In C#, `SubscriptionClient.ReadSnapshotAsync(selector)` sends this request: it posts the selector
exactly as `SubscribeAsync` posts it to `POST /api/subscriptions`, and answers `SnapshotReadResult`,
the watermark and the snapshot. It registers no subscription, so there is no identifier to stream and
no `UnsubscribeAsync` to call. A selector the broker refuses is raised as `SubscriptionRefusedException`
with the broker's status and words, as a refused subscription is; its message names the read.

### `POST /api/subscriptions` (Bearer) → snapshot + watermark

Body is a selector:

```jsonc
{
  "all": false,                       // true = whole model + all future objects
  "ids":   ["<guid>"],                // seed objects
  "names": ["Pump-01"],               // seed by name
  "types": ["Pump"],                  // seed by type (transitive `is`)
  "typeIds": ["<archetype guid>"],    // the same, by the archetype's identifier, because names are not unique
  "boundTypes": ["<role thing guid>"],        // the archetype a role Thing binds, and every Thing that is it
  "boundKinds": ["<role thing guid>"],        // the archetype a role binds and every archetype beneath it, no instance
  "boundArchetypes": ["<role thing guid>"],   // the one Thing a role binds, alone
  "propertyValues": { "<property>": "<text>" }, // with a type field: only the members whose property holds exactly that text
  "traverse": [ { "predicate": "produces", "direction": "outgoing", "depth": 1 } ],  // or predicateRole
  "includeIsAncestors": true,         // default true (keeps inherited values correct)
  "includeRelationships": true,
  "relationships": [ { "predicate": "holds", "direction": "outgoing" } ],  // which relationships travel; absent = every incident one
  "includeSnapshot": true,            // false = the watermark alone, no closure sent back
  "includeLaterMatches": false        // true = the type-shaped parts and every depth-one traversal go on matching
}
```

Returns `{ subscriptionId, watermark, snapshot }`. The snapshot lists `things` and
`relationships`, each with own `Properties` and `InheritedOverrides` (kept separate), `States`,
and incident relationship ids. `watermark` is the commit sequence the snapshot was taken at.

**`"includeSnapshot": false` answers `{ subscriptionId, watermark }` and nothing else.** Use it when
you already hold the objects — a page that loaded its part of the model through the narrowed list
reads, for instance — and only want the changes from here. Nothing else about the subscription
differs: it covers what it would have covered, and the watermark is the one you would have been given,
so `Last-Event-ID` resume works unchanged.

**`"includeLaterMatches": true` keeps the subscription matching.** Without it a narrowed membership is
fixed the moment the subscription opens, so the only way to see a Thing made later is `{"all": true}` —
the whole model, on every connect. With it, a Thing of a type the selector names reaches you whenever
it appears. Know these before you rely on it:

- **What follows.** `types`, `typeIds`, marked types, `boundTypes` and `boundKinds` follow. A depth-one traversal
  follows too: a relationship along its predicate, from a Thing the selector picks outright, brings in
  the Thing at its other end, which reaches nothing further; retracting that relationship sends
  `ThingLeft` unless something else still holds the Thing. A Thing given when you opened leaves this
  way only if one step alone reached it then. `ids`, `names` and deeper traversals still fix their part
  when you open: a longer traversal is a walk of the model, and the match is asked inside every commit
  for every subscriber.
- **A relationship is covered when either of its ends is.** `"includeRelationships": false` turns
  that off.
- **A Thing enters when its `is` relationship types it, and arrives whole.** A Thing is created before
  it is typed, so its creation is judged when it has no type and is not delivered; the `is`
  relationship that first makes it match delivers it as `ThingEntered`, whole, before that
  relationship's own `RelationshipCreated`, with any relationships it already held as
  `RelationshipEntered`. This holds whether or not relationships travel: a subscription that declined
  them still enters the Thing. A Thing the rule admitted whose last matching `is` relationship is
  retracted leaves as `ThingLeft`, with the relationships it alone held as `RelationshipLeft`, and
  stops flowing until typed again; a deleted Thing is `ThingDeleted`. The membership you opened with is
  kept as given.

**Read both, and read them through `StatedValue`.** A value written for a property name the Thing's
archetype declares is not an own property: the platform clones the declaration into an override under
that archetype's id and writes there, so the instance keeps its own value without touching the type.
`InheritedOverrides` is where it lands, and `Properties` is empty. Almost every figure a submission
sends is of that kind, so a reader of `Properties` alone finds them all absent while the same figures
read back over the REST routes, which resolve. `SnapshotValues.StatedValue(name)` answers the question
a service is asking — did this Thing state this — by reading own properties first, then the override
sets and any nested inside them, and never up the `is` chain, so a member never answers with the
default its archetype carries. `ValuesStated()` does the same for a reader taking whatever it
finds.

A Thing also carries `DerivedProperties` — **how each computed value it owns is worked out**, keyed
the way its properties are, and absent rather than empty when it owns none. A value the platform
derives reads back as a type alone (`vos.DecimalExpression` for a formula), which says that it was
computed and not what produced it; this is what a caller reads to show a figure's working. One form
is described per definition and never both: `Expression` for a formula, or `Function`, `Path`,
`RelatedType` and `PropertyPath` for a reduction, with `Scope` present only where it is not the
default of the owner computing alone.

`Reads` names what the definition reads, by the name you can look up on the Thing you already have —
a formula's own terms, a reduction's the property it reduces off each member. One key whichever form,
so showing a figure's inputs needs no branch on which it took, and absent rather than empty when a
definition reads nothing. **Do not parse the formula to recover these**; a second parser in a caller
drifts from the one the platform evaluates with. A formula's terms reached through a path are
deliberately not listed, because you cannot resolve one against the Thing you have.

**Own definitions only.** A definition is declared once, on the Thing that owns it, so a member
computing its own value carries the value and not the formula. Read the formula off the archetype
the way an inherited value is read — by walking `is` — which a snapshot supports because it carries
the `is`-ancestors of everything it reached unless a caller turns that off.

Each Thing also carries `IsArchetype` — whether it is a **type** or a **member** of one.
Read it before working over the members of a type. Nothing else in the payload answers the
question: a type and a member are the same shape, and a type whose members do not exist yet has no
`is` relationship pointing at it, so a handler that guessed would treat that type as a real unit.

### Selecting a slice

The selector is how a handler says *which* objects it wants. Mycelium puts no object identifiers
on a launch command: you ask for the slice **by shape** and get exactly those objects. Recipes:

| Need | Selector body |
|---|---|
| Whole model + all future objects | `{ "all": true }` |
| Specific objects by id | `{ "ids": ["<guid>", …] }` |
| By name | `{ "names": ["Pump-01"] }` |
| Every Thing of a type (transitive `is`) | `{ "types": ["Pump"] }` |
| The same, without knowing what the model calls the type | `{ "boundTypes": ["<role thing guid>"] }` |
| An archetype and its members by identifier, including ones made later | `{ "typeIds": ["<archetype guid>"], "includeLaterMatches": true }` |
| The kinds a model declares beneath the one playing a role, without what holds them | `{ "boundKinds": ["<role thing guid>"] }` |
| Just the Thing playing a role, to write `X is Y` or a relationship along it | `{ "boundArchetypes": ["<role thing guid>"] }` |
| The members of a type whose property holds a given value, compared exactly and case included | `{ "typeIds": ["<archetype guid>"], "propertyValues": { "status": "open" } }`; refused without `types`, `typeIds` or `boundTypes`, or for a property no named type declares |
| A type **and** its neighbours along a relationship | `{ "types": ["OpenDataSource"], "traverse": [{ "predicate": "provides", "direction": "outgoing", "depth": 1 }] }` |
| Drop inherited type-default values | add `"includeIsAncestors": false` |
| Things only, no relationships | add `"includeRelationships": false` |
| A Thing's own outgoing relationships, not the inbound ones made against it | add `"relationships": [{ "direction": "outgoing" }]`, or name the predicates: `[{ "predicate": "holds" }, { "predicateRole": "<role thing guid>", "direction": "incoming" }]` |
| Only the changes — you already read the objects | add `"includeSnapshot": false` |
| Every Thing of a type, **including ones made later** | add `"includeLaterMatches": true` |

**Naming which relationships travel.** `includeRelationships` alone carries every active relationship
touching a selected Thing, in both directions and over every predicate. A long-lived Thing gains an
inbound relationship for every unit of work drawn against it and keeps them, so a handler that needs
only the Thing's own outgoing relationships would otherwise read the whole history on every call, and
pay more for it the longer the run. `relationships` is a list of rules — each a `direction` and a
predicate by `predicate` or by `predicateRole`, or neither for every predicate — and with it the
snapshot carries the relationships a selected Thing holds in a rule's direction over its predicate,
and no others. A rule may also name the far end's kind, by `farEndType` (one kind name or a list) or
by `farEndRole` (one role Thing identifier or a list); then only the relationships whose far end is of
a named kind, or of a kind under one, travel. The far end is the target of an outgoing relationship and
the subject of an incoming one. In C#, `RelationshipRule.FarEndType` and `FarEndRole` take either form:
`= "FlowMeter"` or `= ["FlowMeter", "Pump"]`. A subscription with `includeLaterMatches` admits later
relationships under the same rules, so a later match arrives with the relationships its snapshot would
have carried. A rule naming its predicate more than one way, a rule naming its far-end kind both by
name and by role, or rules given beside `"includeRelationships": false`, is refused with `400` rather
than guessed at. On `POST /api/snapshots` a rule that names its far-end kind may also name states that far
end must be in, as `farEndState`; a subscription with such a rule is refused with `400`.

**Selecting by role rather than by name.** A role is a Thing with a fixed identifier that `binds` the
one archetype or predicate playing it, so a handler can ask for the role instead of the name the model
happens to have given it — and keep working when that model renames it. `boundTypes` is a list of role
Thing identifiers; each selects the archetype the role binds and every Thing that `is` it, walked from
the archetype rather than by scanning every Thing. `boundKinds` selects the bound archetype and every
archetype beneath it, and no instance, so the answer does not grow with the Things already made. `boundArchetypes` selects the one Thing each role
binds, alone — an archetype, a predicate or a single Thing — which is what a handler needs when it only
has to write a relationship to it; asking for a role with many members that way is the difference
between one Thing and every instance ever recorded. None of them carries the role Thing or its `binds`
relationship, so a reader that has to tell which bound Thing plays which role asks for the role Things
by id and follows `binds`. A traversal or relationship rule names its predicate the same way, as
`predicateRole` — the role Thing's identifier, following the predicate it binds. This is how the
pipeline orchestrator and the console ask, and what a service reading role-bound vocabulary should
use.

**A role is followed as it is bound now.** A following subscription that names a role — in
`boundTypes`, `boundKinds`, `boundArchetypes`, a rule's `predicateRole` or `farEndRole`, or a traversal by
`predicateRole` — is not fixed when it opens. When the model rebinds the role, the subscription is sent
what now matches: the relationships along a newly bound predicate from the Things it holds, the members
of a newly bound archetype, and the Things one step along a newly followed predicate. Things reached
through the old binding stay members, and still leave when the relationship that reached them is
retracted. So a service naming a role keeps working when the model renames or replaces the predicate
or archetype the role stands for.

**A name is resolved when the subscription opens.** A type name the selector asks for is resolved to
the one Thing it means: a name matching nothing is refused with `400` naming it, and a name two Things
carry with `409` naming both. Membership is then by identity, so an archetype renamed under an open
subscription keeps its subscribers. A traversal or relationship rule naming a predicate no Thing
carries follows and carries nothing, and one naming a predicate two Things carry is refused like a type
name.

`traverse.direction` is `outgoing` \| `incoming` \| `both`; `depth` walks N hops. Fields combine:
the objects selected are every object any field names, then what the traversal and the
`is`-ancestors add. Every
reference handler ships a runnable example at `POST /demo/subscribe { "type": "OpenDataSource",
"predicate": "provides" }` — the open data sources and what they provide, which the platform's shared
templates declare, so the example slices on any seeded model — that subscribes for that slice, reports
what it selected (how many of each, and their names), and unsubscribes. A slice the platform refuses is answered by
the demo with the platform's own status and words.

#### What a slice costs

A snapshot carries every relationship **incident to what it selects** — a relationship arrives if
either of its ends is selected. What resolving a selector costs follows from that:

| Selector | What it costs |
|---|---|
| `ids` | the objects named, and their own relationships |
| `traverse` | the same again for each object the walk reaches |
| `names` | the Things carrying the name |
| `types` | the members of the type, reached by descending its `is` chain |
| `all` | the whole model, by definition |

What follows from that, when writing a handler:

- **Selecting a Thing selects everything pointing at it.** Naming an archetype in a slice that
  carries relationships brings back an `is` relationship for every instance of that archetype — a cost that
  keeps growing for as long as the model does. When a handler needs an archetype's *identity* rather
  than its members, ask for it by name with `"includeRelationships": false`.
- **Read by id wherever the id is known.** A handler that is handed a subject and asks for that
  subject's *type* pays for every other object of the type, on every call. Ask for the subject.

Both are easy to write by accident, and neither shows up in a small model: the slice is correct, the
handler works, and the cost only becomes visible once the model has run for a while.

#### Reference: select a slice, per language

```csharp
// C# (.NET) — SubscriptionClient
var sel = new SubscriptionSelector { Types = new() { "OpenDataSource" },
    Traverse = new() { new() { Predicate = "provides", Direction = "outgoing", Depth = 1 } } };
SubscribeResult sub = await subscriptions.SubscribeAsync(sel);
// sub.Snapshot.Things / .Relationships is exactly what was asked for; then follow StreamAsync.
```

```go
sub, _ := s.subscribe(sliceByTypeAndTraverse("OpenDataSource", "provides"))
// sub.Snapshot.Things / sub.Snapshot.Relationships = what was asked for
```

```ts
const sub = await subscribe(cfg, sliceByTypeAndTraverse("OpenDataSource", "provides"));
```

```python
sub = await subscribe(slice_by_type_and_traverse("OpenDataSource", "provides"))
```

```rust
let sub = subscribe(cfg, &http, &slice_by_type_and_traverse("OpenDataSource", "provides")).await?;
```

### `GET /api/subscriptions/{id}/stream` → SSE change stream

`Accept: text/event-stream`. Each event:

```text
id: 1235
event: PropertyChanged
data: {"Kind":"PropertyChanged","EntityId":"<guid>","PropertyName":"temp","Value":92}

```

`id:` is the commit sequence. The stream delivers changes to the subscription's **membership**, so a
Thing or a relationship you meet for the first time arrives whole and you fetch nothing:

| Kind | `data` beside `Kind` and `EntityId` | When |
| --- | --- | --- |
| `ThingCreated` | `Thing`: the Thing in the snapshot's shape (`Id`, `Name`, `IsArchetype`, `Properties`, `DerivedProperties`, `InheritedOverrides`, `States`), without the snapshot's `Relationships` list — its relationships arrive as events | a Thing created that the subscription covers at its creation |
| `ThingEntered` | `Thing`, as above | a Thing a later fact brought into a following subscription: the `is` relationship that first typed it into a watched type, or a property change on a Thing typed while nothing was watching |
| `ThingLeft` | — | a Thing the rule admitted whose last matching `is` relationship was retracted while the Thing stays |
| `ThingDeleted` | — | |
| `RelationshipCreated` | `Relationship`: the relationship in the snapshot's shape (`Id`, `Name`, `SubjectId`, `PredicateId`, `TargetId`, `Properties`, `InheritedOverrides`, `States`) | |
| `RelationshipEntered` | `Relationship`, as above | a relationship an entering Thing already held |
| `RelationshipLeft` | — | a relationship a leaving Thing alone held in the membership |
| `RelationshipDeleted` | — | |
| `PropertyChanged`, `RelationshipPropertyChanged` | `PropertyName`, `Value` | |
| `PropertyDeleted`, `RelationshipPropertyDeleted` | `PropertyName` | |
| `PropertyObserved` | `PropertyName`, `Value` | a reading, sent only to a subscription opened with `includeObservations`; it carries no `id:` and is not sent again on resume |

A body is the entity as it stands when the event is written, so it may already hold a later change
that then arrives again as its own event; apply both. `States` in a body are the states at that
moment; later state changes still arrive on the events stream as `StatesChanged`.

**Entries and departures ride beside the change that caused them**, written before it. Of the events
delivered for one change, only the last carries `id:` — the change itself, or the last entry where the
change is not delivered — so a resume position names a sequence you received whole.
**Resume:** on reconnect send the last sequence seen via the `Last-Event-ID` header (EventSource
does this automatically) or `?lastEventId=`; the server replays committed changes after it, with the
entries and departures each caused, then goes live, with nothing missed and nothing sent twice. Initial connect
resumes from the snapshot `watermark`.

**Two events end the stream instead.** Neither carries an `id:`. `SnapshotRequired` says that the platform no
longer keeps the changes after your position: subscribe again and start from the new snapshot.
`CommitLogDamaged` says that the platform's record of changes is damaged at a place the replay had to read;
opening the stream again does not help until an administrator restores it. Damage met before the stream
has opened answers `409`.

**A derived change carries no `id:`.** A derived property's change arrives as an ordinary
property-changed event without an `id:`, because no Fact exists for it, so it does not move your resume
position. Each time a stream opens, the first connection included, the server first sends the current value
of every covered derived property that changed since the position you open from. On the same subscription you
therefore need not read derived values again. You may be sent a value you already hold, and not every value a
property had in between.

### Mutable membership (no reconnect)

- `POST /api/subscriptions/{id}/objects` (selector body) — add objects; returns a snapshot of the added objects alone, or the watermark alone with `"includeSnapshot": false`
- `DELETE /api/subscriptions/{id}/objects` (`{ "ids": [...] }`) — drop objects
- `DELETE /api/subscriptions/{id}` — unsubscribe

**The answer to an addition is not in order with an open stream.** The stream can bring a change to an added
object before the answer arrives. An object deleted, or a relationship made, while the platform works out the
answer can be wrong in the answer and missing from the stream. A reader that must be exact has two ways: add the
objects before it opens the stream, or, once it has applied the answer, open the stream again with
`?lastEventId=` set to the answer's `watermark`. The server then sends every later change to what the
subscription covers, the added objects included; changes you already applied arrive again, and applying them
again is harmless. This does not cover `States`: their changes come on the events stream, which cannot resume,
so a state in the answer can be older than one you were already told.

Wait for the answer to one change of the membership before you send the next. A removal and an addition of the
same object sent together can be handled in either order.

### `GET /api/events/stream` → operational events

A separate stream for non-object events: `ActivityEvent`, `ModelChanged`, `ModelCleared`,
`ServiceHealthChanged`, `DaemonStatusChanged`, `EndpointServiceRequestCompleted`,
`ServiceRequestCompleted`, `StatesChanged`, `RelationshipStatesChanged`,
`EngineConfigurationChanged`, and `ModelClockChanged`, carrying `{ Now, Rate, Simulated }` when the
model clock is anchored or the anchor dropped. These events are not kept, so this stream
cannot resume: read again after a reconnect.

> Field casing: **a Thing or a relationship is PascalCase wherever it appears** — in a snapshot
> (`Id`, `Name`, `IsArchetype`, `Properties`; `SubjectId`, `PredicateId`, `TargetId`), in an SSE
> `data` payload, and in a `/api/things` answer, whatever the casing of the body you sent. Only the
> envelope around it is camelCase: `subscriptionId`, `watermark`, `snapshot`, `things`,
> `relationships`. Keys inside `Properties` are the model's own property names and keep their own
> casing. Parse case-insensitively (all reference clients do) — a client that asks for one casing
> reads the field as absent, so a create that worked reads as a create that failed and a snapshot
> that arrived reads as an empty model.

## Reference: subscribe + follow, per language

Each snippet POSTs an all-model subscription, opens the stream, and applies changes; reconnect +
`Last-Event-ID` resume is shown where the language's SSE client doesn't do it natively.

### Go

```go
// POST /api/subscriptions {all:true} -> {subscriptionId, watermark}; then read the SSE stream.
body, _ := json.Marshal(map[string]any{"all": true})
req, _ := http.NewRequest("POST", base+"/api/subscriptions", bytes.NewReader(body))
req.Header.Set("Authorization", "Bearer "+token)
req.Header.Set("Content-Type", "application/json")
resp, _ := client.Do(req)
var sub struct{ SubscriptionID string `json:"subscriptionId"`; Watermark int64 `json:"watermark"` }
json.NewDecoder(resp.Body).Decode(&sub)

last := sub.Watermark
for { // reconnect loop; EventSource-style resume via Last-Event-ID
    sreq, _ := http.NewRequest("GET", fmt.Sprintf("%s/api/subscriptions/%s/stream", base, sub.SubscriptionID), nil)
    sreq.Header.Set("Authorization", "Bearer "+token)
    sreq.Header.Set("Last-Event-ID", strconv.FormatInt(last, 10))
    sresp, err := client.Do(sreq)
    if err != nil { time.Sleep(2 * time.Second); continue }
    sc := bufio.NewScanner(sresp.Body)
    var id, kind, data string
    for sc.Scan() {
        line := sc.Text()
        switch {
        case strings.HasPrefix(line, "id:"):    id = strings.TrimSpace(line[3:])
        case strings.HasPrefix(line, "event:"): kind = strings.TrimSpace(line[6:])
        case strings.HasPrefix(line, "data:"):  data = strings.TrimSpace(line[5:])
        case line == "":
            if data != "" { apply(kind, data); if id != "" { last, _ = strconv.ParseInt(id, 10, 64) } }
            id, kind, data = "", "", ""
        }
    }
    sresp.Body.Close()
}
```

### Node

```js
import { EventSource } from 'eventsource'; // sets Last-Event-ID on reconnect automatically

const sub = await (await fetch(`${base}/api/subscriptions`, {
  method: 'POST',
  headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
  body: JSON.stringify({ all: true }),
})).json();

const es = new EventSource(
  `${base}/api/subscriptions/${sub.subscriptionId}/stream?lastEventId=${sub.watermark}`,
  { fetch: (u, o) => fetch(u, { ...o, headers: { ...o.headers, Authorization: `Bearer ${token}` } }) },
);
for (const kind of ['ThingCreated','ThingEntered','ThingLeft','ThingDeleted','PropertyChanged','RelationshipPropertyChanged'])
  es.addEventListener(kind, e => apply(kind, JSON.parse(e.data)));
```

### Python

```python
import json, httpx, time

sub = httpx.post(f"{base}/api/subscriptions", json={"all": True},
                 headers={"Authorization": f"Bearer {token}"}).json()
last = sub["watermark"]
while True:  # reconnect loop with Last-Event-ID resume
    headers = {"Authorization": f"Bearer {token}", "Accept": "text/event-stream",
               "Last-Event-ID": str(last)}
    try:
        with httpx.stream("GET", f"{base}/api/subscriptions/{sub['subscriptionId']}/stream",
                          headers=headers, timeout=None) as r:
            ev, data = None, None
            for line in r.iter_lines():
                if line.startswith("id:"):     last = int(line[3:].strip())
                elif line.startswith("event:"): ev = line[6:].strip()
                elif line.startswith("data:"):  data = line[5:].strip()
                elif line == "" and data:       apply(ev, json.loads(data)); ev = data = None
    except httpx.HTTPError:
        time.sleep(2)
```

### Rust

```rust
// reqwest streaming body; parse SSE frames; reconnect with Last-Event-ID.
let sub: serde_json::Value = client.post(format!("{base}/api/subscriptions"))
    .bearer_auth(&token).json(&serde_json::json!({ "all": true })).send().await?.json().await?;
let id = sub["subscriptionId"].as_str().unwrap().to_string();
let mut last = sub["watermark"].as_i64().unwrap();
loop {
    let resp = client.get(format!("{base}/api/subscriptions/{id}/stream"))
        .bearer_auth(&token).header("Last-Event-ID", last.to_string()).send().await;
    let Ok(resp) = resp else { tokio::time::sleep(Duration::from_secs(2)).await; continue };
    let mut stream = resp.bytes_stream();
    let (mut ev, mut data) = (String::new(), String::new());
    // accumulate lines from the byte stream; on a blank line dispatch (ev, data)
    // and update `last` from the most recent `id:` field, then keep reading.
    while let Some(Ok(chunk)) = stream.next().await { /* parse id:/event:/data:/blank per SSE */ }
}
```

## Writing data back: Facts, Observations, Sediment

A handler often needs to write to the model, not only read it. There are three write kinds, each a
POST carrying the bearer token. Pick by intent:

| Kind | When | Route | Body | Success |
|---|---|---|---|---|
| **Fact** | a value the model must keep and rebuild on every reload (status, a setting, a corrected value); written before the answer, never dropped | `POST /api/things/{id}/properties/{property}/facts` | `{ "value": <scalar> }` | `201 { sequenceNumber, value }` |
| **Observation** (single) | one sampled reading — queued and batched | `POST /api/things/{id}/properties/{property}/observations` | `{ "value": <scalar>, "observedAt"?: <iso8601> }` | `202` |
| **Observation** (batch) | many samples across one entity's properties, one call | `POST /api/things/{id}/observations` | `[{ "property", "value", "observedAt"? }]` | `202 { accepted }` |
| **Sediment** | a large load of past readings, written straight to Sapwood's long-term storage; entities must already exist; `observedAt` **required** | `POST /api/sediment` | `[{ "objectId", "property", "value", "observedAt" }]` | `202 { batchId, series, buckets, samples }` |

**Computed properties refuse every write kind.** A property whose value the platform computes
— a reduction over related Things or a formula, serialized with a `typeInfo` of `vos.DerivedDecimal`,
`vos.DerivedInteger`, `vos.DerivedSet` or `vos.DecimalExpression` — answers `400` to
Facts, Observations, and Sediment alike: its value belongs to the platform's computing pass, and
a stored write would only be overwritten on the next pass.

**Gating.** A property declares which kinds it accepts (`AllowedWriteKinds`: `Both` / `FactOnly` /
`ObservationOnly`). Writing the wrong kind is rejected with **405** — a Fact to an `ObservationOnly`
property, or an observation to a `FactOnly` one. An unknown thing/property is **404**. When the queue of
readings is full, an observation answers **503** with `Retry-After` and nothing of the request is queued: send
it again after that wait.

**A property holds only what its declared type can hold.** A value the type cannot hold is refused
with **400** on every write kind, naming the property, the Thing, the value and the type expected —
and nothing is written. Widths convert freely (`10` into a `vos.Decimal`, `"3.5"` into a
`vos.Double`), but a boolean written to a property declared as a number is refused, as is a number
written to a `vos.Boolean`: .NET converts `true` to 1 and any non-zero number to `true`, so without
the refusal a quantity nobody measured reaches the model looking like real data and every reduction
over that property counts it. Write `1` if that is what you mean.

**Runnable demo.** Every reference handler exposes `POST /demo/write-kinds { "thingId": "<existing>" }`,
which performs one of each kind against a Thing whose `status` accepts Facts and `temperature`/`flow`
accept Observations. A demo route whose call is refused, or cannot be made for want of a credential,
answers `500` with the reason in `error`, in every reference handler. In the C#, Python and Rust
handlers a call the platform does not answer in time is answered the same way.

## Writing structure back: the fragment upsert

The writes above set property **values**. To create or update **structure** — Things, their
relationships (including the `is` type relationship), and their initial values — in one call, POST a
**fragment**: a partial-model `{ "Things", "Relationships" }` batch.

| Route | Body | Success |
|---|---|---|
| `POST /api/model/fragment` | `{ "Name", "Things": [ {Id, Name, Properties} ], "Relationships": [ {Name, Subject, Predicate, Target} ] }`, and where needed `Retractions`, `Adjustments` and `ReliedOn` | `200 { thingsCreated, thingsUpdated, relationshipsCreated, things, thingsNotRendered, thingsRetired }`; `400` naming a key no field reads and where it sits |

The reply counts what the batch changed and lists the Things it leaves the caller holding.
`thingsNotRendered` names, by id with the reason, any Thing the batch wrote but could not send back.
`thingsRetired` names, by id with the reason, every Thing the batch leaves retired, so a caller is
never told it created a Thing the model no longer holds live.

- **Creates or updates, and safe to send again.** Existing Things and relationships are left in place
  (values written again); sending the same fragment again neither duplicates nor fails. It needs the
  `ModifyData` permission, which an editor, an administrator and a **service** hold.
- **Removes only the relationships it names.** A fragment never deletes a Thing or a property, and never
  renames an existing Thing (identity is by `Id`; the `Name` sent for a known `Id` is ignored). Its
  `Retractions` list names relationships to retract in the same commit, each by `Id` or by `Subject`,
  `Predicate` and `Target`; one already retracted is passed over. Anything in the model but absent from
  the fragment is left untouched.
- **All of it or none of it.** References, typed envelopes and computed names are validated up front, so
  those faults fail `400` with **zero** mutation. Every other refusal is found while the batch is
  written to copies, before the model changes, so a refused fragment leaves the model a caller reads
  afterwards exactly as they posted against it. The model changes only once the commit log holds every
  record the fragment writes. Sending a fragment again is safe either way, so a corrected fragment
  sent again puts the model right.
- **It may move amounts in the same commit.** `Adjustments` holds `RecordedBy`, `Entries` and, where needed,
  `Expecting`. The entries are those of `POST /api/adjustments` (see
  [RELATIONSHIP_SERVICES.md](RELATIONSHIP_SERVICES.md)). One refused entry refuses the whole fragment with
  `400` and gives its place as `entry`.
  - `RecordedBy` names one of the fragment's own Things, the record of the move. When the model already
    holds it, nothing is written and the answer carries `alreadyApplied` true under `adjustments`, so a
    fragment sent again does not move the amounts twice. Give each move a record of its own.
  - `Expecting` is for a record that stands before the move: `{ "PropertyName", "Value" }` names the value
    the record must still hold, and the fragment writes another value to that property. A record that
    already holds the new value is answered `alreadyApplied`; one that holds neither is answered `409`
    with its value as `held`.
- **It may say what it relied on.** `ReliedOn` lists what the sender read before it worked the fragment out,
  and the fragment is written only while all of it still holds.
  - `Values` holds `{ "ThingId", "PropertyName", "Value" }`, with `null` for a property that held none. A
    derived value may be listed.
  - `Relationships` holds `{ "Subject", "Predicate", "Found" }` or `{ "Target", "Predicate", "Found" }`. `Found`
    names every Thing at the other end, and is an empty list where there was none.
  - Where something differs, nothing is written. The answer is `409` with the type
    `/problems/fragment/relied-on-has-changed` and lists what differs as `changed`. Read again, work the
    fragment out again, and send the new one.
  - A fragment sent a second time is answered `200` with `alreadyApplied` true when the model holds all of it,
    with at least one Thing that it made. So choose a new identifier for that Thing each time you work the
    fragment out, and keep it when you send the same fragment again. A fragment that makes no Thing is not
    known as a repeat, and is compared with its list.
- **Every key is one the platform reads.** A key no field reads — on the fragment, a Thing, a
  relationship or an override level — refuses the whole fragment with `400`, naming the key and where
  it sits; a key beginning with `_` is a note and is accepted. Every client in this repository sends
  only accepted keys.
- **An `is` must reach a declared type.** A fragment typing a Thing by one that is not a declared type
  is refused `400` with **zero** mutation. A type the fragment itself creates counts once it carries
  `"IsArchetype": true`; the same rule refuses a single `POST /api/relationships` that would do it.
- **A computed name cannot be written.** If a derived property computes a property name for a Thing — through a
  definition it owns, one it inherits from a type it already has, or one a type in the same batch brings —
  writing a value for that name fails `400` with **zero** mutation. Send the members; the value follows.
- **Server resolves inheritance.** The model refuses an `is` relationship that would make a Thing
  inherit a property name it already owns. A fragment never trips that rule: a Thing that carries a
  value for a name it will *inherit* is created **bare**, gains its `is` relationship, then has the
  value written as an **override** — so you send the natural
  `{Thing-with-own-Properties} + {Thing is Archetype}` shape. Batches order writes so an `is`-target's
  own properties land before the subject that inherits them.
- **Emits the same Facts and stream events** as the per-write endpoints (it writes through the same path), so
  every created Thing, relationship and value shows live on open pages and is rebuilt on every reload. Property values carry a
  typed envelope (`{ "typeInfo": "vos.Decimal", "value": 2.5 }`) so decimals and measures are not truncated.
- **An envelope can configure the property, not only value it.** Alongside `typeInfo` and `value` it
  may carry `writeKind` (the `AllowedWriteKinds` gating above: `Both` / `FactOnly` / `ObservationOnly`)
  and `mode` / `ringBufferSize` / `sampleRate` / `sampleSeconds` (the `PropertyMode` and its size, or
  the slot of a property sampled by time — see
  [TEMPORAL_READS.md](TEMPORAL_READS.md)). This is how a fragment sets up a property that records
  sampled readings, in the same call that creates it:

  ```json
  { "typeInfo": "vos.Double", "writeKind": "ObservationOnly", "mode": "RingBuffer", "ringBufferSize": 240 }
  ```

  Omit them and nothing changes: the property accepts either kind and follows the model's default
  retention. An unrecognised name for either fails `400` up front with zero mutation, and so does a
  size with no `mode` to apply it to — it would otherwise be accepted and then do nothing. A `value`
  is optional here: an envelope that declares a property without valuing it creates the property and
  asserts nothing, which is how you set up one that only ever receives observations. The settings
  land on the property the Thing **owns**; for a name it only inherits, the archetype's declaration
  governs.
- **Derived values are worked out once per fragment.** A fragment is one commit, and that commit
  recomputes the derived values its writes feed **once**, before it releases the commit lock: each value reached is computed
  once however many writes reach it, and a batch that writes nothing a derived value reads computes
  nothing. The judging of each write's ranges is held until the batch closes, so a range is judged on
  what the whole batch leaves. Send big graphs as one fragment rather than many single writes.
- **What a service may not write.** A service's fragment may declare neither ranges nor derived
  properties. Only an administrator writes or removes a relationship along the protected-category
  grant, secret, launch-settings, run-mode, only-caller, trigger or own-deletion grant predicates, or a predicate
  beneath one; writes a service's or a connection's launch settings or its `callParameters`; deletes
  a predicate a role binds or gives it another kind; or writes a `binds` from a role that already
  binds something or to a predicate the model already holds. A role's first binding to a predicate
  created in the same write is allowed, so a service may add the predicate it needs. Each refusal
  answers `403`, and a fragment is refused whole. Writes along a role-bound predicate are never
  refused, and a write restating a relationship or kind the model already holds changes nothing and
  is not refused.

Contrast `POST /api/model`, which **replaces** the whole model (administrators only, bulk load); the fragment
endpoint adds to the running model.

### Calculating what another service saves

Several services can each work out a part of one change, and one service saves all parts in one commit.

1. **Propose.** A service whose kind carries `proposesWrites` answers its call with a fragment in the field
   `proposal`, beside `result` and `outputs`. The fragment gives every Thing it makes an identifier and
   carries `ReliedOn` or `Adjustments`. The connection of the service names an only caller. The platform
   replaces the field by a signed text, the **part**. Where it cannot sign, the caller is answered `422` with
   the reason, and calling again does not help.
2. **Make a Thing of your own,** or find your earlier result as point 3 says. The platform knows a saved part
   by the Things it made, whatever their values are since, and answers it `alreadyApplied`. At least one of
   them must belong to this step of this run alone: make its identifier from the run and the node the call
   names. A Thing that other parts may make too does not count.
3. **Look for your own earlier work first.** Calculating again happens after a change and after a restart. A
   service that finds its result in the model already, by that identifier or by the state it finishes,
   proposes nothing.
4. **List something your own fragment changes,** such as the state it finishes. A part that makes no Thing is
   known as saved only while everything it writes stands and the parts sent with it were saved too. Otherwise
   it is compared with its list, and that entry keeps it from being written twice.
5. **Save.** A service whose kind carries `savesProposals` sends the parts as it received them.

| Route | Body | Success |
|---|---|---|
| `POST /api/model/parts` | `{ "Parts": [ "<part>" ] }` | `200` with counts, the identifiers in `things`, and `alreadyApplied` |

- All parts are written in one commit, or none. No two parts state the same Thing. Parts sent together carry
  no `Adjustments`; a part sent alone may.
- Each part is judged by the rights of the service that calculated it, and that service is recorded as its
  writer.
- A part holds for fifteen minutes. An older one is answered `409` with the type
  `/problems/fragment/part-too-old`: calculate again.
- A part the platform did not sign for this model is answered `403` with the type
  `/problems/fragment/part-not-genuine`.
- A refusal that concerns one part names the service that calculated it in `calculatedBy`. Decide by
  `type`, never by the text.

ModelBridge does step 5 for any pipeline, in its *save* mode ([MODELBRIDGE.md](MODELBRIDGE.md)).

### Reference: write the three kinds, per language

#### C# (.NET) — `MyceliumClientBase` helpers

```csharp
long seq = await mycelium.SetFactAsync(thingId, "status", "active");                 // Fact → 201
await mycelium.RecordObservationAsync(thingId, "temperature", 21.5m, DateTime.UtcNow); // Observation → 202
int n = await mycelium.RecordObservationsAsync(thingId, new[] {                       // batch → 202
    new ObservationSample("temperature", 21.7m),
    new ObservationSample("flow", 3.1m),
});
SedimentDepositResult d = await mycelium.DepositSedimentAsync(new[] {                 // Sediment → 202
    new SedimentReading(thingId, "temperature", 19.8m, DateTime.UtcNow.AddDays(-1)),
});
```

#### Go

```go
seq, _ := s.setFact(thingID, "status", "active")                                   // Fact
_ = s.recordObservation(thingID, "temperature", 21.5, time.Now().UTC().Format(time.RFC3339))
n, _ := s.recordObservations(thingID, []observationSample{{Property: "temperature", Value: 21.7}})
res, _ := s.depositSediment([]sedimentReading{{ObjectID: thingID, Property: "temperature",
    Value: 19.8, ObservedAt: "2026-06-19T12:00:00Z"}})
```

#### Node / TypeScript

```ts
const seq = await setFact(cfg, thingId, "status", "active");
await recordObservation(cfg, thingId, "temperature", 21.5, new Date().toISOString());
const n = await recordObservations(cfg, thingId, [{ property: "temperature", value: 21.7 }]);
const res = await depositSediment(cfg, [
  { objectId: thingId, property: "temperature", value: 19.8, observedAt: "2026-06-19T12:00:00Z" },
]);
```

#### Python

```python
seq = await set_fact(thing_id, "status", "active")
await record_observation(thing_id, "temperature", 21.5, datetime.now(timezone.utc).isoformat())
n = await record_observations(thing_id, [{"property": "temperature", "value": 21.7}])
res = await deposit_sediment([sediment_reading(thing_id, "temperature", 19.8, "2026-06-19T12:00:00Z")])
```

#### Rust

```rust
let seq = set_fact(cfg, &http, thing_id, "status", json!("active")).await?;
record_observation(cfg, &http, thing_id, "temperature", json!(21.5), Some("2026-06-20T12:00:00Z")).await?;
let n = record_observations(cfg, &http, thing_id,
    &[ObservationSample { property: "temperature".into(), value: json!(21.7), observed_at: None }]).await?;
let res = deposit_sediment(cfg, &http,
    &[SedimentReading { object_id: thing_id.into(), property: "temperature".into(),
        value: json!(19.8), observed_at: "2026-06-19T12:00:00Z".into() }]).await?;
```

## Being told once: a watching Thing

A `state` connection's service is called for every Thing of an archetype entering the range it watches.
A service whose work is finished later by somebody else — a step that waits on one particular Thing
reaching one particular state — needs to be told once, about that Thing, without following every
state change in the model. It writes two relationships on a Thing of its own, in one fragment: the
Thing **awaits** the subject along the predicate the `AwaitedThing` role binds, and **watches** the
range Thing along the predicate the `StateWatch` role binds. No route places a wait; any Thing holding
both relationships is a watching Thing.

When the subject enters the range, the platform calls **once** the connection the watching Thing names
along the predicate the `NotifiedConnection` role binds (`notifies` in the shipped template), on itself
or on an archetype it `is`. The call is the same `POST /handle` a `state` connection's call makes:
`subjectId` is the subject, `targetId` is the watching Thing, and `properties.__CallRecordState` is the
state's name. A Thing naming no connection is called itself, so the call fails saying so rather than
going nowhere. A subject already standing in the range is answered as the write completing the watch
commits. The call is a record the platform owns, sent again like any other service call and completing under
the connection's own completion rules, so it can arrive more than once exactly as a `state`
connection's call can: handle a repeat of the same `relationshipId` as done.

An answered watch is not answered again. Its record stays until the wait ends — the `awaits` or
`watches` relationship retracted, or the watching Thing deleted — and goes with it, whatever became of
its call. Two watching Things on one Thing for one state are two answers, even to one connection, so a
service waiting twice on one Thing writes two. A service with no Thing of its own to wait with watches
through its own connection, which `awaits` the subject and `watches` the range and, naming no
`notifies`, is called itself.

The range is named as a Thing, not as a state's name: a watch reaches a range declared as a Thing of
its own — one that `is` the archetype the `Range` role binds and relates to the archetype it judges —
which is the form a range takes whenever something needs a relationship to it.
