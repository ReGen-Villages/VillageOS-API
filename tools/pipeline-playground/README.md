# pipeline-playground

A generator for example **pipelines and services** to try out the Trellis **Pipelines page** — the service
palette, wiring, field mapping, transforms, run parameters, running a node once per item of a list, the
checks before a run, run history, and live node status. It writes Things and relationships in the seed
JSON shape and can add them to any model.

Plain Python 3.10 or later, with no packages to install. For *using* the generated pipelines in the console, see
[docs/PIPELINE_PLAYGROUND.md](../../docs/PIPELINE_PLAYGROUND.md).

## Files

| File | What it is |
| --- | --- |
| `catalog.py` | The content: the service catalog (`SERVICES`) and the example pipelines (`PIPELINES`). Edit this to add or change services and pipelines. Each entry carries a `name`, formed as the site template forms its own names, and a `label`: the words a page shows for it in every page language, written as its `wording`. |
| `generate.py` | Turns the catalog into Things + Relationships and writes a standalone seed or merges into an existing one. |
| `declare_service.py` | Declares one service in a seed from its `GET /manifest`, with a published pipeline that runs it. |
| `validate_fragment.py` | Reads the generated pipelines the way Trellis and Phloem do, and checks that every one resolves and passes the checks before a run. |

## Use it

```bash
# a standalone seed you can load on its own to play with the Pipeline page
python3 generate.py --out PipelinePlayground.seed.json

# add the playground to any model seed, in place (running it again changes nothing; writes a .bak beside it)
python3 generate.py --into /path/to/Some.seed.json

# ...with per-model ids, so the same pipelines in two seeds can load into one broker together
python3 generate.py --into /path/to/Some.seed.json --namespace SomeModel

# take it back out again (leaves the shared archetypes, predicates, role Things and what they bind in place; pass the same --namespace)
python3 generate.py --into /path/to/Some.seed.json --remove

# check the output resolves the way Trellis and Phloem read it
python3 validate_fragment.py PipelinePlayground.seed.json
```

## Declare one service from its manifest

A pipeline can use a service only when the model declares it: the service, its connection, its ports and
the vocabulary Phloem refuses to work without. `declare_service.py` writes all of that into a seed in place
from what the service says about itself at `GET /manifest`, plus what only the deployment knows: the
subdomain the platform forwards calls to it under, the port it is started on and the program it is started
from.

```bash
# from a saved manifest; --manifest also takes the address of a running service
python3 declare_service.py --manifest quadrat.manifest.json --subdomain quadrat --port 5110 \
    --program /srv/quadrat/app.py --into /path/to/Some.seed.json

# take it out again, with the same --manifest, --subdomain and --namespace it went in with
python3 declare_service.py --manifest quadrat.manifest.json --subdomain quadrat --into /path/to/Some.seed.json --remove
```

**A running service asks for a token.** Put one addressed to that service in the environment variable
`VOS_SERVICE_TOKEN`; the tool takes none on the command line, which other programs on the machine can read. Without
one, or with one the service refuses, it says so and changes nothing.

**What the manifest carries.** Either the bare list of ports an older service answers, or an object:

```json
{
  "service": "Quadrat",
  "rehearses": true,
  "ports": [{"portName": "raster", "direction": "in", "type": "string", "required": true},
            {"portName": "result", "direction": "out", "type": "object"}],
  "settings": [{"name": "operation", "required": true, "values": ["metadata", "point", "zonal"]},
               {"name": "resampling", "values": ["nearest", "bilinear"]}]
}
```

- `service` names the service; `--name` overrides it, and the subdomain stands in when both are absent.
- `rehearses` says the service writes nothing but its answer, so a rehearsal may call it. Absent, the
  service does not rehearse.
- each port names itself and its direction (`in` or `out`); `type` (empty is a wildcard), `required` and
  `collection` are read as the catalog's ports are.
- each setting is a value the node carries and the service reads from `params`, not from a port. The
  node is written with the setting's `default`, else the first of its `values` when it is `required`, else
  empty — declared empty because a property write on a Thing updates and never creates.

**What it writes, or confirms the seed already holds:** the service (its port and
`rehearses`), the launch settings naming its program, its connection triggered over http and carrying the subdomain, one Port Thing per manifest
port, the port the `ErrorPort` role binds, and every role Phloem requires, bound. Then a published
pipeline: the service node carrying the settings and binding each required in port to the run parameter
of its name, with no Input node drawn; a wire from each out port to the Output node taken on success; and
the error port wired to the Output node taken on fail. The seed is edited in place with a `.bak` beside
it, as `generate.py --into` does, and running it a second time changes nothing. A seed declared before
keeps the Input node it was given then.

**A seed that already declares the service keeps its own Things.** The connection is found by its subdomain,
the service along the predicate the seed's `RunsOn` role binds, and each port along the one its `HoldsPort`
role binds, by name and direction, on the service or a kind above it; what the manifest lists and the seed
lacks is added, and the rest is left as it is, the service's launch settings included. A seed binding neither role keeps its connection and gets the
manifest's service and ports, because nothing says which of its own the connection runs on. The vocabulary reconciles as the playground's does: through what the seed's role Things bind, then by name. The
tool prints what it found and what it added. `--remove` takes out what it added and leaves the seed's own
Things and the shared vocabulary.

## How it drops into any model

Every id is a version 5 identifier derived from a stable key, so running it again replaces the same Things
rather than adding copies, and merging twice changes nothing. When merging, the target's own vocabulary is reused rather than doubled:
the `is` / `binds` predicates are matched **by name**, and each archetype or predicate playing a role is
matched **through what the target's role Thing binds**, then by name — a match by name passes over role
Things — so a model that calls its pipeline
archetype something else keeps its own. One the target holds under the same name but has never bound comes
to play the role as it reconciles, and the target's own role Things are kept — the binding is what says
what an archetype is for, and the editor and the orchestrator both read it. The predicates a pipeline's parts
and a run's records are joined along are matched the same way: a model whose roles all bind one predicate, such
as `has`, gets the playground's drawings joined along that one. A model that binds none of these roles gets the
playground's own predicates, and drawings of its own that are joined along `has` are then not found, because no
role binds `has` there; bind the roles to it before merging. A model that binds its own stop
kind keeps that kind's ports, and one that binds its own `stops` predicate keeps the connection it names: the playground adds neither the kind nor a `stops connection` to such a model,
which would leave a required port unfilled on every stop node or send each stop request to a second
service. The playground adds its orchestrator (the `Phloem prototype` kind with its launch settings, its service and the `phloem`
connection) unless the model binds the `Orchestrator` role; a model that does keeps its own, and the
playground's stop connection holds that model's orchestrator service. A model that binds the
`RunStopping` role but not the `Orchestrator` role is refused, by `generate.py --into` and
`declare_service.py --into` alike, naming both roles and leaving the seed as it was: runs would go
through the playground's orchestrator and stop requests through the model's own, so bind both roles or
neither. Everything else is namespaced so it will not collide with a
host model's own Things.

The playground also declares the roots every archetype in a model sits under, `Configuration`,
`Operation` and `Predicate`, bound by the `Configuration`, `Operation` and `Predicate` roles, and places
what it mints: the pipeline, node, port, wire, service, connection, external-system, message-kind,
strategy and protected-category archetypes under `Configuration`; `LaunchSettings` under `ProtectedCategory`; every predicate it declares under `Predicate`; every role
Thing `is Role`, and `Role` is under `Configuration`; the run, node-run, sent-message and stop-request archetypes,
which record what a run did, under `Operation`. Merged into a model that already binds the roots, the placements land on that model's own
roots, like the rest of the shared vocabulary. Merged into one that does not, the roots arrive with the
playground, and seed validation then holds the whole model to them.

Those ids are the same in every seed by default, which is what you want for a standalone fragment but not
when two model seeds carrying the playground load into one broker together — they would collide. Pass
`--namespace <ModelName>` when merging to derive a per-model id root, so each seed's copy of the pipelines gets
its own ids. Reconciliation does not depend on the namespace, so the shared vocabulary still folds onto the
target's own predicates and archetypes either way. Role Things are the one set of identifiers `--namespace` does not
change, because every model declares them alike. Use the same `--namespace` with `--remove`.

## What's in the catalog

**Services** (each a palette entry — a `PlatformServiceConnection` carrying the `Subdomain` it is called at, bound to
a `Service` that declares typed ports): text and data transforms (Echo, Uppercase, Reverse, JSON Merge,
Format Report), sources (Generate Text, Timer Tick, Random Number, Site Parameters), arithmetic (Multiply,
Sum), the site-analysis domains (Water Reserve, Metabolism, Model Bridge), a fan-out Scorer
and Batch Enrich, a Decide block whose `strategy` port offers Things to choose from, and a Publish
sink. In the stand-alone seed Echo, Water Reserve and Model Bridge have a port and launch settings naming a program, so a
run can call them; every other service, and all of them in a model the playground is merged into, are stand-ins for the editor; [what runs and what does not](../../docs/PIPELINE_PLAYGROUND.md#what-actually-runs-vs-whats-editor-only)
says how to get a run with real output.

**External systems and message kinds** (`EXTERNAL_SYSTEMS`, `MESSAGE_KINDS`) — what stands outside the
platform and what crosses its boundary: a `Sensor gateway` that sends a batch of readings, a `Reporting
office` that is told the daily report. A system `sends` or is `told` kinds of message; a kind `arrivesAt`
a connection; every connection is `triggeredBy` `http`. The `http` and `graph` triggers are each bound
by their role (`HttpTrigger`, `GraphTrigger`), as the platform recognises a trigger only through its
role. A **cadence** `is Cadence`, carries `intervalMinutes` and `lastDue` (declared empty), and a start
node may stand for it: `Every hour` starts the Hourly Tally drawing.

**Pipelines** — each showcases a Pipeline-page feature:

| Pipeline | Shows |
| --- | --- |
| Hello Echo | The simplest straight pipeline, plus a seeded succeeded and failed run so the History panel and node status rings work with no live Phloem. |
| Boundary I/O Echo | `PipelineInput` / `PipelineOutput` boundary nodes; the Input's output is filled from a run param, the Output's input becomes the run result. |
| Text Studio | A multi-stage transform chain driven from a run parameter. |
| Field Merge | Two sources landing at different to-paths of one input, deep-merged. |
| Wire Transform | A JSONata list transform reshaping the payload on the wire. |
| Diamond Fan | A wider fan-out/fan-in pipeline — layout + multi-input merge + report. |
| Fan-out Scoring | A collection input that spreads into one run item each, `onItemError=continue`, with a seeded partial run showing fan-out progress. |
| Water / Food Self-Sufficiency | Param-bound site-analysis nodes. |
| Site Analysis (Combined) | A capstone: a source feeding one wired input while others are param-bound, two analyses in parallel, merge → report → publish → Output. |
| Number Cruncher | A numeric chain mixing wired and param-bound inputs on the same node. |
| Enrichment Batch | Fan-out, then publish, ending at the Output node. |
| Readings Arrive | A start standing for the kind of message the Sensor gateway sends, ending at the answer. |
| Daily Report | A tell node, The office is told, tells the Reporting office the report and passes it on to the Output node, Reported. |
| Branching Decision | A node holding the choices `accept` and `refuse`; `accept` is taken when the strategy it was given is Nearest first or Cheapest first, `refuse` otherwise; the other branch is recorded not taken and the Output node is reached once. |
| Hourly Tally | A start standing for the cadence `Every hour`, its `due` port wired into Echo, ending at `tally`. |
| Echo and Follow On | A follow-on node, Boundary I/O Echo follows, starts Boundary I/O Echo with the seed Echo answered as that run's `seed`, and passes the seed on to the Output node. |
| Stop the Runs About Them | A stop node, Stop their runs, stops the runs about each Thing given in `things`, carrying `reason`, and passes on how many stop requests it wrote as `requested`. |
| Each Item Reshaped | An item transform on the wire between two enrichment nodes that run once per item, so each record goes on reshaped without waiting for slower ones. |

Every drawing is published. Every service rehearses except Water Reserve, Metabolism and
Model Bridge, which the catalog does not mark as writing nothing but their answer.

## The graph shape it writes

The contract read by `vos.Trellis/src/pipeline/model.ts` and `vos.Service.Phloem`:

Each part is joined along the predicate a role binds, never along one found by its name. The playground's own
predicates are named below; each is bound by the role of the same word, except `reachesService`, which the
`RunsOn` role binds.

- A **pipeline** `is Pipeline` and `holdsBox` each of its nodes.
- A **node** `is PipelineNode` and `callsThrough` a `PlatformServiceConnection` (a boundary node instead `is`
  `PipelineInput` / `PipelineOutput` and `holdsPort` each port of its own). A service node may also
  `holdsPort` Port Things of its own and `holdsPath` each choice it decides between, and an in port offers Things along the predicate the `Choice` role binds,
  the node relating to the one chosen along the same predicate. Node canvas position rides
  as `x` / `y`; a parameter binding rides as a `parameterBindings` JSON property.
- A **connection** `is PlatformServiceConnection`, carries a `Subdomain`, and `reachesService` a `Service`; the
  service `holdsPort` each `Port` (`portName` / `direction` / `type` / `required` / `collection` / `eachItemOnce`).
- A service the broker starts carries its `ServicePort` and is `launchedWith` a Thing that `is LaunchSettings` and
  states the program in `ExecutablePath`. `launchedWith` is bound by the `ServiceLaunchSettings` role. `LaunchSettings`
  is bound by the role of its own name and `is ProtectedCategory`, as seed validation requires.
- A **wire** is a Thing of the wire archetype that its node `holdsWire`. It reaches the node it feeds along
  `carries`, the out port it takes its value from along `inputConnector` and the in port it delivers to
  along `outputConnector`. `carries` is bound by the `WirePredicate` role, and `inputConnector` and
  `outputConnector` each by a role of their own word. The wire carries `fromPath`,
  `toPath`, `listTransform` and `itemTransform` and no port names. A wire drawn as a relationship
  between two nodes is refused.
- A **stop node** `is` the stop kind, which the `PipelineStop` role binds, and holds no ports of its own:
  its `things`, `reason` and `requested` ports are the kind's. A **stop request** `is StopRequest`,
  carries `reason`, names the run that wrote it along `requestedBy`, and is related along `stops` to
  what it stops — a run, or a Thing whose runs stop. `stops` is a predicate, bound by the `RunStopping`
  role, and names `stops connection` along `notifies`: the `graph` trigger fires that connection and it
  `reachesService` the orchestrator service, so the request reaches the orchestrator. Each `tells<System>` names its
  own `tells<System> connection` the same way, and is still a connection itself with that trigger and
  service, because the orchestrator and the Pipelines page find it as one. A stopped run relates along
  `stoppedBy` to the request.
- A seeded **run** `is PipelineRun`, reaches its pipeline along `runOf`, and `holdsNodeRun` each `NodeRun`, which
  reaches its node along `nodeRunOf` (a per-item `NodeRun` carrying `index` / `total` drives fan-out progress).
- An **external system** `is ExternalSystem` and `sends` or is `told` message kinds; a **message kind**
  `is MessageKind` and `arrivesAt` a connection; a **boundary node** `standsFor` the Thing it stands for
  — a connection, a state, a message kind or an external system. Each of these predicates and
  archetypes is bound by its role Thing (`sends`, `told`, `arrivesAt`, `standsFor`, …), so the page
  reads roles and never names.
