# Pipeline Playground — using the example pipelines

A set of ready-made **services and pipelines** for exercising the Trellis
[Pipelines page](FIELD_GUIDE.md#41-building-one-on-the-canvas) — the service palette, wiring, field mapping,
transforms, parameter binding, fan-out, pre-run validation, run history, and live node status.

They come from a generator (see [tools/pipeline-playground](../tools/pipeline-playground/README.md)); this
guide is about *using* what it produced.

## Where the examples live

The generator writes the same content to either of two places:

- **`PipelinePlayground` seed** — a small standalone model (`generate.py --out PipelinePlayground.seed.json`,
  placed in the server's seeds directory). Load this to work with just the pipelines, nothing else.
- **A site seed** — the generator can also merge the same services and pipelines into a site model
  (`generate.py --into`), so you can build pipelines alongside real building data. The merge reuses
  the site model's own vocabulary and adds no `is` that the site's own kinds already reach, so a
  predicate the site already places under a narrower kind of predicate is not placed under `Predicate`
  a second time.

Beside the examples, `declare_service.py` declares one service of your own in a seed from its
`GET /manifest`, with a published pipeline that runs it; the tool's
[README](../tools/pipeline-playground/README.md) says how.

## Load them

Open the console and click **Switch Model** in the sidebar footer to open the seed picker, then choose
**PipelinePlayground** (or the site seed you merged into). Mycelium replaces the current model with the
seed and re-scopes your session to it.

Now click **Pipelines** in the sidebar. On the left you'll see the **catalysts** — everything that sets a run
off — and beside them the **roster** of the model's pipelines, the example pipelines among them; the first opens
on arrival. On the right are the **outputs** and, under them, the **services**.

## The Pipelines page in 60 seconds

- **Catalysts (left)** — what starts a run, in groups that are always shown: **Messages from
  outside**, **States the model enters**, **The clock** and **Relationships written**. A state the clock
  re-checks carries its *every N s* tag, and a cadence its *every N model min*. Click a row to place a start
  node standing for it; **By hand** places a start filled from the run's parameters. A row no run can start
  from offers no start node.
  - Each row has a handling cell on the right: the drawing that runs (green), the service the catalyst is
    sent to (grey), or *nothing*. A relationship row for a connection used as a predicate that names no
    connection along `notifies` reads *nothing*, with the tooltip "the platform calls nothing for it: it
    names no connection along notifies".
  - A predicate that names a connection along `notifies` is one relationship row, and the connection it
    names has no row of its own. The orchestrator's resumption and stop-request connections, and a
    predicate an external system is told through with the connection it names, are left off, because no
    run starts from them.
  - A state row whose entries go to a service other than the orchestrator names that service in its cell,
    links its drawing, and offers **Handle with the orchestrator**, which rebinds the state's connection
    so entering the state starts the drawing. A state row watched through one connection also offers
    **Call settings**, the settings of that connection's calls.
- **Roster (left, beside the catalysts)** — the model's pipelines. Click one to open it.
- **Outputs (right)** — the answer, which places the Output node; the other pipelines, each placing a
  follow-on node; the external systems told through a predicate that names a connection along
  `notifies`, each placing a tell node; under *Steps the orchestrator runs*, a wait box and a relate box;
  and under *Stopping runs*, a stop node. Each is offered only where the model binds its kind, and the
  relate box only to an admin, because the broker lets only an admin save one.
- **Services (right, beneath)** — each entry is a service that declares at least one port, which you can
  drop as a node. Click one to add it to the canvas.
- **Wire ports** — drag from a node's output handle (right) to another node's input handle (left). Wires are
  type-checked; an incompatible connection is refused.
- **New** clears the canvas.
- **Run** — starts the pipeline (enabled only once it is saved and passes validation). **Params** bar
  appears above the canvas when a node binds an input to a run parameter.
- **History** — past runs of the loaded pipeline; selecting one replays its node statuses onto the canvas.
- **Inspector** — click a node to bind its inputs to run parameters (or edit a boundary node's ports), to
  edit its choices and the Things each choice compares with, and to change which offered Thing it chose for
  each in port that offers Things; a service step also names each Thing it works by; click the Output node for its rule; click a wire to set what it is taken
  on, its field paths, an item transform (sees one item, which goes on by itself) and a list transform
  (sees every item at once). A tell or follow-on node chooses what it stands for and edits each value it
  passes on as one in and one out port; a stop node binds its in ports to run parameters.
  - A wait box chooses the state it waits for (every declared state, grouped by the kind it judges), the
    predicate it then follows (those that relationships from Things of that kind run along, or every
    predicate where there are none), and how long it waits at most: **Counted in** chooses model minutes
    or real minutes, and **Waits at most** takes a whole number of them, empty for no limit. Choosing the
    other clock moves the number to it, so a box never holds both limits; a save writes the limit the page
    shows and writes the other one empty if the box held it.
  - A relate box chooses the predicate it stands for. The list holds only the predicates the orchestrator
    accepts, sorted by their names in the page language, and says so when none qualifies. A predicate is
    accepted when it names a connection along `notifies`, that connection binds a service, and the
    connection names exactly one state its work is proven by. Under the choice, read-only, are the state
    the box will wait for and the service it calls. It has **Counted in** and **Waits at most** as the wait box does.

Full reference: [the Field Guide, Part VI](FIELD_GUIDE.md#41-building-one-on-the-canvas).

## The example pipelines

Open each from the **roster**. Grouped by what it demonstrates.

### Start here

| Pipeline | What it shows | Try |
|----------|---------------|-----|
| **Hello Echo** | The simplest pipeline: `Generate Text → Echo`. Ships with a seeded **succeeded** and **failed** run. | Load it, open **History**, and select a run — the node status rings light up with no services running. |

### Boundary nodes and multi-stage flow

| Pipeline | What it shows |
|----------|---------------|
| **Boundary I/O Echo** | `Input → Echo → Output`. The **Input** node's output is seeded from a run parameter; the value wired into the **Output** node becomes the run's published result. Click the Input/Output nodes to see their editable ports. |
| **Text Studio** | A three-stage transform chain: `Input → Uppercase → Reverse → Output`. |

### Field mapping and transforms on wires

Click a **wire** to open its inspector and see the field paths and transforms in place.

| Pipeline | What it shows |
|----------|---------------|
| **Field Merge** | Two sources land at different **to-paths** (`greeting`, `roll`) of one `JSON Merge` input, so they deep-merge into one object instead of overwriting. |
| **Wire Transform** | A JSONata **list transform** on the `Generate Text → Echo` wire reshapes the payload (`{"message": "shout: " & $}`) before it reaches the input. |
| **Each Item Reshaped** | An **item transform** on the wire between two enrichment nodes that run once per item, so each record goes on reshaped (`{"record": $, "reshaped": true}`) without waiting for slower ones. |
| **Diamond Fan** | A wider pipeline — one source fans to two transforms that merge (at to-paths `upper` / `lower`), then a report. Good for seeing canvas layout and multi-input merge. |

### Parameters, fan-out, and the analysis domains

These bind inputs to **run parameters** — the **Params** bar appears above the canvas. See the
[cheat-sheet](#running-a-pipeline) below for values to type.

| Pipeline | What it shows |
|----------|---------------|
| **Fan-out Scoring** | The Scorer's `item` input is a **collection**, so a list parameter spreads into one run item each; `onItemError=continue` collects partial results. Ships with a seeded **partial** run showing 4/5 fan-out progress. |
| **Water Self-Sufficiency** | A `Water Reserve` node with three param-bound inputs. |
| **Energy Self-Sufficiency** | An `Energy Balance` node with every input param-bound. |
| **Number Cruncher** | A numeric chain mixing **wired and param-bound** inputs on the same node: `Random → Multiply (factor param) → Sum (offset param) → Output`. |
| **Site Analysis (Combined)** | The capstone. A `Site Parameters` source supplies one wired input (`population`) while others are param-bound; `Water Reserve` and `Energy Balance` run in parallel, merge into a report, pass through a `Publish` node and end at the Output node. |
| **Enrichment Batch** | Fan-out: a list of records is enriched one item at a time, then published, ending at the Output node. |

### Catalysts and outputs that stand for the world outside

| Pipeline | What it shows |
|----------|---------------|
| **Readings Arrive** | A start standing for the kind of message the `Sensor gateway` sends — a batch of readings arriving at a connection — ending at the answer. |
| **Daily Report** | A tell node, *The office is told*, stands for the `Reporting office`, an external system, and tells it the report; it passes the report on to the Output node, *Reported*. The office is told through `tells Reporting office`, a predicate that names the connection `tells Reporting office connection` along `notifies`, bound to the `Publish` stand-in. The catalyst rail leaves both off because no run starts from them; a run relates a sent message to the office along the predicate, and the server delivers it to that connection once. |

### A drawing that branches

| Pipeline | What it shows |
|----------|---------------|
| **Branching Decision** | A `Decide` node holding the choices `accept` and `refuse`, with a `strategy` input that offers three Things to choose from. `accept` is taken when the strategy the node was given is *Nearest first* or *Cheapest first* — its rule compares with those two Things — and `refuse` otherwise, so only the wire taken on that choice runs; the other branch is recorded *not taken*, and the Output node is reached once. The inspector edits the strategy the node chose, its choices and what each choice compares with. |

### A drawing the clock starts

| Pipeline | What it shows |
|----------|---------------|
| **Hourly Tally** | A start standing for the cadence `Every hour`, its `due` port wired into Echo, ending at `tally`. A cadence is a catalyst of its own: the orchestrator starts the drawing for each hour due, with the instant as `due`. The rail lists it under *The clock*, handled by Hourly Tally, and places a start with the `due` port. |

### Runs that start or stop other runs

| Pipeline | What it shows |
|----------|---------------|
| **Echo and Follow On** | A follow-on node, *Boundary I/O Echo follows*, stands for the Boundary I/O Echo drawing. What Echo answered reaches its `seed` port, and becomes the `seed` parameter of a new Boundary I/O Echo run; the node passes the seed on to the Output node. |
| **Stop the Runs About Them** | A stop node, *Stop their runs*, writes one stop request for each run or Thing given in `things`, carrying `reason`. A run given stops; a Thing given stops every run about it that is still going. The run that wrote the requests is never stopped by them. The node holds no ports of its own: `things`, `reason` and `requested`, the number of requests written, are its kind's. |

Every drawing is published, so the model may start any of them. Every service rehearses except Water
Reserve, Energy Balance, Metabolism and Model Bridge, which the catalog does not mark as writing nothing
but their answer.

## Running a pipeline

1. **Open** the pipeline from the roster.
2. If a **Params** bar appears, fill it in (see the cheat-sheet). A value that is valid JSON is parsed as
   JSON — so `["a","b","c"]` becomes a list (driving fan-out) and `42` becomes a number; anything else is
   passed as a plain string.
3. Click **Run**. Node status rings animate as the run progresses; the panel at the bottom lists each node's
   status.

**Parameter cheat-sheet** — the keys each pipeline surfaces in the Params bar, with values to try:

| Pipeline | Params to enter |
|----------|-----------------|
| Fan-out Scoring | `items` = `["alpha","beta","gamma","delta","epsilon"]`, `weight` = `2` |
| Water Self-Sufficiency | `population` = `5000`, `domesticWaterLitresPerResidentPerDay` = `150`, `storageCapacityM3` = `40000` |
| Energy Self-Sufficiency | `solarPvAreaM2` = `12000`, `solarResourceKwhPerM2PerYear` = `1400`, `moduleEfficiency` = `0.17`, `performanceRatio` = `0.77`, `solarSoilingLoss` = `0.03`, `otherGenerationMwhPerYear` = `500`, `annualConsumptionMwhPerYear` = `3200` |
| Number Cruncher | `factor` = `10`, `offset` = `5` |
| Site Analysis (Combined) | `domesticWaterLitresPerResidentPerDay` = `150`, `storageCapacityM3` = `40000`, plus the Energy params above |
| Echo and Follow On | `seed` = `hello` |
| Each Item Reshaped | `records` = a list, for example `["slow", "quick"]` |
| Stop the Runs About Them | `things` = a list of run or Thing identifiers, such as `["<run identifier>"]`; `reason` = a sentence saying why |

> **`domesticWaterLitresPerResidentPerDay` is in litres a day**, as the site-analysis templates state
> it; the service turns it into cubic metres a year itself (× 365 ÷ 1,000). `solarSoilingLoss` is a
> share from 0 to 1, as `performanceRatio` is.

### What actually runs vs. what's editor-only

Everything on the **canvas** (building, wiring, validation, save/load, field mapping, transforms, boundary
ports) works from seed data alone, and the seeded run history (Hello Echo, Fan-out Scoring) shows how a run
is displayed.

A node calls the **Subdomain** on its connection. The broker passes a call on only to a service whose Thing
states a port and a program. In the stand-alone seed that `generate.py --out` writes, **Echo**, **Water Reserve**,
**Energy Balance** and **Model Bridge** state both, and the broker starts each at its first call. Build this repository first, because
the seed names the built programs. A pipeline of these services alone, such as **Water Self-Sufficiency** or
**Energy Self-Sufficiency**, then runs with real output.

The other services are stand-ins for the editor. The broker answers a call to one with `404`, and the node fails.
**Hello Echo** begins at such a stand-in, Generate Text, so a run of it fails there.

In a model the playground is merged into with `--into`, or written for with `--namespace`, every service is a
stand-in: two such models in one broker would each start a program of its own on the same port. To run a service
in such a model, declare it under a subdomain the model does not hold yet, with
[`declare_service.py`](../tools/pipeline-playground/README.md#declare-one-service-from-its-manifest).

> **The stand-alone seed brings its own orchestrator.** A seed made with `generate.py --out` declares the
> orchestrator, which the broker starts with itself under the subdomain `phloem` on port 7410 and runs as
> a daemon, and binds the `Orchestrator` role, so **Run** on the Pipelines page, and **Start again** and
> **Carry on** on the Dashboard, reach it with no site model. Its program path assumes the VillageOS-API
> checkout sits beside the broker's.

> **Boundary `Input` seeding.** An Input node fills its outputs from run parameters matched to its **port
> names**, but the Params bar only surfaces parameters that *service* nodes bind in their inspector — it does
> not add a field for an Input node's ports. To feed a boundary Input a value, spawn the run through Phloem
> with an explicit `parameters` object (through the API) rather than the Params bar. In the console the boundary
> pipelines are best used to explore the **editor** behaviour.

## Seeded run history

These pipelines carry pre-recorded runs, so the run display works with nothing else running:

- **Hello Echo** — one succeeded run and one failed run. Load it, open **History**, pick a run, and the node
  rings paint green / red accordingly.
- **Fan-out Scoring** — one partial run where the fan-out node shows **4 of 5** items done.

## Regenerate or customize

The services and pipelines are plain data in
[tools/pipeline-playground/catalog.py](../tools/pipeline-playground/catalog.py) — add a service to `SERVICES`
or a pipeline to `PIPELINES` and re-run the generator to refresh the seeds. See the
[tool README](../tools/pipeline-playground/README.md) for the commands (including dropping the playground into
any other model, and taking it back out).
