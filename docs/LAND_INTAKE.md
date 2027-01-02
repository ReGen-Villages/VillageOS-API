# Land Intake and Site Analysis

> **How a piece of land is taken in and analysed:** the intake wizard and the public pages, open-data
> discovery, the site analysis with its calculations worked through, the model all of it lives in,
> and what guards a route a stranger may post to. Written for a general reader.

## Contents

- [1. The problem](#1-the-problem)
- [2. The parts](#2-the-parts)
- [3. The three phases in one picture](#3-the-three-phases-in-one-picture)
- [4. Phase one — intake](#4-phase-one--intake)
- [5. Phase two — discovery](#5-phase-two--discovery)
- [6. Phase three — analysis](#6-phase-three--analysis)
- [7. The model](#7-the-model)
- [8. The calculations, worked through](#8-the-calculations-worked-through)
- [9. Public submissions and the trust boundary](#9-public-submissions-and-the-trust-boundary)
- [10. Where each capability lives](#10-where-each-capability-lives)
- [11. Handling personal data](#11-handling-personal-data)

---

## 1. The problem

Someone owns a piece of land and wonders whether a regenerative village could work on it. Answering
that means knowing **where the land is**, **how big it is**, **what the site's climate
and hazards are**, and **whether the land can plausibly feed, water and power the people you would
put on it**.

A questionnaire and a calculator can ask those questions in the right order, and still leave these
problems behind:

| Problem | What it means in practice |
|---|---|
| **Nothing persists** | The answers live in the browser's memory. A page refresh loses them. |
| **Nothing is fetched** | A person opens each data source, reads a number off a map, and types it in. |
| **No number has a source** | A hazard level is whatever someone typed. Once it is in a file, an estimate and a measurement look identical. |

Land intake keeps the sequence and answers each of them, by expressing intake in the platform itself
rather than as a standalone tool.

**The one-line version:** a planner draws a parcel, the platform fetches what is publicly known
about that location, the model computes the balances, and everything — the
answers, the fetched values, the results, and where each came from — lives in the model.

---

## 2. The parts

```mermaid
flowchart LR
  subgraph client["What people use"]
    T["<b>Trellis</b><br/>the web console"]
    TR["<b>Taproot</b><br/>the command line"]
  end
  M["<b>Mycelium</b><br/>the broker — holds the model,<br/>serves the API, runs the services"]
  subgraph svc["Services (each a small program)"]
    I["<b>Intake</b><br/>composes a submission into the model"]
    P["<b>Phloem</b><br/>runs the discovery drawing"]
    TB["<b>Tributary</b><br/>fetches outside data"]
    D["<b>Delta</b><br/>registers data sources"]
    F["<b>Forage</b><br/>plans the calls for a site"]
  end
  T --> M
  TR --> M
  M --> I & P & TB & D & F
```

People use Trellis, the web console, or Taproot, the command line. Both talk to Mycelium, the
broker: it holds the models, serves the API, checks every caller's credential, and starts and watches
the services. Each service is a small program that does one job and may be written in any language;
Mycelium starts it, hands it a token and calls it over plain HTTP. Intake puts a submission into the
model. Delta checks and registers descriptions of outside data providers. Forage works out which
registered sources cover a site, plans the calls to each one and records what each call came to.
Tributary makes those calls; a provider is described entirely by configuration, never by code written
for that provider. Phloem runs a pipeline drawn as boxes and wires, one box at a time; discovery is one
such drawing, whose boxes call Forage and Tributary.

A calculation here is **not** a service and is not run in steps. Each figure is a **derived property**
the study declares: a formula or a sum the model works out over the study's own values, what it
inherits and the Things it is related to. A formula reads inherited values too, so an assumption
declared once on a shared archetype reaches every study. Each verdict is a **range** the study
declares, a condition such as "generation covers consumption": a Thing that meets it is in that
state, so a verdict is a range rather than a stored yes or no. Nothing has to be run again: a planner
changing an assumption changes a property, and every figure that reads it is worked out again.

---

## 3. The three phases in one picture

Three phases, in order. Each is independent of the others and can be re-run on its own.

```mermaid
flowchart TB
  subgraph P1["① INTAKE — a person answers questions"]
    direction LR
    W["Trellis wizard<br/>project · contact<br/>location · size · programme"] --> MAP["Map +<br/>parcel drawing"]
  end

  subgraph P2["② DISCOVERY — the platform looks the place up"]
    direction LR
    SEL["Forage plans a call for each<br/>source covering this site"] --> FETCH["Tributary makes each<br/>with the site's coordinates"]
  end

  subgraph P3["③ ANALYSIS — the model does the arithmetic"]
    direction LR
    READ["Read the study"] --> CALC["Land split →<br/>energy · food · water"] --> WRITE["Results<br/>on the study"]
  end

  DASH["Operations dashboard<br/>reads it all back"]
  MODEL[("<b>The model</b><br/>Site · Parcel · Programme<br/>discovered values · results")]

  P1 --> P2 --> P3 --> DASH --> MODEL
  P1 -.->|"writes the submission"| MODEL
  P2 -.->|"writes observations"| MODEL
  P3 -.->|"writes results"| MODEL
```

**Why three phases and not one.** Discovery talks to the outside world; analysis does not. Keeping
them apart means a planner can adjust an assumption and re-run the analysis instantly, without
re-calling a public data provider. It also means one unreachable provider leaves a gap in the
picture instead of failing the whole of it.

---

## 4. Phase one — intake

### What is collected

| Step | Questions |
|---|---|
| **Project** | Project name, country, nearest city, notes on any existing surveys or data |
| **Contact** | Name, relationship to the project, email, phone |
| **Location** | Coordinates — typed, or extracted from a pasted map link |
| **Size and programme** | Land area (hectares or acres), population, household size, and which programme categories the village needs with roughly how the land divides between them |
| **Parcel** | The actual boundary, drawn on a map |

The wizard holds a submission back until the site name, the project name, and the contact's name and
email address are filled in and a boundary encloses land. It holds it too while a typed population or
household size cannot be read, and says why under the field. Everything else can be left for later. The address is where the reviewer's
decision is sent, which is why it is not among the fields a part-filled submission may go without. The
service itself needs only the address: the page for one site asks for no name and sends none.

The programme categories are residential; food and agriculture; green, water and restoration;
commercial and retail; community, education and health; and mobility and infrastructure. Each is
toggled on or off and given a share.

### The map and the parcel

The wizard draws the site on a map as soon as both coordinates are given, and the parcel is drawn
on that map. To get a boundary:

1. **Place a draft.** Given a stated area and a location, drop a square of exactly that area centred
   on the point. The planner then drags its corners to the real boundary.
2. **Draw it.** Click points around the perimeter, then adjust.

Either way, the drawn area is measured and compared against the stated area:

```text
  Stated:  24.00 ha        Drawn:  23.4 ha        ✓ within tolerance
  Stated:  24.00 ha        Drawn:  9.7 ha         ✗ 60% smaller
```

That comparison matters. Someone types "60 acres" off a deed, draws what they believe the boundary
is, and the two disagree by half. Catching that here stops a wrong area reaching every calculation,
because **every** later figure is proportional to it. The two read as a match when they are within 8% of each
other: loose enough for hand-drawing and tight enough to catch a wrong unit. The figure is the
constant `AREA_MATCH_TOLERANCE` in `vos.Trellis/src/utils/borderGeometry.ts`.

> **How an area is measured is the model's choice.** The Parcel archetype relates along `measuresAreaWith`
> to one area method, which the intake recognises through the role that binds it. `MeanSphere`
> (role `MeanSphereAreaMethod`) measures on a sphere of the Earth's mean radius.
> `WGS84Ellipsoid` (role `Wgs84EllipsoidAreaMethod`) moves each latitude onto the ellipsoid's equal-area sphere
> and takes the border's edges as great circles there; on the shapes its tests measure it agrees with
> the exact area on the ellipsoid (Karney's method) to within a part per million. The intake measures each submitted parcel with the
> chosen method, writes `measuredAreaHectares` with an `areaMeasuredWith` relationship to that method,
> retracts the parcel's relationship to every other method so an amendment after a change of method names
> one method only, and
> names the method in the form answer as `areaMethod`, by its role word, so a page measures its live area
> the same way. A model choosing no method, or two, is refused. Neither method treats latitude and longitude
> as flat coordinates, which looks fine near the equator and is meaningfully wrong at higher latitudes.

### What gets written

The wizard posts the **submission** — what it has collected so far — to the intake service
(`vos.Service.Intake`). The service composes one **fragment** from it (Things, relationships and values
in a single call) and applies it. Because a fragment adds or updates, progress can be saved as the planner
goes: the same submission posted again updates rather than duplicating. Closing the tab does not lose
the work.

```jsonc
{
  "submissionId": "9f1c74d6-0b8e-4a52-bd31-6c7e5a92f048",  // every identifier derives from this
  "project": {                                // the undertaking; it holds the site
    "name": "Willow Bend Regeneration",
    "country": "Portugal",
    "nearestCity": "Santarém",
    "existingDataNotes": "Rainfall held from a 2024 survey; no solar measurements."
  },
  "contact": {                                // hangs off the project, so it can change on its own
    "name": "Ana Ferreira",
    "relationshipToProject": "landowner",
    "emailAddress": "ana.ferreira@example.pt",
    "phoneNumber": "+351 200 000 000"
  },
  "site": {
    "name": "Willow Bend",
    "latitude": 39.5012,
    "longitude": -8.4137,
    "statedAreaHectares": 24.0,              // what the planner asserted
    "population": 320,
    "householdSize": 2.4
  },
  "parcel": {                                 // left out until a boundary has been drawn
    "boundarySource": "<id of a boundary source>", // the id the form options serve for a term the model declares
    "boundary": [
      { "latitude": 39.4990248, "longitude": -8.4165190 }
      // …at least three corners
    ]
  },
  "allocations": [                            // shares are taken as given and normalised later
    { "category": "<id of a category>", "sharePercent": 22 },
    { "category": "<id of another category>", "sharePercent": 34 }
    // …one entry per category, each naming a category only once
  ],
  "hazards": [                                // no level here: that is read from the source
    {
      "hazardType": "<id of a hazard type>", // the id of a term the model declares
      "source": {                             // becomes a Thing the assessment hangs off
        "name": "National flood portal",
        "coverageDescription": "Mainland river catchments, updated yearly."
      }
    },
    { "hazardType": "<id of another hazard type>", "source": { "name": "National flood portal" } }
    // …two hazards naming one source share that source
  ]
}
```

**An allocation carries a share and nothing else.** The shared analysis declares
`allocatedAreaHectares` and `normalisedSharePercent` as formulas on the allocation itself, computed from its
own share and the parcel its site holds, so a submitted area is a second answer to a question the model
already answers — and writing one would fail the whole fragment, since a derived property refuses every
value write. The wire therefore does not take one, and a caller that sends it is told which field by
name. It is the same rule as the measured area below, and for the same reason.

Each of these rules exists to stop a particular kind of quiet damage:

| Rule | Why |
|---|---|
| **One place composes the fragment** | The signed-in wizard and a public submission post the same document to the same service, so there is one mapping from a submission to the model rather than one per caller. |
| **Identifiers derive from the submission** | A wizard saves as it goes and a planner can double-click. A freshly generated identifier would build a second site beside the first; a derived one lands on the same Things every time, which is also what makes promotion idempotent. |
| **A field not filled in yet is left out, not zeroed** | An absent value reads as absent. A zero standing in for one cannot be told from a real answer — the same reason a computed output is declared and left empty. |
| **A submission names somebody to answer** | A submission is reviewed, and a decision nobody can be told is a decision nobody acts on. The service refuses a submission without a project or an email address, and the wizard asks for the contact's name as well; the address is checked for the shape of one, which catches a mistake in the typing and nothing more. |
| **A submission describes the land** | The analysis divides the parcel's area, so a submission carrying no parcel is assessed on nothing: no footprints are written, and every balance above them reads as unassessed. Accepting one answers the submitter with a reference and silence. Drawing corners is not what is required — a square generated from the stated area satisfies it, and records that it was generated rather than surveyed. |
| **A field the service does not write is refused** | A submission accepted and quietly dropped leaves the planner believing it was recorded. The refusal names the field. |
| **The submission's identifier is a unique one** | Every Thing derives its identity from it, so two submissions carrying one identifier are one site. On a route anybody may post to, an identifier anybody could arrive at is a way to write over somebody else's submission. |

The **measured area is computed by the service** from the boundary, not submitted alongside it, so the
figure the planner saw and the figure the model holds cannot drift apart. Coordinates arrive as named
`latitude` / `longitude` pairs, because a coordinate pair read in the wrong order is a mistake nothing
downstream can catch; the boundary is stored as a GeoJSON polygon, which is longitude-first.

**A site's elevation is looked up by the service, never taken from the page.** When a submission arrives
with a boundary, the service asks the registration the `BorderElevation` role binds, in its fallback
order, and writes the centre, lowest and highest point (`elevationMetres`, `elevationMinimumMetres`,
`elevationMaximumMetres`) onto the site as facts: stated values, written before the answer and never dropped. What a page sends is a claim; what the lookup answered
is what the site keeps. A page may post the whole submission again each time a figure changes, so
the boundary is looked up only when it differs from the one the parcel holds or a figure is missing. A
lookup that answers only some figures, such as a fallback that knows the centre alone, still lets the
submission be accepted with those: for a moved boundary, any figure the new answer lacks is removed
first, and the next save asks again. The fragment that writes a moved
boundary also writes `borderMovedAt` onto the study. Both the ground's and the climate's range are
judged by it, so both are worked out again, also when a run that read the old boundary ends after the
change. The model must declare `borderMovedAt` and `siteLayersChangedAt`, so this service runs only
against a model seeded with them.

The body is **capped at a few hundred kilobytes** — far above a form's worth of answers and a drawn
boundary, and low enough that a body cannot cost the service its memory before anything has looked at
it. Every field inside it is bounded too: text has a length, coordinates a range, and areas, populations
and shares a plausible span. `SubmissionLimits` holds the whole set, and each bound refuses by naming the
field and never by quoting what was in it. The cap and the bounds sit under the rate limiting and the
ticket a public endpoint needs, not in place of them
([§9](#9-public-submissions-and-the-trust-boundary)).

The routes whose bodies are small (a position, a place search, a map's view, an address, an address and its
code, and a findings request) are held to 1 KB. The server stops reading at that size whether or not the
caller states the body's length, and answers as it does for a body with no usable field.

**The answer carries a reference and nothing else.** A submitter is told what to quote to whoever
reviews the submission — the identifier the form generated — and not what the model called the Things it
composed. A stranger has no business knowing the shape of the model they submitted into, and the planner
using the wizard has the submissions page for that.

---

## 5. Phase two — discovery

### The idea

Rather than a person looking each figure up, each data provider is **registered** as a Thing in the
model describing how to call it. Tributary reads that description and makes the call.

There is no code anywhere that knows about any particular provider. A provider is configuration.

### How a registration works

Registrations inherit from a small hierarchy of templates, so shared behaviour is declared once:

```mermaid
flowchart BT
  R1["<b>a registration</b><br/>ClimateAverages<br/>supplies: url, responseTransform"]
  R2["<b>a registration</b><br/>county-parcels<br/>supplies: url, tokenUrl, tokenRequest"]
  E1["<b>Endpoint</b> (root)<br/>httpMethod=GET · no authentication · no paging"]
  E2["<b>EsriEndpoint</b><br/>token exchange · offset paging<br/>provider's field names fixed"]
  R1 -->|is| E1
  R2 -->|is| E2
  E2 -->|is| E1
```

A registration may use every setting declared anywhere along its chain, and a value
resolves to the nearest ancestor that sets it. **Delta** validates all of that at registration time
and refuses anything that does not fit, so a broken configuration fails immediately rather than
partway through a run.

**A registration lives in the project's own model, not in a catalogue shared between projects.** A
model is the boundary of every read, so an endpoint and the Site its readings name have to be in the
same one. [`DELTA.md`](DELTA.md#which-model-a-registration-lives-in) records the decision and what
forces it.

### A registration, in full

This is the sunlight source as the seed declares it, shortened to the parts that carry meaning:

```jsonc
{
  "name": "ClimateAverages",
  "properties": {
    "url": "https://power.larc.nasa.gov/api/temporal/climatology/point?parameters=ALLSKY_SFC_SW_DWN&community=RE&latitude={latitude}&longitude={longitude}&format=JSON",
    "httpMethod": "GET",
    "responseTransform": "($sunlightKwhPerM2PerDay := properties.parameter.ALLSKY_SFC_SW_DWN.ANN; {\"properties\": $sunlightKwhPerM2PerDay > 0 ? {\"solarResourceKwhPerM2PerYear\": $sunlightKwhPerM2PerDay * 365.25} : {}})"
  },
  "relationships": [
    { "subject": "ClimateAverages", "predicate": "is", "target": "Endpoint" },
    { "subject": "NASAPOWERClimateAverages", "predicate": "resolvedBy", "target": "ClimateAverages" },
    { "subject": "NASAPOWERClimateAverages", "predicate": "covers", "target": "Earth" }
  ]
}
```

These parts do the work:

- **`url`**, whose placeholders are the subject's own property names — `{latitude}` and `{longitude}`
  are the Site's — filled in per call from the `addressParameters` the run supplies. One registration
  serves every site.
- **`responseTransform`** — a **JSONata** expression, which is a small language for reshaping JSON.
  It turns whatever the provider returns into a **reading**. This one writes nothing where the
  provider answered nothing, so a site it holds no figure for stays honestly unknown.
- **`resolvedBy`**, from the source to the registration. The source is the Thing a run selects and
  reports on; the registration is how it is called. Renaming either cannot strand the other.
- **`covers`**, from the source to a Place. Where a source applies is a relationship to a Thing, not a word
  on it, and `Earth` is the Place every other Place nests under — so covering it covers every site.
  *The discovery run* below says why that is a walk rather than a name match.

### What a reading is

A reading is the standard shape Tributary takes in:

```jsonc
{
  "name": "Willow Bend",                                  // which Thing this is about
  "properties": { "solarResourceKwhPerM2PerYear": 1750 }, // what was measured
  "observedAt": "2026-07-26T00:00:00Z"                    // when
}
```

Tributary finds the Thing of the registration's entity kind named `Willow Bend`, by the identifier
derived from the two, and writes the value onto it as an **observation** at
that time: a sampled reading, written in batches, of which the model keeps only so many. A property
declares whether it takes facts, observations or both, and the wrong one is refused. The site now carries a solar figure that came from somewhere, with a date attached.

**A registered source leaves `name` out.** The discovery run says which Thing each call is about, so a
name here would fit one site and be wrong for every other — see
[TRIBUTARY.md](TRIBUTARY.md#naming-the-subject-a-call-is-about).

> Every source in the table below is registered in the seed, and
> [TRIBUTARY.md](TRIBUTARY.md#example-a-climate-zone-onto-a-site) walks through the climate-zone
> and hazard registrations reshaping a real provider's answer.

### The discovery run

```mermaid
sequenceDiagram
  participant Site
  participant Mycelium
  participant Phloem
  participant Forage
  participant Tributary
  participant Provider as Outside provider
  Site->>Mycelium: coordinates written, coverage never worked out
  Note over Mycelium: the site enters SiteAwaitingDiscovery,<br/>which the discovery connection watches
  Mycelium->>Phloem: service call, naming the site as the subject
  Note over Phloem: runs the Site discovery drawing
  Phloem->>Forage: Resolve region: the site's division, where the model has none
  Phloem->>Forage: Plan calls
  Forage->>Mycelium: which sources cover this site,<br/>and what does each one's coverage already say?
  Mycelium-->>Forage: sources reached by walking<br/>isIn and covers relationships, and their coverages
  Forage->>Mycelium: mint a SourceCoverage per call with none,<br/>appliesTo the Site and sourcedFrom the source
  Forage-->>Phloem: one item per outstanding call, or per slice of a long history
  loop each planned call, one at a time
    Phloem->>Tributary: Fetch each call: the source, the site's coordinates<br/>and the site as the subject
    Tributary->>Provider: HTTP request
    Provider-->>Tributary: response
    Tributary->>Tributary: reshape into a reading
    Tributary->>Mycelium: relate the registration to the Site<br/>through observed, once
    Tributary->>Mycelium: write observation onto the Site
  end
  Phloem->>Tributary: Judge history: each subject the fetches wrote onto
  Phloem->>Forage: Record results
  Forage->>Mycelium: resolvedAt on each coverage that answered;<br/>attempts, lastAttemptAt and failureReason on each that did not
  Phloem->>Forage: Resolve words
  Forage->>Mycelium: WillowBend classifiedAs Csa<br/>each fetched word becomes its declared relationship
  Phloem->>Forage: Mark discovered
  Forage->>Mycelium: coverageMatchedAt on the Site
  Note over Site: coverage worked out and none outstanding:<br/>the site leaves SiteAwaitingDiscovery
  Note over Site: a coverage left outstanding keeps it in<br/>SiteAwaitingDiscovery, and the next run plans only that source
  Phloem->>Mycelium: the run ended, which finishes the service call
```

**Nothing calls Forage by hand.** The site entering `SiteAwaitingDiscovery` is what starts a run, and
the call record that writes is what a reader asks afterwards to find out what started it — see
[FORAGE.md](FORAGE.md#what-starts-a-run).

**A source added to the catalogue reaches the sites already in the model the same way.** The source
enters its own state, `SourceAwaitingSites`, which starts a run of the Source offer drawing; its one
Forage box walks from the source down through the Places it covers to every site in them and creates the
coverages those sites' runs will look for, fetching nothing. Any coverage still to be fetched puts a site back
in `SiteAwaitingDiscovery`, and that site's run plans only the new source — see
[FORAGE.md](FORAGE.md#a-source-added-to-the-catalogue).

**Discovery starts no analysis.** The analysis is the study's own formulas and ranges, so a value
discovery writes is read by every figure that declares it as soon as it lands, whatever mixture of
sources resolved, including none — a site whose sources were all unavailable is the case a planner
most needs an answer about.

Selection is a **graph walk, not a string match**: a source `covers` a Place, the site `isIn` a
Place, and Places nest. A source cannot be silently skipped because a country was spelled two ways
— see [FORAGE.md](FORAGE.md). Coverage selection lives in a service rather than in Mycelium,
which carries no intake vocabulary.

**Partial failure is normal and must be tolerated.** Public data portals go down. One source failing
leaves its value undiscovered; it does not stop the others and it does not abort the run. The run
reports exactly what did and did not resolve, with a reason, because a quietly short list reads as
a complete one.

### What the catalogue fetches

Each of these is registered as seed data.

| Value | What a fetch gives that typing could not |
|---|---|
| Climate zone | The property takes observations only, so nobody can type one in and a fetch is the only thing that writes it |
| Solar resource | A measured long-term average, where a curve applied to latitude is an estimate that looks like a measurement |
| Hazard levels | One grading per hazard, read from the portal with its date, called once per assessment. Beside the level it keeps the portal's general recommendation and its climate-change recommendation, word for word, read again with the level |
| Climate history | Ten years of hourly readings, which the climate charts, the study's yearly rain and the frost-day and comfort figures are worked out from |
| Daily rain | The latest 35 complete years of daily totals, which the water figures read for wet and dry spells |
| Air quality | Hourly particulate matter, dust and aerosol readings over a ten-year window, as far back as the provider holds them |
| Soil | Bulk density, clay, sand, silt, pH and organic carbon at each soil depth the model declares, called once per soil horizon |

**No source states a yearly rainfall.** The study works out its yearly rain
from the site's hourly rain readings, averaged over the latest ten complete years, because an average
over years is what a balance about a place asks for, and a single wet year would size a harvest nobody
gets twice. The solar resource's provider could answer a yearly rainfall too, but it averages over an
area wide enough to lose a hillside's own rain, so it is asked for sunlight alone.

**Elevation and terrain are not among them.** The intake looks up the site's centre elevation when
the border arrives and writes it as a fact, so `Site.elevationMetres` takes facts only; its
border-elevation lookup answers the centre, lowest and highest heights. `Site` holds no surface for a
terrain model to land on.

**Two registrations in the catalogue fetch no value at all.** Forage's Resolve region step makes them to work out which
administrative division a site stands in, so the hazard call can be addressed: one turns the site's
position into an area name, the other searches the portal's own divisions for that name. Neither
covers a Place and neither carries a reshape expression, because nothing they answer is a reading
about the site — see [§8](#hazards).

**Others answer a public page before any site exists.** `parcel-at-position`
asks a country's land register for the legal parcel enclosing a clicked point — the French national
cadastre is the one the seed registers — and `place-search` turns what somebody typed into positions.
`plots-in-view` asks a register for the plots inside the map in view, and `border-elevation` answers a
finished border's height at the centre of its box and its lowest and highest point. A border's body is
read under the cap a submission's body has, so the largest border a submission may hold is answered; the
other lookups' bodies are read under the verification cap.
All are called through the same fetching service, and none carries a `responseTransform`: no
Thing exists to write onto at that point, so each carries its reshape under `lookupTransform` and
the intake service applies it to the raw body. Where a register applies is a pair of latitude and longitude bounds on the
registration rather than a `covers` relationship, because a bare coordinate is in no Place a walk could
start from; a click outside every register's bounds is refused before any provider is contacted. A
further country's register is one more registration — data, not code.

**Place searches and border elevations are asked in the model's order.** The intake service asks the
registration the role binds first and follows the predicate the `FallsBackTo` role binds from it. A
search that is refused (one whose provider key is missing, for instance), cannot be reached or finds
nothing hands the query to the next. A call the provider's request budgets hold back is refused in
the same way (Tributary answers 429), so it falls back too. Finding nothing in any search is answered as no places; every
search being unreachable is answered as unavailable. A border answered that no elevation is available
is logged as a warning that says how many elevation lookups the model declares and how many answered
without a height, so a model declaring none can be told from providers holding no height.

**Plots in view come from every register that covers the view.** Each registration of the kind the
`PlotsInViewLookup` role binds states the closest zoom it answers from (`minimumZoom`) and the most plots
it answers a call (`mostPlotsPerRequest`). The intake service asks every one whose bounds overlap the view
and that answers at the zoom asked for, and answers their plots together, crediting each register that
answered plots.

**The registered sources ship in the seed, not in a call.** A registration lives in the project's own
model, so a source every project uses belongs in the seed every project is created from — which is a
template in the platform repository, `open-data-sources.template.json`. That template also declares the
`Place` archetype coverage is walked over and the `isIn`, `covers`, `resolvedBy` and `resolvesOnto`
predicates. See
[`DELTA.md`](DELTA.md#which-model-a-registration-lives-in) for why there is no catalogue shared
between projects.

**A site's climate zone is a Köppen-Geiger code** — `Csa`, `BSk`, `BWh` and the rest of that scheme.
Naming the scheme is what makes a code mean anything: the provider registered for it answers with a
code from every classification it holds, and several of them use overlapping letters, so a zone read
against the wrong scheme is a plausible value nothing can tell apart from the right one. The
registration selects Köppen-Geiger by the marker the provider gives it; see
[`TRIBUTARY.md`](TRIBUTARY.md#example-a-climate-zone-onto-a-site).

Not every provider can be registered. Some are map portals with no data interface; some are
commercial products behind a licence. The catalogue holds none of those.

---

## 6. Phase three — analysis

The analysis reads what is in the model and answers back onto the study. It makes no outside calls.

**A figure is a formula on the study wherever a formula can answer it.** A service writes only what needs
a calculation over many hours or a search, such as the electricity generated, which EnergyBalance adds up
hour by hour. For every other figure the shared `SiteStudy` archetype
carries the formula or the reduction, and the model computes it when the model loads and
again whenever a term moves — so the arithmetic is checked against the properties the study declares,
a page can show a figure's working, and a term with no answer leaves the figure unknown rather than
failing whatever would have written it. That last part is what lets a site nobody surveyed read as not
assessed instead of as a site that failed.

**A verdict is a range on the study.** The energy verdict is the `EnergyNetPositive`,
`EnergyShortOfTarget` and `EnergyNotAssessed` ranges, each reading `percentOfConsumption`. A figure
summed across a set is a reduction the study declares, and the harvest apportioned over the demands is
worked out by the demands themselves, each taking the smaller of what it wants and what the demands
before it left.

```mermaid
flowchart TB
  R["<b>On the study</b><br/>area · programme split · population · household size<br/>solar resource · rainfall <i>(discovered)</i>"]
  M["<b>Worked out by the model</b><br/>each allocation's area · both footprints<br/>electricity demand · its share generated<br/>every stored-water and food figure · the harvest<br/>each demand's size and what it takes"]
  W["<b>Judged by the study's ranges</b>"]
  E["<b>EnergyBalance</b><br/>generation hour by hour · sizes of panels, turbines and battery"]

  R --> M --> W
  M --> E --> M
```

The arrows are property reads, not wires. EnergyBalance runs when the demand or another input it reads
has changed, and writes the generation back onto the study. Nothing sequences the formulas: each is
worked out again when a term it reads moves, and a chain where one derived property feeds another stops after the model's
limit of recompute rounds, naming what was still changing.

**Each allocation's own area is a formula, not a write.** An allocation works out its normalised share of
the stated programme and its share of the parcel from definitions the shared analysis declares on the
`ProgrammeAllocation` archetype, so a page can show the working and nothing asserts either figure.
The form's share for food, for urban space, for water and for energy are reductions on the study carrying a
condition, because each sums the allocations whose *category* `is` one kind, and the category is one relationship
beyond the allocation, where the reduction's path does not reach — so the condition does what the path cannot.
The study's land figures read these through its `SystemLand` Things, one for each of the four: the share a person
set comes first, then the form's, then the recommended one.

**Assumptions are inherited, not supplied per run.** Yield per hectare, runoff coefficient, water per
person — these are judgement calls a planner varies, and they live on the
shared `SiteStudy` archetype. A study inherits them through its `is` relationship, so correcting one is
an edit to the model rather than a redeploy, and a planner varying one sees the balances move without
asking for anything to run again. A graph of steps run once per request could not do that.

**A missing discovered value is reported, not defaulted.** Until the site's hourly rain readings are
drawn, the harvest volume stays unknown rather than falling to nought, and the study's rain ranges hold
"not assessed". A balance computed against a silently substituted number is worse than no answer,
because it looks like an answer.

**An input the study does not carry yet is waited for, not failed.** A submission describes land,
a boundary and programme shares, so a reservoir capacity is absent until a building model exists or
somebody states one. The figures that read it stay unknown, the ranges that judge them hold "not
assessed", and every one is worked out when the figure arrives.

---

## 7. The model

### The archetypes

```mermaid
flowchart LR
  SU["<b>Submission</b><br/>submission id · arrived at<br/>resolved at · resolved by"]
  SD["<b>SubmissionDisposition</b><br/>Rejected · Promoted"]
  PR["<b>Project</b><br/>name · country · city"]
  CO["<b>Contact</b><br/>name · role<br/>email · phone"]
  SI["<b>Site</b><br/>lat · lng · elevation<br/>climate zone<br/>stated area · population<br/>household size<br/><i>+ discovered values</i>"]
  ST["<b>SiteStudy</b><br/><i>computed outputs</i><br/><i>judge-ranges</i>"]
  PA["<b>Parcel</b><br/>boundary · measured area"]
  AL["<b>ProgrammeAllocation</b><br/>share · area"]
  HA["<b>HazardAssessment</b><br/>level · date<br/>general and climate-change recommendations"]
  SH["<b>SoilHorizon</b><br/>soil properties at one depth"]
  LCS["<b>LandCoverShare</b><br/>share · area · pixels of one class"]
  SCS["<b>SlopeClassShare</b><br/>share · area"]
  ASH["<b>AspectShare</b><br/>share"]
  DS["<b>SubmittedSource</b><br/>which source · coverage<br/>last resolved"]

  BS["<b>BoundarySource</b><br/>DrawnByHand · ImportedFromFile<br/>GeneratedFromStatedArea · FetchedFromRegister"]
  AC["<b>AllocationCategory</b><br/>Residential · FoodAndAgriculture<br/>…one Thing per category"]
  HT["<b>HazardType</b><br/>RiverFlood · Landslide · Wildfire<br/>…one Thing per hazard"]
  SDE["<b>SoilDepth</b><br/>From0To5Centimetres · From5To15Centimetres<br/>…one Thing per depth"]
  LCC["<b>LandCoverClass</b><br/>TreeCover · Cropland · BuiltUp<br/>…one Thing per class"]
  SCL["<b>SlopeClass</b><br/>Under2Percent · From2To5Percent<br/>…one Thing per class"]
  ADI["<b>AspectDirection</b><br/>NorthFacing · Flat<br/>…one Thing per aspect"]

  SU -->|proposes| SI
  SU -->|resolvedAs| SD
  PR -->|has| CO
  PR -->|has| SI
  SI -->|has| PA
  SI -->|has| AL
  SI -->|has| HA
  SI -->|has| DS
  HA -->|has| DS
  ST -->|studies| SI
  PA -->|obtainedBy| BS
  AL -->|categorizedAs| AC
  HA -->|assesses| HT
  SI -->|has| SH
  SH -->|assesses| SDE
  SI -->|has| LCS
  LCS -->|assesses| LCC
  SI -->|has| SCS
  SCS -->|assesses| SCL
  SI -->|has| ASH
  ASH -->|assesses| ADI
```

**A category, a boundary source and a hazard type are Things, and a submission relates to them.** Each
vocabulary is declared in the model, so a project whose programme divides differently, or whose
hazards differ, adds a Thing rather than changing a service. The composer resolves the submitted word against what the model declares and refuses one that
matches nothing, naming the terms the model holds. It finds each vocabulary through the role that binds
its archetype and writes the relationship through the predicate a role binds, never by either name — so
a model that renames one keeps working, and each footprint's reduction narrows by what the Thing at the
end of the relationship `is`. **The relationship is the only record**: neither term is also written
as a word on the Thing it came from, because a copy beside the relationship can be read but not walked
from, and two readings of one value
can come to disagree with nothing to notice.

**A site is also related to the Place it sits in, and that is not a vocabulary.** Nothing is resolved
against it — a submission names no Place. The producer relates every site to the Place the `RootPlace`
role binds, along the predicate the `PlaceNesting` role binds, because discovery walks outwards from the site
through that relationship to find which sources cover it. A site related to no Place reaches none, every source
then reads as covering nowhere, and the run reports neither a resolved source nor an unresolved one — a
planner is told nothing was found rather than that nothing was looked for.

**Why the country is not used for this.** It is tempting to relate the site to the country the submitter
named, and wrong for two reasons: `country` is optional, and the vocabulary pattern above *refuses* a word the
model does not hold, which would turn an undeclared country into a rejected submission. Countries are an
open set nobody can enumerate, so they stay text. A source covering the root covers every site, which is
all the registered sources need. The hazard portal needs an administrative division code rather than
narrower coverage, and a discovery run works one out from the site's position where no Place carries it.

The reasons behind the shape:

**The parcel is its own Thing, not a property on the site.** A site can be re-surveyed. Keeping the
boundary separate means a new survey is a new Thing with its own history, and the geometry can record
where it came from — drawn by hand, imported from a file, auto-generated from a stated area, or
fetched from a country's land register. The generated one matters most: a square generated from a
number is not evidence of anything and should not look identical to a surveyed boundary. The
register's boundary is the opposite case — the legal record of the parcel — and it is still its own term rather
than a survey, because a register records ownership rather than a measurement on the ground.

**Everything relates to its holder by the generic `has` predicate.** Nothing binds a service to these
relationships, so a predicate per pair — `hasParcel`, `hasHazard` — would be vocabulary the platform
carries for no behaviour. A reader tells a parcel from a hazard by what the target `is`. These predicates
are named instead: `studies`, which relates a study to the site it is about whether the site was
submitted or surveyed, and `proposes`, which the arrival record uses to reach the site — for the reason
below.

**The arrival is a Thing of its own, and it does not travel.** A `Submission` holds the identifier the
wizard sent, the time the service accepted it, and — once someone has dealt with it — when and by whom.
It reaches its site through `proposes` rather than `has`, and it asserts that relationship itself.
Promotion carries the group reachable from the site through `has` and `studies`, together with every
relationship a member
of that group asserts; both halves are what leave this record in the staging model where it belongs. A
copy of it in a project model would read as waiting for ever, because the record is resolved after the
copy has landed.

**What was decided is a Thing too.** A `SubmissionDisposition` — `Rejected`, `Promoted` — reached
through `resolvedAs`, a vocabulary the model declares like the boundary sources, the allocation
categories and the hazard types. A word would say what was decided and nothing else; a Thing carries what follows from it,
which is where the retention period below lives. A submission with no disposition is one nobody has
dealt with, and that is what a reviewer's list is.

**Hazards are Things, not a set of properties.** There is a fixed vocabulary of hazard types and a
fixed scale of levels, and modelling each assessment as a Thing lets it carry its date and reach the
source that produced it. A flat map of levels could say nothing about where any level came from.

**The type is a Thing too, reached by a relationship.** The hazard types are declared in the model under a
`HazardType` archetype, and an assessment `assesses` one of them. A word could name a hazard
that exists nowhere and nothing would notice; nothing could be asked of it either — what it means, which
other sites carry it. A project whose hazards differ adds a Thing and deploys nothing.

**A submitter may say what they have seen, and it is kept apart from what the portal graded.**
`reportedLevel` takes facts where `hazardLevel` takes observations, and `reportedAs`
carries the relationship to the level Thing beside `gradedAs`, so neither can overwrite the other even by
mistake. Written into the graded one it would join the series a discovery run writes, read as a grading,
and be gone at the next run — and local knowledge of a parcel is often the better of the two, since
somebody who has watched their land flood every winter knows what a regional model does not. The two
disagreeing is the answer rather than a conflict to settle.

**Every hazard the model declares gets an assessment, whether or not the submission names it.**
A discovery run grades one hazard per assessment the site has, so a site with none would be
graded on nothing — and no form asks about hazards. A landowner is asking which hazards apply to their
land, not asking for a list they supplied to be graded. Naming one therefore tells the reviewer what they have
seen, not choosing what is looked into: it adds the source they cite, and the assessment is the same
Thing the site has in any case. A model declaring a hazard of its own gets it assessed with no change here.
A site likewise gets one `SoilHorizon` per soil depth the model declares, which `assesses` that depth,
and a model declaring no soil vocabulary composes without them. It also gets one `LandCoverShare` per
land-cover class, which `assesses` that class; a model declaring no land-cover vocabulary composes
without them. It likewise gets one `SlopeClassShare` per slope class and one `AspectShare` per aspect,
each assessing its class; a model declaring none of these composes without them.

**An assessment reaches its source, rather than naming it.** The source is the `SubmittedSource` Thing
the assessment is related to, not a name copied onto it — one per submission, under the archetype that says a
submitter named it rather than the catalogue's, so clearing a rejected submission takes it too.
Two hazards read off one portal share one source, so
resolving that source updates both, and a reader can walk from a hazard to what produced it. A copied
name could be walked to by nothing and could disagree with the source's own with nothing to notice —
which is the difference between an assessment and a recollection.

### A site, filled in

Using a synthetic example throughout — **Willow Bend**, a fictional 24-hectare site in Portugal for
320 residents.

| Thing | Property | Value | Written as |
|---|---|---|---|
| Willow Bend *(Site)* | `latitude` | 39.5012 | Fact |
| | `longitude` | −8.4137 | Fact |
| | `statedAreaHectares` | 24.0 | Fact |
| | `population` | 320 | Fact |
| | `householdSize` | 2.4 | Fact |
| | `solarResourceKwhPerM2PerYear` | 1750 | **Observation** — discovered |
| | `boundary` | Parcel-01's polygon | Derived — passed through from the one parcel the site `has` |
| Willow Bend Site Study *(SiteStudy)* | `percentOfConsumption` | 83.9 | Derived — the model computes it, and `EnergyShortOfTarget` judges it |
| | `precipitationMillimetresPerYear` | 700 | Derived — worked out from the site's hourly rain readings |
| Parcel-01 *(Parcel)* | `boundary` | GeoJSON polygon | Fact |
| | `measuredAreaHectares` | 23.4 | Fact |
| | `obtainedBy` → `DrawnByHand` | a relationship to the Thing | Relationship — the only place it is recorded |

The stated area is what the planner asserted. The measured area is what the boundary actually
encloses. The solar figure is an observation because it was sampled from a provider on a date. That
distinction is the whole point of holding this in the model.

**Computed values belong to the study, not the site.** A `SiteStudy` relates to its `Site` by `studies`,
and it is the study that carries the assumptions, the computed outputs and the ranges that judge them — whether the facts came from
a submission or from an imported building model. The site carries what is true of the land; the
study carries what an analysis made of it. A submission therefore creates both, in the same relationship
shape the building-model import produces, so no reader has to ask where a site's facts came from.

Each computed output is **declared on the study with its type and no value** until something writes it.
A seeded zero cannot be told from a real result, and a range reading it would report a verdict
about an analysis that never ran.

**`percentOfConsumption` is answered in one place.** The shared `SiteStudy` archetype declares the formula
for it, the model computes it, and that archetype's `EnergyNetPositive` range reads it. A submission's
study declares no computed output of its own — it `is` the archetype and inherits every one, so there is
one place the name is answered rather than two that can disagree.

---

## 8. The calculations, worked through

All figures below are for Willow Bend. Every number is derived from the ones above it.

### The programme shares

Shares are normalised across the selected categories, so they always describe the whole parcel even
if the planner's numbers do not add to 100.

| Category | Share | Area |
|---|---|---|
| Residential | 22% | 5.28 ha |
| Food and agriculture | 34% | 8.16 ha |
| Green, water and restoration | 20% | 4.80 ha |
| Commercial and retail | 8% | 1.92 ha |
| Community, education and health | 9% | 2.16 ha |
| Mobility and infrastructure | 7% | 1.68 ha |
| **Total** | **100%** | **24.00 ha** |

Footprints are reduced from those shares, because several figures need them and they must be
defined in exactly one place:

- **Built footprint** = residential + commercial + mobility = **8.88 ha** — the hard surface that
  sheds rainwater. Once the building model holds roofs, the built footprint is their area instead, and
  the land set aside for building is reported against it as `builtFootprintDivergencePercent`.
- **Productive footprint** = food and agriculture = **8.16 ha** — the land that grows food.

Which categories count in which footprint is **a kind each category is in the model**, not a list
of names in code. A category counts in a footprint when it `is` that footprint's kind: one that is a
`BuiltFootprintCategory` sheds rainwater into the built footprint, and one that is a
`ProductiveFootprintCategory` grows food into the productive one. A project whose programme divides differently changes a
category's `is` relationships rather than anything that runs.

A category may be both kinds — a roofed growing area is hard surface the rain runs off *and* land that
grows food — so the two footprints can overlap and together exceed the parcel. What must sum to the
parcel is the per-category areas.

### Energy

EnergyBalance works the generation out hour by hour. This is its sum over a mean year, for a village
whose roofs carry 3,168 m² of panels and that has no turbines:

```text
  Generation       = 3,168 m² × 1,750 kWh/m²/yr on the panels
                     × 0.17 × 0.75 × (1 − 0.0225)                 = 691 MWh/yr
  Demand           = 320 residents × 2,500 kWh/yr × (1 + 0.03)    = 824 MWh/yr
  Self-sufficiency = 691 ÷ 824                                    = 84%
```

**Solar output takes three factors, not one.** `moduleEfficiency` (0.17 for Willow Bend's panels) is what the panel
delivers under test conditions; the study works it out from one panel's `panelRatedPowerWatts` and
`panelAreaSquareMetres`. `performanceRatio` (0.75) is what is lost between panel and meter other than
to dust: inverter losses, wiring, heat and downtime. `solarSoilingLoss` (0.0225) is the dust: the
panels' daily soiling over half the days between cleanings, plus each dust-event day's loss, read from
the site's air quality record once it counts them and from an estimate until then, capped at
`solarSoilingLossCeilingPercent`. EnergyBalance reads the panel's rated power, the performance ratio and
the soiling loss as separate inputs, so leaving a loss out is a visible omission: a module efficiency alone
would overstate output by more than a third.

**Each input reads the best source the model holds.** EnergyBalance sizes the panels, the turbines and
the battery until the model holds arrays or generators, and counts those as they stand from then on. The
demand is what the residents and the parts of the village use until somebody states a consumption;
0.03 is the loss in the network. One set of energy ranges judges the balance throughout. Where
the site's country has no electricity figure and nobody has stated a consumption, the balance reads as not
assessed.

### What the land could support

The capacity figures on the study read no population at all, which is what lets a submission
carrying only a boundary get a first answer: **people fed** (the growing land times the yield),
**people watered** (the harvest divided by the household water one resident uses in a year), and **people powered**
(the generation the balance reads — the estimate until a building model arrives — divided by what one
person consumes). For Willow Bend they come to about
21, 840 and 280 people — the growing land is what limits the site, which is itself the finding.
The submitter dashboard leads with them, and a population entered afterwards is what turns the
percentages and the demand coverages from *not assessed* into verdicts.

### Food

```text
  People fed       = 8.16 ha × 2.5 people/ha/yr × 1.04            = 21.2 people
  Population fed   = 21.2 ÷ 320                                   = 6.6%
```

The yield is a baseline times a factor for the climate. `peopleFedPerHectareBaseline` on the shared
study archetype is 2.5: regenerative mixed farming producing a full diet supports roughly two to three
people per hectare. Each climate zone Thing carries a `peopleFedMultiplier`, and the study multiplies
the baseline by the multiplier of the zone its site is classified as. Willow Bend is `Csa`, whose
multiplier is 1.04. Every class the shared template declares carries one; the Field Guide's
[Appendix D](FIELD_GUIDE.md#appendix-d--how-every-site-figure-is-worked-out) gives each class's factor
and where it comes from. Correcting the baseline moves the answer for every study; a site with no zone
yet, or in a zone a project adds without a multiplier, reads as not assessed.

Two lines of arithmetic, and both are declared on the study rather than run by a service. The result
still carries which yield assumption produced it and which parcel area it read, and still moves on its
own when either changes — that is what a declared formula gives, without an executable to deploy. A
number worked out in a page carries neither.

Neither figure is rounded where it is computed. People fed is conceptually a whole number, but rounding
21.2 to 21 leaves it disagreeing with the 6.6% worked out from it, so the rounding belongs where the two
are displayed together.

> Yield-per-hectare is a coarse abstraction that hides crop mix, climate and diet. That is fine for
> an intake-stage estimate and should be labelled as such wherever it is displayed.

### Water

Two different questions, both the study's own.

**Catchment — how much rain can we capture?** *(formulas on the study and on its demands)*

```text
  Harvest          = 8.88 ha built × 0.7 m rain × 80% collected   = 49,728 m³/yr

  Domestic demand  = 320 × 163 litres/day × 365 ÷ 1,000           = 19,038 m³/yr
  Irrigation       = 8.16 ha × 5,000 m³/ha/yr                     = 40,800 m³/yr
  Total demand                                                    = 59,838 m³/yr

  Self-sufficiency = 49,728 ÷ 59,838                              = 83%
```

The rain is the study's `precipitationMillimetresPerYear`, 700 mm for Willow Bend: the site's hourly
rain readings over the latest ten complete calendar years, totalled for each year and averaged.

That single 83% hides the most useful fact on the page. It cannot be split by measuring the harvest
against each demand on its own — one body of water serves both, so that counts the same cubic metre twice
and reports 261% and 122%, which between them claim nearly four times the water there is.

The demands are served in the order the model states: drinking water first, irrigation from what is left.

```text
  Domestic     takes 19,038 of the 49,728        covered 100%,  short       0 m³/yr
  Irrigation   takes the 30,690 left, of 40,800  covered  75%,  short  10,110 m³/yr
```

Willow Bend has abundant drinking water and a marginal irrigation position, and the study says so
with a figure a planner can act on: 10,110 m³ a year has to come from somewhere else. A site with the same
overall 83% could be the exact opposite.

**Which demands there are and the order they are served in are Things in the shared analysis template**,
never a list inside a service. A submission creates for the study one demand of its own under each, related to
every demand served before it, and each works out what it takes, how much of what it wanted that is and
what is left short. Every demand is a quantity times a rate — residents times the water a resident
uses, growing hectares times cubic metres a hectare — so another demand is a template edit and nothing else.

**A submission also creates the village on the study.** The study holds one Thing under each kind of village
element, one under each kind of animal herd, one reservoir, one under each type of apartment, one under each
food coverage level, and one for each land share. The kinds are the ones the model declares beneath what the `villageElement`, `animalHerd`,
`reservoir`, `apartmentType`, `foodCoverageLevel` and `systemLand` roles bind; a kind that others refine only groups them, so the study holds none of it. Each Thing is created
without values of its own and takes every default and formula from its kind. Its identifier is derived from the
study and the kind, exactly as an import derives it. A model that binds none of these roles gives the study no
village.

The domestic figure is `domesticWaterLitresPerResidentPerDay` on the shared study archetype, in litres
a resident uses a day, which the study turns into cubic metres a year itself (× 365 ÷ 1,000) — the same
assumption the storage question reads. Two questions asked of one figure is what keeps a correction to it
from having to be made twice.

**Storage — how long does the tank last?** *(formulas on the study)*

```text
  Annual consumption = 320 × 163 litres/day × 365 ÷ 1,000         = 19,038 m³/yr
  Days of supply     = 3,000 m³ storage ÷ (19,038 ÷ 365)          = 58 days
```

Different inputs, different outputs, different question — and every term is a value the study already
holds, so the shared archetype declares each of these as a formula and no service is called to work
them out.

### Hazards

River flood, landslide, wildfire, earthquake, cyclone, extreme heat, water scarcity, urban flood,
coastal flood, tsunami and volcano — every hazard the portal grades — each graded on a scale from
"no data" to "high". Discovery writes each grade as a reading with a
source and a date, which is the difference between an assessment and a recollection.

**The portal is ThinkHazard, and its grading is the scale.** The levels are the ones it publishes.

| Grade | Means |
|---|---|
| High | Potentially damaging and life-threatening events are expected at least once in the next ten years |
| Medium | Damaging events are expected, less often than that |
| Low | Events are possible but infrequent |
| Very low | No hazard of this kind is expected |
| No data | The portal holds nothing for this place, which is not the same as no hazard |

"No data" is a grade of its own and is the reason an unassessed hazard must not read as a safe one: a
hazard the portal holds nothing about stays unassessed rather than being graded "very low". These grades
are also the `HazardLevel` Things the platform's intake template declares; the
discovery run resolves the written word against them by the declaration that template carries.

**The portal is called once per assessment.** Every one of its routes takes an administrative
division code, and its per-hazard route takes a two-letter code for the hazard type — `FL`, `LS`, `WF`.
Neither is a value a site carries, so the registration leans on the model holding both as Things:

- **The division code is `hazardPortalDivision`**, which either the site itself or a Place it is in
  carries. A Place is a natural home rather than a workaround — the portal's divisions are exactly what
  a Place is, and coverage already walks `Site isIn Place`, so the coverage read already returns the
  Thing the value sits on. A project declares its division Place, relates its sites into it, and deploys
  nothing. Where neither the site nor any of its Places carries a code, a discovery run works one out
  from the site's position and writes it onto the site with the division's name beside it — see
  [`FORAGE.md`](FORAGE.md#resolving-the-hazard-division).
- **The hazard type carries the portal's own code for it**, as `hazardPortalCode` on the Thing under
  the `HazardType` archetype reached by `assesses` — a code belonging to one portal sits
  on the type Thing, where a word on an assessment could carry nothing.

The source declares that it resolves onto the assessment archetype, so a discovery run calls it once
per assessment the site has, with that assessment as the call's subject: the reading — `hazardLevel`
as the vocabulary word, `assessedOn`, and the portal's `recommendation` and
`climateChangeRecommendation` word for word — lands on the assessment it grades. Forage's Resolve
words step then relates
the assessment to the `HazardLevel` Thing the word names, reading the declaration the
platform model carries; a word the vocabulary does not hold writes no
relationship and is reported, and either way the word stays on the series as the record of what the portal
answered. A division the
portal holds no data about for a hazard is answered 404, so nothing is written and that hazard stays
honestly unassessed. The proxy in front of the portal answers 404 too while the portal restarts; that
one is refused rather than taken as an answer, and the grading is asked again on the next run. A site
that carries no division code and whose position resolved to none has no hazard call made, and the
coverage of each hazard says why. It is asked again on the next run after a search that failed, and not
where the search was answered and no division matched.

---

## 9. Public submissions and the trust boundary

A planner using Trellis is signed in. A stranger submitting their land is not. Those are different
situations and they are treated differently.

### How authentication works

Every request to the API carries a token, and the token names the model it applies to. There are no
exceptions except signing in itself. That single rule is what keeps two projects from seeing each
other's data.

Callers hold a role — administrator, editor, viewer, or service — and endpoints require a named policy such
as "may read the model" or "may modify data".

### The route for service endpoints

```mermaid
sequenceDiagram
  participant Trellis
  participant Mycelium
  participant Service
  Trellis->>Mycelium: POST /api/endpoints/&lt;service&gt;<br/>Authorization: Bearer …
  Mycelium->>Mycelium: check token · check policy<br/>resolve the model from the token
  Mycelium->>Mycelium: find the service by its routing label<br/>(read live from the model)
  Mycelium->>Service: start it if not running,<br/>then forward the body to /handle
  Service-->>Mycelium: result
  Mycelium-->>Trellis: result
```

This route provides one authentication system, model scoping, services started on demand,
per-route traffic statistics, and — importantly — the services themselves never listen on a public
address. They are reachable only from the machine Mycelium runs on.

**A planner's signed-in work uses this route.** Trellis posts to it and the service runs.

**A signed-in submission goes through the intake service all the same.** Not because it has to — a signed-in
wizard could compose the fragment itself — but because then there would be two mappings from a
submission to the model, and the second one to change would be the one that was wrong. The planner's
wizard and a stranger's form make the same calls and carry no credential on either, so there is one
path to keep working rather than a guarded one and an unguarded one that only the stranger ever
exercises.

**A refusal says only what the caller can act on.** A submission naming a field wrongly is answered
`400` with the field named, because whoever filled the form in can correct it. Anything wrong with the
deployment — a model where a role the submission service reads its archetypes and predicates through
binds nothing, for one — is answered `503` with nothing in the body, and what is actually wrong goes to
the log, which names every such role in one line. A stranger is not told the state of
the model they are submitting into.

### Why public intake gets its own service

The obvious shortcut would be to admit anonymous calls on that route for the intake label. Intake
does not take it.

The route resolves its routing **from data in the model**. Whatever labels the model happens to
contain are what the route can reach. Taking strangers' traffic there means one mistyped or copied
property in a seed file publishes an internal service to the internet. Security that depends on
nobody mistyping a property is not security.

So public submission gets a separate, small program with one job:

```mermaid
flowchart TB
  U["Someone with land<br/><i>public internet</i>"]
  PX["Reverse proxy — ends HTTPS"]
  LI["<b>Land intake service</b><br/>the only public-facing service"]
  M["<b>Mycelium</b><br/>API + Trellis<br/><i>every other service stays on loopback</i>"]
  IM[("<b>Intake model</b><br/>write-only for<br/>this service")]
  PM[("Project<br/>models")]

  U -->|"intake.example.org"| PX
  PX --> LI
  PX -->|"app.example.org"| M
  LI -->|"service key → token<br/>writes a fragment"| M
  M -->|"its token names<br/>only this model"| IM
  M --> PM
  LI -.->|"credential refused"| PM
```

| Property | How it is achieved |
|---|---|
| Anonymous in | The service decides; no platform rule is widened |
| Rate limited, size capped, address verified | Owned by the service, where the public traffic is — see "What guards the route" below |
| Cannot read project data | Its credential names only the intake model: a key created against a model is exchanged for a token naming that model, and refused one naming any other |
| Writes go through normal authentication | It mints a Mycelium token and posts a fragment, like any service |
| What a mistake can reach | One service, not every endpoint in the model |

### What guards the route

`POST /submissions` demands no credential of anybody. These guards stand in place of one, each answering a
different way the route can be abused, and each owned by this service rather than by a platform rule.

| Guard | What it does | What it does not do |
|---|---|---|
| **Body cap** | A body larger than a form's worth of answers is refused on its declared length, before anything reads it | Say anything about a body that fits |
| **Field bounds** | Text has a length, a coordinate a range, an area and a population a plausible span, and an email address the shape of one. A refusal names the field | Judge whether the answer is true |
| **Verified address** | `POST /submissions/verification` sends a code to an address; `POST /submissions/ticket` exchanges that code for a ticket signed against it, renewed with each accepted request and refused after 30 minutes without one; `POST /submissions` reads the ticket back in `X-Submission-Ticket` and refuses a submission naming any other address | Say who the person is. It establishes that somebody reads that mailbox, and a person may hold as many mailboxes as they like |
| **Rate limit** | Every public route except the map tiles counts requests under one of two budgets, each a request count in a window of seconds. A request carrying a live ticket is counted against the address it was issued for, under the verified budget, so renewing a ticket keeps the count and moving to another network does not reset it. Every other request, an expired or forged ticket included, is counted against its source, under the unverified budget; verification and ticket requests are among them. `GET /basemaps/{registration}/{z}/{x}/{y}` has a separate budget per address, 600 tiles a minute, so drawing a map never spends the budget a submission needs. Over any budget, `429` with a `Retry-After` telling the caller when to come back | Tell two submitters behind one address apart before they verify |

**Where the two budgets come from.** The land-intake template binds each to a role, `VerifiedRequestBudget` and
`UnverifiedRequestBudget`, and each bound Thing states `requestCount` and `windowSeconds`. The service reads
them in the background every ten seconds, so a changed budget applies within that time and without a restart,
and the rate limiter never waits on the model. Until the model gives budgets it can be held to, both are 20
requests in 600 seconds. The same applies to a budget the model gives with no request count, with a window
under 60 seconds, or, for the verified budget, with fewer requests than the unverified one; each such budget is
logged once. A model that cannot be read leaves the last budgets read in place.

**Submissions are counted on their own.** Each submission starts a discovery run that calls the outside
sources, so `POST /submissions` also counts the submissions each verified address makes, under the budget the
`SubmissionBudget` role binds: 40 in 3600 seconds in the template, read and falling back as above. The window
opens at an address's first submission. A submission past the count is refused with `429`, code
`tooManyRequests`, the seconds until the window closes as `seconds` and in `Retry-After`, and nothing is
written. A submission refused this way is not counted; one refused after it, such as for a missing field, is.

Every refusal the service answers carries a `code`, such as `serviceUnavailable` or `fieldTooLong`, and
the `values` its wording needs, so a page words it in the reader's language; a `503` carries the code
too, and nothing else, with `Retry-After: 10`. The service answers a `503` both when the broker cannot be
reached and when the broker has not yet exchanged the service's key for a token, as while it loads the
model; ten seconds is longer than the service waits before asking for a token again.

The verification and the rate limit work as a pair: answering a code costs a submitter a mailbox and a
wait, and the rate limit is what bounds how fast they can spend either. Neither is a challenge from a
third-party service, and this platform is meant to run without one — so this is what it can honestly
claim, and the staging model in front of a reviewer is what catches the rest.

**What bounds the sending itself.** The verification route is the one thing this service does to somebody
who did not ask, because the address is a stranger's word for whose mailbox it is. A code lasts fifteen
minutes and dies after a handful of wrong answers, so guessing six figures runs out rather than merely
being unlikely; one address is sent only a few codes an hour, so the route cannot be pointed at a mailbox
its owner never gave us; and what is held pending is capped, so a stranger asking about a fresh address
each time cannot make the service grow. A send that fails hands the budget back, so a mail server having
a bad afternoon does not lock an address out for the hour with no code delivered.

**Answering a code tells the caller nothing about the address.** Every refusal on that route is worded
identically — a wrong code, an expired one, a code answered too often, and an address nothing was ever
sent to all read the same. Answering costs a caller nothing and they name the address themselves, so a
message that told those apart would answer "has somebody just started a submission under this address"
for any address anybody cared to type.

**Asking for a code is not silent in the same way, and that is a deliberate trade.** The route answers
`429` once an address has had its few codes for the hour, so a caller counting requests until that
refusal can learn roughly how many codes an address was recently sent. Closing that would mean answering
`202` to a request nothing was sent for, which leaves somebody who asked again in good faith waiting for
mail that is never coming. The disclosure is narrow and costs the caller a real message to the mailbox
they are probing on every attempt, which is the abuse the per-source rate limit is there to catch.

**Nothing pending survives a restart.** A code is good for minutes and the person whose was lost asks for
another. Keeping them would mean writing addresses to disk, which is the one thing this flow exists to
avoid.

**One way out of the verified address exists, and it is refused off a development machine.**
`--mailDelivery=console` writes each code to the log rather than sending it, because the exchange cannot
otherwise be run at all without a mail relay — and a relay is exactly what a developer, or a domain whose
policy forbids application passwords, does not have. A code written down was received by nobody, so that
service verifies nothing and would accept a submission naming any address. The service refuses to start
that way unless it is running as Development, and the startup it does allow says so in the log.

**A source is the address the reverse proxy forwards.** Every caller reaches this service through the
proxy, so the connection itself is always from loopback; the caller's own address arrives in
`X-Forwarded-For`, which the service reads and trusts only from loopback. Without that, one budget would
be shared by everybody on the internet. The signing key for tickets is made when the process starts, so a
ticket is only good at the instance that issued it — one service, one hostname, as in
[`deploy/`](../deploy/README.md).

**On "subdomain".** The routing label on an endpoint connection is called a subdomain, but it is a
part of the path, not of the host name — nothing in the broker reads the request's host name. If you want
`intake.example.org`, that split belongs in the reverse proxy. Do not make the broker route by host
name; it knows nothing about how it is deployed, and that is deliberate. The proxy
configuration that makes the split — both hostnames, where HTTPS ends, and the form's cross-origin
allowance — lives in [`deploy/`](../deploy/README.md).

### Where the form lives

**The pages somebody with land uses are a build of their own, served from a public site.** Not a route in
the signed-in application, which renders nothing until somebody has signed in, and not a page the intake
service serves — the site the pages belong on is the one that brought the person there. That build is
the site study page (`public-study.html`, drawn by `src/study/StudyPage.tsx`), and it calls the routes below.

The public pages are built from `vos.Trellis` all the same, so a form among them renders the same wizard
the planner's page renders: one definition of what a submission asks for, not two that can disagree. The
parcel lookup and the place search are anonymous routes too, standing under the same rate limit as
everything here, with a parcel click refused before any outbound call unless a register's declared bounds
cover it. What differs between the planner's page and the public build is only where each gets what the form
is drawn with:

| | The planner's page | The public form |
|---|---|---|
| Programme categories | Read from the model over the authenticated API | `GET /submissions/form` |
| Basemap sources | Read from the model over the authenticated API | `GET /submissions/form` |
| Lookups and their licences | Read from the model over the authenticated API | `GET /submissions/form` |
| Where the draft is kept | Under the model it proposes into | Under the form |
| What it may reach | The whole API | The intake service, and nothing else |

**That last row is asserted rather than intended.** `src/publicPages/noSignedInCode.test.ts` follows the
imports of every page the public build names and fails if one leads to the broker client, to the
signed-in state, or to any part of the application behind sign-in. The public pages share files with that
application, so sharing a file is the point and reaching the broker through one is what must not happen.

**`GET /submissions/form` answers what a form draws itself with and nothing else.** It demands no
credential for the same reason `POST /submissions` demands none, and it spends the same request budget.
The categories are found through the role that binds their archetype; the basemap sources are the
Things of the archetype the `BasemapSource` role binds, whatever that archetype is called, each
carrying its `order` (see
[the Field Guide's map chapter](FIELD_GUIDE.md#95-the-map-and-its-basemap-sources));
the themes a report's tiles are faced with are the members of the archetype the `Theme` role binds, each with its identifier,
which a section names it by, and its colour, icon and order as the model states them, and none where the model declares no themes. The kinds a layer
file's shapes may be given are the members of the archetype the `SiteLayerKind` role binds, each with its
colour, and none where the model declares no site layer. Each kind also carries `themes`, the names of
the form's themes it is related to along the predicate the `ShownUnder` role binds, in the order the
form offers its themes; a model that binds no `ShownUnder` role answers every kind with an empty list.
Its `lookups` name each Thing bound to the parcel lookup, place search, border elevation and
plots-in-view roles, with the role that binds it, and the licences it needs along the predicate the
`licence` role binds: each licence's wording in every page language, its credit line, its terms
address, whether commercial use is allowed and whether credit is required, each absent where the model
states none. Its `mostSitesStudiedTogether` is the `mostSites` the Thing bound to the `SitesStudiedTogether`
role states, the most polygons of one imported file a page lets a person study together, and 1 where the model
states none or fewer. Its `editPauseMilliseconds` is the `pauseMilliseconds` the Thing bound to the
`PublicPagePostPause` role states, how long a page waits after the last edit before it sends one, and 0 where the
model states none. A page credits a lookup it called from these, since it holds no credential to read the
model itself.
The form's `wording` holds the words of each category,
hazard type, hazard level, theme and layer kind in every language the model states them in, keyed by
the term's name, so the form offers a term in the reader's language. Each category, hazard type,
hazard level and layer kind is served as `id` beside `name`; `defaultProgramme` names each category by
its `id`; and `boundarySources` lists each way of obtaining a boundary as the `role` that binds it, its
`id` and its `name`. A submission names each term by that `id`: the intake resolves
`parcel.boundarySource`, `allocation.category`, `hazard.hazardType`, `hazard.reportedLevel` and each
layer feature's kind by identifier only, and refuses anything else, a name included, with
`termUnknown`, listing the terms the model declares. A model that was never
seeded is answered `503` carrying the code `serviceUnavailable` and nothing else, as a submission into
one is.

**What the form is drawn with is held for ten seconds.** The form's options, the submission's shape,
the vocabularies and the shared-document declarations are held in the service for ten seconds and
read from the model again after that, so an edit to the model reaches a public page opened ten seconds
later; a study that is already open keeps the options it began with. They are held for a short while rather than until a change is heard, because the model's
change stream goes quiet while the broker replaces its model. The read of one submission's contact is
never held.

**Nothing but the email address reaches the service before the address is verified.** The page holds what
was collected in the browser; asking for a code sends the address alone; the answers go with the ticket
that answering the code bought. So a submission is written into the model only for an address somebody
proved they read.

### What a submitter gets back

**A submitter reads what the platform found about their land, holding no account.** Within a minute
of a submission arriving the platform has discovered the site's climate, rainfall and sunlight, worked
out its hard surface and growing land from the boundary drawn, and judged what it can.
`POST /submissions/findings` answers the person who submitted it with all of that.

**What names the page is the reference and the mailbox together, because neither is enough alone.** The
reference is known to whoever submitted and to anybody who guessed one, so it names a submission without
establishing whose it is. The ticket says somebody answered a code sent to one mailbox, and says nothing
about which submission. So the service reads the address that submission names and refuses unless the
two agree:

```mermaid
sequenceDiagram
  participant S as Submitter
  participant LI as Land intake service
  participant M as Mycelium
  S->>LI: POST /submissions/verification { emailAddress }
  LI-->>S: a code, by mail
  S->>LI: POST /submissions/ticket { emailAddress, code }
  LI-->>S: a ticket, signed against that address
  S->>LI: POST /submissions/findings { submissionId, emailAddress, page, namesHeld }<br/>X-Submission-Ticket: …
  LI->>M: the address this reference names
  opt the page lists a kind with no walk
    LI->>M: which of those kinds every site shares
    LI->>M: the members of those kinds, and what their own list's columns walk
  end
  LI->>M: the site this reference names, and what the page's own specification walks
  LI-->>S: the page to draw, and the reading to draw it from
```

**A reference nothing was submitted under, a reference naming a different address, and a submission
already cleared are answered in one wording.** Told apart, answering would say whether a reference exists
to whoever tried one.

**The model decides what may travel.** Which page a submitter may read
is the Thing bound to the page role the request names in `page`, `SubmitterLiteDataPage`,
`SubmitterProDataPage`, `SubmitterProVillagePage`, `SubmitterProLayoutPage` or `SubmitterLocationPage`; any other role is refused with `400` `pageNotOffered` before the model is
read. The findings reduction and the shared-document routes read the contact's address alone and
need no page bound. What never leaves the model is whatever `is`
the archetype the `PersonalDetail` role binds, dropped whatever walk reached it rather than by trusting
that no walk does; and the relationships the reading follows are the ones that page's own specification walks,
asked for in order of their distance from the site: each list's own walk first, then the first step of what a
row shows, then the second. The platform follows the rules in the order they are given, each from every Thing
reached so far, so a step asked for before the step that reaches its starting Thing would find nothing. A model
whose roles bind neither is a deployment that was never seeded for this, answered `503` as an unseeded model
is — not `200` with a page drawn from a reading nothing was filtered out of.

**The walk is rooted at one site.** A selector naming the archetypes instead would answer with every
Thing of that kind, which in a staging model is every other submitter's land. A list the page draws with
no walk, such as a wind rose's cells, is the one exception, and only for a kind every site shares. The
service first reads which of the kinds the page lists that way are, or are a kind of, the Thing the
`sharedBetweenGroups` role binds. It then reads the members of those kinds in a request of their own, which
follows only the walks that list's own columns use, so none of the site's walks starts from a shared Thing.
A page that lists any other kind with no walk is answered `503`, as an unseeded model is, because each
member of such a kind belongs to one submitter. Beside the site and those members, the reading asks for
each Thing a binding names, such as the class Things a chart's bounds are read from. The page names each of
these, each kind and each relationship type by its identifier, and the service asks for them by it; a name in
their place is followed to nothing. The readings are joined, and personal details are dropped from all of them.
Where the page [sets inputs](FIELD_GUIDE.md#93-the-widgets-that-write-and-translation), the reading also holds the
Things that name the properties, and from each of them who may set it, the figure that limits it, its unit, its
source status and its sources. The answer carries these in a part of its own, `names`: only the ones for the
inputs the page's own fields, editable columns, share boxes and check lists set, the figures that limit those, and what
these alone lead to. A page that also offers `levers` is sent every one. An edit changes none of this, so the
page keeps `names` and sends `namesHeld: true` with each later read. The service then asks the model for the
values and for who may set each input, and answers no `names`.

**The study's steps are the model's too.** `POST /submissions/study-steps`, under the same ticket, takes
`{ edition, emailAddress, submissionId }`. `edition` is the role of a study edition,
`submitterLiteStudyEdition` or `submitterProStudyEdition`; any other is refused with `400`
`editionNotOffered`. The answer is the edition's wording and its steps in the order the model chains them,
from the edition along `startsWith` and then `followedBy`. Each step carries the role of the page it
`shows` (none while it has no page), its wording in every page language, and whether it opens. The first
step always opens. A later step opens only when a submission is named, the step before it opens, and the
range it `opensWhen`, if it names one, holds on that submission's study. A reference that names no
submission under the address asked for is answered `404` `notYourSubmission`, as the findings read
answers it.

**The page is the model's own dashboard, not a second telling of it.** It renders the same specification, through
the same resolver and the same widgets the signed-in page uses, so a figure added to that dashboard
appears for the submitter with no code change, and a balance nobody assessed reads as *not assessed* in
the same words on both. That works because the resolver opens no connection of its own: see
[the Field Guide](FIELD_GUIDE.md#85-the-pages-and-their-addresses).

The answer says whether the site awaits discovery, and whether discovery has stopped. `awaitsDiscovery`
is true while the site holds the state of the range the `AwaitingDiscovery` role binds, and false once
it has left it or where a model binds no such role. The service names no range: it reads the one the
role binds. While the site holds that state, the service also reads the platform's record of the call
that state started: each of the site's relationships along the predicate the `callRecord` role binds,
read by its own route, because the platform writes a call's state onto the record without announcing
it. `discoveryStopped` is true when the record entered for that range says the call is blocked: the
platform has stopped asking, and a site whose sources keep refusing stays in the range until a person
asks again. The site study's Data step reads the findings again every 15 seconds while
`awaitsDiscovery` is true and discovery has not stopped, and says that discovery is still running.
Once discovery has stopped it reads no more and says "Discovery has stopped because some sources did
not answer. Missing values appear once someone asks for discovery again." It makes no read while its
tab is hidden, reads at once when the tab is shown again, and stops on a refusal with what it has
drawn left in place.

**The page lives as long as the submission does.** Nothing expires it and nothing stores a link. Once a
rejected submission's retention period has run and `submissions dispose` has taken it out of the live
model, the reference and the address name nothing, and the page says so in the same words as a reference
nobody ever submitted under.

**Reads the page makes after the document arrived go through the same service.** The
charts over the site's climate history ask the platform's reduction over one property's series
([the Field Guide](FIELD_GUIDE.md#91-series-and-charts)), a question the page cannot put to the broker.
It puts it to `POST /findings/{submissionId}/reduce`, under the ticket, with the reduce read's request
minus its `thingId`: the service verifies the ticket was issued for the address the submission names, supplies
the submission's own site, and hands the platform's answer back in its own words, status included, so
a question the platform refuses reaches the page with the reason. The satellite view's tiles, from
the `EoxSatelliteTiles` registration in the shipped templates, come
through `GET /basemaps/{registration}/{z}/{x}/{y}`, anonymous like the position lookups because the
opening map is drawn before anything is verified: the route serves only the registration the
`BasemapTileRegistration` role binds, one per model, forwards the three placeholders through the
fetching service — which keeps the bytes on its disk for the registration's cache life — and serves
the bytes back with a `Cache-Control` of the same life. A route naming any other registration is not
served, so this service is a proxy for the basemaps the model declares and for nothing else. Tiles are
counted on a budget of their own, per address, not on the submission budget, so a map drawn never costs
a submission its requests. Neither route hands a page the provider's address or any key.

**A submitter can change the inputs of their own study that the model marks, and nothing else.**
`POST /submissions/changes`, under the ticket, takes the `submissionId`, the `emailAddress` and a list of
`changes`. Each change names a Thing by `thingId` and one of its inputs by `inputId`, with either:

- a `value`, where the input is a property name the model marks. The value has the type the property
  declares, lies from its `lowest` to its `highest`, and is a whole number of its `stepSize` above the lowest; or
- a `chosenId`, where the input is a predicate the model marks. The Thing chosen is of a kind that a rule
  allowing one such relationship reaches, and it replaces the one held; or
- `withdraw: true`, where the input is a property name the model marks. The value stated on the Thing is removed,
  and the model's own figure returns. The value a kind gives instead is judged as if it had been asked for,
  except for its step. Where no kind gives one, the figure the property name reaches along the predicate the
  `FallsBackTo` role binds returns, and is judged the same way: a land share withdrawn gives way to the form's
  or to the recommended one. A value held by a limit, such as a land share, is not withdrawn while the model has
  neither. Withdrawing a value that is not stated does nothing.

An input is marked when it reaches the Thing the `Submitter` role binds, along the predicate the
`AdjustableBy` role binds, so a project offers a further input by a relationship in the model. Where the most
a property can take depends on other figures, the property name reaches the figure that holds it, along the
predicate the `HighestHeldBy` role binds. Raising the property past that figure is refused, lowering it never
is, and while the figure is unknown only the fixed highest holds. Until the property is stated, a raise is counted
from the figure it falls back to. One request raises one such property on one
Thing only, because each raise is judged on the figure as it stood before the request. Requests on one study
are judged one after another for the same reason; this holds while one intake process serves the model.

The Thing changed is the submission's site or study, or one of the Things either `has`. The service judges every change
before it writes any. If one is refused, nothing is written: the answer is `400` `changesRefused`, whose
`changes` list each refused change by its `index` in the request, with its own `code` and values. Otherwise
the values and choices are one write, and the values they replace stay in the history. Withdrawn values are
removed after it, one by one; if a removal fails, the request answers a failure and sending it again
completes it. Up to 100 changes and 32 KB are taken in one request, so a page sends the edits of one pause
together.

A change to a submission a reviewer has decided returns it to the waiting list. The same write withdraws the
decision and records it along the predicate the `FormerlyResolvedAs` role binds, and the answer's
`returnedToReview` says so. A decision made while the change was being written is withdrawn in the same way
straight after it. If that withdrawal fails, the request answers a failure, though the change is written, and
sending it again withdraws the decision. So a request with nothing refused returns a decided submission to the
waiting list even when the study already holds everything it asks for.

**An editor or administrator signed in to the console can change the same inputs, by the same rules.**
`POST /sites/{site}/changes`, with the person's console sign-in as a bearer token, takes the same `changes` and
answers `returnedToReview`. The service asks the platform whether it accepts the sign-in, and finds the submission
that proposes the site. It writes under the person's own sign-in, so the platform judges the write as well. The
sign-in has to be for the model the service serves. The refusals are `401` `signInRequired`, `403` `mayNotChange`
for a viewer or another model's sign-in, `404` `siteNotSubmitted`, and those of the submitter's own route. Requests
are counted for each account once the platform has accepted the sign-in, and for each source address before that.

The same write relates the submission to the Thing the `ReviewingSide` role binds, along the predicate the
`LastChangedBy` role binds, unless it is related already. The submitter's next change withdraws that relationship,
so the model's history says which side made each change. A model without the two roles refuses every change to a
study, the submitter's included, so the template and this service are deployed together.

The console reaches the route on its own host, under `/intake/sites/`. A proxy that cannot remove the `/intake`
needs the service started with `--pathPrefix=/intake`; it answers with and without the prefix.

**A person marks the village's entrances on the border of the site.** `POST /submissions/entrances`, under the
ticket, takes the `submissionId`, the `emailAddress` and one `entrance`; `POST /sites/{site}/entrances` takes the
console sign-in and one `entrance`. A `latitude` and a `longitude` mark a new one, with a `number` they move the
entrance of that number, and a `number` with `remove` removes it. `mobilityHub`, true or false, says whether a mobility
hub is drawn beside the entrance; it goes with a position, or with a `number` alone. A new entrance has one unless the
request says no, and a move leaves it as it is. The entrance is stored at the nearest point of the
border, and a new one takes the lowest free number. A position within a metre of an entrance already marked adds none.
The answer is the `entrance` as it is stored, or null after a removal, and `returnedToReview`, because marking an
entrance is a change to the study by the rules above. A site without a border is refused with `noBorder`,
and an entrance past the most a study takes with `entrancesTooMany`. The Layout page sends these requests: a person
marks, moves and removes the entrances on its map, and the layout is worked out again after each change.

The entrance is a Thing of the kind the `VillageEntrance` role binds, held by the study. Removing one takes it out of
the study and leaves the Thing in the model, where the next entrance of that number uses it again. Its `mobilityHubs` is
1 or 0, and the kind's value counts for an entrance that states none.

**A person draws the zones of the local plan on the site.** `POST /submissions/zones`, under the ticket, takes the
`submissionId`, the `emailAddress` and one `zone`; `POST /sites/{site}/zones` takes the console sign-in and one `zone`.
`corners`, each with a `latitude` and a `longitude`, draw a new zone. An `id` names a zone the site has, whether it was
drawn or came in a layer file, and with `remove` it is removed. What the request leaves out stays as it is:

- `usesNotAllowed` is the whole list of the uses the zone does not allow, each the identifier of a use the model declares.
- `limits` sets or withdraws limits. Each names the `limit` by its identifier, with a `figure` and a `source`. Without a
  `figure` the limit is withdrawn.
- `source` says where the zone comes from. An empty one withdraws it.

The answer is the identifier of the `zone`, or null after a removal, and `returnedToReview`. The same corners sent again
add no second zone. A zone is refused with `zoneUnreadable` where it has too few corners, with `zoneOutsideTheSite` where
it covers no ground of the site, with `zonesTooMany` past the most a site takes, and with `noBorder` on a site without a
border. Each change is stamped on the study as `siteLayersChangedAt`, so the ground is worked out again. Removing a zone
takes its uses and limits away too, because the next zone drawn may take its identifier.

**The Layout page asks for a study's places with a request of its own.** `POST /submissions/layout-request`, under
the ticket, takes the `submissionId` and the `emailAddress`. `POST /sites/{site}/layout-request` takes the console
sign-in and no body. Both write the model's time as `layoutAskedForAt` on the study and answer `204`; the model then
starts the pipeline that works the places out. A request is not a change: it returns no decided submission to the
waiting list, and it does not count as the last change. The refusals are those of the two routes for changes.

**A submitter can read every change made to their study's inputs.** `POST /submissions/changes/history`, under
the ticket, takes the `submissionId` and the `emailAddress`, and answers `steps`, oldest first. A step is what
was written together: `at`, `changedBy`, and `changes`, each with the `thingId`, the `thingName`, the `inputId`, the
input's words by language as `inputWording`, and the value `before` and `after`. For a choice, both are the Thing chosen, with its `id` and `name`. A null means the
study stated nothing there, so the model's own figure or choice held. What the form itself gave is not a change.
Only inputs the model marks are listed. `changedBy` holds the reviewing side's words by language where that side
made the change through this service, never a person's name, and is null where the submitter made it.
The figures the model works out from the inputs are not part of the answer. The newest thousand changes are read;
`more` says that there are older ones, and the oldest step read is then left out, because it may not be whole.

**A submitter can read every assumption their study rests on.** `POST /submissions/sources`, under the ticket,
takes the `submissionId`, the `emailAddress` and the page's `language`, and answers `groups`, in the order the
model states. Each group has a `title` and its `assumptions`. An assumption has its `name`, its `unit`, its
`status`, its `explanation`, its `workingNote`, and under `restsOn` the `title` and `address` of each publication.
`isUnsourced` marks one with no source yet. `values` holds the study's own value, or the model's where the study
states none; where several Things state the assumption, each value names its Thing under `of`. `dataRequests`
lists the licences the model does not hold yet, each with its `state` and the address of its terms. Words the
model lacks in that language are answered in English. A working note and a title stay as they were written.

**A submitter can share files about their land once the report is up, and the same service takes
them.** `POST /submissions/{submissionId}/documents`, under the ticket, is a form carrying
`file` and a `description`: any type, up to 25 MB, refused over that with the limit named. The bytes
go to a folder beside the service (`--documentDirectory`, `documents` by default), keyed by submission
and under a key of the store's own, so the name a person gave the file is a value on a Thing and never
a path. The model gets what it declares for one — a Thing of the archetype the `SharedDocument` role
binds, with the file's name, description, media type, size and when it was shared — related to the
submission's project along the predicate the `Shares` role binds, so the review page
lists a submission's files from the model and never asks this service. `GET
/submissions/{submissionId}/documents`, under the ticket, lists the same for the page that shared them.
A model declaring no shared file takes none: the route says files are not taken here rather than
keeping bytes nothing can list. The Location page then still confirms the site, and says that the file was not kept.

**A layer file is a shared file with the kind chosen for each named shape.** The upload carries a
`features` field beside `file`: a JSON object from each feature's name to the name of the kind chosen
for it, such as `{"Mill Brook": "BrookOrWadi"}`; a page offers the kinds `GET /submissions/form`
answers. The service reads the file itself — KML, KMZ (the first
KML inside), GeoJSON or GPX — and keeps its named outlines and lines; points and unnamed shapes are left
out. In the one write that stores the document it adds one Thing of the archetype the `SiteLayerFeature`
role binds for every shape bearing a chosen name: its outline as `geometry`, related from the site along
the predicate the `Holding` role binds, to its kind along the predicate the `OfLayerKind` role binds, and to the document along the
predicate the `SourcedFrom` role binds. The same write puts `siteLayersChangedAt` on the study, so its
ground is worked out again. Removing the document does the same: one write takes the features off the
site and dates the mark, and the features and the document are deleted after it. A kind is
resolved against the Things that `is` the archetype the `SiteLayerKind` role binds, so a kind added to
the model needs no change here. A name the file does not hold, a kind the model does not declare, a file that is not a layer, and a shape with more corners than a
border may have are each refused before anything is kept. KML and GPX are read with external references
switched off, and a KMZ is unpacked no further than a file may be.

Only shapes bearing a chosen name are parsed. KML, KMZ and GPX are read one element at a time, so a large
shape nobody chose costs nothing to step past, and a chosen one is refused as soon as it passes the corner
limit. Those formats give a shape's name before its geometry, so a shape whose name comes after it is left
out. A GeoJSON file is held as its bytes while it is read, since a feature may give its name after its
geometry. A KML placemark with no name element is named by its first text field: the first field its
schema declares a `string`, or, for a field given no type, the first whose value does not read as a
number. A GeoJSON feature with no `name` is named by its first string property other than its
`description`.

**A page reads a border or layer file before anything is kept.** `POST /submissions/read-file`, under
the ticket, is a form carrying `file` and the `emailAddress` the ticket was issued against. It reads the
same formats with the same limits and refusals, and keeps nothing: no Thing, no document and no
bytes, and it writes nothing to the model, reading only the area method the model chooses. It answers every shape the file holds, named or not, each with
its `name`, the KML `folder` it sits in, its `description` and its GeoJSON `geometry`; points are left
out. `areas` lists every polygon in the file, largest first: the `shape` it belongs to, its `part`
among that shape's polygons when the shape holds several (null otherwise), its outer `boundary` as
corners without the closing position, and its `hectares`, measured as a submission measures a border.
A file holding no polygon answers `areas` empty. Because there is no submission to read
an address from, the address comes with the file, and the answer carries a fresh ticket issued against
it.

**A submitter can remove a file they shared.** `DELETE /submissions/{submissionId}/documents/{documentId}`,
under the ticket, removes each feature that came from the file, then the file's Thing, then its bytes.
Only a file the submission's project shares can be removed. A removal that fails part way leaves the file
listed, and asking again carries on from where it stopped.

Once the retention pass has taken a rejected submission out of the
model, its files go with it — the store asks the model each hour which of the submissions it holds
files for still stand, and forgets the rest — and a folder of its own is the reason a deployment that
never shares a file configures nothing.

### Sending through an assistant

A person can have an assistant fill the form in and send it. The person types the code and adds the boundary
file on a page of this service, so neither goes through the assistant. From a chat application this takes an
editor's or an administrator's account and a connection that may write. Everyone else uses the public form.

| Route | Who calls it | What it does |
|---|---|---|
| `GET /submissions/form-description` | Assistant | Answers every field of the form with its type, its limits and whether it is required, from the same rules that refuse a submission |
| `POST /submissions/assisted` | Assistant | Sends a code to `emailAddress`, as `/submissions/verification` does, and answers a `handle` and the path of a `page` |
| `/submissions/assisted/{link}` | Person | The page: it takes the code, then one boundary file, then the choice of its sites |
| `POST /submissions/assisted/state` | Assistant | Answers whether the code was typed, and each chosen site with its `reference`, area, corner count and whether it was `sent` |
| `POST /submissions` | Assistant | Sends the form under the handle, one submission for each chosen site |
| `POST /submissions/findings` | Assistant | Answers a submission's result under the handle |

**The handle and the page's link are two separate random values.** The assistant sends the handle in
`X-Submission-Handle` in place of a ticket. The link goes to the person, and whoever reads it cannot send under
it. Both last 30 minutes. They are held in memory only, at most 1,000 at once: past that the ended ones go
first, then the oldest, and a restart loses them all. The person then starts again with a new code.

**The page has no script.** It names the address the code went to and says that an assistant asked for it. It
takes no file before the code is typed. It lists the file's areas largest first with the largest ticked, and
takes at least one and no more than the model lets be studied together. It ends when sites are chosen or the
submission is sent.

**Each chosen site is sent as a submission of its own, and never twice.** The form gives the facts, and the
service fills in the rest for each site:

- the reference, made when the site is chosen, so an identifier in the form is not used;
- the name: the area's own, else the form's site name, else the project's;
- the position: the middle of the border's extent;
- the border, and the model's word for one read from a file.

The file is attached to each submission as a shared file. Where the model declares no place for a file, each site
is still sent, and the file is not kept: the page says so once the file is added, and each submission in the answer
gives the reason in `fileNotKept`. Where one site is refused, such as past the submission
budget, the sites before it stay sent. The refusal lists every site and whether it was sent, and sending again
sends only what is missing. Without a file, the form's own `parcel` is sent, once. Nothing is sent while another
sending is under way, or while a file is there and no site is chosen; both are answered `409`.

**An unsent file is kept for about 30 minutes at most.** It waits in a folder of its own
(`--unsentFileDirectory`, `unsent-files` by default) under a random name, apart from the shared files. It is
removed when another file replaces it, when every site is sent, within a minute of the handle ending, and when
the service starts. A file still being sent as its handle ends is removed once that sending is over. A file that
cannot be removed is tried again each minute. The chosen sites are let go within a minute of the handle ending
too. The folder
holds at most `--mostUnsentFileMegabytes`, 500 by default; past that a file is refused and the page asks the
person to try again later.

**Requests with a live handle are counted for that handle,** because everybody using an assistant reaches this
service from the assistant server's one address. They fall under the verified budget once the code is typed, and
under the unverified one before. Asking for a code has no handle yet, so it is counted for that one address.

### From submission to project

Submissions land in a staging model. Becoming a project is a deliberate act.

```mermaid
flowchart LR
  S["Submission<br/><i>arrived</i>"] --> R{"Planner<br/>reviews"}
  R -->|junk| X["Rejected<br/><i>disposable</i>"]
  R -->|real| P["Promoted<br/>into a project model"]
  P --> O["Project records:<br/>which submission · when · by whom"]
```

Anything anonymous attracts junk, and junk already sitting in a working model is expensive to remove.
Promotion is safe to repeat — a planner double-clicking does not create two projects — because the new
identifiers are derived from the submission rather than generated fresh.

**A rejected submission is cleared once its period has run; every other submission is kept.** The
period lives on the disposition Thing — `daysBeforeColdStorage` on `Rejected`, thirty in the shipped
template — so changing it is a model edit, and a disposition naming no period is kept. A submission
nobody has dealt with is kept too. `POST /api/model/prune` takes a submission and everything it
created out of the live model, and the contact details go with it, because they are declared to keep
no history ([§11](#11-handling-personal-data)).

A reviewer does this either from the **Submissions** page in Trellis or from `submissions list`,
`submissions reject` and `submissions promote` in Taproot. Both read the same model the same way — by
the roles that bind its own vocabulary rather than by any name — and both call the same actions,
so a staging model can be worked from a browser or a terminal. Clearing the rejected ones once their
period has run is `submissions dispose`, which has no page: it is a retention pass rather than
something a reviewer decides. See [the Field Guide](FIELD_GUIDE.md#58-reviewing-what-has-arrived), which covers the page and the
commands.

---

## 10. Where each capability lives

Most of land intake is the platform's general machinery, pointed at land by data in the model.

| Capability | Where it lives |
|---|---|
| The energy verdict | The energy ranges the study declares |
| Water storage, the food balance, land allocation and the footprints | Formulas and reductions the study declares |
| The rainwater harvest, apportioned over the demands in serving order | Formulas on the study and on each of its demands |
| Capacity figures needing no population, default programme shares, the intake-stage energy estimate | Declarations in the analysis templates |
| Starting discovery when a site enters a state | A connection watching that state, which calls the orchestrator |
| Running discovery a box at a time | The Site discovery and Source offer drawings, run by Phloem |
| Bounding a chain where one computed value feeds another | The recompute round limit |
| Fetching outside data as configuration, reshaping it, writing it onto a Thing | Tributary |
| Checking data-source registrations against the model's template tree, and writing them | Delta |
| Working out which sources cover a site, planning the calls, and recording what each came to | Forage, as steps of the discovery drawing |
| Rendering a report from a specification stored in the model | The dashboard pages |
| Posting a whole submission in one call that is safe to repeat | Fragments |
| Authentication, model isolation, service supervision | Mycelium |
| Composing a submission into the model's own shape | `vos.Service.Intake` |
| The map, the wizard, and drawing a parcel with the drawn area checked against the stated area | `vos.Trellis` |
| Anonymous submission: rate limits, size caps, field bounds, a verified address | `vos.Service.Intake`, guarded as [§9](#what-guards-the-route) describes |
| The public pages: the site study page | A build of their own from `vos.Trellis`, drawn from the intake service because they hold no credential to read the model with — see [§9](#where-the-form-lives) |
| The parcel boundary at a clicked position, a place search, the plots in a map view and a border's elevation, answered to a page with no credential | `POST /submissions/parcel-at-position`, `POST /submissions/place-search`, `POST /submissions/plots-in-view` and `POST /submissions/border-elevation`, from the registrations the `ParcelLookup`, `PlaceSearch`, `PlotsInViewLookup` and `BorderElevation` roles bind |
| A site's centre, lowest and highest point, kept when its border arrives | `vos.Service.Intake`, from the registration the `BorderElevation` role binds |
| The features of a shared layer file, kept under the site and removed with the file | `POST` and `DELETE` on `/submissions/{submissionId}/documents`, under the ticket |
| Every shape in a border or layer file, and each polygon measured, read before anything is kept | `POST /submissions/read-file`, under the ticket |
| Land-intake archetypes, registrations, the discovery drawings, dashboard specification | Data in the platform's templates, not code |

The one message the intake service sends is the verification code. A reviewer's decision is recorded
in the model and is not mailed to the submitter. A submitter reads their findings with the mailbox
proof and holds no account.

---

## 11. Handling personal data

Intake collects names, email addresses and phone numbers by design. That makes it the one flow in the
platform where personal data moves through application code, so it carries a standing rule.

**Contact details live in the model, under a retention rule. Nowhere else.**

| Place | Rule |
|---|---|
| Source code | No contact details in constants, examples, presets or defaults |
| Seed and example data | Invented people, invented addresses, invented numbers |
| Test fixtures | Synthetic. Never a copied real submission |
| Logs | A submission may be logged **by reference**, never by content. A refusal is logged by its reason and its source; rejected payloads are not logged verbatim |
| Error responses | Name the field, not the value. Nothing echoes a submitted detail back |
| Documentation and screenshots | Synthetic submissions only — as in this document |
| Chat applications through Hypha | Not sent. The template binds `Contact` to the personal-detail role, so Hypha withholds every contact, its name included ([Field Guide chapter 97](FIELD_GUIDE.md#97-asking-an-assistant-about-a-model)) |

**The model keeps them, and keeps no history of them.** Every property on the `Contact` archetype is
declared to keep only its current value. A property that keeps history is copied out of the commit log
into the storage tiers, where retracting the Thing that owned it removes nothing — so a submission
cleared at the end of its retention period would have left the details behind. Keeping none means the
only copies are the log segment and the newest snapshots, which the platform deletes within two days
while it runs. Nothing is lost by it: nobody asks what a phone number meant last week.

**A person's name is a property too.** A Thing's own name keeps its history whatever its properties
declare, so every contact is named "Contact" and the person's name is written to `fullName`.

The model is the intended home and is handled by design. The risk is everywhere else — the places
nobody classifies as a data store. An example preset built from a real enquiry because it makes the
demo convincing. A fixture copied from a genuine submission because it was to hand. A log line that
dumps the request body during debugging and stays. A validation error that helpfully quotes the
invalid address back.

Each is reasonable in the moment, and collectively it is how personal data ends up in a repository or
a log aggregator. **One synthetic contact set, defined once and reused,** removes the temptation at
source. Log rules are enforced by test, not convention — a rule survives about as long as the next
debugging session otherwise. `SubmissionEndpointTests` posts a submission carrying a synthetic contact
and reads the service's own log back, both when the submission lands and when it is refused.

---

## Related documents

| Doc | Why it matters here |
|---|---|
| [TRIBUTARY.md](TRIBUTARY.md) | The fetcher — templates, authentication kinds, paging, and worked examples of readings written onto a site |
| [DELTA.md](DELTA.md) | How registrations are checked against the model's template tree |
| [SERVICES.md](SERVICES.md) | Section 14 for endpoint services and how a relationship along a predicate that names a connection calls one |
| [SERVICE_CONTRACT.md](SERVICE_CONTRACT.md) | The HTTP contract, and the fact / observation / fragment write kinds |
| [FIELD_GUIDE.md](FIELD_GUIDE.md) | The console and the command line, and the page-authoring contract in Part IX |

---

## Diagrams

**Every diagram is written into this page as a `mermaid` block.** The source is the diagram, so
there is nothing to re-render and nothing that can fall behind. A changed picture reads as changed
text in a pull request, so a reviewer can see what moved.

They draw wherever this page is read: GitHub, the wiki generated from it, and the PDF.

Written here, a diagram can also be checked. `ArchetypeDiagramTests` reads the archetype diagram in
§7 out of this file and fails when a relationship in it names a predicate the submission service does
not write,
so that picture cannot quietly stop describing the model.

### Reading this as a document

`LAND_INTAKE.pdf` is the version to open, print or share. It is not kept in the repository — build it
with [`tools/docs-pdf`](../tools/docs-pdf/README.md) when you need one, and it lands beside this
file. Rebuild it after changing this document, or you are sharing the previous version.

Opening the Markdown directly in a word processor shows the diagrams as their source text. A
`mermaid` block is text until something draws it, and a word processor draws nothing; the PDF is the
path that does.
