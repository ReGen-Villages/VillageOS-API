# Temporal Reads

VillageOS is a temporal knowledge graph: every property value and relationship carries its
history — as much as the model declares, which is all of it unless the model says otherwise — and
you can query state "as of now" or "as of a past time." This page is the
reference for *how* those reads are served — the tiered time-series store behind history queries,
how data is addressed across tiers, and why current-state reads stay fast.

## Two read shapes, two homes

- **"As of now"** — the current value of a property, the live set of relationships — is answered
  entirely from the in-memory model. It never touches the time-series tiers.
- **"As of time T"**, and **"how did X change between T1 and T2"** — historical and temporal
  reads — are served from **Rings**, the time-series store.

This split is what keeps high-frequency, long-lived observation streams sustainable: the
in-memory footprint stays bounded by the size of the graph, not by the length of its history.

## Which clock T is measured against

**Model time** — the clock `GET /api/time` serves. An instant you pass to an as-of read is read in
that clock, the timestamps you get back are recorded in it, and it is the clock the platform judges
by when it evaluates a criterion or a range.

Left alone, model time *is* wall time, so the distinction never shows. A deployment that **anchors**
the clock — setting a start instant, a rate, or both — moves the two apart by however much it
chooses, and from then on the difference decides whether a read lands on the history at all. Ask in
wall time against an anchored model and you are asking about an interval nothing was recorded in.

So a client that reasons about time should read the current instant from `/api/time` rather than from
its own clock, and stamp any timestamp of its own from the same place. One clock, one base, whether
or not anything ever anchors it.

## Derived-state history is the exception

A Thing's derived states (the ranges whose criteria hold) are computed, never stored as a value —
there is no state Fact and no state series in Rings. Their *history* is kept only for a range declared
as a range Thing that carries `KeepsStateHistory: true`: each time the Thing enters that state the
platform writes a relationship from the Thing to the range Thing, carrying the triggering property
write, and closes it when the Thing leaves.

- `GET /api/things/{id}/state-transitions` — change points: states entered and exited, plus the
  triggering property write.
- `GET /api/things/{id}/states/{stateName}/occurrences` — intervals the Thing held one state.

Both answer from those records in memory and on disk, so they answer the same after the Thing is
deleted and after a restart. Both responses carry a `Coverage` block with `From`, `To`,
`RangesKeepingHistory` and `RangesKeepingNoHistory`. A range that keeps no history answers no
transitions, so absence of a transition is not evidence the state never held — read
`RangesKeepingNoHistory` before drawing that conclusion.

## Rings: the tiered time-series store

Rings stores samples keyed by `(entity, property, time-bucket)`. A bucket becomes a sealed,
immutable file once it rotates — cheap to compress, cache, and tier. The tiers are named for a tree's
layers from the outside in:

| Tier | Medium | Holds |
|------|--------|-------|
| **Canopy** | memory | the most recent buckets |
| **Sapwood** | local disk (sealed bucket files) | recent weeks to months |
| **Heartwood** | an archive volume | the long term |

Buckets age outward — Canopy → Sapwood → Heartwood — driven by retention policy. Heartwood is
optional; a small deployment can live entirely in Canopy + Sapwood.

Both write paths land in the same store. Sensor **observations** (`POST …/observations`) and
Fact-path **property changes** (asserting or retracting a value through the API) are both
projected into Rings, each point marked with the path it came from. So
`GET …/properties/{p}/history` returns one unified timeline regardless of how each point was
written, each sample labelled `observation`, `fact` or `retraction` — a retraction carries no value —
and `?timestamp=` as-of reads see both. A `CurrentOnly` property's history is its present value, one
sample at the instant it was set, read from the model. The history reads answer for a Thing or a
relationship that was retracted too, before and after the server lets it go from memory.

## Access is key-addressed — there are no stubs

A read never holds a pointer to "where the data went." Every tier stores its data under the same
`(entity, property)` key, and each can cheaply report the time span it currently holds for that
series — its *coverage*. A temporal read:

1. recomputes the `(entity, property)` key from the query;
2. asks each tier's coverage whether it can intersect the requested time range, skipping the ones
   that can't;
3. reads the tiers that can; and
4. merges the results, de-duplicating on `(observed-time, value)`.

When a bucket ages from one tier to the next, the outer tier keeps **nothing** pointing to it —
the key *is* the address, and the reader re-derives location on every read.

This is a deliberate choice over a paging/swap model that would keep an in-memory **stub** per
series pointing at the tier its data moved to. Stubs are avoided because:

- a stub per `(entity, property)` is memory that grows with the number of distinct series and
  never shrinks — the opposite of what tiering is for;
- the key is already the address, so a pointer would be redundant;
- a single series' history lives across several tiers at once (recent in Canopy, older in
  Sapwood, oldest in Heartwood), so there is no one "moved-to" tier to point at — only a union
  read across the intersecting tiers is correct;
- data moves continually (a bucket leaving memory by count or by age, age-out, a restart putting
  back in memory what never reached disk, late or out-of-order arrivals), so each tier keeps its
  coverage from what it holds: Canopy works it out from its buckets, and a disk tier reads a series'
  files once, on the series' first read or write after a start, keeps the span of bucket starts each
  file holds, and keeps that current on every write and delete.

The one thing a stub would buy — knowing where the data is without asking the tier — is provided
instead by the per-tier coverage check: in-memory for Canopy, and for the on-disk tiers the spans
they keep, one per file per series and never one entry per bucket.

## Retention is per property

How much history a property keeps — and therefore how far back a temporal read can see it — is set
per property by its **PropertyMode**:

| PropertyMode | Kept in Rings |
|--------------|---------------|
| **CurrentOnly** | nothing (current value only) |
| **RingBuffer** | every sample; the most recent N are held in memory |
| **SampledByObservations** | every Nth reading; memory holds the current value only |
| **SampledByTime** | the newest reading in each slot of so many seconds; memory holds the current value only |
| **FullHistory** | every sample, tiered Canopy → Sapwood → Heartwood |

`FullHistory` is the default. A model can set another default for the properties created in it, and
a property declares its own mode where it differs: a fast-moving reading is usually given one of the
two sampled modes, so its storage is bounded where it is written, or `RingBuffer`, which bounds only
what memory holds. Where a deployment turns `Persistence:CompactionEnabled` on (off by default), the
hot tier keeps only a sampled series' samples as readings arrive; there is no background pass.

Memory holds a `FullHistory` property's first version and its newest ones, within a count and an age
the model sets (ten versions and an hour unless changed); a past read takes anything older from Rings,
so these limits bound memory and not history.

### What a read answers beyond a property's retention

A temporal read answers with the value that **stood at the instant asked for**. Where the property's
retention cannot reach that instant, the property is **left out of the answer** — not returned
carrying the value it holds now.

| Instant asked for | Answer |
|---|---|
| At or after the property's last write | The current value. It is the value that stood then |
| Earlier, and within what the mode retains | The value in force then |
| Earlier, and beyond what the mode retains | The property is omitted |

So an absent property in an as-of read means **no value can be known for that instant**. It does not
mean the value was null: a property that genuinely held null reports null. The two are different
answers and are reported differently.

With `CurrentOnly`, every instant before the last write is beyond retention — that is what keeping
nothing amounts to when something asks about the past. Ask at or after the last write and the answer
is exact; ask earlier and there is nothing to answer from.

## What a read answers about a Thing or relationship that was not there

A Thing and a relationship each carry the instant the model started holding them, so an as-of read
answers about the graph as it stood rather than the graph as it is now:

| Instant asked for | Answer |
|---|---|
| Before the object joined the model | Left out. `GET /api/things/{id}?timestamp=` answers `404` |
| While it stood, and it is still in the model | Included, with the values that stood then — see below for where they are |
| While it stood, but it has been retracted since | Left out, unless the request says `retracted=true` |
| At or after it was retracted | Left out — the same answer as before it arrived |

The instant is taken when the object **joins the model**, not when a client composed it, so composing
a relationship and inserting it later dates it from the insertion. A Thing joining for the first time
also has the values it arrives with — its own properties and the overrides it inherits — dated by the
model clock at that moment.

Both `GET /api/things/{id}?timestamp=` and `GET /api/model?timestamp=` leave out what was retracted
since the instant, so the answer does not depend on whether the server still holds it. Add
`&retracted=true` (or `=1`) to keep it; `false` and `0` are the default, and any other value is
refused with `400`.

Some time after a deletion the server lets the object go from memory. With the flag, both reads still
answer for an instant it stood, from the record of its lifetime kept on disk: the name it held then,
its values, its relationships live then, and values under names it no longer holds. A Thing read this
way appears only for a caller the Thing's categories admit, and a relationship only when all three of
its ends may be read at the instant.

## What a Thing at an instant carries

A Thing or a relationship read at an instant carries values in the two places the live read carries
them, each as of the instant:

| Member | Holds |
|---|---|
| `Properties` | Its own properties, each at the value in force then |
| `InheritedOverrides` | The values it holds for names its sources declare, keyed by source id and nested as the live read nests them, each at the value in force then |

The second is where a value written onto an archetype-declared name lives, so it is where every seeded
value and every value a service writes through the fragment route is answered from. A reader that
resolves a live Thing by reading `Properties`, then its override sets, then up the `is` chain reads an
instant the same way: the archetypes' defaults at the instant are the own properties of the archetype
Things in the same snapshot, and the `is` relationships live then are in the same answer.

Values in both members are bare, not the `{ typeInfo, value }` envelope the live read uses. A value
that cannot be answered for the instant is left out, under the retention rule above, and so is an
override that did not yet exist then; an override set with nothing left to say is left out whole, and
the source's own value in the same snapshot is what the object held.

## A restart does not move the history

Every instant the model recorded is written durably alongside what it describes — when an object
began, when it was retracted, when each property value took effect. A restart replays that history and
restores those instants, so an as-of read gives the same answer before and after one. Timestamps you
read from the platform are safe to store and ask about again later.

This holds for a run on an anchored clock too: the instants come back in model time, not in the wall
time of whenever the platform was last started.

## Reducing into time buckets

A history read answers *what one property was worth over time*. A different question — *how much
happened per slice of time, across everything of a kind* — is answered by
`POST /api/temporal/aggregate`.

It reads the **live model**, not the tiers: the members are the instances of a type, each placed by
an instant it carries as an ordinary property, written once when its event happened. So the cost
follows the member population rather than the depth of history, and the answer does not shrink when
a property's retention runs out.

```http
POST /api/temporal/aggregate
{"function":"Sum","memberType":"PumpRun","timestampProperty":"finishedAt","measureProperty":"litres",
 "windowSeconds":28800,"bucketSeconds":900}

{"Buckets":[12,0,7,…],"FirstBucketStart":"2026-07-05T04:00:00+00:00","BucketSeconds":900,"UnusableMembers":0}
```

| Field | Meaning |
|---|---|
| `function` | The reduction per bucket: `Min`, `Max`, `Sum`, `Average` or `Count` |
| `memberType` | Only Things that `is` this type, followed through the whole chain. A Thing declared as a type never contributes, only its instances |
| `timestampProperty` | The property holding the instant each member's event happened |
| `measureProperty` | The property reduced per member. `Count` needs none; every other reduction does |
| `windowSeconds` | How far back the window reaches from the model clock's now |
| `bucketSeconds` | How wide each bucket is. The window must be a whole number of them, and at most ten thousand |
| `within` | Only members this container reaches, at any depth, through the predicates the model's `containment` role binds, itself or as a kind they `is`. A model that binds none is refused |

The window ends at the **model clock's** now — the same clock as every other temporal read on this
page — and each bucket is closed at its end, so an event exactly at now falls in the last bucket and
one exactly at the window start belongs to the window before this. A window equal to one bucket answers
one figure for the whole window: the question a tile asks, answered by the same code as the series it sits
above. An answer holds at most ten thousand values, so a caller reaching further back widens its
buckets rather than asking for a reply nobody can read.

A question the platform cannot run is refused with `400` naming what is wrong, rather than answered
with an empty series that would read as "nothing happened". Members carrying no readable instant or
measure do not fail the request; they are counted in `UnusableMembers`, so a reading of zero because
nobody stamped the instant is distinguishable from a reading of zero because nothing happened.

## Reducing one property's history by calendar

The third question — *what one property's readings come to by calendar: the monthly mean of the
daily high, the share of hours inside a band, the frost days a year* — is answered by
`POST /api/temporal/reduce`, over the property's retained samples in the tiers, in steps.

```http
POST /api/temporal/reduce
{"thingId":"<guid>","property":"temperatureCelsius","windowSeconds":315360000,"utcOffsetSeconds":7200,
 "steps":[{"fold":"day","function":"Max"},{"fold":"monthOfYear","function":"Average"}]}

{"Groups":[{"Key":"1","Value":3.4},{"Key":"2","Value":4.9},…],"Samples":87600,"UnusableSamples":0}
```

| Field | Meaning |
|---|---|
| `thingId`, `property` | The one Thing and the series on it. A property keeping no history is refused |
| `windowSeconds` | How far back the window reaches from the model clock's now |
| `calendarYears` | Instead of `windowSeconds`: the latest complete calendar years before this one, in the Thing's local time, so it needs `utcOffsetSeconds`. A year enters only with readings on `minimumDaysPerYear` of its days, 365 when left out. A request naming both windows, or neither, is refused |
| `utcOffsetSeconds` | The offset the calendar folds are taken in; universal time when left out. A site's own `utcOffsetSeconds` is the one to pass |
| `steps` | Applied in order: the first folds the samples, each later one the groups the step before it produced |
| a step's `fold` | A calendar period — `hour`, `day`, `month`, `year`, keyed `2026-07-05T09`, `2026-07-05`, `2026-07`, `2026` — or a cycle laid over itself — `hourOfDay`, `dayOfYear`, `monthOfYear`, `hourOfDay,dayOfYear`, `monthOfYear,hourOfDay`, keyed by the numbers, a composite by each part — or `all`, one group. Two more pairs key each reading by what it reads, and can only count and only come first: `value` and `monthOfYear,value` key a reading by itself (a whole number as written, or a Thing's identifier in its lower-case form), and `cell` and `monthOfYear,cell` key an instant by the bins its reading and its paired reading fall in |
| a step's `function` | `Min`, `Max`, `Average`, `Sum`, `Count`; `Percentile` with `percentile` (interpolated between ranks); `ShareWithin` with `from` and `to` (closed at both ends, a bound left out open, answering a fraction); `CountAtOrBelow`, `CountAbove` and `CountAtOrAbove` with `threshold`; `SumAbove` and `SumBelow` with `threshold` — the positive excess beyond it, summed: degree days |
| a step's `minimumCount` | A group holding fewer values is dropped before the next step |
| a step's `everyPeriod` | A group is kept only when it holds every shorter period the step before grouped by, such as every day of its year. Not on the first step, and only where the fold is a calendar period made of the step before's periods |
| `bins` | For a `cell` fold: `{ width, upTo? }`. Bins are counted from nought in steps of `width`; a reading at or above `upTo` falls in the last bin below it, so the top of a closed scale is not a bin of its own |
| `pairedWith` | For a `cell` fold: `{ property, bins }`, a second property of the same Thing whose reading at each instant gives the second half of that instant's cell |

The answer is the groups in key order — numeric where the key is a number, part by part where it is
composite — with the capitals every Mycelium route answers in, beside how many samples the window held
that could and could not be read, so an answer with no groups says whether the window was empty or
unreadable. A retraction sample is left out before anything is read and counted in `Retractions`. A
cell key is the two bins' lower bounds, such as `21,14`, written without trailing noughts; a paired read
counts each pair as one usable sample and a reading with no partner at its instant in `UnpairedSamples`.
Every answer states the window it read, `StartTime` and `EndTime` in universal time. A `calendarYears`
answer also states `CountedYears`, the local years with readings on enough days, in order; it is empty
when no year counted, and a `windowSeconds` answer leaves it out. A group a cyclic fold produced sits at no instant, so only `all` can fold it further. Each of these is
refused with `400` and the reason:

- a first step that could produce more than ten thousand groups, and a `value` or `cell` fold that
  reaches more while it reads;
- a parameter beside a function that does not read it;
- an unknown fold or function;
- a `value` or `cell` fold reducing by anything but `Count`, or as a later step;
- a `cell` fold without `bins` and `pairedWith`, or `bins` or `pairedWith` beside any other fold;
- a `calendarYears` window with a `cell` fold, because it pairs two series as it reads them and cannot
  leave out a year with too few days.

The read walks
the property's retained samples once, so its cost follows the depth of history the property keeps and
not the size of the model; a window reaching further back than the retention answers what is retained
and says nothing more.

Worked questions the site charts ask: the monthly mean of the daily high across ten years is
`[{day, Max}, {month, Average}]`; frost days a year averaged across the years is
`[{day, Min}, {year, CountAtOrBelow 0}, {all, Average}]`; the hour-by-day grid is
`[{"hourOfDay,dayOfYear", Average}]`; cooling degree days a month is
`[{day, Average}, {month, SumAbove 18}, {monthOfYear, Average}]`.

The same question reaches a page holding no credential through the intake service, which supplies
the submission's own site: `POST /findings/{submissionId}/reduce` under the page's ticket, with the
body above minus `thingId` — see [LAND_INTAKE.md §9](LAND_INTAKE.md#what-a-submitter-gets-back).

## See also

- [`TRIBUTARY.md`](TRIBUTARY.md) — the outbound fetcher that ingests readings as observations into
  these tiers.
- [`SERVICES.md`](SERVICES.md) — bulk historical backfill (Sediment) that writes sealed
  Sapwood buckets directly.
