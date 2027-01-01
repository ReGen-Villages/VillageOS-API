# ModelBridge

ModelBridge is a generic **bridge between a pipeline and the model**.
It is a pipeline *node* like Echo, but instead of computing anything it moves a single value
across the boundary between the graph and the model: in one direction it **reads** a Thing's
property into the pipeline, in the other it **writes** a pipeline value back onto a Thing. A third
mode **copies** the history one Thing already holds onto another, so the same data is not fetched twice. A
fourth **saves**, in one commit, what other steps of the pipeline calculated.

It is deliberately generic — there is no per-domain code. The Thing and property it touches
are supplied as node params when the seed is built, so the same program serves any read or write the
pipeline needs. `SERVICES.md` §1 and §16 introduce ModelBridge as one of the .NET
services and a pipeline node; this page describes how it behaves in full.

## Why it exists

Phloem (the pipeline orchestrator, see [`SERVICES.md`](SERVICES.md) §16) assembles
each node's inputs from just two sources: **wires** from upstream nodes and the run's
**params**. There is no built-in path for a node to reach into the model — to read a property
off a Thing, or to write a computed result back. ModelBridge is that path, built as an
ordinary node so it connects through the same node-to-node wires every pipeline already uses. No
orchestrator change is required.

A common shape:

```mermaid
flowchart LR
    R["ModelBridge<br/>(mode: read)<br/>site.total_pv_area"] -->|value| C["compute node<br/>(such as EnergyBalance)"]
    C -->|value| W["ModelBridge<br/>(mode: write)<br/>site.pv_generation_kwh"]
```

The read node pulls a value out of the model, a compute node transforms it, and the write
node persists the result back — all as plain wires.

## Ports

Each mode uses its own ports:

| Port | Direction | Used in |
|---|---|---|
| `value` | input | **write** mode — the value to persist |
| `value` | output | **read** mode (the value read) and **write** mode (the written value, echoed) |
| `copy` | input, one item at a time | **copy** mode — the planned copy |
| `outcome` | output, a collection | **copy** mode — what was copied |
| `call` | output, a collection | **copy** mode — the call to be fetched after all |
| `parts` | input | **save** mode — the signed parts to save |
| `alreadySaved` | output | **save** mode — whether an earlier call had written them |
| `things` | output | **save** mode — the identifiers of what was written |

Each copy answers `outcome` or `call`, never both. Both are collections, so Phloem gathers each into a
list of the copies that answered it. Wire `call` on success and on fail, because a copy that failed answers
it too.

## Node params — the contract

Every invocation is configured by params carried in the node envelope's `params`. The copy and save modes
take `mode` alone:

| Param | Required | Meaning |
|---|---|---|
| `mode` | yes | `"read"`, `"write"`, `"copy"` or `"save"`. Any other value fails the node. |
| `thingId` | yes | Identifier of the Thing to read from / write to. Written into the node's params when the seed is built, so nothing is looked up at run time. |
| `property` | yes | Name of the property to read or write. |

A missing or malformed param fails the node cleanly (the throw becomes
`{ result: "fail", error: "…" }`), never an unhandled 500 — so Phloem records the failure and
follows the node's fail wires.

## `mode: "read"`

1. `GET {myceliumUrl}/api/things/{thingId}/properties` — the Thing's resolved properties, own plus inherited.
2. Find `property` on the returned object (case-insensitive).
3. Turn its `Value` into a plain value (number → `long`/`double`, string, bool, null;
   anything else passes through as JSON).
4. Emit it on the `value` **output**.

Because it reads **effective** properties, the value may be an inherited property or a
**derived property** — a value computed live from a reduction over related Things (such as the total
panel area summed across everything that `is SolarArray`). ModelBridge needs no special handling for that;
it resolves as an ordinary effective property.

A reduction can resolve to **null**. When a related Thing cannot contribute a number — its property is
missing, unreadable, or not a number — the model decides whether the reduction skips that Thing or yields
no value at all, and yielding no value is the default. The property is still present, so this emits
`null` on the `value` output rather than failing.

A response that is not a success fails the node with an `HttpRequestException`; a property that isn't present
fails with `KeyNotFoundException`.

## `mode: "write"`

1. Read the value from the `value` **input** (required — missing input fails the node).
2. `POST {myceliumUrl}/api/things/{thingId}/properties/{property}/facts` with body `{ "value": … }`.
3. Echo the written value back on the `value` **output**, so a later node can read it.

The write is a **Fact**, a value the model holds as worked out rather than read from an
instrument, which is the right kind for a computed result (see
[`SERVICES.md`](SERVICES.md) §15 for Facts, Observations and Sediment). The
target property's `AllowedWriteKinds` still applies: a property that only accepts
Observations returns 405, and an unknown thing/property returns 404 — both surface as an
`HttpRequestException` whose message names the status code.

## `mode: "copy"`

Takes one planned copy: a call whose answer another Thing of the model already holds, or is about to.

| Field of `copy` | Meaning |
|---|---|
| `call` | The call as it was planned, handed on unchanged |
| `copiedFrom`, `copiedTo` | The two Things |
| `properties` | The series to copy, at least one |
| `propertiesCopiedWhole` | Values answered beside the series, copied without the span |
| `answer` | `{ thingId, answeredIn, failedIn }`: the Thing recording what the earlier call came to, and the properties saying when it was answered and why it failed |
| `from`, `until` | The span, `from` included and `until` left out |
| `whereEqual` | A series both Things must hold equally over the span, or nothing is copied |

1. Read the record in `answer`. While it states neither an answer nor a failure, answer "nothing sent,
   come back later", which uses none of the box's attempts. The box's own time limit bounds the wait.
2. `POST {myceliumUrl}/api/things/{copiedTo}/history/copy`. The platform compares and copies, so no reading
   passes through ModelBridge, and copying again writes nothing twice.
3. Emit `outcome`: the call, `copiedFrom`, `answeredAt` (when the source was asked, not when it was
   copied) and `written`, the newest value of each series.

It emits `call` instead where the earlier call failed, where the compared series differ, or where a
copy with a span finds a series empty. A copy without a span that finds nothing is an answer: the
source had none. A copy that fails hands on `call` too, so it always ends in a fetch.

A service that copies declares the kinds it copies onto, like any other write.

## `mode: "save"`

Saves what other steps calculated. A service marked as one that proposes writes answers its call with a
proposal, and the platform signs it. The signed text is a **part**. This mode hands all parts to the
platform in one call, and the platform writes all of them or none.

- **Each part is judged by the rights of the service that calculated it.** ModelBridge needs no right over
  what it saves, and it cannot change a part.
- **The `parts` input** takes one part, a list, or an object with one part in each field. Where several wires
  bring a part each, give each wire a field of its own. Of two wires without one, only the last arrives.
- **Without a part** it asks nothing and answers that everything is saved already. A step that finds its own
  earlier work in the model proposes nothing.

It emits `things`, the identifiers of what was written, and `alreadySaved`, which is true where an
earlier call had written the same parts. A repeated call is a success and writes nothing twice.

A failure names its `kind` beside `error`:

| `kind` | When | May be tried again |
|---|---|---|
| `somethingChanged` | What a part relied on has changed since, or a part is too old | Only after calculating again |
| `notReached` | No answer, 408, 429 or 5xx | Yes |
| `noRight` | 401 or 403 | No |
| `refusedByARule` | Any other refusal | No |

## Worked example — read a reduction, compute, write back

Three nodes wired in series. The read and write nodes are both ModelBridge; only their params
differ.

**Read node** — pull the site's total panel area into the pipeline:

```jsonc
// node params
{ "mode": "read", "thingId": "<site-guid>", "property": "total_pv_area" }
// → outputs { "value": 13842.0 }
```

**Compute node** — any node that consumes `value` and produces a `value` (such as a generation
estimate).

**Write node** — persist the computed figure back onto the site as a Fact:

```jsonc
// node params
{ "mode": "write", "thingId": "<site-guid>", "property": "pv_generation_kwh" }
// inputs { "value": 24917.6 }  ← wired from the compute node
// → POST /api/things/<site-guid>/properties/pv_generation_kwh/facts { "value": 24917.6 }
```

## Command line and registration

ModelBridge takes only the **standard launch settings** — no service-specific args (see
[`SERVICES.md`](SERVICES.md) §4):

```bash
dotnet run -- --port=<port> --myceliumUrl=<url> [--issuer=<iss>] [--audience=<aud>] [--logDirectory=<folder>] [--serviceCallLimitSeconds=<n>] [--passedOnRequestLimitSeconds=<n>]
```

It registers with Mycelium as service name `ModelBridge`, start command `endpoint-service`.

## Source & tests

- Node logic: `vos.Service.ModelBridge/Services/ModelBridgeNode.cs`
  (a `DagNodeService` subclass — see [`SERVICES.md`](SERVICES.md) §16.2 for the
  node envelope and the base class).
- Launch settings: `vos.Service.Shared/Configuration/ServiceLaunchSettings.cs` (shared).
- Mycelium client: `vos.Service.Shared/EndpointServiceMyceliumClient.cs` (shared).
- Tests: `Tests/vos.Service.ModelBridge.Tests/`.
