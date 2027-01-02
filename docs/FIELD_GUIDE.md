# The VillageOS Field Guide

> **What VillageOS is, why it is built the way it is, and how to install and use every part of it.**
> It is written for anyone who meets the platform — a landowner, a planner, an investor, an
> operator, a modeller or an engineer — in plain words. It describes the platform as it is.

<sub>VillageOS is made by ReGen Villages BV. This guide belongs to the public VillageOS-API
repository, beside the console, the command line and the services it describes.</sub>

## How to read this

Find yourself in the left column and read the parts on the right. Every part stands on its own.

| You are | Read | You will come away knowing |
| --- | --- | --- |
| Meeting the platform for the first time | Part I | What it is and the three ideas it rests on; Appendix A says where each word it uses is first explained |
| A decision-maker, investor, planner or consultant | Parts I and II | What it does for a project, with a worked example, and what a project sets up without writing any code |
| Curious how it keeps everything judged and up to date | Parts III and IV | The model, and the engine that re-judges every value the moment anything changes |
| An engineer extending it | Parts V, VI and IX | Services in any programming language, pipelines of services drawn on a canvas, and the inside of the console with the page-authoring contract |
| A person who will use it day to day | Part VII | The web console page by page, the command line command by command, land intake, dashboards, and what to do when something looks wrong |
| The person installing and running it | Part VIII | What you need, the first start, giving it a model, serving it to people, and keeping it safe |
| Someone who wants an assistant in a chat application to use it | Part X | How to connect with your own account, what to ask, what a refusal means, and how to disconnect |

## Contents

- Part I — The idea
- Part II — What it does for a project
- Part III — The model
- Part IV — How every change is judged
- Part V — Services: relationships that do work
- Part VI — Pipelines
- Part VII — Using it day to day
- Part VIII — Installing and running it
- Part IX — Inside the console
- Part X — Using it from a chat application
- Appendix A — Where each word is explained
- Appendix B — The criteria language on one page
- Appendix C — The guides beside this one
- Appendix D — How every site figure is worked out

Chapters are numbered straight through, so a chapter can be named from anywhere.

---

## Part I — The idea

*For everyone. No technical background needed.*

### 1. In one paragraph
A modern village, campus or building is a web of moving parts. Energy, water, food, waste,
materials, money and the people who use them all change every hour. Most software captures a
snapshot of *now*, and only one of those parts at a time. **VillageOS keeps the whole picture and
its entire history, judges it continuously against the goals you set, and lets the same model that
describes a place be run forward in time by simulation services.** One foundation does the work
usually split across a database of connected records, a store of readings over time, a simulation
tool and a design suite.

### 2. The problem it solves
Four kinds of tool each solve part of the problem, and a project that uses all four spends its time
joining them together.

| Tool | What it keeps | What it loses |
| --- | --- | --- |
| A database of connected records | How things connect | History. It knows what is true now, not what was true last spring |
| A store of readings over time | Readings, by the second | Connections. A reading is a bare number with no building, no system and no goal behind it |
| A simulation platform | How a system behaves | A shared record. The simulated place and the real place are described in two different ways |
| A building design tool | The building as designed | Everything after handover. The model stays in a design file |

VillageOS unites the four on one foundation, so history, connections, judgement and simulation are
the *same* system rather than four integrations to maintain. Two rules make that possible, and
every chapter of this guide comes back to them:

- **Nothing is ever silently overwritten or lost.** Every change is recorded, and every value keeps
  as much history as the model declares for it — all of it unless the model says otherwise — so
  "how did we get here?" has an answer.
- **The platform stays small and general.** The specifics of any domain live in the model and in
  small plug-in services, never in the core. That is why it can grow from one sensor to a whole
  village without the core growing.

### 3. Three ideas, and everything else assembled from them
![A kind, a member, a relationship that does work, and a range that judges](assets/field-guide-three-ideas.svg)

1. **A Thing.** Any entity, from a single sensor to a whole village. A building, a pump, a soil
   probe, a data source, a study, even a *kind* of thing such as "reservoir" — all are Things.
   There are no tables and no classes. A kind is simply a Thing that other Things point to.
2. **A relationship that does work.** A relationship is a named link between two Things:
   *Reservoir-01 feeds Home-4*. The name in the middle is the **predicate**. Most predicates only
   describe structure. Some *do* something: when a home *consumes* from an energy pool, a small
   service is called and works out the consumption. Each behaviour is a separate, swappable service that
   can be written in almost any programming language.
3. **A range that judges.** A target, or a healthy band, that a value should stay inside. The
   instant a value drifts outside it, the platform reacts. It does not matter whether the value
   came from a simulation or from a real meter.

Two predicates are built into the platform: `is`, which says a Thing is a kind of another Thing
and lets it inherit that kind's values and ranges, and `binds`, along which a **role** — a Thing with
a fixed identifier standing for something the platform asks for — reaches the one Thing playing it,
so a reader asks for a role and never for a name. Every other predicate is data in the model, and
any of them can be made to call a service.

### 4. Two kinds of knowledge
The platform records two different sorts of claim, and keeps them apart because they have
different jobs.

| | A Fact | An Observation |
| --- | --- | --- |
| What it is | A statement that holds until it is withdrawn: this Thing exists, this relationship exists, this parcel is 24 hectares | A value sampled at one instant: the reservoir held 2,412 cubic metres at 14:29 |
| Who writes it | People, importers, and services correcting what they know | Sensors, simulations, fetched data |
| How fast it arrives | At human pace | At machine pace, sometimes thousands a second |
| What it can change | Structure and values | Values only. An Observation can never create or remove a Thing |
| How it is kept | Written to disk before the writer is answered, and never lost | Accepted, queued and written in batches; how much is kept is decided per value |

A planner's statement that a parcel is 24 hectares and a weather service's report of 820
millimetres of rain a year are genuinely different sorts of claim. The platform records which is
which, and a page can say where every figure came from.

### 5. Time is built in
Every value and every relationship carries its history, as much of it as the model declares, which
is all of it unless the model says otherwise. You can ask what a reservoir held on any past
afternoon, how a property changed between two dates, or what the whole model looked like at a
given moment. Nothing is overwritten: a new value is laid down beside the old one, and a deletion is
recorded as a deletion rather than an erasure. A restart rebuilds the model from that record, so
the answer to "what was true then" is the same before and after one.

### 6. How one change travels
![How one change travels from the world to everyone who needs to know](assets/field-guide-journey.svg)

Every piece of information follows the same path, whether it is a temperature, a water level, a
figure typed by a planner or a wall in a building model:

1. **The world produces a change** — a meter, a person in the console, a service, an outside data
   source.
2. **The server identifies the caller** and checks that its role allows the change.
3. **The change is written to a record on disk** — for a Fact, before the caller is answered.
4. **The live model is updated.** This is what answers every question about "now".
5. **Derived values are recomputed** — totals and formulas that read what changed.
6. **Every range that reads what changed is judged again**, and anything that starts or stops
   holding changes the Thing's state.
7. **The change is pushed live** to every console, page, command line and service that subscribed.

Part IV walks through steps 5 and 6 in detail, because they are what make the platform *reactive*
rather than a place where data sits.

### 7. One loop, from design to operation
![One loop from design to operation, with the same ranges judging both](assets/field-guide-loop.svg)

The platform is shaped around one loop. Before a place exists, its goals are stated as ranges, a
candidate design is described as a model, simulation services run it forward, and the ranges judge
the result. Once it is built, real readings stream into the same model, the same ranges judge
them, and the design assumptions can be checked against what actually happened. The thing you
simulated and the thing you operate are described in exactly the same way, so what is learned on
one side flows to the other.

### 8. The names, and why they come from a forest
The platform's parts are named for living systems, because each name says what the part does
better than a technical label would.

| Name | What it is | The picture |
| --- | --- | --- |
| **Mycelium** | The server. It holds the models, answers every request, identifies every caller, and starts and supervises the services | The underground network that connects everything |
| **Trellis** | The web console | The lattice that gives growth a shape you can see and climb |
| **Taproot** | The command line | Direct, deep access straight to the ground |
| **Hypha** | The server an assistant in a chat application connects to, to read and change a model | One thread of a mycelium |
| **Hyphae** | The reactive engine inside the server, which carries a change through every range that depends on it | The threads along which signals travel through a mycelium |
| **Rings** | The store of every value over time, in layers: the last minutes in memory, recent months on disk, and the long past in an archive | Growth rings: one layer per period, the oldest at the centre |
| **Metabolism** | The service that simulates consumption and production | What a living thing does with what it takes in |
| **Delta** and **Tributary** | The service that registers outside data sources, and the fetcher that calls one | Channels that bring water in without changing it |
| **Forage** | The service that looks a site up in every source that covers it | Going out to find what the surroundings hold |
| **Phloem** | The orchestrator that runs a pipeline of services drawn on a canvas | The tissue that routes a plant's products from source to sink |
| **Xylem** | The service that takes a building model file and raises it into the model | The tissue that carries water up from the roots |
| **Intake** | The service that takes a description of a piece of land from a member of the public | Kept plain: it is the one service that takes requests from strangers |

A **seed** is the file a model is first planted from. A **fragment** is a partial model added to a
live one. Both words are used throughout this guide.

---

## Part II — What it does for a project

*For decision-makers, investors, planners and consultants.*

### 9. From a piece of land to a living village
Someone owns a piece of land and wonders whether a regenerative village could work on it.
Answering that means knowing where the land is, how big it is, what the site's climate and hazards
are, and whether the land can plausibly feed, water and power the people you would put on it. The
platform answers it in three phases, each of which can be re-run on its own.

![From a piece of land to a living village](assets/field-guide-land.svg)

**Intake.** A planner fills in the intake steps in the console, or a member of the public fills in the
same steps on a public website: the project, a contact, the location, the size and the programme
(how the land divides between homes, growing, restoration, commerce, community and transport), the
parcel boundary drawn on a map, and the hazards the person has seen on the land. The submission becomes Things in the model at once: a Site, a
Parcel with its boundary and a record of how the boundary was obtained, the programme as shares of
the parcel, and a Study that will hold the results. A public submission is accepted only from
somebody who answered a code sent to the email address on it, and waits on a review page for a
planner to reject it or promote it into a project of its own.

**Discovery.** The platform works out which open data sources cover the site — by walking the
places the site sits in, never by matching a country name — and calls each one with the site's
coordinates: rainfall, sunlight, a climate classification, hazard gradings, ten years of hourly
climate history, hourly air quality over as much of those ten years as the provider holds,
thirty-five years of daily rain, and the soil at each depth the
model declares. Every fetched value is recorded as an Observation with its source and the date it
was fetched, so it can never be mistaken for something a person typed. The site's elevation is not
among them: the intake looks it up when the border arrives and writes it as a fact.

**Analysis.** The study inherits the physical assumptions that belong to the technology, such as
what a solar panel delivers per square metre and what one person drinks in a year, and works out
the balances from the site's own figures: how much land each part of the programme takes, how much
energy the site generates against what it consumes, how many days of water it holds in reserve,
how many people its growing land could feed, and how far the rain it captures goes towards each
demand on it. Each balance has a *not assessed* verdict beside its pass and its shortfall, so a site nobody has assessed reads as *not
assessed*, never as *failed*. [Appendix D](#appendix-d--how-every-site-figure-is-worked-out) lists
every figure, how it is worked out and why.

**The dashboard.** A page the model itself publishes shows every figure with where it came from,
how it was worked out, and what would move it. A shortfall names the inputs that would close it:
raise this one, or lower that one.

Everything — the answers, the fetched values, the results and the origin of each — lives in the
model and keeps its history. Adjusting an assumption changes one value, and every balance that
depends on it recomputes on its own, without calling a public data portal again.

### 10. A worked example
Alder Hollow is an invented site, but every rule in the example is the platform's. Its building
model carries the solar arrays and wind turbines; everything the model does not hold is declared as
an assumption, in the open, on the study, where a reader can see it and a planner can change it.

| Input | Where it comes from | Value |
| --- | --- | --- |
| Solar array area | Summed live from the building model's panels | 9,400 m² |
| Sunlight on the panels | Worked out for each hour from the site's radiation, the height of the sun and the tilt of the panels, over the latest complete years | 1,600 kWh per m² a year |
| Panel efficiency × system losses | Two assumptions: what the panel delivers, and what is lost between panel and meter other than to dust | 0.17 × 0.77 |
| Soiling loss | Worked out from the dust that settles on the panels each day, the days between cleanings and the site's dust-event days | 0.04 |
| Wind generation | Summed from the model's turbines at an assumed yield per turbine | 10 turbines × 8 MWh = 80 MWh a year |
| Annual consumption | Stated on the study: an all-electric settlement at 3.5 MWh per resident | 3,150 MWh a year |
| Loss in the electricity network | Assumption | 3% |
| Population | Assumption | 900 |
| Water per person | Assumption: 150 litres a day | 55 m³ a year |
| Emergency water storage | Assumption, sized for the residents | 3,000 m³ |
| Parcel | Site data | 120 hectares, with a programme of six shares summing to 100 |
| Rainfall | Fetched by discovery, recorded with its source and date | 820 mm a year |

What the model works out from those, and how it judges the result:

| Quantity | Working | Result |
| --- | --- | --- |
| Solar generation | 9,400 × 1,600 × (0.17 × 0.77) × (1 − 0.04) ÷ 1,000 | 1,890.0 MWh a year |
| Total generation | solar + wind | 1,970.0 MWh a year |
| Electricity demand | 3,150 × (1 + 0.03) | 3,244.5 MWh a year |
| Share of consumption | 1,970.0 ÷ 3,244.5 | 61%, so **short of the energy target** |
| Daily drinking water | 900 × 55 ÷ 365 | 135.6 m³ a day |
| Days of supply | 3,000 ÷ 135.6 | 22.1 days, so **water resilient** (the target is 14) |
| Rain captured | built area × rainfall | served to each water demand in turn: drinking water first, irrigation from what is left |

The solar and total generation are sums over the hours of a year, which EnergyBalance works out; the
table shows that sum in one line.

What the example shows: **Solar output takes three factors, not one.** Panel
efficiency is measured at the panel under test conditions; the second factor is what is lost
between panel and meter other than to dust; the third is the dust, which depends on the site and on
how often the panels are cleaned, and reads an estimate of the site's dust-event days until its air
quality record counts them. Keeping them
separate makes leaving the losses out a visible omission rather than a plausible number. **The shortfall is a real result about the site as modelled, not a
defect.** Closing it is a design decision: more array area, less assumed consumption, or more firm
generation. The dashboard names those inputs beside the figure, and a planner who changes one sees
every dependent figure move.

### 11. What a project configures without writing code
Almost everything a project differs by is data in its model, not code in the platform. A
consultant configuring a project edits the model and deploys nothing.

| What varies by project | Where it lives | How it is changed |
| --- | --- | --- |
| The kinds of Thing the project has, and what each kind knows | Kind Things, with their properties and defaults | Add or edit a Thing in the seed, or in a running model |
| The physical assumptions the analysis rests on | Properties on shared kinds | Edit one value; every study that inherits it recomputes |
| The goals, and what counts as good | Ranges, each a named condition in a small language | Write a criterion such as `daysOfSupply IS KNOWN AND daysOfSupply >= 14` |
| Figures worked out from other figures | Derived properties declared on a Thing | Declare a reduction over related Things, or a formula over the Thing's own values |
| Which outside sources the project reads | Data-source Things, related to the places they cover | Add a source Thing and relate it to the places it covers |
| The vocabulary a form offers | Things under a kind a role binds: programme categories, hazard types, climate zones | Add a term as a Thing; the form and the services find it through the role |
| The pages people see | Page Things carrying a page description | Author the page as data; the console draws whatever the model publishes |
| Which services run, and what starts them | Connection and Service Things | Declare the service and the relationship that starts it |
| Who may read what | Kinds that are a protected category, and roles on accounts | Make the category a protected category; grant it to the accounts that need it |

The rule behind the table: **Things and relationships, not words.** A value that names a kind is a
Thing, so something can be said about it. A value that names another Thing is a relationship, so it
can be followed, checked, and survives a rename. A plain word is right only for a value nobody will
ever ask a question of, such as a phone number.

### 12. Trust: who can see and do what
- **Every caller is identified.** People sign in with a username and password, or through the
  directory their model names, or hold a key; services hold a signed pass the server issued to
  them. Every pass names the model it may reach.
- **Roles add up.** A viewer reads. An editor also writes values, structure and ranges. An
  administrator also manages accounts, keys and the server. A service writes values, structure and
  ranges within the one model its pass names, but may not create a model, delete or rename a Thing,
  or copy, promote or prune part of a model. A caller key reaches only the connections that declare
  themselves open to one.
- **Some Things are protected.** A model declares the categories only certain accounts may read, such
  as the people who submitted land. A caller without the grant does not see those Things, nor any
  relationship reaching them, and cannot write onto them.
- **Everything is audited.** Every change is a record kept on disk, in order, carrying who made it.
  There is no way to change a value without leaving that record.
- **Personal data can be cleared.** What a person gave about themselves is declared to keep no
  history, so a rejected submission, once its retention period runs, is gone from disk and not
  merely out of reach.
- **Failed sign-ins are slowed down**, per account and per calling address, and nothing is ever
  locked out permanently.

### 13. Licensing, and the two repositories
The platform is two repositories. **VillageOS** is proprietary and holds the server, the storage
layer and the seed tools; a release archive built from it carries everything a consumer needs to
run the platform. **VillageOS-API** is dual-licensed — free under the AGPL for open-source use, and
available under a commercial licence for proprietary use — and holds everything a consumer builds
against: the web console, the command line, the services, and the contract for writing a service
of your own. This guide lives in the public repository.

---

## Part III — The model

*For modellers, consultants and anyone who wants to know what the platform holds and how.*

### 14. Words used in this guide
This guide says *kind* where the platform's code and seeds say *archetype*: a Thing that other
Things `is`. Each word the guide uses is explained in the chapter that first needs it, and
Appendix A says where.

### 15. Things, kinds and inheritance
![A member resolves what it inherits on read; a value of its own is an override](assets/field-guide-inheritance.svg)

A Thing may `is` another Thing, which makes the second a **kind**. A kind declares the properties
every member shares — as defaults — and the ranges every member is judged by. A member holds only
what is its own.

- **Inherited values are live.** A member reads a default straight off its kind at the moment of
  reading; nothing is copied. Change the default on the kind and every member that has not set its
  own value sees the change at once.
- **The first write makes an override.** When a member sets a value for a name it inherits, the
  member keeps that value and the kind is untouched. Every other member still sees the default.
  Deleting the override gives the default back.
- **Chains run as deep as a model likes.** *Reservoir-01 is Reservoir is PhysicalThing* resolves
  through the whole chain, the nearest declaration winning.
- **A kind is never judged by its own ranges.** It declares the ranges its members are judged by,
  and never enters a state itself.
- **A kind declares itself.** Whether a Thing is a kind is a declaration its author makes when the
  Thing is created, because a kind with no members yet has nothing pointing at it to reveal it. Only
  a declared kind can be the far end of an `is`: the server refuses to type a Thing by one that is
  not, whether the write is a single relationship or a fragment, and the validator refuses a seed
  that does it.

A read of a Thing answers its **effective** properties: its own values plus everything it inherits,
own values winning, each tagged with where it came from.

### 16. Relationships and predicates
A relationship joins a subject to a target through a predicate. All three are Things. The same
pair may be joined by several predicates (*Zone-A has Sensor-1* and *Zone-A monitors Sensor-1*),
but the same triple exists only once, a Thing cannot relate to itself, and the reverse of an
existing relationship under the same predicate is refused.

Predicates are of two sorts:

| Sort | What it does | Examples |
| --- | --- | --- |
| **Structural** | Describes how things are arranged. The platform reads it, pages draw it, ranges can follow it, and nothing else happens | `contains`, `has`, `feeds`, `powers`, `isIn` |
| **Handled** | Names a connection along `notifies`, the predicate the `NotifiedConnection` role binds. Creating a relationship through it calls that connection's service with the subject and the target | `consumes`, `produces`, `runs` |

Two predicates have behaviour built into the server: `is`, whose behaviour is inheritance, and
`binds`, along which a role Thing reaches the one Thing playing that role. Every other behaviour is a
service (Part V). This is how the platform grows: a new capability ships as a service, a
connection bound to it, and a predicate that names the connection, and the server does not change. A
predicate that names no connection calls nothing, even when it is a connection itself.

A model says which of its predicates mean *containment* — one Thing physically inside another — by
binding them to the `containment` role. Every read that narrows to "what is within this building"
follows the predicates that role binds, so a model with its own nesting vocabulary works without
telling anyone its predicate names.

### 17. Properties: type, write kind and retention
Every property has a **type** — text, a whole number, a number with a fraction, a yes-or-no, an
instant, an identifier, a shape on the map, or building geometry — and a value it holds only if
the type can hold it. A property may be **declared without a value**: the name is known, the type
is fixed, and a service may fill it in later. That is how an analysis says "this output exists and
nothing has computed it yet", which is a different answer from zero.

Two more settings belong to a property:

| Setting | Choices | Meaning |
| --- | --- | --- |
| **Write kind** | both, Facts only, Observations only | Which of the two kinds of write it accepts. A planner's stated area takes Facts only; a fetched climate zone takes Observations only, so nobody can type one in |
| **Retention** | full history; a ring buffer, holding the last so-many readings in memory and keeping every one on disk; sampled by observations, keeping one reading in so-many; sampled by time, keeping the newest reading in each slot of so-many seconds; or the current value only | How much history it keeps, and therefore how far back a question about the past can reach |

Full history is the default. A property keeping only its current value is a deliberate choice —
the contact details on a submission are declared that way, so clearing the submission clears
them.

Property names are letters, digits and underscores, because the criteria language reads anything
else as structure.

### 18. Roles: how the platform finds what it needs without names
A **role Thing** stands for something a reader asks for — the kind every service `is`, the kind every
connection `is`, the predicate a state connection watches through, the kind that holds programme
categories, the page kind, and so on — and reaches the one Thing playing it along `binds`. Its
identifier is derived from its word, so every model declares the same role. The platform, the
console and the services all find a Thing through the role that binds it and never by its name — so
a model may call its Things whatever suits it, and a project adds a term of its own by adding a Thing
under the bound kind and deploying nothing.

A role binds one Thing. A lookup by name never answers a role, so a role named like the Thing it
binds leaves that name answering the Thing. Properties whose names begin with two underscores, called marks, belong
to the platform, and no reader finds a Thing by one. A seed that declares a role or kind and still
carries the mark that role or kind stands in for is refused, and the refusal names the role or kind.
A mark meant to protect a Thing is refused in every seed, because a seed relying on it would load
protecting nothing.

### 19. Seeds, templates and fragments
A **seed** is a text file (in the JSON format, a plain-text way of writing structured data)
describing one whole model: its Things with their properties, ranges and derived values, and the
relationships between them. The server plants a model from it **once**. From then on the model
lives in its own record on disk and is rebuilt from that on every restart; the seed is an initial
import, not a settings file that is re-read. A later version of the seed can be merged into the
running model on request, which adds only what the model never held and changes nothing it holds. A
model can be exported back to a seed at any time, and that export is a complete snapshot that can be
planted elsewhere.

The smallest complete seed the platform ships has the `is` and `binds` predicates, the role Things a
page asks for, a display-settings Thing, one kind and one member of it. The shape of a Thing, with
the parts a modeller meets most:

```json
{
  "Id": "b1a73a00-88ab-50ca-b3ad-f0cda8a6da80",
  "Name": "Reservoir-01",
  "Properties": {
    "capacityM3": { "typeInfo": "vos.Decimal", "value": 3000 },
    "quantity":   { "typeInfo": "vos.Decimal", "value": 2412, "writeKind": "ObservationOnly", "mode": "RingBuffer", "ringBufferSize": 500 }
  },
  "OwnRanges": {
    "LowWater": { "Name": "LowWater", "Criteria": "quantity < capacityM3 * 0.2" }
  }
}
```

Every value is written with its type beside it. A relationship names its three Things by
identifier. A kind is declared with `"IsArchetype": true`, and its derived values are declared
under `DerivedProperties` (chapter 25 shows one). Every seed carries the `is` predicate and binds a
display settings Thing through which the model says how it should be displayed: the Thing the
`DisplaySettings` role binds, whatever it is called. The console finds it through that binding.

A **template** is a seed the server creates new models from — one per project, for instance —
rather than loading as a model of its own. A **fragment** is a partial model applied to a live one:
it creates what is missing, updates what exists, never deletes, and is applied whole or not at all,
so posting the same fragment twice leaves one result. Fragments are how a submission enters the
model, how a building-model import lands, and how a service writes structure back.

A **validator** ships beside the seed tools. It reads a seed with the server's own reader, without
starting the server, and reports every problem in one pass: a value the type cannot hold, a
criterion that reads a property nothing can supply, a page that names something the model does not
hold, a missing required predicate. Every generator ends by running it.

### 20. Pages the model publishes
A dashboard is a page the model publishes as data — a Thing carrying a page description — and the
console draws it without knowing what it is about. Every word on the page is the model's; the
widgets are the console's. A page can show:

| On the page | What it means |
| --- | --- |
| A large figure with a unit | A value read off one Thing, a count of Things in a state, or a total over many; a small line under it is its recent history |
| A sentence such as "Energy generation covers 65% of consumption, short of the 100% target" | A **verdict**: the states a balance can hold, read as a sentence, with the target taken from the range itself rather than typed into the page |
| A footnote saying *stated by the submitter*, *fetched from a source on a date*, *the platform's assumption*, or *unrecorded* | The **origin** of a figure, read from how the property is declared, never guessed from its name |
| A figure that opens to show a formula and each input's value | The **working**: how the figure was reached, read from the declaration the model holds |
| "Raise the array area" or "lower the assumed consumption" beside a shortfall | **The inputs that would move the figure**, and in which direction, worked out from the same formula |
| A table, a leaderboard, bars against a band, a funnel, a timeline, a chart over a calendar | The other widget kinds; each row can open the Thing behind it |

A page authored wrong is never blank: a binding that names something the model does not hold draws
a dash where the figure would be, and the validator refuses the seed before it ships when it can. A
figure the model does not hold is a dash too, never a nought: a row of a leaderboard that lacks a figure
its score is made of has no score and stands last. A page
carries its own translations, so it reads in the reader's language.

---

## Part IV — How every change is judged

*For anyone who wants to understand the engine at the centre of the platform. This is the part to
read slowly.*

### 21. The two engines, in one sentence each
Inside the server two engines watch every model. The **derived-value engine** keeps every total and
formula current. The **range engine** keeps every state current. They run in a fixed order on every
change — derived values first, then ranges — so a judgement is always made on settled figures.

### 22. The journey of one change, in order
![What happens to one committed change, in order](assets/field-guide-evaluation.svg)

**A change is committed.** A Fact — a person editing a value, a service writing a result, a
relationship created or removed — is written to a record on disk and then reacted to at once,
inside the same request, because a Fact can change which values depend on which.
Observations arrive faster than anything should react to, so they are gathered: the engine collects
every Thing-and-property that received a reading and reacts once every fifty
milliseconds or so. The current value is written first, newest by observed time, so a late sample updates
history without overwriting a newer reading; the reaction reads it strictly afterwards.

**Step 0: derived values.** Every total and formula the change feeds is recomputed — each after the
ones it reads, so a chain of any depth settles in one pass — until none moves. Only then are ranges
judged. The reason matters: a range that reads both a value and a total derived from it sees the
total the change *leaves*, never the one it is about to move, so a Thing enters a state once
rather than entering on the old total and leaving on the new. The recompute runs inside the commit
that changes the model, before anyone else can read it, so a read, a later write or a listener told
of the commit never sees the change without its derived values.

**Step 1: states.** The engine looks up every range that reads what changed — on the Thing itself,
and on any Thing whose range reaches this one across a relationship — and evaluates each. A range
that starts or stops holding changes its Thing's **state**. A state is not stored; it is the set of
ranges that currently hold, kept in an index so "who is in this state?" is answered at once. Since
a range may read another Thing's state, a state change can flip further ranges, so the engine
re-evaluates every dependent range until nothing changes any more. A range judged more than ten
times in one pass reads states that never settle, and the pass stops with a warning naming it. Once
the pass settles, each range's change is announced once, so a state entered and left inside one pass
starts no work and is not recorded; a model can ask for every transition instead.

**Step 2: bindings.** Once states are settled, the engine evaluates each range's **bindings** —
bounds a value should stay inside, with an optional guard saying when the bounds apply — and reports
**deviations**: how far the actual value sits from what was expected. Guards may read states but
never produce them, which is what keeps the two steps from feeding each other.

**Everyone is told.** Every state that changed is recorded in the Thing's state history where its range keeps one, published
on the live stream, and — where a connection watches that state — its service is called (chapter
28).

### 23. Ranges: a named condition
A range is a named condition over a Thing's (or a relationship's) values, written in the criteria
language of the next chapter:

```text
LowWater        quantity IS KNOWN AND quantity < capacityM3 * 0.2
NotMeasured     quantity IS UNKNOWN
```

A range describes; it does not restrict. It never refuses a value; it describes what is true — "this
reservoir is low", "this study is water resilient" — and the platform reacts to the description.
Violations produce deviations, never errors.

Three habits make ranges trustworthy:

- **Name every case.** A value nothing has written is *unknown*, and a range over it answers false
  rather than raising an error. A companion range naming the unknown case is what keeps "not
  measured" from reading as "healthy", and a third range for the middle case is what keeps a judged
  Thing from holding no state at all. Every balance in the site analysis has exactly three: the
  guarded verdict, the shortfall, and the unassessed case.
- **Put the range on the kind.** A range declared on a kind judges every member and never the kind
  itself. Declare `normal_pressure` once on the `Pump` kind and every pump is judged by it; add a
  pump and it is judged the moment it exists.
- **Read across relationships.** A range on a pump may read the reservoir it draws from:
  `[drawsFrom].quantity > 0`. The engine keeps that wiring current: when a relationship along the
  path is added or removed, the ranges that read through it are re-evaluated.

![The dependency graph: values feed ranges, ranges produce states, states feed other ranges](assets/field-guide-dependency.svg)

The engine keeps this wiring as a graph: which ranges read each value, which states each range
produces, and which ranges read those states, on this Thing and across relationships. That is what
lets one write re-judge exactly the ranges it touches and nothing else, however large the model.

A range may also carry an **evaluation interval** in seconds, so a criterion that reads the clock is
re-judged on a timer, and **bindings** for deviation reporting (chapter 27).

### 24. The criteria language
![A criterion taken apart, part by part](assets/field-guide-criterion.svg)

The criteria language is the one small language the platform reads everywhere a condition or a
formula is needed: in ranges, in the guards on bindings, in the conditions that narrow a total, and
in derived formulas. It is written by people and stored as data, so it is kept deliberately small.

**Values.** A property of this Thing by its name (`quantity`); a number (`14`, `0.2`, with a dot
for the decimal point on every machine); text in quotes (`'Running'`); `true` and `false`.

**Comparison.** `=`, `!=`, `<`, `<=`, `>`, `>=`. Numbers compare as numbers; text compares
exactly. `IN ('open', 'held')` tests membership; `MATCHES '^Sensor.*'` tests a text pattern.

**Known or unknown.** `daysOfSupply IS KNOWN` asks whether the value exists at all — a computed
zero is known; a declared-but-unwritten property, a missing property, and a total that could not be
computed are unknown. This is the only way a criterion tells "nothing has answered" from "the
answer is no", and the reason every verdict has an unassessed companion.

**Arithmetic.** `+`, `-`, `*`, `/` and parentheses, between any two values a criterion can read —
so a threshold stored in days can be judged against a clock counting seconds:
`elapsed(lastInspected) > daysBetweenInspections * 86400`.

**Functions of figures.** `min(a, b)` is the smaller of two figures and `max(a, b)` the
larger, each unknown when either one is. Together they hold a figure between a lowest and a highest
value: `min(max(x, lowest), highest)`. `min` or `max` followed by a path is still the total over
related Things. `exp(x)` is e raised to a figure, unknown when the figure is unknown or when the
answer is too large for the platform's numbers. `onlyIf(condition, figure)` is the figure where its
condition holds and unknown where it fails. The condition is comparisons joined by `AND`, `OR` and
`NOT`. Unlike a range's criteria, an unknown figure anywhere in the condition makes the answer
unknown: a range reads `NOT (a >= 1)` as holding while `a` is unknown, and `onlyIf` reads it as
unknown. `DISTANCE(latitude, longitude, latitude, longitude)` is the distance in kilometres between
two points, measured by the model's area method: on the Mean sphere by the great-circle formula at
6,371.0088 km, and on the WGS84 ellipsoid by Vincenty's formula, which agrees with Karney's to a
tenth of a millimetre and reads unknown for two points almost opposite each other. It is unknown
when a coordinate is, or when the method cannot be read, and a change of the Parcel archetype's
`measuresAreaWith` measures every such figure again. The seed validator refuses it in a range's
criteria and in a reduction's condition, since neither is judged again when the method changes.
`firstKnown(a, b, …)` is the first figure, in the order written, that has a number to give:
one that is unknown, a text, or a path reaching several Things is passed over, and zero is an answer.
It is how a figure with more than one source is written —
`firstKnown(measuredPopulation, plannedPopulation)` counts the people the building model's spaces are
for once it states them, and reads the planned population until then.

**Logic.** `AND`, `OR`, `NOT`, and parentheses.

**Across relationships.** `[feeds].quantity` follows the `feeds` relationship and reads the far
Thing's `quantity`. A kind after a step narrows what is reached: `[feeds.Reservoir]`. Steps chain:
`[<-contains.Site.contains]` — the arrow `<-` follows a predicate backwards. A path may reach
several Things, and a **quantifier** says how to judge them: `ANY` (the default), `ALL`, `NONE`.
Over an empty set `ANY` is false and `ALL` and `NONE` are true — unless the path names a
predicate or a kind the model does not hold at all, in which case every quantifier answers false
and the evaluation names what it could not find, because a criterion should not certify that
things are well when it could not look. A quantifier applies to a comparison, `IN` and `MATCHES`
alike, judging each Thing the path reaches, and a Thing without the value is left out; under `ALL`
or `NONE`, `IS KNOWN` and `IS UNKNOWN` ask each Thing too, so `ALL [connected_to].status IS KNOWN`
holds when every connection holds a status. A quantified test reads every member each time it is
judged; over a large set, a count the model keeps up to date is cheaper (chapter 25).

**States.** `self.state HAS 'Overheating'`, `[powered_by].state HAS 'Running'`,
`ANY [connected_to].state NOT HAS 'Healthy'`.

**Totals over related Things.** `SUM [feeds.Reservoir].quantity > 5000`, and likewise `MIN`,
`MAX`, `AVG`, `COUNT`. A total in a criterion answers **zero over an empty set**, every one of
them, so a range that must not pass on nothing tests the members:
`COUNT [has.Parcel] >= 1 AND SUM [has.Parcel].area <= 100`.

**A trailing window.** `SUM [feeds].volume OVER flowed_at LAST 3600 < 100` narrows a total to the
members whose event instant falls in the last hour. The window slides with the clock, so a range
using one is re-judged on the timer as well as on a write.

**The clock.** `elapsed(x)` is the seconds since the instant `x`; `Now()` is the current instant.
Both read the **model clock** (chapter 29).

A criterion has one answer: it holds, or it does not. Anything that is not two comparable values —
text against a number, a missing value — makes the comparison false rather than raising, because a
criterion is judged while a model is loading and one bad value must not stop the pass. The
validator refuses a criterion whose property nothing in the model can supply, so a range that
would answer false forever never ships.

A few recipes:

```text
# Three states over one property
nominal    temp >= 50 AND temp <= 100
overheat   temp > 100
critical   temp > 150

# A hub judged by what it connects to
all_connected_healthy   ALL [connected_to].status = 'ok'
any_connection_failed   ANY [connected_to].state HAS 'failed'
isolated                NONE [connected_to].status = 'ok'

# A guarded verdict and its two companions
EnergyNetPositive     percentOfConsumption IS KNOWN AND percentOfConsumption >= 100
EnergyShortOfTarget   percentOfConsumption IS KNOWN AND percentOfConsumption < 100
EnergyNotAssessed     percentOfConsumption IS UNKNOWN

# Recent behaviour
flow_stopped   SUM [feeds].volume OVER flowed_at LAST 3600 < 100
```

Appendix B has the language on one page.

### 25. Derived values: totals and formulas
![A derived value is worked out from related Things, then judged by ranges](assets/field-guide-derived.svg)

A property may be declared as **worked out** rather than written, in one of two forms:

- **A total over related Things** — a *reduction*: the sum, minimum, maximum, average, count or
  distinct set of one property across the Things a path reaches. `Sum` of `quantity` over every
  Thing that `is Reservoir` is the water a site holds.
- **A formula** over what the owner itself can reach: `storedM3 / dailyDemandM3`. A formula may
  begin with a total, and may sum up a property's history by calendar — the frost days a year, from ten years of
  hourly temperature readings — in the same steps the questions about time offer (chapter 30).

A derived value reads like any other property — on a page, in a criterion, from the command line
— and refuses every write, because the platform will only compute it again. It is computed when
the model loads and again whenever a term moves: a member's property changes, a relationship along
its path is added or removed, or a formula term is edited.

The rules a modeller relies on:

| Rule | What it means |
| --- | --- |
| **A total over nothing is zero — unless told otherwise** | `Sum` and `Count` over an empty set are zero; `Min`, `Max` and `Average` are unknown, because there is no smallest of nothing. A definition may *require members*, in which case an empty set answers unknown rather than zero, for a model where "none" and "nobody has said" differ |
| **A member that cannot contribute** | A missing value, text where a number belongs, an ambiguous name. The model's policy decides: **withhold** the whole total (the default, because a partial total is a wrong answer presented as a right one), or **skip** the member and total the rest. Withholding one value never stops the pass |
| **A formula with no answer is unknown, never zero** | A term nothing has written, a division by zero, a path reaching several Things, a name the Thing inherits from two kinds — each leaves the figure unknown, which is the one place a formula behaves differently as a value than as a comparison. `firstKnown` is how a figure falls back to a second source instead. A name inherited from two kinds is also logged, naming both kinds: give the Thing its own value, or rename the property on all but one kind |
| **A condition narrows the members** | A total may carry a criterion each member must satisfy; one that fails it is not a member. This is how the built footprint sums only the programme categories of the built kind: `[categorizedAs] IS BuiltFootprintCategory` |
| **Who computes** | The declaring Thing computes one value, or every member computes its own (*per instance*). A formula declared on a kind almost always wants per instance, since the terms it reads sit on the members. The exception is a formula reading only totals over the kind's own members: the kind computes that once |
| **Chains settle in one pass** | A round visits a definition after the ones it reads, so a chain of any depth settles at once. Only a graph that feeds itself repeats, up to a limit the model declares, and reaching the limit is logged naming every definition still moving |
| **The derived value comes first** | On every change, derived values are recomputed before the ranges that read the raw change are judged (chapter 22) |
| **A count can stand in for a quantifier** | With `keepWalksUpToDate` on the model's settings Thing, a `Count` over one step whose condition reads only the member's own properties is kept up to date as members change, so `lowSprings > 0` can replace `ANY [<-feeds.Spring].level < 1` and `lowSprings = springsReporting` can replace `ALL …`, where `lowSprings` counts the springs with `level < 1` and `springsReporting` those whose level is known |

Every derived definition also declares what it **reads**, and which way its result **rises and
falls** with each input. That is what lets a page show a figure's working and the inputs that would move it without
a second calculator in the page.

### 26. Inheritance and evaluation
Ranges follow the `is` chain the way values do. When *Dog is Mammal is Animal*, a dog is judged by
its own ranges, Mammal's and Animal's, the nearest definition of a name winning. Adding or removing
an `is` relationship, or adding or removing a range on a kind, re-synchronises every member. A kind
never enters the states it defines.

When a **kind's property changes**, every member that inherits it and has not set its own value is
re-judged — recursing down the chain — so correcting one assumption on a shared kind re-judges
every study at once. No value is copied; only the re-judgement is triggered.

Ranges on **relationships** read the relationship's own properties and states only. Relationships
do not inherit.

### 27. Bindings, guards and deviations
A range may say not only *whether* a Thing is in a state but *how far* a value sits from where it
should be. A **binding** names a property and its **bounds** — numeric limits, a set of allowed
words, a text pattern, a comparison with a value reached along a path, or a quantified judgement
over related Things — and an optional **guard**, a criterion that says when the bounds apply. Two
bindings on one range give different bounds by operating mode: temperature in 80–120 while the
motor runs fast, 60–100 while it runs slow. A **deviation** reports the bounds, the actual value,
how far off it is and how severe that is, once the state has settled.

### 28. When a state starts work
![A Thing entering a state starts a service, and leaving the completion state proves the work done](assets/field-guide-state-call.svg)

A **state connection** is a connection whose trigger is a state: it watches a range, and for every
Thing entering that range the connection's service is called. Bound to the pipeline orchestrator,
the state starts the pipeline drawn from it rather than one service (chapter 42). Nothing calls the
service by hand; what started a run is a fact in the model afterwards.

- **The service call survives a restart.** Entering the state writes a **call record** — a relationship
  from the Thing to the connection — before the service is called. The record carries how the
  call is going: Pending, Sent, Received (the service has it), Completed, Failed, Refused (the
  service said the request itself was wrong) or Blocked (the connection's limits stopped it). A
  record is sent once at a time, a failed one is called again, and a refused one
  is not. A server restart brings every record back as it stood: a finished, refused or held one is
  not sent again, one sent before the restart is given its window from that attempt, and one never
  sent is sent at once.
- **When a call is finished is a choice the model makes.** The connection, or the service it has, or
  that service's kind, relates along `completesWhen` to one of these Things: *when the service
  answers*; *when the Thing reaches its done state*, the **completion range** the connection names,
  which the service's own last write usually causes; or *when the service reports it has finished*,
  for work that outlives the call, which the service reports as received, completed or failed. With no
  choice, a connection naming a done range finishes on the done state, and any other when the service
  answers. A connection also says how long a sent call may take, `done_within`. A pipeline a state
  starts finishes on the orchestrator's report, when its run ends; discovery is one: a site entering
  *awaiting discovery* starts the discovery drawing, and the call closes when that run ends.
- **Calling again is bounded.** When a call is finished and the Thing is still in the range, the
  connection is called again, at least `doesNotCallAgainForSeconds` after the last call finished, until
  a run of calls has lasted `callsAgainForNoLongerThanSeconds` or made `callsAgainAtMost` calls again;
  the next call is then Blocked, with the reason, until a person retries it or deletes its record.
  `callsAgainWhileItsThingStaysIn` false turns calling again off. Each is set on the connection, the
  service it has, or that service's kind, and the platform's own values apply where none is set.
- **Several connections may watch one state**; the first by identifier is called and the rest
  are named on the record, so a service that watched and was not called is visible. A more specific
  kind's connection overrides its parent's.

A service that needs to be told once, about one particular Thing reaching one particular state,
writes a **watch**: a Thing of its own that relates to the subject along the predicate the
`AwaitedThing` role binds and to the range along the one the `StateWatch` role binds. When the subject
enters the range, the platform calls once the connection the watching Thing or its archetype names
along `notifies`, with the watching Thing as the call's `targetId`. The record stays until the wait
ends — either relationship retracted, or the watching Thing deleted — and goes with it.

### 29. The clock
Everything that judges time reads the **model clock**: `elapsed()` and `Now()` in a criterion, the
timer that re-judges ranges carrying an interval, trailing windows, and every temporal question.
Left alone the model clock is the wall clock. An administrator may **anchor** it to a start instant
and a rate, so a year of a simulation can run in an afternoon and every range judges the
simulated time. Credentials, health checks and cooldowns keep reading the real clock, so anchoring
a run cannot expire a sign-in or make a service look dead.

A range that reads the clock is re-judged on the scheduler's tick at the interval it declares. The
tick visits only the Things that carry such a range, so a model's size does not set what a tick
costs.

### 30. What you can ask afterwards
| Question | Where the answer comes from |
| --- | --- |
| What is true now: a value, a relationship, who is in state S | The live model, at once |
| What was true at instant T; how did X change between T1 and T2 | Rings, the store of every value over time, reading only the layers that hold the span asked for |
| The model, or one Thing, as it stood at T | The live model's recent versions, and Rings for a value memory has let go of; a Thing not yet created, or already deleted, at T is answered as absent. One Thing asked about by itself is also read back after the server has let go of it entirely, from the record of its lifetime kept on disk |
| Which states a Thing held, and when; how long it spent in one | The state records the platform keeps for each range that keeps state history, with the ranges that keep none named |
| How much happened per slice of time across a kind: litres pumped per quarter hour over the last eight hours | A total for each slice of time over the live model's members and the instant each carries |
| What one property's readings come to by calendar: the monthly mean of the daily high, the frost days a year, the share of hours inside a comfort band | A total over the property's kept readings, worked out in steps — by day, then by month, then across the years |

A value memory no longer holds for the instant asked for is read from Rings, and is left out of the
answer only when Rings holds nothing for it either — never answered with what it holds now. An absent property means *no value can be known for that
instant*; a property that genuinely held nothing reports nothing. The two are different answers.

### 31. Where every value comes to rest
![Three ways a value arrives, one record on disk, and where each comes to rest](assets/field-guide-lanes.svg)

Every change is a record kept on disk, in order; nothing is kept only in memory. A Fact is written and
synced to disk before the writer is answered, then applied to the live model and reacted to at
once. An Observation is queued and the writer answered in microseconds; a background worker writes
the queue in batches and applies each batch. Bulk history — a one-time backfill of past readings
for Things that already exist — is written straight into the history as files that are never changed afterwards.

**Rings** holds every value over time in layers: the most recent slices of time in memory, files
on local disk for recent weeks and months, never changed once written, and, when a deployment turns it on, an
archive for the long past. A reading moves outwards through the layers as it ages, and a question about the past reads only the
layers whose span it touches. A Fact-path change to a property that keeps history is copied into
the same store, tagged with the path it came from, so one history read spans both kinds of write.

A **checkpoint** of the model's structure is taken every so often, so a restart loads the newest
checkpoint and applies again only the changes recorded after it. Older parts of the record are deleted once a
kept checkpoint covers them and their readings have reached the on-disk layer.

---

## Part V — Services: relationships that do work

*For engineers, and for anyone who wants to know what a "service" is here.*

### 32. What a service is
A service is a separate program that the server launches, calls and supervises. The contract
between them is deliberately small — plain web requests, plus one signed pass — so a service can be
written in any language with a web server and a mainstream cryptography library. Reference
services ship in C#, Go, Node, Python and Rust; each is an echo service that acknowledges what it
was sent and reflects it back, ready to have its one function replaced.

![The life of a service: launched, registered, called, checked, stopped](assets/field-guide-lifecycle.svg)

A service must answer three routes: **handle** (do the work), **health** (say it is alive, quickly,
with no dependencies) and **shutdown** (finish what it is doing and stop). The server launches it with its port and
the server's own address on the command line, and hands it its two credentials privately, through
settings only that process can read — never on the command line, which every program on the host
can read.

**Identity runs both ways.** The server signs every call to a service with a short-lived pass that
names the model the call is about; the service checks the signature against the server's public
key, so nobody can imitate the server. A service calls the server back with that same pass, so a
service shared between several projects always writes into the project the call was about. A
service the server launches is handed a pass for a day and swaps it for a fresh one before it runs
out. One process can serve several models: the server hands it a pass for each model holding it, and
it keeps each model's background work under that model's pass. A service the server does not launch holds a key confined to one model instead, never both.

**A relationship may be delivered more than once.** When the server cannot confirm a service finished, it sends the
relationship again, and a service that reconnects after a break is sent what it missed. Every
delivery of one relationship carries the same relationship identifier, so a service does the work
once per identifier and answers "done" to a repeat.

**A fragment is applied whole before any service sees it.** When the relationship that starts a
service arrives inside a fragment, the service is called only after every Thing, relationship and
value in the batch is readable and every derived value has been recomputed.

### 33. Three ways a service is started
![How the model says which program a relationship starts](assets/field-guide-connection.svg)

A **connection** is a Thing that routes to a service. It `is` the kind the `Connection` role binds,
`has` a service Thing, and reaches its **trigger** through a relationship. The service Thing `is` a
shared **prototype** — one program with its shared settings — which `is` the kind the `Service` role
binds. Each concrete service overrides only what differs: its port, its arguments, whether it
starts automatically.

| Trigger | What starts the service | What it is sent |
| --- | --- | --- |
| **graph** | Creating a relationship whose predicate names the connection along `notifies` | The relationship's identifier, the subject and target, both names, and the relationship's own values, so the service need not call back for its first look |
| **http** | A request to the server naming the connection's routing label | The request body, forwarded as it is, under a pass that also names the caller; the reply returned to the caller directly |
| **state** | A Thing entering the range the connection watches | The Thing as subject (chapter 28) |

A connection marked to **start automatically** is launched when the model loads and called for
every relationship already through it, so a simulation resumes on every start. Otherwise a service
is launched the first time something needs it.

The server probes a service's port before launching: a healthy answer means it is already running;
a refused connection means nothing is bound and it is launched; a timeout means something holds
the port but will not answer, and it is left alone rather than duplicated. A service that fails to
start three times waits out a cooldown. Every launched service runs under a memory ceiling, so one
that allocates without end fails on its own rather than taking the host down. Health is checked
every fifteen seconds; a service the model declares is shown as stopped rather than removed, while
a service that announced itself from outside is removed after three consecutive failures. Such a
service checks every `--registrationCheckSeconds`, 60 by default, that the server still holds its
registration, and registers again when the server answers that it holds none, as it does after a
restart or that removal. A check that gets no answer changes nothing, and the next one still runs.

### 34. Reading live data: subscriptions
A service that needs live model data does not poll. It opens a **subscription** with a
**selector** saying which slice of the model it wants — everything; particular Things by
identifier or name; every Thing of a kind, found by name, by mark or by the role that binds the
kind; the one Thing a role binds, which is how the console asks for its pages and its display
settings; the neighbours of those along a predicate; and which relationships should travel with
them. Walks along predicates are followed in the order the selector gives them, each from every Thing
reached so far; a walk listed before the one that reaches its starting Thing finds nothing from it.
The answer is a **snapshot** of that
slice, stamped with the sequence number it was taken at, and from then on a **stream** carries
every change to those Things and no others: created, deleted, a property changed, a relationship
added, a Thing entering the slice because it was later typed into a watched kind. A subscriber that
will read the slice another way declines the snapshot and is answered with the sequence number
alone.

**One read, or a subscription.** Choose by whether the service follows the slice after it has read
it. A service that needs the model once — to answer a call, to check a registration, to plan one run —
asks for a **single read** with the selector. It is answered the same snapshot a subscription would
be, the server registers nothing, and there is nothing to close afterwards. A service that keeps
working from the slice as it changes opens a **subscription**, follows its stream, and closes it when
it stops. The server checks every open subscription on every write until it is closed, so a
subscription opened only to be read once costs every writer until someone closes it.

A call about one catchment needs the catchment and the flow meters that measure it, once:

    var read = await subscriptions.ReadSnapshotAsync(new SubscriptionSelector
    {
        Ids = [catchmentId],
        Traverse = [new TraverseRule { Predicate = "measures", Direction = "incoming", Depth = 1 }],
    });
    Answer(read.Snapshot);

A service that recalculates each catchment's capacity whenever a flow meter's rated flow changes
follows the flow meters:

    var subscribed = await subscriptions.SubscribeAsync(new SubscriptionSelector { Types = ["FlowMeter"] });
    Hold(subscribed.Snapshot);
    await foreach (var change in subscriptions.StreamAsync(subscribed.SubscriptionId, subscribed.Watermark, stopping))
        Recalculate(change);
    await subscriptions.UnsubscribeAsync(subscribed.SubscriptionId);

**Name a role rather than a predicate when the model decides what a rule means.** A rule that names
`feeds` keeps reading `feeds` after the model starts using `drains` for the same idea; a rule that
names the role standing for the idea keeps up without being changed, because the service is sent what
now matches when the model rebinds the role, and what it reached through the old binding stays. A
rule by role names the role Thing's identifier:

    new RelationshipRule { PredicateRole = inflowRoleId, Direction = "incoming" }

Name the predicate itself only when the service means that one predicate whatever the model calls the
idea.

Every change on the stream carries the sequence number it was committed at, so a client that
drops its connection resumes from the last sequence it applied and misses nothing. When the platform
no longer keeps the changes after that position, the shared client closes the subscription and ends
the stream, and a follower opens a new subscription and recomputes once. A derived
value's change is not in the commit log, so every stream that opens is first sent the current value of each
covered derived value that changed since the position it opens from. The membership of a live subscription can be
widened or narrowed without reconnecting.

A snapshot carries every relationship touching what it selects, so a service that needs only a
Thing's own outgoing relationships names them, and a service handed a subject asks for that subject
rather than its whole kind. Neither mistake shows on a small model.

### 35. Writing back
| Kind | When | What happens |
| --- | --- | --- |
| **Fact** | A structural truth that must survive a restart: a status, a configuration, a corrected value, a computed verdict | Written to disk before the reply; every range that reads it is judged at once |
| **Observation** | One sampled reading, or a batch of readings across one Thing's properties | Queued and batched; the reading's own observed time is kept, so late and out-of-order samples land in their right place |
| **Bulk history** | A one-time load of past readings whose Things already exist and whose readings all carry an observed time | Written straight into the history as files that are never changed afterwards |
| **A fragment** | Structure: Things, their relationships including `is`, and their initial values, in one call | Created or updated as one batch, whole or not at all; the server resolves inheritance so a value for an inherited name lands as an override |

A property's write kind decides what it accepts; a value its type cannot hold is refused naming the
property; a derived property refuses every write.

### 36. The services that ship
| Service | Started by | What it does |
| --- | --- | --- |
| **Metabolism** | graph: `consumes`, `produces` | One program, two modes. For each relationship it runs a loop that takes from, or adds to, a numeric property on the target at the relationship's rate, and reconfigures itself live when the relationship's values change (chapter 37) |
| **Delta** | http | Checks every registration against the catalogue of data-source templates the model holds, and writes it (chapter 38) |
| **Tributary** | http, and a pipeline node | Fetches a registered source with its resolved settings, reshapes the reply, and writes the readings onto the Thing the call was about: as Observations, except that a history source's timed readings go to bulk history until the Thing's history is judged. As a pipeline step it fetches, or asks for a Thing's history to be judged (chapter 38) |
| **Forage** | a pipeline node | Discovery's steps: finds every source covering a site, plans each source's calls, records what they came to, resolves each fetched word to the Thing it names, and marks the site discovered (chapter 39) |
| **EnergyBalance** | a pipeline node | Balances a site study's electricity hour by hour over its site's climate, sizes its panels, turbines, battery and the network of its homes, and writes the figures on the study and its elements |
| **WaterReserve** | a pipeline node | Two steps: reserve figures for a pipeline run, and the years rain needs to fill a site study's reservoirs, with and without imported water, from the site's daily rain record |
| **Phyllotaxis** | a pipeline node | Works out where the village core, the reservoirs and the wind turbines of a site study can stand on its ground, draws the blocks, streets, homes, services and parks round the core, and says why something has no place |
| **Watershed** | a pipeline node | Two steps: the ground of a site, from its heights to where the rain of a storm runs, and the storage the storm water basin of a drawn village needs |
| **Ecotone** | a pipeline node | Checks the drawn village: ways for fire engines, fire water and hydrants, the sewer, the sensor network, the sky seen from the streets and the wildfire ring |
| **Transect** | a pipeline node | Measures a parcel's border again with the area method the model configures, and records the method |
| **ModelBridge** | a pipeline node | Reads a Thing's property into a pipeline, or writes a pipeline value onto one (chapter 44) |
| **Phloem** | http | The pipeline orchestrator (Part VI) |
| **Xylem** | http | Accepts a building-model upload, runs the importer, and applies the result to the model |
| **Intake** | its own address | Takes a public submission, composes it into the model as one fragment, sends the verification code, keeps shared files, answers a submitter's findings page, and writes the changes a submitter makes to their own study. It registers with nothing and holds its own confined key |
| **Feedback** | its own address | Takes a bug report or an idea from a signed-in person's report panel and files it as a work item, with the screenshot attached, after the server has accepted the caller's pass (chapter 78). It registers with nothing |
| **The echo examples** | graph | The reference service in each language, and the reference pipeline node |

### 37. Metabolism: a simulation that runs in the model
A relationship *Home-4 consumes Energy pool* carries a quantity, a property name on the target, and
a frequency in seconds — at least one, fractions allowed. Creating it calls Metabolism, which runs a loop: every so many
seconds it takes that quantity from the pool's property — through the server, as a change written to disk and applied
once — and adds it to a running total on the relationship itself. `produces` does the reverse: it
adds the quantity to the target's property. Loops start a little apart, so a seed with twenty relationships does not send
every write at once the moment it loads; a loop may carry a start delay, a start instant and an end instant.

Metabolism subscribes to its own relationships, so when someone edits the frequency in the console
the running loop picks it up at once, with no restart. Any range on the pool — *low power when
quantity < 50* — is judged on every tick. A decrement that would take a quantity below zero is
refused before anything is written.

### 38. Fetching outside data: Delta and Tributary
There is no code anywhere that knows about any particular data provider. A provider is
**configuration**: a **registration** Thing carrying an address, how to call it, and a small
**reshaping rule** that turns whatever the provider answers into readings.

![Coverage is relationships: a source covers a place, a site sits in a place, and places nest](assets/field-guide-discovery.svg)

Registrations inherit from a small tree of **templates**, so shared behaviour is declared once: the
root template says a plain call, a child template fixes one provider's field names and says that it
authenticates by exchanging a credential for a token and pages through its results in offsets. How
an endpoint authenticates, pages and reads its body are **kinds it reaches** by relationship, each
declaring the settings it requires — so a registration that cannot satisfy its kind is refused
before anything is called. The tree is part of the seed. **Delta** reads it from the model on every
registration, checks the registration against it, and refuses one that does not fit.

**Tributary** makes the call. Its address may carry placeholders — `{latitude}`, `{longitude}`, a
map tile's `{z}/{x}/{y}` — filled per call from the values of the Thing the call is about, so one
registration serves every site. The reply is reshaped by the registration's rule (written in a
small expression language for reshaping structured data) into readings: which property, what value,
observed when. A reading that names its Thing instead of being sent with a subject lands on the Thing
whose identifier is derived from its kind and that name, so a second run finds the same Thing; when the
server cannot answer whether that Thing exists, the step stops rather than create a second one. Each
reading is written as an Observation onto the subject, and the registration is
related to that Thing through `observed`, so every fetched value leads back to what produced it. A
history source, an endpoint under the kind the `HistorySource` role binds, is the exception: its
readings that carry a time go to bulk history without recomputing anything, until the subject's history
is judged (the discovery drawing's *Judge history* box), which moves its current values to the newest
readings and works out again the derived values that read them.
When the server's readings queue is full it refuses the readings and says when to send them again;
Tributary waits that long and sends them again, a few times at most, and stops if the call it is part
of has been given up. Where there is still no room, the pipeline box fails so it may be tried again.
Tributary fetches and reshapes; it computes nothing. A
reply the provider refused is carried back with the provider's own status and words, and with the
wait the provider asked for where it gave one.

A provider's licence states how often it may be called, as request budgets, and Tributary keeps one
count per budget for every model. The window is counted from the moment the call before was answered. A
call whose turn comes too late to leave the provider its whole timeout is not sent: the step is told when
to come back, and that uses none of the box's attempts.

Some sources return bytes rather than text — map tiles, imagery — and a registration says so by
reaching the kind that reads its body as bytes. Any registration may also have its answers kept on disk
for the life the provider's terms allow, within a limit the deployment sets. A registration that reaches the kind that **keeps** what it retrieved has
Tributary hand the bytes to the server's store and write the ticket it is answered with — a name made
from the content — onto a property as a reading, so a property's history becomes the history of what
was fetched. The console draws such a property as the image it names.

**Coverage is relationships.** A source relates to a **Place**; a site relates to the Place it sits in;
Places nest. A source covering a region covers every site within it without naming any, and a
country spelled two ways can never hide a source. The registrations every project shares ship as
template data: a climate classification, rainfall and sunlight averaged over twenty years, hazard
gradings from a public portal, ten years of hourly climate history, hourly air quality over as much of those ten years as the
provider holds, thirty-five
years of daily rain, and the soil at each declared depth.

### 39. Discovery: Forage
Discovery is a pipeline drawn in the model, and Forage answers its steps. A site whose coordinates
are known and whose coverage has not yet been worked out enters a state; a connection bound to the
orchestrator watches that state and runs the discovery drawing with the site as subject (chapter 28).
Its boxes, in order:

1. **Resolve region** reads the site's places, the sources covering them, and their registrations in
   one snapshot. A failed read writes nothing, because an unreachable server must never read as "no
   source covers this site"; the box fails and may be tried again. It also works out the site's
   administrative division with outside lookups; a lookup that is slow or refused leaves
   the division out, hands on the reason, and does not fail the box.
2. **Plan calls** records one coverage per call it plans: a Thing per site and source that says whether
   the call answered, when, how many attempts, and why not. Its identifier is worked out from the site
   and the source, and the record and its relationships go in one write, so writing it twice changes
   nothing. A call already answered is not planned again, so a run after a partial failure asks only
   the sources that failed. Each call is addressed from the site's own values outward — its
   coordinates, then the values of the places it sits in, then the source's own settings. A source that
   grades one hazard per call is called once per hazard assessment the site has, with that assessment
   as the subject. A call an earlier site of the model has the answer to is handed on as a copy, which
   ModelBridge has the platform make, so the source is not asked again. *Plan comparisons* and *Fetch comparisons* run before
   it, for the series two sites' climate years are compared by.
3. **Fetch each call** is Tributary's fetch step. It asks each planned call and tries a failed one again
   as the box's own settings say, so the box, not Forage, bounds the calls. It runs beside the copies; a
   call a copy hands back is asked by a second box of the same kind, *Fetch what was not copied*.
4. **Judge history** is Tributary's other step: it asks for each subject's stored history to be judged.
   It runs once in a discovery, after every fetch and copy wired into it has ended, and judges each
   subject once however many of them wrote onto it.
5. **Record results** records what each call came to, once every subject's history is judged.
6. **Resolve words.** A climate code or a hazard grade arrives as a word; the box relates the subject
   to the vocabulary Thing the word names, reading the declaration the model carries, so a project
   adding a vocabulary edits its model and deploys nothing. A word the vocabulary does not hold writes
   no relationship and is reported as unknown. A relationship the platform refuses for good is reported
   in `refusedWords` and the step succeeds; one it rejects makes Forage read the vocabulary again,
   failing at once on the same refusal, failing so it may be tried again where a member changed, and
   reporting the word as unknown where its member is gone. Told the site, the box also resolves the
   words an earlier run left without a relationship on the site and on the Things it has.
7. **Mark discovered** writes `coverageMatchedAt` on the site and answers the site's one study.

Partial failure is normal. A source that fails leaves its value undiscovered and its coverage
outstanding, and the site stays in the state and is driven again, because a site whose sources were
all unavailable is exactly the case a planner needs an answer about. A source added to the catalogue
later is offered to every site under the places it covers by a second drawing, whose *Offer a source*
box is Forage's `offerSource` step. Every write is safe to repeat, so a run caught by a restart, or two
runs for one site, leave one result.

Forage answers nothing but these steps, each box running the step its service holds as `step` in the
service's `callParameters`, a JSON object such as `{"step":"planCalls"}`: `resolveRegion`,
`planComparisons`, `planCalls`, `recordResults`, `resolveWords`, `markDiscovered` and `offerSource`. A box that sets
`step` itself is refused when the drawing is built. A relationship call is refused with `400`. A failed read of the model is a failure the orchestrator may try again.

---

## Part VI — Pipelines

*For anyone who wants to chain services together on a canvas, and for engineers making a service a
node.*

### 40. What a pipeline is
![A pipeline is Things and relationships: nodes bound to services, joined by typed wires](assets/field-guide-pipeline-model.svg)

A pipeline is a drawing of services joined by wires: each **node** is a service, each **wire**
carries a value from one node's output **port** to another node's input port, and the drawing runs
from its sources to its sinks with no cycles. A pipeline is nothing but Things and relationships in
the model — the pipeline `has` its nodes, a node `has` the connection it calls, a service
declares its typed ports, a wire is a Thing reaching the two ports it joins — so there is no second store, and a
pipeline can be read, exported and judged like anything else. Every role is a role Thing that `binds`
the archetype or predicate playing it, so a model may name its pipeline vocabulary as it likes.

Pipelines and the engines of Part IV answer different questions. The engines recompute and re-judge
on their own every time anything changes. A pipeline runs a chosen set of services in a chosen order
when somebody asks — fetched details added to each item of a list, a report assembled from two analyses, a
value read from the model, transformed and written back.

### 41. Building one on the canvas
The **Pipelines** page in the console is the editor.

![The Pipelines page with a saved pipeline loaded: the catalysts and the roster on the left, the nodes wired on the canvas, the outputs and the services on the right, the name and the Save, Run and Try it buttons along the top](assets/trellis-pipelines.png)

- **The catalysts**, in the rail on the left, are everything in the model that sets a run off, in
  four groups that are always shown: *Messages from outside*, *States the model enters*, *The clock*
  and *Relationships written*. A state the clock re-checks carries its *every N s* tag, and a cadence
  its *every N model min*. Each row has a handling cell on the right: the drawing that runs (green), the
  service the catalyst is sent to (grey), or *nothing*. A relationship row for a connection used as a
  predicate that names no connection along `notifies` reads *nothing*, with a tooltip saying the
  platform calls nothing for it, and offers no start node. A predicate that names a connection along
  `notifies` is one relationship row, and that connection has no row of its own. The orchestrator's
  resumption connection, which a waiting node run is answered through, its stop-request connection, and
  the predicate an external system is told through with the connection it names are left out, because
  no run starts from them. A state row whose entries go to a service other than the orchestrator names that
  service in its cell, keeps its drawing as the row's link, and offers **Handle with the
  orchestrator**, which rebinds the state's connection. A state row watched through one connection
  also offers **Call settings**, which opens the settings of that connection's calls (chapter 86a).
  Clicking a row places a **start node** standing for it, and a row no run can start from offers none;
  *By hand* places a start whose ports are
  filled from the run's parameters, except `subject`, which reaches the start as `{id, name}` read from
  the model, so a run whose subject names no Thing is refused. Beside
  the catalysts the **roster** lists the model's pipelines; one opens from it, and the first opens on
  arrival. A draft of a live pipeline has no row of its own: the live pipeline's row carries a
  *draft* mark, as does the row of a pipeline never published, and opening a live pipeline that has a
  draft opens the draft. At the foot of the roster, a **Trace a Thing** field lists by name the Things
  that kept runs are about or produced.
- **The outputs**, in the rail on the right, offer the answer, the other pipelines, the external
  systems told through a predicate that names a connection along `notifies`, under *Steps the orchestrator runs* a wait box and, to an admin only, a relate box,
  and under *Stopping runs* a stop. The answer places the **Output node**, where every path ends, and
  the value wired into it becomes the run's published result. A pipeline row places a **follow-on
  node**, a system row a **tell node**, the two steps a **wait node** and a **relate node**, each with
  its kind's ports, and the stop row a **stop node** (chapter 42); each is offered only where the model
  binds its kind. The pipeline rows leave out the open pipeline, any draft of a live pipeline, and, on
  an open draft, the live pipeline it revises. The **services** stand under the outputs: clicking
  one drops a node bound to its connection, with the typed ports the service declares. Each
  entry shows the connection's name, then which service it calls, and under that what the service does, where its
  `explanation` states that (chapter 43). Only a service
  that declares at least one port is listed, so the platform's own connections (the orchestrator
  and Delta), which declare none, are not.
- **A boundary node stands for its catalyst or its outcome**, read through roles, never by name. The
  **findings** under the canvas list what stops a run, including an end standing for the wrong kind of
  Thing, and a follow-on node standing for a pipeline not yet published, which publishing that
  pipeline clears. On a screen narrower than a tablet's the rails sit above the canvas rather than beside it.
- **Wiring** is dragging from an output port to an input port. Wires are checked by type; a
  wire between ports of different types is refused. A new wire carries on success. Clicking a wire shows what it is taken
  on — success, fail, or a choice of the node it leaves — and at least one stays ticked. A fail wire is
  drawn dashed, and a wire taken on a choice shows the choice's name. Dragging either end of a wire to
  another port moves it, and it keeps its field mapping, its transforms and what it is taken on, except a
  choice of a node it no longer leaves.
- **Another service.** Clicking a node that calls a service names that service, which opens its details,
  and offers **Use another service**: every other service, those that keep every wire first. Choosing one
  says which wires come loose, which settings are removed and which choices have a rule to check, and
  nothing changes before **Change the service**. A wire stays attached where the new service has a port of
  the same name and direction whose type fits. Any other wire stays on the canvas, red and marked, on a
  crossed-out port, until it is dragged to another port or removed. The node keeps its
  place, retry settings, rules for a kind of failure, choices, settings for lists and earlier runs. It loses
  a run parameter or a wait on an input the new service does not have, a chosen Thing the new service does
  not offer, and what belongs to the first service alone: what it works by and its fixed values. Changing to
  another connection of the same service removes neither of those two. One **Undo** takes the whole change back.
  The change is made on this node only, never on the connection, which other pipelines may also call.
- **Choices and the Output rule.** Clicking a service node lists its **choices**, each with a name and
  a rule over its inputs and outputs; a choice can be added, renamed, edited and removed. Under each
  choice the inspector lists the Things its rule reads as `$things`: adding one lists only what the
  node's in ports offer, and a switch beside it searches every Thing the page holds, turning itself off
  after each addition. For each in port that offers Things, the inspector shows the one the node
  chose, which can be changed or cleared. Clicking the Output node shows its rule; adding one starts it
  as `$count(failures) = 0`, and removing it returns the node to failing the run on any fail wire.
- **What a service and a choice do.** The inspector says what the node's service does, when to use it
  and an example, and the same for the Thing chosen on an in port. *Explain all choices* unfolds the
  texts of every Thing the port offers, so they can be compared before one is chosen. *Applies to* lists
  which Things each choice is right for, by name. A long list is cut short and ends with how many there
  are in all. A service or a choice that states none of this is shown by its name alone.
- **Field mapping** on a wire picks a part of the upstream value and places it at a named part of
  the downstream input, so several wires into one input merge into one composed object.
- **Transforms** on a wire reshape the value on its way, in the same expression language Tributary
  uses. The wire's inspector has two fields, each saying what it sees: an **item transform** sees one
  item, which goes on by itself, and a **list transform** sees every item at once, so the items meet on
  that wire. An invalid expression is caught before the run.
- **What a service step works by.** A step that calls a service may stand for Things it is configured by,
  such as a table of ranges, along the predicate the `StandsFor` role binds. The inspector names each one
  under *Works by*, for reading only. A draft's step stands for the same Things as the live step it copies.
  A save adds a missing relationship, and removes one only when the step is given another service.
- **A tell or follow-on node** chooses what it stands for, and edits each value it passes on as one in
  and one out port. A **stop node** binds its in ports to run parameters.
- **A wait node** chooses the state it waits for (every declared state, grouped by the kind it
  judges), the predicate it then follows (those that relationships from Things of that kind run along,
  or every predicate where there are none), and how long it waits at most: *Counted in* chooses model
  minutes or real minutes, and *Waits at most* takes a whole number of them, empty for no limit.
  Choosing the other clock moves the number to it, so a node never holds both limits; a save writes
  the limit the page shows and writes the other one empty if the node held it.
- **A relate node** chooses the predicate it stands for, from only the predicates the orchestrator
  accepts, sorted by their names in the page language; the list says so when none qualifies. A
  predicate is accepted when it names a connection along `notifies`, that connection binds a service,
  and the connection names exactly one state its work is proven by. Under the choice, read-only, are
  the state the node will wait for and the service it calls, and the node has *Counted in*
  and *Waits at most* as a wait node does. On the canvas it reads *relates along <predicate>, then waits for
  <state>*, or the orchestrator's reason for refusing it. A relate node loaded from an older drawing
  that the orchestrator would refuse opens unchanged, shows the reason, and is saved back as it was.
- **Retry settings.** A node that calls a service has *Attempts*, *Pause before the second attempt
  (minutes)*, *Pause grows by*, *Random share added to the pause* and *Keeps trying for (minutes)*.
  The last four are greyed out while *Attempts* is empty, because the orchestrator reads none of them
  then, and one sentence beside them says which failures are tried again (chapter 42). No other kind of
  node has them. Where the node holds rules for a kind of failure, they are listed below, for reading only.
- **Running over a list.** A node that calls a service and runs once for each item of a list has *After a
  failed item*, which stops the node or goes on with the others, and *Items at once*. Left empty, the
  orchestrator runs as many at once as it allows, and a higher number has no effect.
- **Fixed values.** A property of the node that the page has no field for is sent with every call. Each is
  listed under *Sent with every call* with its name and value, and can be removed.
- **Parameters.** An unwired input can be bound to a run parameter by name; the parameters appear
  in a bar above the canvas where values are typed at run time.
- **Validation** runs before every run: a required input that no wire, parameter or choice fills, a wire with a
  loose end or between types that do not fit, a wait node with no state, a relate node with no predicate or one the orchestrator would
  refuse (with the reason), a wait or relate node with nothing wired into its port, a limit that is
  not a whole number of minutes above zero, a retry number out of range, and a number of items at once
  that is not a whole number of at least one each disable Run, **Try
  it** and **Publish** and say why. A follow-on node standing for a pipeline not yet published
  withholds Run and Publish but leaves Try it, because a rehearsal starts no other pipeline.
- **Save and undo.** A save sends the nodes, the wires and every relationship to take away as one change, so a
  run that starts meanwhile reads the drawing from before it or after it, never part of each. Things the
  drawing no longer holds are removed after that. A new pipeline is saved unpublished. The first save of an edit to a live
  pipeline saves a draft of it: a pipeline of its own whose nodes each revise the live node they copy
  and state everything it states, so a rehearsal of the draft runs as the live pipeline would.
  Later saves update the draft, and the live pipeline keeps running as it was; the toolbar names it
  *Draft of <name>*. **Publish** puts a draft onto its live pipeline, a node by the live node it
  revises, a port by name and direction and a choice by name, and removes the draft; on a pipeline
  never published it marks that pipeline published. **Discard draft** asks once, removes the draft
  and opens the live pipeline. Publish and Try it need the drawing saved, as Run does. Every edit shows
  at once, before the server answers, and can be undone; when the server refuses a save, a publish
  or a discard, the drawing stays on the canvas, unsaved, and the page says in its own language that
  the change was refused. Opening another pipeline, **New** and the browser's Back each ask before
  unsaved drawing is discarded.
- **History.** Run is offered only on a published pipeline; **Try it** starts a rehearsal of any
  pipeline, with the same parameters bar. The history lists a pipeline's past runs; picking one
  shows each node's status in that run on the canvas. On a draft it holds the draft's rehearsals and the live
  pipeline's runs, newest first, labelled *rehearsal* and *live*, and a live run is painted on the
  draft's nodes through the live nodes they revise. Every status the orchestrator writes has a ring of
  its own, *trying*, *not taken*, *interrupted*, *refused*, *rehearsed* and *cannot rehearse* among
  them. A refused or cannot-rehearse node shows the orchestrator's sentence, and a trying node shows how
  many of its attempts it has made. With a run chosen, the inspector lists the node's attempts: each
  one's number, how it ended, when it started and finished, and its error.
- **Trace.** The trace of a Thing opens at `/pipelines/trace/<thingId>` in place of the canvas, from
  the *Trace a Thing* field or from **Trace in Pipelines** in any Thing's detail window. It lists,
  newest first, each kept run about the Thing or that produced it, labelled *About it* or *Produced it
  at <nodes>*, with its pipeline, start, status and each node it reached. Choosing a run opens its
  pipeline with the run painted. **Stop every run about <name>** is offered while such a run is still
  going; it asks once, naming how many runs it stops, and writes one stop request to the Thing. A
  sentence under the trace says a run is cleared after the days the model keeps runs for.

### 42. Running one
![What happens when a pipeline runs](assets/field-guide-pipeline-run.svg)

**Phloem** is the orchestrator, a service like any other. A run reads the pipeline in one
snapshot, builds the graph — each node's address, its ports, its wires — and checks it up front:
the nodes are put in dependency order (a cycle is refused), every wire's types must agree, every
required input must be filled by a wire, a choice or a parameter the run was given, a node runs once
per item over one collection input only, there is exactly one **Output node** and every node can reach it, and
every choice a node holds has a wire taken on it. A drawing that fails is refused before anything
runs: the run is recorded *refused* with every reason listed rather than the first. Then it starts
each node as soon as every wire into it has a settled source, several independent nodes at once, up to a
limit, calling each through the server and routing each wire that carries to the input it feeds.

**Branching.** A node answers *success* or *fail*, and every wire is taken on one of those or on a
choice the node holds; a wire carries only when the answer is what it is taken on. A node that fails
follows its fail wires. A node's **choices** each carry a rule over what reached the node and what it
answered, and may compare with Things the choice relates to: on a success the one choice whose rule
holds is taken, or the one without a rule when none holds, and two holding, or none with no choice
without a rule, fail the node. A node every wire into which carried nothing is recorded *not taken*
and never called.

**How the run ends.** The Output node may carry a rule, in the same language as wire transforms, read
over what reached it and one entry for each fail wire that carried into it — the node it came from, the
port and that node's error. The rule alone decides: true passes the run; false or nothing fails it with
*its rule does not hold*; any other answer, or an error while evaluating it, fails the run and says
why. A rule that cannot be read refuses the run before anything runs. Without a rule, any fail wire
carrying into the Output node fails the run.

**Telling, starting and stopping.** A **tell node** stands for an external system and sends it what
reached the node, as a sent message related to the system along the predicate the system is told
through, which the server delivers once to the connection that predicate names along `notifies`; a
system told through no predicate that names a connection refuses the run. A **follow-on node** stands for a
pipeline and starts a run of it, the new run related to this one; it waits until that run is
recorded, not until it ends, and fails with the started pipeline's reason when that run is refused or
cannot be recorded. A **stop node** takes one Thing or a
list and a reason, writes a stop request for each, and answers how many it wrote; its own run is never
stopped by them. Each answers success or fail, passes on what reached it, and carries on towards the
Output node. A **wait node** calls no service: the run stands at *waiting* as soon as it reaches the
box, until the Thing on its port enters the state the box names, and then gives that Thing on. A wait
node may follow a predicate from the Thing it waited for and give, on a second port, the Things it
reaches, so "wait until decided" hands on the decision; a read that fails fails the node. A
**relate node** starts a service the way the model does: it stands for a predicate, which names along
`notifies` the connection the platform calls. It relates the Thing reaching it along that predicate to
the connection's service unless it is related already, so the platform calls the service, and waits
until the state that connection is proven by holds. It then gives the Thing on, and says whether this
run wrote the relationship. Both fail with the service's error when the platform says that the call
meant to bring the Thing into the state failed for good. A wait or relate node may carry `waitsAtMostMinutes`, a whole number of
model minutes above zero; once that passes without the Thing entering the state, the node fails with a
reason naming the Thing, the state and the minutes. A node waiting for work done outside the model, such
as a service that fetches readings, carries `waitsAtMostRealMinutes` instead: the same whole number,
counted in real minutes, so the limit holds however fast the model clock runs. A node naming both is
refused. With neither, it waits without limit.

A node may carry a **retry policy**: while a call never reaches its service — a failed connection, a
timeout, an error from the server — it is called again after a pause in model minutes. It is
also called again when the service answers *fail* and says the failure can be tried again, optionally
naming how many seconds to wait; a wait longer than the policy's pause is taken in real time, and
counts against the trying time as it passes in real time, as does a call the service held back and never sent.
A wait that would end past the trying time ends trying, and the node
takes the service's answer. Any other answer from the service is final, a refusal among them. Each attempt is recorded as an attempt Thing
the node run holds, and the node run stands at *trying* between attempts. A node that gives up fails
like any other.

A node may also hold a **rule for each kind of failure**: something changed, not reached, refused by a rule,
or no right. Each rule has its own number of attempts and its own pause, in real seconds because a person
may be waiting. A kind without a rule follows the node's retry policy.

Some steps only calculate. They answer with what they **propose** to write, and one later step saves all
proposals together (chapter 44). When the save finds that something a proposal relied on has changed, and the
save has a rule for that kind, the steps before it calculate again and the save is tried with their new
proposals. The same happens after a restart, because a run's record never holds a proposal, only how many
Things and relationships it would write.

When a call fails and the Thing the run is about has been deleted, the run ends: nothing further is called,
and the run is recorded *cancelled*, saying the Thing was deleted. A Thing that Phloem may no longer read is not
taken for deleted, and its run goes on.

**After a restart of the orchestrator** a run carries on from its record. A node or item caught in
the middle of a call is called again only when its service says it may be called again; otherwise the
run fails with the reason and the caught node is recorded *interrupted*. The Dashboard lists such a
run (chapter 52), where a person allowed to change data can **start it again**, as a fresh run related
to the one it repeats, or **carry it on**, calling the interrupted node again and keeping everything
that answered.

A run and each node's run are recorded as Things, written *running* before the node's service is
called and their final status after, so the console animates a run from the ordinary live stream and
history is a read of the model. A node may wait for a state: it names the range and the port whose
Thing must enter it, and the run records a service node's answer, or a wait node as soon as the run
reaches it, as *waiting* — shown on the page with a ring and
colour of its own — and resumes from its record when the platform answers the waiting node run.
**Cancel** writes a stop request for the run, with an optional reason, and is offered on a run that
is queued, running, waiting or trying: a queued run never begins, a run under way stops at its next node, a waiting run stops at once,
and the reason is recorded on the run and on each node not finished. A pipeline can also stop the
runs about a Thing itself, with a stop node, and a person can stop them from the Thing's trace on the
Pipelines page (chapter 41). Once a stop has ended every run it names, the orchestrator writes
`answeredUtc` onto the stop's relationship, so the same stop delivered again is answered
`alreadyAnswered` and stops nothing, not even a run started since. A stop that did not finish carries no
mark and is carried out again on its next delivery.

**Drafts and rehearsals.** Only a published pipeline is started by the model; a draft runs only as a
rehearsal, in which only services that declare they write nothing but their answer are called. A
rehearsal stops at a service node that waits; a tell, follow-on, stop, wait or relate node records
what it would have done instead. The Pipelines page makes these drafts: a new pipeline is saved
unpublished, an edit to a live pipeline is saved as a draft that revises it, and **Try it** posts the
run as a rehearsal. A rehearsal's records are left for the model's usual clearing of runs.

**Once per item.** A node whose service declares a **collection** input runs once per item when that
input receives a list — the other inputs are the same for every item — and each output is gathered
into a list for downstream, an output marked as a collection into one flat list. The node may
continue past a failed item, marking the node partial, its failed items taking the fail wires and
dropped where there are none; or it fails as a whole. From a node set to continue, each item goes on
to the next once-per-item node as soon as it answers, without waiting for the others, where a wire
with no list transform alone fills that node's list input; the item keeps its place and count from
where the items were first spread out. An item transform reshapes each item on the way; one that
fails fails that item without a call, and fails a node fed items that meet. A stop starts no more items.
A node given an empty list succeeds without a call and hands an empty list along its success wires, so
the run goes on, and each once-per-item node after it runs over no items too. Its node run states a
`total` of 0. Its fail wires and the wires of its choices carry nothing.

Several wires into one list input are gathered into one list, in the order of the wires' identifiers.
The node starts once, when every step wired into it has ended; a step that failed, or whose branch was
not taken, does not hold it up. An input marked `eachItemOnce` takes the first of several equal items
and skips the others, and waits for its whole list to do so. Two items are equal when their JSON text
is. Every item keeps its place, so a run resumed after a restart skips none and calls for none it
already has an answer for.

A pipeline can also be started **from the model**. A `runs` predicate that names a Phloem connection
along `notifies` makes creating *X runs Pipeline* start it, so any service can start a pipeline by
creating one relationship. A relationship written along any other predicate that names a Phloem
connection starts first a pipeline whose start node stands for that predicate; otherwise it starts the
one whose start node stands for what the relationship reaches. The orchestrator reads the relationship
by its identifier to find it. A relationship starts one run, whose identifier is worked out from the
relationship's: the same relationship delivered again is answered with that run and `alreadyStarted`,
and starts nothing, even when two deliveries arrive together. Every answer to a relationship's start
names the run as `runId`. Runs started by hand, by a cadence or by a follow-on node each get a new
identifier. A connection written along directly is no starting point of its own. A **state connection** bound to Phloem starts a pipeline
drawn from it when a Thing enters the state, with the entering Thing as the run's `subject`: the name
the Pipelines page gives a start node's port, carrying the Thing's id and name, which a wire narrows
by its from-path. The run relates to that Thing along the predicate the run-subject role binds, and
the state entry's call stays open until the run ends: the orchestrator reports it received, then
completed, or failed with the run's reason. A
**cadence** starts the pipeline drawn from it every so many model minutes. And a follow-on node in
another drawing starts the pipeline it stands for, the new run related to the one that started it.

A start offers the Thing the relationship reaches, the states that Thing watches, and the message
kind and external system the arriving Thing relates to. A published pipeline fits when everything its
start node stands for is among those, and of the pipelines that fit, the one whose start node stands
for the most starts, whatever order the pipelines are read in. Two that stand for exactly the same
Things, or for as many different Things, refuse the start with `400`, naming both. A draft never
counts; when nothing fits, the start falls back to the pipeline the target reaches along the
pipeline-start predicate. What the orchestrator is asked to run by name is resolved against the
model: a pipeline runs itself, a connection runs the pipeline drawn from it or the one it reaches
along the pipeline-start predicate, and anything else is refused.

### 43. A service becomes a node
A node is an ordinary service that recognises one extra shape of handle request — one carrying a
run identifier and a node identifier, with **inputs by port name** and any fixed parameters — and
answers **success or fail**, with **outputs by port name** and an error. Nothing else about the
service changes. A
service advertises its ports (name, direction, type, whether required, whether a collection) so
the editor can check wires.

An input may arrive as a **reference** to a Thing's property rather than the value itself, which
the node resolves before running — the way to hand a large value, or a derived value, into a
pipeline without copying it through every wire. A derived reference may resolve to nothing, and a
node handles that rather than assuming a number.

**A service explains itself in the model.** The service Thing may state three texts, which the Pipelines
page shows: `explanation` says what it does, `whenToUse` when to choose it, and `example` gives a case.
Each is a JSON object of words by language, like `wording`, and each may be left out. A Thing an in port
offers may state the same three. It may also relate to each Thing it is the right choice for, along the
predicate the `ChoiceAppliesTo` role binds. The model's author states those relationships or the service
writes them, and a service that writes them declares it on its prototype, as for any relationship it
writes. The page reads all of this from the model and calls no service for it.

### 44. Reaching the model from a pipeline: ModelBridge
Phloem assembles a node's inputs from wires and run parameters only. **ModelBridge** is the node
that reaches the model: in *read* mode it outputs a named property of a named Thing — an inherited
value or a derived total resolves like any other — and in *write* mode it writes its input onto a
named Thing's property as a Fact, so every range that reads it is judged. Read, compute, write is
three nodes in a row. In *save* mode it saves what several steps before it calculated, all of it or none.
Each part is judged by the rights of the service that calculated it, and saving the same parts a second
time writes nothing twice.

### 45. The playground
A generator produces a small seed of example services and pipelines that exercise every feature
of the editor: the simplest two-node chain, boundary nodes, a three-stage transform, field
merging, a transform on a wire, a node run once per item with a partial run already recorded, a numeric chain
mixing wired and parameter-bound inputs, and a site-analysis pipeline running two balances in
parallel into a report. Load the playground seed, or drop the same content into any model, and
open the Pipelines page. Everything on the canvas works from seed data alone; a live run with real
output needs the node's service running.

---

## Part VII — Using it day to day

*For planners, operators and analysts: the web console first, then the command line.*

### 46. Trellis, the web console
Trellis runs in a browser against a Mycelium. In development it is served by its own development
server on port 5173; in a deployment the server serves it from its own address.

```bash
# Terminal 1: the server
dotnet run --project vos.Mycelium

# Terminal 2: the console's development server
cd vos.Trellis
npm run dev
```

Open `http://localhost:5173`. Sign in as `admin` with the password the server wrote to
`bootstrap-credentials.txt` in its data directory on its first start — or the one held in the file
`VOS_ADMIN_PASSWORD_FILE` named then. There is no default password. A developer may put a key in
`VITE_API_KEY` in a local settings file for automatic sign-in.

![The sign-in form: username, password and the ReGen mark above them, with the theme switch and the language in the corner](assets/trellis-sign-in.png)

The sign-in and password pages carry the theme switch and the language in their corner, and follow
the theme the rest of the console is in. With
several models loaded, they are offered by name after sign-in; an account enters only the models it
has been granted, and an administrator every one (chapter 54).

![Choosing a model after sign-in: the loaded models listed by name](assets/trellis-choose-a-model.png)

The console keeps your session alive by renewing its pass in the background before it expires. An
account flagged to change its password — one an administrator created, or added or reset from the
Accounts page — is shown the change form first and nothing else until it has.

![The password change form shown after sign-in when a change is required](assets/trellis-change-password.png)

**The pages.** The left rail lists them; it collapses to icons with the chevron at its top. On a
screen narrower than a tablet's (below 768 pixels) it starts as icons, opens over the page rather than
beside it, and closes again once a page is chosen.

| Page | What it is for |
| --- | --- |
| **Dashboard** | What the model holds, what the two engines are carrying, which services are registered and healthy, and a live feed of what is happening |
| **Operations**, and the model's own pages | Every page the model publishes, one rail entry each with the icon its description names, in the reader's language; a model that publishes none shows one Operations entry saying so |
| **Accounts**, **API keys** | The pages the platform declares for administrators: who may sign in, which models each account may enter and who is active now; and every key, with a form that issues one and the acts that revoke one (chapter 54). Listed only to an administrator, before the model's own pages |
| **Compose** | A table built from what the model declares for a kind — its properties, its links and its states — kept as a page of the model's own |
| **Design** | A page laid out on a grid from the palette every seeded page was drawn with, and kept as a page of the model's own (chapter 53) |
| **Land intake** | The step-by-step form that describes a piece of land, shown where an intake service is configured |
| **Graph** | The model as a picture: search, clustering, the 3D view of one building, and every create, edit and delete |
| **Model** | The whole building model in 3D, with filtering by element type and a map of where the site is |
| **Pipelines** | The canvas where a pipeline is drawn, wired, run and watched (Part VI) |
| **Temporal** | Every change to a property over a time range you choose; a property whose values name stored images shows them, with a slider across them and one moment pinned beside another to compare |
| **Things**, **Properties** | Search the whole model by name, or by property name; a property found opens its history, which names the kind where the Thing inherits its value from one |
| **Logs** | The server's log, live |
| **Requests** | The requests the server passed to services in the last day, newest first, each added as it is recorded (chapter 55) |

![The same page with the sidebar collapsed to its icon strip](assets/trellis-sidebar-collapsed.png)

The rail's footer holds what is the same on every page: the light or dark **theme**, **Switch
Model**, for administrators **Load a Seed**, **Log Out**, and the **language**. Where the console was built with a feedback relay's
address, a speech-bubble button in the corner of every page opens the **report panel**: pick a problem
or an idea, write a title and details, add a screenshot you can mark up, and it is filed as a work
item (chapter 78). The console also reports each sign-in, sign-out and change a person makes to the
server, so a model that names recipients for operator alerts hears of them.

Above the controls a **model statement** says three things. The first is the state of the live
stream, as a coloured mark and in words: amber *Connecting…* while a stream is being opened, green
*Live* once it is open, red *Connection lost* after a stream fails and while the console retries. A
stream that has sent nothing for thirty seconds counts as failed: the server sends a short signal every
fifteen seconds to say it is still there, and the console asks for it as an event so the page can notice it stopping. The
second is how many Things and relationships the model holds — *Reading the model…* until it is
loaded, and *On this page:* before the count where the open page holds only its own set of Things
and not the whole model. The third is when the newest event arrived (*Nothing has moved yet* before
one). Collapsed, only the mark stays, with the statement as its tooltip.

The theme toggle switches the whole console between day and night. Every other picture in this guide
is taken in day mode; here is the Dashboard in both.

![The Dashboard in day mode](assets/trellis-dashboard.png)

![The Dashboard in night mode, after the theme toggle](assets/trellis-dashboard-night.png)

**Switching models.** Switch Model lists the running models you may enter. Choosing one moves your
session to it, and the graph resets and draws it. No model changes, and nobody else's session moves.

**Loading and saving seeds.** An administrator also has **Load a Seed** beside it, which opens the seed
library: every seed file in the server's seeds directory, searchable and sortable by name and size.
Choosing one replaces the model the session is on, for everyone who uses it: the server clears what it
holds, loads the seed, and the console moves your session to the new model. At the bottom of the
library, type a name and click **Save** to write the current model to it; it appears in the list at
once. **Cancel** goes back and changes nothing.

**A first model.** The console starts with an empty model. Put a seed file in the server's seeds
directory before starting it, or load one from the command line (`deserialize` in Taproot,
chapter 67), then open **Graph**. The shipped village seed is the one to learn
on: it has kinds several levels deep, energy, water, biodiversity and transport relationships, and
building geometry for the 3D views.

### 47. The graph page
The Graph page draws every Thing as a node and every relationship as a line with an arrowhead, laid out by a
simulation that pulls related Things together and pushes the rest apart: Things with many relationships drift to the centre, and Things with only one drift to the edge.

![The Graph page on the village seed: the drawn graph, the search bar top left, the predicate and type filters on the right and the toolbar bottom left](assets/trellis-graph.png)

On a screen narrower than a tablet's the two filter panels start closed, so the graph keeps the width.

**What you see.**

- **Node size** follows how many relationships point at a Thing, so kinds and hubs are large and
  leaves small.
- **Node colour** is read from the data. Kinds — anything that is the target of an `is` — are blue.
  Predicates — `is`, `has`, `feeds` — are amber. A member is coloured by the property the model's
  display settings name as its classifying property, or by its kind, so every home shares one colour
  and every solar array another; a new kind gets a distinct colour with no configuration. A Thing
  with no kind is grey.
- **Relationship colour** is one colour per predicate, so every `consumes` relationship reads the same
  across the graph. A model may name the colour a predicate takes in its display settings; the rest
  are assigned from a fixed palette. The predicate menu uses the same colours.
- **Physical and logical Things.** A Thing carrying geometry — a building, a sensor mounted on one —
  is physical. A Thing without it — a kind, a predicate, an abstract concept — is logical, and is
  gathered under the nearest physical Thing it relates to. Logical Things are revealed by opening
  their parent, by searching, or by zooming in.

**Navigating.** Drag the background to pan; scroll to zoom, centred on the pointer.

| Toolbar control | What it does |
| --- | --- |
| **+** beside the search bar | Create a Thing by name, in place; tick **Is a type** to create it as a kind, which cannot be changed afterwards |
| **+** and **−** | Zoom in and out |
| **Fit** | Frame the drawing. On a large graph the outermost half percent of nodes at each edge is left out of the fit, so a few nodes the simulation briefly throws far out do not shrink the whole drawing; a small graph is framed to every node |
| **Re-layout** | Nudge every node so the simulation settles into a new arrangement |
| **Spread** | Push nodes apart while keeping their clusters; click again to return |
| **Freeze layout** and **Resume layout** | Stop the simulation to read the graph as it stands; start it again |
| **Enable semantic zoom** | Open the logical Things near the pointer as you zoom in; close them all as you zoom out |
| **Layers** | The predicate menu, the same as a right-click on the background |

A top-right control imports a fragment file into the model. When clustering is active, the active
predicate and its relationship count appear on the toolbar with a control to clear it.

### 48. Inspecting a Thing or a relationship
**Click a node** and a panel slides in from the right. Its header carries the Thing's name with a
pencil: rename it in place, and the Thing keeps its identifier and every relationship. The panel
opens on **Ranges**, with **Properties** and **Relationships** beside it, and **3D** for a Thing
with geometry.

![A node selected: the community centre's detail panel opens on its Ranges tab](assets/trellis-graph-node-selected.png)

| Tab | What it shows |
| --- | --- |
| **Ranges** | The states the Thing currently holds as coloured badges; its own ranges with their criteria and whether each holds; the ranges it inherits, grouped by the kind that supplies them, each name a link to that kind; the ranges on every relationship it sits on; and, per binding, how far a value sits from its bounds. **Add Range** creates one from a name and a criterion; each own range has a delete control; an inherited range is removed from the kind that declares it. The tab holds a still picture of the world while you read it, so a stream of state changes does not shuffle the panel under you; the refresh control takes a fresh one |
| **Properties** | The Thing's own values, each formatted to its type — a date as a date, an identifier shortened, geometry as a summary, decimals to the precision the model's display settings ask for, a ticket naming a stored image as the image itself (the ticket text, with the reason, where the image cannot be shown). Under them, what the Thing inherits, grouped by source, each group a link to that kind. The pencil turns on editing: each value becomes a field that follows its type (a checkbox, a date picker, a number field, a text box), saved on Enter or on clicking away, cancelled with Escape; a value the type cannot hold is refused before it is sent, naming the property. A value the model takes only from readings keeps no field and says so, because the platform refuses one written by hand. A row at the bottom adds a property with a name, a type and a value. Editing an inherited value creates an override on this Thing. Geometry is not edited here |
| **Relationships** | What points at the Thing and what it points to, each name a link. A chevron opens a relationship's own values for editing; an icon opens the relationship's own panel. In editing mode a row at the bottom of each list adds a relationship from a predicate and a Thing, and a **retype** row repoints the Thing's `is` to another kind in one step, offering declared kinds only |
| **3D** | A slowly turning view of the element. Drag to orbit, scroll to zoom. A container with no geometry of its own — a building, a storey — shows what it contains, coloured by element class |

![The Properties tab in edit mode: each own value in a field with a delete control, an add-property row beneath, the inherited groups below](assets/trellis-graph-properties-edit.png)

![The Relationships tab: outgoing and incoming relationships, each expandable](assets/trellis-graph-relationships.png)

**Click a relationship** for its panel: its subject, predicate and target as links, its own
values with editing (a value taken only from readings keeps no field, as on a Thing), its ranges and
states, and a delete control.

![A relationship selected: subject, predicate and target as links, the Ranges and Properties tabs beneath](assets/trellis-graph-edge-selected.png)

**A page outside the console.** A kind may relate, along the predicate the `editedIn` role binds, to a
page that edits its members: a Thing under the kind the `outsideEditor` role binds. For a Thing under
such a kind, the panel shows a link under the Thing's name, **Open in** and the page's wording, read from
the nearest kinds along `is` that relate to a page. The link opens in a new tab at the page's `address`
with the Thing's identifier in place of `{id}`. An address is accepted only when it is a path on this
host that holds `{id}`, does not start with `/api`, and holds no space, control character or backslash.
The Thing detail window shows the same link, and so does the Pipelines page's step inspector, under the
node's name for the Thing the node stands for, under each Thing a service step works by, and under each
Thing a step chose.

**Right-click a node** for a menu: view details, expand its relationships, show or hide the logical
Things under it, view it in 3D, copy its identifier, and delete it after a confirmation. Right-click
the background for the predicate menu (chapter 50). Click the empty background to
deselect everything and close every panel and menu.

![The context menu on a node, with the node's relationships labelled while the pointer rests on it](assets/trellis-graph-context-menu.png)

### 49. Searching
**On the graph page.** Type in the search bar and every Thing whose name contains the text stays
bright while the rest dim (physical Things) or hide (logical ones). Relationships are hidden unless
both ends match. The match count appears beside the bar. Three toggles change the matching:
**Aa** for case-sensitive, **=** for the whole name exactly, and **.\*** for a pattern
(`^Solar` for everything starting with Solar; `Sensor|Monitor` for either word). Several names
separated by commas highlight all of them and their neighbourhoods at once — the way to see what two
homes share. Clearing the bar restores the graph.

![A search for one name: everything else dims or hides, and the count reads "1 found"](assets/trellis-graph-search.png)

**The Things page** finds Things by name without drawing the graph, which matters on a large
model. Results update as you type and are ranked: an exact match first, then names that begin with
the text, then names that contain it, then Things whose identifier contains it. Each result shows
the name (a link that opens the Thing on the graph), its kind, a few of its own values, and how
many properties and relationships it has. The first hundred are shown, with a control for the next
hundred, and the whole result set can be copied or downloaded as a table.

![The Things page: a search for "Community" listing each match with its type, a property or two, and its counts](assets/trellis-things.png)

**The Properties page** searches by property name across every Thing and relationship — for when
you know a value exists but not which Things carry it. Results are grouped by property name, each
row naming the owner, whether the value is inherited and from where, and the current value; a row's
**history** control shows every past value.

![The Properties page: a search by property name, each holder listed with the value it holds](assets/trellis-properties.png)

| To find | Use |
| --- | --- |
| The Thing called Building-A | Things |
| Every Thing named something like Sensor | Things |
| Every Thing that has a `temperature` property | Properties |
| Which Things have a `quantity` below target | Properties, then open the owners |

### 50. Clustering by predicate
Right-click the graph background and a radial menu lists every predicate in the model, ordered by
how many relationships use it, each with its colour and count. Click one to cluster on it; click
several to cluster on several. The choice is the same one the **Filter by Predicate** panel on the
right makes: the predicate's entry there follows the menu, and its count of hidden relationships says
how many left the view.

![The radial predicate menu on the village seed, one entry per predicate with its colour and count](assets/trellis-graph-predicate-menu.png)

![After choosing a predicate in the menu: its relationships leave the view and the filter panel shows it unticked](assets/trellis-graph-predicate-hidden.png)

With `is` active, every kind gathers its members around it at full brightness, the predicates
shrink to dots, unclustered Things dim, and the `is` relationships appear. A large cluster starts folded
into one node with a count badge — click it to open. Double-click any node in cluster mode to show
all of its relationships at reduced brightness, not only the clustered ones. The toolbar shows the
active predicate, a control to open or fold every cluster, a toggle to hide rather than dim the other
relationships, and a control to clear clustering.

`is` shows the kind hierarchy; `has` shows containment; `feeds` shows how resources flow.

### 51. The building model in 3D, and the map
There are two 3D views, with different gestures.

**The Model page** draws the whole building model at once, from the render file the importer wrote
beside the seed; a model loaded without one says how to make it.

![The Model page on a building-model site: the type filter on the left, the village in the viewer, 3D and plan views and the section slider top right](assets/trellis-model.png)

| Gesture | Action |
| --- | --- |
| Left-drag | Orbit around the model |
| Right-drag, or Shift, Cmd or Ctrl with a left-drag | Pan across the screen |
| Scroll, or middle-drag | Zoom |

Click an element to open the same panel the graph page uses. The filter in the corner hides or
shows whole element types; hiding every type empties the view. In the overhead (plan) camera mode
orbiting is off; pan and zoom still work. Dropping a building-model file onto the page posts it to
the Xylem service, which runs the importer and applies the result to the model, so no local tooling
is needed.

A **map** sits in the bottom corner, centred on the average position of the Things that carry a
latitude and longitude, with a marker and the coordinates beside it; **Recentre** returns to the
marker. What the map draws comes from the model: it declares the basemaps it offers, and the map
names each as a button when there is more than one. A model that declares terrain draws the ground
in relief, raises the buildings its basemap carries, and lets the camera tilt to the horizon; a
control shows where north lies as the map turns. A model that declares no basemap says so in place of
the map. Chapter 95 says how a model declares one.

**The 3D tab** on a Thing's panel shows one element, slowly turning: drag to orbit, scroll to zoom.
Panning is deliberately off, so the element never drifts out of frame.

Safari limits how many drawing surfaces a page may hold, so the 3D tab is hidden there; if the
graph goes blank on Safari, resize the window, or reload the page.

### 52. The Dashboard page
The landing page after sign-in.

**Runs a restart stopped.** When there is such a run, a panel at the top lists every run a restart of
the orchestrator failed while a node was in the middle of a call, with its pipeline, start time and
reason. An admin or editor account gets **Start again** and **Carry on** on each row. A run someone
started again leaves the list.

**Model statistics.** Counts of Things, relationships, distinct predicates, properties and
registered services, and the most-used predicates. The counts are drawn only once the console holds
the whole model; until then each reads as a dash and the card says *Reading the model…*, so a part
of the model is never shown as its size.

**Reactive engines.** What the two engines are carrying for this model: registered ranges and the
dependencies they watch, derived-value definitions and the members they total over, and an estimate of the
memory each uses. The card refreshes when the model changes and when a range or definition
is registered. Before the first load, or while the connection is down, it reads *Metrics
unavailable* rather than zeros.

**Services.** One card per connection the model routes to — graph connections reached through a
predicate, and request connections reached through an address — each with its request count,
average response time and last request. A graph connection also shows its supervised process: a
health badge (Healthy, Unhealthy, Unreachable, or Unknown before the first check), a running badge,
whether the process was started outside the server, its process identifier and last contact, and
**Start** and **Stop** controls for an administrator. A request connection shows its error count
and a **Delete** control that removes the connection from the model after a confirmation — distinct
from Stop, which only ends the process.

**Property storage mode.** The default retention a new property takes (chapter 17), with the ring
buffer's size, the sample rate or the sample slot where the mode has one, and **Apply** to change
it. The panel also shows, for the whole model, how many versions a full-history property keeps in
memory and how many seconds a replaced version stays there; zero means no limit. Older versions are
read from disk, so these limits bound memory and not history.

**Activity feed.** Every change to the model, live: a Thing created, a relationship created, a
property changed, a service called, each in its own colour. A *property observed* is a reading
delivered to a subscription that asked for readings — a published page asks, the navigation does
not — so the feed shows one only while such a page is open. The feed keeps the most recent two
hundred. **Pause** freezes it and counts what arrives meanwhile; **Play** shows them. Chips at the
top show or hide the Model, Things, Relationships, Properties and Services categories. The panel
collapses and resizes, and remembers its height.

The top-right controls carry two lights, open the server's interactive route listing, **reload the
seeds** (discard the current model and load the seeds directory again), and **shut the server down**
after a confirmation. The **Mycelium** light is amber until the server's first answer, green once
it has answered, and red when it does not answer. The second light is the live stream's, with its
state beside it in words: amber *Connecting…*, green *Live*, red *Connection lost*.

### 53. Reading a published page
A dashboard is a page the model publishes, and the console draws it without knowing what it is
about. Every word on it is the model's; the widgets are the console's. Chapter 20 lists what a page
can show. As a reader:

- A **switcher** at the top of a page that compares entities narrows every widget to one site, or
  shows every site side by side under *All*. A page comparing a single entity opens on it and offers
  no *All*. A page holding a widget whose figure needs one entity opens on the entity last chosen on
  that page in this browser, or else the first, and still offers *All*; a page without one opens on
  *All*. Under *All*, a widget whose figure needs one entity says to choose one, named by the page's
  compare label, and where its title names a figure only one entity fills, its hint stands in for
  the title.
- A **dotted rule** under a figure means the model derived it, and it opens to show what it is
  made of: the Things counted, the members summed and what each contributed, the slices of time a
  trailing-window figure was added up from. A row in the evidence opens that Thing's detail window.
- A figure that reads ***not assessed*** has an input nobody has supplied yet. That is a real
  answer, not a fault, and the page names what is missing.
- A card that reads ***waiting for its reading*** has its reading still being worked out, such as a
  study's climate; the reading follows when that work ends.
- A **footnote** under a figure says where it came from — stated by a submitter, fetched from a
  source on a date, assumed by the platform — read from how the property is declared.
- A **Thing detail window** opens from any row: the states it holds, a timeline of its state
  changes with the write that caused each, its properties, the Things involved, and every service
  the platform called on it with how each call ended. The timeline says how far back it
  reaches; an empty one reads as *not retained*, never as *never happened*.

![A model's operations dashboard: verdicts, figures, and how each figure was worked out](assets/trellis-operations-dashboard.png)

A page refreshes its trailing-window figures on the cadence it declares, and every figure that
depends on a derived state re-reads the moment that state moves.

**Compose** builds a table with no seeding at all. Choose a kind, and the page offers what the model
declares for it: its properties up its `is` chain with an example value, the links its members carry
outward and inward with the kind at the far end, and the states it derives. Every choice becomes a
column, a filter or the sort; a link column shows the name of the Thing at the far end, or a property
of it, or walks on along another link; **In state** keeps only the rows holding a state, and
**Where** keeps only the rows whose property satisfies a comparison. **Keep as a page** writes the
table as a page of the model's own, in the rail at once for everyone; a kept page can be renamed or
removed, and a seeded one cannot. **A moment in time** reads the same table as the model stood at an
instant — with no state column, because a state at an instant is not something the platform
answers.

![Compose: a kind chosen on the left, a link and a state picked as columns, the table drawn on the right](assets/trellis-compose.png)

**Design** lays a page out on a grid from the palette every seeded page was drawn with, and keeps it as
the same kind of page Thing a seeded page is. The pages the model holds stand on the left; the one
opened is edited on the canvas between the palette and the properties of whatever is selected. A seeded
page is opened as a copy and never written over; a page the console kept is edited in place. Every
binding is chosen from the model's own words — its kinds, properties, links and states — with what each
costs to read said beside it, and the page's words can be given in every language. What the seed's
validation would refuse the Design page refuses first, and warns about the rest, so a kept page never
draws a dash for a name nothing holds. It also refuses a binding that reads a property the kind does
not hold, stored or derived, on the kind or a kind above it; a binding with a path is judged on the kind
its last step names. A leaderboard that ranks the compared Things is refused when a property it
compares is declared as anything but a number or a yes or no, which it compares as 1 and 0: a text, a
date, an identifier, a building shape, a map shape, a grid or a computed set. The declared type is read
from the kind, so no Thing needs a value yet; a property whose kind declares no type is judged by its
value. A map reading a property declared `vos.ChartShape` is refused, since a shape in a chart's units has
no place on the ground, as is a map outline read through anything but a `value` binding,
which would hand the map text and draw no border. A page that compares Things is refused while the label
or the kind is missing. A grid map bound to a grid larger than a map draws is warned
about where a Thing of the page's kind already holds one.

### 54. The Accounts, Chat applications and API keys pages
**Accounts**, **Chat applications** and **API keys** are neither pages the console ships nor pages a model publishes: the
platform declares them, as page descriptions, to an administrator, and the console draws them exactly
as it draws a model's own pages. Anyone who is not an administrator sees no such entry.

![The Accounts page: every account, a form that adds one, and the acts that grant, revoke, change a role, reset a password and delete](assets/trellis-accounts.png)

Every read and write on these pages goes to the platform's administration route. The Accounts page
opens with an **Active now** figure: how many accounts have a request open now or made one in the last
five minutes with their own credentials, and which, each with when it was last seen and whether it is
still connected. The record is kept in memory only, so a restart clears it, and services and keys are
not counted. An account added or reset here signs in with the password typed and must then choose its
own. An account holds one role and enters only the models it is granted; an administrator enters every
model and needs no grant. Nothing on the page acts on the administrator's own account. The same acts
are the `user` commands in Taproot (chapter 68), through the same route, so the two say and refuse the
same things.

![The API keys page: every key with its role, the model it may enter, its fingerprint, when it expires and whether it is in use or revoked; the form that issues one, showing the key it just issued once; and the keys in use to revoke](assets/trellis-api-keys.png)

The **API keys** page lists every key with whether it is in use, revoked or expired. **Issue a key**
takes a name, a role, optionally the model the key is confined to, and optionally the days until it
expires — a fraction of a day is accepted, so `0.5` is twelve hours — and shows the raw key once, in
the reply. A service key is issued **For service**: it names the service's Thing and that Thing's
model, and its token carries that service's grants; a caller key names its model. **Revoke a key** names a key in use, so a name belongs to one key in use at a time: a name a
key in use already has is refused, and a revoked or expired key frees its name. The first
administrator key the server wrote at its first start can be revoked here once nothing uses it.

The **Chat applications** page registers the chat applications people may connect to Hypha
(chapter 97). **Register a chat application** takes the application's name and its return addresses,
one a line: the addresses a person's browser may be sent back to after signing in. Each is HTTPS, or
HTTP to `127.0.0.1` or `[::1]`. The reply shows the application's identifier and its secret once; only
a fingerprint of the secret is kept, so copy it then and give both to the people who connect that
application. **Issue a new secret** shows a new one once and refuses the old one from then on.
**Withdraw** stops anyone signing in through the application; only a withdrawn application can be
removed, and **Remove** removes it with every connection made through it. Under **Connections** the
page lists every connection anyone has made, with the account, the application, what it was allowed,
when, when it was last used and whether it is in use; **End** ends one, and the application cannot
renew it. Each person sees and ends their own on the **Connected applications** page (chapter 97).
These acts are refused with an API key: only an administrator who has signed in may make them.

### 55. Time and the log
**Temporal** reads the model's past: property changes across the model or for one Thing, the model
as it stood at an instant, one property's history, and which Things held a state. Each tab takes a
time range and asks the platform's temporal reads (chapter 30). Where a property's history holds
tickets naming stored images, the history tab adds **Imagery over time**: a slider across the images
from oldest to newest, opening on the newest, and **Pin for comparison** to hold one moment beside
another.

![The Temporal page: the Mutations tab, a time range and the changes it found](assets/trellis-temporal.png)

**Logs** shows the server's log as it is written, with a pause, a snapshot, and the whole file to
download.

![The Logs page streaming the server's log](assets/trellis-logs.png)

**Requests** lists the requests the server passed to services in the last day, newest first, and
adds each as it is recorded. It narrows to one connection, downloads one hour's file, and opens one
request in full — or says it is no longer kept, once it is past the log's retention period. A
pipeline run's history panel links the run to the request that started it.

### 56. Creating and changing data
Everything is done in place on the graph page.

| To | Do |
| --- | --- |
| Create a Thing | **+** beside the search bar, type a name, Enter. It appears at once. Tick **Is a type** first to create a kind other Things can be typed by |
| Add a property | Select a node, pencil, the row at the bottom of the property list: name, type, value, Enter. The field stays focused for the next one |
| Edit a property | In editing mode click a value; Enter or click away saves, Escape reverts; a blue border marks an unsaved change. Editing an inherited value creates an override |
| Delete a property | The bin on its row. An inherited property cannot be deleted, only overridden |
| Create a relationship | Select a node, pencil, the row at the bottom of the outgoing or incoming list: pick a predicate (known predicates first) and a Thing, then **+** |
| Edit a relationship's values | Open its chevron, or click the relationship on the graph |
| Delete a relationship | Click it on the graph, **Delete Relationship**, confirm |
| Delete a Thing | Right-click, **Delete**, confirm |
| Retype a Thing | In editing mode, the retype row on the Relationships tab, which offers declared kinds only |
| Add a range | The Ranges tab, **Add Range**: a name and a criterion |

A change you make appears on every other open console through the live stream, and a deletion you
make comes back to you the same way. Export the model before a destructive change: `serialize` in
Taproot, or the save control in the seed library.

Whole-model operations — export, import, clear — are the command line's (chapter
67).

### 57. Land intake, from either end
![The land-intake form on its first step, the steps across the top](assets/trellis-land-intake.png)

**From the console**, the Land intake page goes through these steps: project, contact, location, size and
programme, parcel, hazards. You can move between any step already visited, and progress is written to browser
storage on every keystroke, keyed by the model, so closing the tab loses nothing; a posted
submission clears its draft. The page is offered only where the console was built with an intake
service's address; otherwise the submit button says so and stays disabled.

- **Location.** Paste a map link and the coordinates are read out of it — a pinned place, a viewport
  centre, a coordinate pair, a marker, or a bare pair typed by hand. A pair that could not be a
  point on Earth is refused. A shortened link cannot be opened from the page, so it says to open the
  link and copy the numbers. Once both coordinates are given the site appears on the map.
- **Size.** Type an area in hectares or acres; it is stored in hectares and the other unit is shown
  beneath. An area that is not a figure is left out rather than sent as zero. A population or a
  household size typed beside it that cannot be read holds the submission back, and the reason shows
  under the field. A household is 1 to 12 people; the service refuses any other size.
- **Programme.** The categories come from the model's own vocabulary, so the page cannot offer a
  term the service would refuse. A use laid over the other uses, such as energy, is not offered,
  because it takes no land from them. Choosing one takes an equal share and leaves the rest in proportion;
  dropping one gives its share back; setting one moves the difference across the others. The shares
  always describe the whole parcel, as whole numbers that add to a hundred.
- **Parcel.** Place a draft square of the stated area and drag its corners, or click corners onto
  the map; dragging the handle at the middle of a side adds a corner there. The drawn area is measured on the sphere — flat arithmetic reads a northern parcel at
  nearly twice its size — and compared with the stated area; within tolerance the two read as a
  match, outside it the page says how far apart they are. The boundary is posted with how it was
  obtained, as a term the model declares, so a generated square never reads as a surveyed boundary.
- **Hazards.** Every hazard the model names is offered, and every one starts unreported, so a blank
  row means the person saw nothing of it. A level marked can be cleared again. A model that names no
  hazards shows the step with nothing to mark rather than hiding it.
- **Sending.** The submission goes once the contact's address is verified: **Send a code** asks the
  intake service to mail one, and entering it posts the submission.

**From the public site**, a member of the public submits through the site study's pages, which hold
no sign-in to the console and talk to the intake service alone. The Location page posts the
submission when its site is confirmed, and one submission for each site when several sites of one file
are confirmed together. Once the site is confirmed, the Location page also offers
**Add data layer**, which reads a KML, KMZ, GeoJSON or GPX file, asks for a kind for each named
feature from the layer kinds the model declares, and sends the file with those kinds only when every
feature has one; removing a sent file removes the layer features it brought.

### 58. Reviewing what has arrived
The land-intake template declares a **Submissions** page, listed in the rail with the model's other
pages. It lists what has arrived in this model: when, what it proposes, and what has been decided
about it — **Waiting** for no decision. Decided rows leave the queue; **Show decided** brings them
back.

![The Submissions page with Show decided ticked: one submission waiting with a Promote and a Reject button, and one already rejected](assets/trellis-submissions.png)

- **A button for each decision the model holds.** The buttons are the Things under the
  `SubmissionDisposition` kind, each labelled by its wording, so a disposition added to the model is
  offered with no change to the page. A press relates the submission to that disposition along
  `resolvedAs` and records when the decision was made; the row leaves the queue and stays gone,
  because the decision is in the model rather than on the page. **Reject** is the button of the
  disposition that names a retention period.
- **Promote** is listed by hand, and asks its questions on the row: the template, what travels with
  the site — the predicates the land-intake template marks as followed by a promotion — and the
  project's name. Its route copies the site the submission proposes, never the record of the
  arrival, into a project model built from that template, and records the decision once the copy has
  landed, so a refused copy leaves the submission waiting. Promoting the same submission twice
  produces one project and one decision, because the server derives the project's identifier from
  the submission.

The same work is `submissions list`, `decide`, `reject` and `promote` in Taproot, so a staging model
can be worked from a browser or a terminal; `decide` records any disposition the model holds.
Clearing rejected submissions once their period has run is `submissions dispose`, a retention pass
with no page.

### 59. Keyboard and mouse reference
| Input | Action |
| --- | --- |
| Scroll | Zoom, centred on the pointer |
| Drag the background | Pan |
| Click a node | Select it, open its panel |
| Click a relationship | Select it, open its panel |
| Click the background | Deselect all, close panels and menus |
| Right-click a node | The node menu |
| Right-click the background | The predicate menu |
| Double-click a node | In cluster mode, show all its relationships |
| Hover a node | Brighten its relationships |
| Escape | Close any menu |

Two habits pay off. Start with the whole graph, then cluster by one predicate at a time. Search
`Home-1, Home-5` to see what two Things share. The graph layout reads how hard it pulls and pushes from the model's
display settings, so a model whose graph settles too tightly or too loosely is tuned there rather
than in the console.

### 60. Taproot, the command line
Taproot is an interactive shell with command history and line editing, running against a Mycelium
over its request interface. It needs a key, read from the file the `VOS_API_KEY_FILE` environment
variable names, holding the key and nothing else. The key itself is never on the command line or in
the environment: a command line is readable by every program on the host for as long as the shell
runs, the shell writes it to its history file, and an environment variable passes to every program
started from the shell, while a key keeps working until somebody revokes it. The first start wrote a
key to `bootstrap-credentials.txt`; an administrator creates more (chapter 74).

```bash
printf '%s' 'vos_ak_...' > ~/.vos-key && chmod 600 ~/.vos-key
export VOS_API_KEY_FILE=~/.vos-key
cd vos.Taproot
dotnet run
```

```text
 __     ___ _ _                   ___  ____
 \ \   / (_) | | __ _  __ _  ___ / _ \/ ___|
  \ \ / /| | | |/ _` |/ _` |/ _ \ | | \___ \
   \ V / | | | | (_| | (_| |  __/ |_| |___) |
    \_/  |_|_|_|\__,_|\__, |\___|\___/|____/
                      |___/
              C L I
VillageOS CLI - Connected to Mycelium at https://localhost:7243
Type 'help' to see available commands.
Successfully authenticated with Mycelium.

>
```

| Setting | How |
| --- | --- |
| The server's address | `--mycelium-url=https://host:7243` on the command line, else `VOS_MYCELIUM_URL`, else `https://localhost:7243` |
| The key | The file `VOS_API_KEY_FILE` names, only. A name with no file there stops Taproot, saying so |
| A development server's self-signed certificate | `VOS_INSECURE_TLS=true` — never in production |

The key is exchanged for a short-lived pass, renewed on its own. Up and Down recall earlier commands.
`help` prints the whole reference, grouped as the next chapter groups it; `exit` leaves. Taproot
reports each session and every command to the server, so a model that names recipients for operator
alerts hears of them; a password, key or token typed on a line is masked before the line is reported.
A command that fails or is refused prints its reason after `Error: ` and is reported as failed.

**Naming a Thing.** Wherever a Thing is named you may give its identifier or its name. The name is
matched exactly, case included, so two Things whose names differ only in case are two different
names, not an ambiguous one. A name shared by two Things is refused with both identifiers listed. Add
`--showguids` (or `-g`) anywhere in a command to print identifiers beside names. Timestamps are
written `2026-01-15T12:30:00Z`, in universal time, or as `now`. A day alone, `2026-01-15`, is its first
instant. A date in another form, such as `03/04/2026`, is refused, because readers take it for
different days.

**Text with a space.** Put double quotation marks around a name, a value, a criterion or a path that
holds a space: `set "Site Study" note "Holds the winter rain"`. An option's value is quoted after its
equals sign: `--type="Site Study"`. The marks are not part of the text; a mark inside a word, as in
`12"`, is. A mark that is opened and never closed is refused, and nothing is sent. A JSON body and the
reason of `retry call` or `pipeline cancel` are the rest of the line, sent as typed. A new name, a
criterion to validate and the file of `apply` are the rest of the line too, and marks around the
whole of it are taken off.

### 61. The commands
| Command | What it does |
| --- | --- |
| `create thing <name> [--archetype]` | Create a Thing; with `--archetype`, as a kind other Things can be typed by. Which it is cannot be changed afterwards |
| `create property <thing> <name> <type> <value>` | Add a property; the types are `string`, `int`, `long`, `double`, `float`, `decimal`, `bool`, `datetime`, `guid` |
| `create rel-property <relationship id> <name> <type> <value>`, `delete rel-property <relationship id> <name>` | Add or remove a property on a relationship |
| `create relation <subject> <predicate> <target>` | Create a relationship |
| `rename <thing> <new name>` | Rename in place, keeping the identifier and every relationship; the name may contain spaces |
| `retype <thing> <kind>` | Repoint a Thing's `is` to another kind; a Thing not created as a kind is refused |
| `delete thing <thing>`, `delete relationship <id>`, `delete property <thing> <name>` | Remove |
| `get thing <thing>`, `get relationship <id>` | The Thing as structured text; a relationship with its properties, by identifier, since a relationship has no name |
| `set <thing> <name> <value>` | Set a property |
| `find thing <pattern>`, `find relationships <thing>` | Find by name; a Thing's relationships in both directions |
| `list things [--type=<kind>] [--within=<thing>] [--limit=N] [--properties=a,b] [--name=x,y]` | Things narrowed to a kind, a container, a count, some properties or some names; with no option, all of them |
| `list relations`, `list predicates` | Every relationship; predicates with how often each is used |
| `query property <name> <value>`, `query predicate <name>` | Things by property value; relationships by predicate |
| `query stats` | Counts of Things, relationships, predicates, properties and handlers, and the most-used predicates |
| `temporal snapshot [instant]` | The whole model at an instant |
| `temporal at <thing> <instant> [--inherited] [--deleted]` | A Thing as it stood then; with `--inherited`, also the values it took from its kinds; with `--deleted`, a Thing deleted since is found too |
| `temporal history <thing> <property> [from] [to] [--limit=N]` | Every version of a property; with `--limit`, only the newest N values |
| `temporal history <thing> <property> <from> --by=<period> --function=<function>` | One figure for each `hour`, `day`, `month` or `year` up to now: `Average`, `Min`, `Max`, `Sum` or `Count` |
| `temporal changes <since> --things=a,b [--properties=a,b] [--predicates=a,b] [--limit=N]` | What changed on those Things after an instant, and the relationships made or withdrawn along the predicates named; `--kind=<kind>` in place of `--things` takes every Thing of a kind, `--within=<thing>` only those inside one. Where neither properties nor predicates are named, every property the kinds declare |
| `temporal mutations [thing \| rel <id>] [from] [to]` | Every property change, model-wide or for one object |
| `range create <thing> <name> <criterion>` | A range, its limits written in the criterion; with `--preview`, which Things would enter or leave the state, tried on a few Things of a kind, and nothing written |
| `range list <thing>`, `range get <thing> <name>`, `range delete <thing> <name>` | Own and inherited ranges |
| `range list relationship <id>`, `state relationship <id>` | The ranges a relationship carries of its own, and its current states |
| `range validate <criterion>` | Whether a criterion parses, and where it went wrong |
| `state <thing>` | The states a Thing holds and every range's evaluation |
| `state query <state> [--type=] [--within=] [--limit=] [--properties=] [--name=] [--also-in=a,b] [--not-in=c] [--include-archetypes] [--count]` | Every Thing in a state, narrowed as `list things` is, and further to those also in or not in other states; kinds left out unless asked for; `--count` prints how many alone |
| `state history <thing> [start] [end]`, `state occurrences <thing> <state> [start] [end]` | Each change of state the platform records for a range that keeps state history — when, what was entered and left, and the property change that caused it — and each spell spent in one state, an open one named as such. `state history` prints the window, then `Keeps no history: <ranges>.` when any range of the Thing keeps none, then each change; with no change it says `No state changes in the window.`, or `No range on <thing> keeps state history.` when none does. `state occurrences` answers `'<state>' keeps no history on <thing>.` for a range keeping none, and refuses a name that is no range of the Thing with `Error: <thing> has no range '<state>'.` |
| `engines [ranges \| derived]` | What the two engines carry, and each engine in detail |
| `snapshots` | What subscription snapshots have cost against the writers |
| `list handlers`, `list services` (`list agents`) | Every connection bound to a service with what the platform resolves for it; every registered service with its running state, endpoint, health, request statistics (count, average milliseconds, errors, last request) and, while running, its process id, whether it was started outside the Mycelium and its last contact; a failure count when not zero |
| `start service <service>`, `stop service <service>` | Start a service's process; stop it |
| `call endpoint <subdomain> <json>`, `call service <handler> <json>` | Post the rest of the line as a JSON body to the endpoint service at that subdomain, or to the handler's service (started if needed), and print the answer, formatted when it is JSON; a body that is not JSON is refused before anything is sent, and a service answering with an error status is reported as `Error:` followed by its status and body |
| `retry call <recordId> [reason]` | Ask the platform to send a Failed or Blocked call again, with the rest of the line as the reason it keeps in the record's history, and print its answer; a `409` is reported as "The call was not retried" and a `403` as "may not change the model", each beside the platform's words |
| `pipeline list`, `pipeline run <pipeline> [json parameters] [--wait]`, `pipeline cancel <run-id> [reason]`, `pipeline history <pipeline>` | Every pipeline, found through the role that binds its archetype; start a run through the orchestrator (`--wait` prints the per-node result instead of the run id); write a stop request for a run that is running, waiting or trying; the runs, found along the predicate the `RunOf` role binds, newest first, a run started by a request ending with `request <id>`, the request-log entry it started from |
| `requests latest [--limit=N] [--connection=<connection>]`, `requests follow [--for=SECONDS] [--connection=<connection>]`, `requests download [--hour=yyyyMMddHH] [file]`, `requests show <request-id>` | The request log: the newest requests the server passed to services in the last day; entries as they are recorded for the given seconds (default 30); one hour's file; one entry in full, or that it is no longer kept once past the log's retention period. A connection is named by identifier or by a unique name |
| `events watch [--for=SECONDS]` | Each model event as it arrives — time, name, payload — for the given number of seconds (default 30), then return; a watch that received nothing says so |
| `logs tail [--lines=N] [--service=name]`, `logs follow [--for=SECONDS] [--service=name]`, `logs download [--service=name] [file]` | The last lines of the Mycelium log, or of the named service's log; lines as they are appended for the given number of seconds (default 30); the whole current log file saved into the working directory, under the platform's file name unless one is given |
| `serialize [file]` (`seed`) | Export the model as a seed, to the screen or a file |
| `deserialize <file>` | Replace the model from a seed |
| `plant <file> [mode] [--ringbuffer=N] [--samplerate=N] [--sampleseconds=N]` | Import a seed and set every property's retention |
| `apply <file>` | Merge a fragment into the live model |
| `ingest <file.ifc> [--new] [--name=] [--url=]` | Upload a building model to Xylem, merging or replacing |
| `seeds list`, `seeds status`, `seeds load <name>`, `seeds save <name>`, `seeds reload` | The seed library and the startup load |
| `model list`, `model switch <id or name>` | The models the server holds; move the session to another |
| `config mode [Mode]`, `config mode get <thing> <property>`, `config mode set <thing> <property> <Mode>` | Retention: the default, and one property's. With the default, `--versionsinmemory=N` and `--secondsinmemory=N` set for the whole model how many versions a full-history property keeps in memory and for how long; one property's mode refuses them |
| `mycelium status`, `mycelium endpoints` | Startup progress, then each connection whose service is unhealthy, unreachable or failing; the request connections the model registers |
| `submissions list`, `submissions decide <disposition> <id>`, `submissions reject <id>`, `submissions promote <id> <template> <predicates> <name>`, `submissions dispose <predicates> [--preview]` | Review — `decide` records any disposition the model holds — and the retention pass, which with `--preview` shows what would go and removes nothing |
| `user list` | Every account, its role, the models it may enter, whether its password must change, and when it was created |
| `user active` | How many accounts are active now, then each one with when it was last seen and whether it is still connected. Active means a request open now, or one in the last five minutes, made with the account's own credentials; services and API keys are not counted |
| `user create <username> <role> [<model name>]` | Add an account, prompting for its first password, which the person must change at first sign-in |
| `user grant <username> <model name>`, `user revoke <username> <model name>` | Let an account enter a model, or take one off it; the model's name is the rest of the line |
| `user role <username> <admin\|editor\|viewer>` | Change an account's role |
| `user reset-password <username>` | Set a password the person must then change, prompting for it |
| `user delete <username>` | Remove an account |
| `user change-password <user id>` | Change your own password, prompted for, never on the command line |
| `clear model`, `shutdown` | Remove every Thing and relationship; stop the server and every service |
| `pwd`, `cd <path>` | The working directory files are read from and written to |

### 62. Things, properties and relationships from the shell
```text
> create thing Forest
Created Thing: Forest

> create property Forest biomeType string Temperate
> create property Forest carbonLevel int 30

> get thing Forest
{
  "Id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "Name": "Forest",
  "Properties": { "biomeType": "Temperate", "carbonLevel": 30 }
}

> set Forest carbonLevel 35
Set carbonLevel = 35 on Forest
```

A search over the village seed, as the console printed it:

```text
> find thing Community
Found 8 thing(s) matching 'Community':
  CommunitySolarField
  CommunityBattery-2
  CommunityCompost-2
  CommunityFoodForest
  CommunityCenter
  CommunityBattery-1
  CommunityBuilding
  CommunityCompost-1
```

A relationship joins a subject to a target through a predicate, and the predicate is a Thing you
create first:

```text
> create thing Watershed
> create thing part_of
> create relation Forest part_of Watershed
Created Relationship: Forest --[part_of]--> Watershed

> find relationships Forest
Relationships for thing 'Forest':
  As Subject (1):
    Forest --[part_of]--> Watershed
  As Target (0):
    (none)

> list predicates
Predicates (1):
  part_of (used in 1 relationship(s))
```

A Thing made, related, listed and removed again, as the console printed it:

```text
> create thing Catchment-Test
Created Thing: Catchment-Test
> create relation Catchment-Test feeds CommunityCenter
Created Relationship: Catchment-Test --[feeds]--> CommunityCenter
> find relationships Catchment-Test
Relationships for thing 'Catchment-Test':
  As Subject (1):
    Catchment-Test --[feeds]--> CommunityCenter
> delete thing Catchment-Test
Deleted thing Catchment-Test
```

`query property biomeType Temperate` lists every Thing with that value; `query stats` gives the
model's counts and its most-used predicates.

### 63. Time from the shell
```text
> temporal snapshot 2026-01-15T12:00:00Z        # the whole model as it stood
> temporal at Forest 2026-01-15T12:00:00Z       # one Thing, with its relationships then
> temporal history Forest carbonLevel           # every version, oldest first
{
  "Versions": [
    {"Timestamp": "2026-01-01T10:00:00Z", "Value": 25},
    {"Timestamp": "2026-01-15T14:30:00Z", "Value": 30},
    {"Timestamp": "2026-02-01T09:00:00Z", "Value": 35}
  ]
}
> temporal mutations Forest 2026-01-01T00:00:00Z 2026-01-31T23:59:59Z
```

`temporal mutations` on its own covers the whole model; `rel <id>` asks about a relationship.
Naming no window asks about everything still kept. A property that keeps only its current value has
no history to answer with. One Thing's changes after a property was edited, as the console printed
it:

```text
> temporal mutations CommunityCenter
{
  "ObjectId": "8bae0512-37ad-4ee1-b33c-4753c8710a5d",
  "ObjectName": "CommunityCenter",
  "Mutations": [
    { "Timestamp": "2026-09-20T12:16:48.691831Z", "PropertyName": "capacity_people",
      "OldValue": "220", "NewValue": "240" }
  ]
}
```

### 64. Ranges and states from the shell
```text
> range create Sensor overheating "temp > 100"
> range create Sensor nominal "temp >= 20 AND temp <= 80"
> range validate "temp >> 100"
Error: Invalid criteria: Parse error at position 5: Unexpected character '>'

> state Sensor
{
  "CurrentStates": ["overheating"],
  "RangeEvaluations": [
    {"RangeName": "overheating", "IsActive": true,  "Criteria": "temp > 100"},
    {"RangeName": "nominal",     "IsActive": false, "Criteria": "temp >= 20 AND temp <= 80"}
  ]
}
> state query overheating
```

A range declared and the Thing's states read back, as the console printed it — the answer carries
the comparison the criterion makes, which is what a page's verdict sentence reads its target from:

```text
> range create Catchment-Test enough-trees trees>=100
{
  "Name": "enough-trees",
  "Criteria": "trees>=100",
  "IsInherited": false,
  "Bindings": [],
  "Comparisons": [ { "PropertyName": "trees", "Operator": ">=", "Value": 100 } ]
}
> state Catchment-Test
{
  "ObjectName": "Catchment-Test",
  "CurrentStates": [],
  "RangeEvaluations": [ { "RangeName": "enough-trees", "IsActive": false, "Criteria": "trees>=100" } ]
}
```

A range on a kind is inherited by every member and appears under **InheritedRanges** in
`range list`, named with the kind that supplies it. Chapter 24 has the language; two habits from it
matter here. Write `MATCHES` patterns with a dot for the decimal point, because a number is turned
into text in one fixed format before the pattern is tried. And guard a verdict with `IS KNOWN` and
give the unanswered case a range of its own, because every other comparison reads an absent value as
*not satisfied*, exactly as it reads a value that fell short:

```text
> range create "Site Study" EnergyNetPositive "percentOfConsumption IS KNOWN AND percentOfConsumption >= 100"
> range create "Site Study" EnergyNotAssessed "percentOfConsumption IS UNKNOWN"
```

### 65. The engines and the cost of reading
`engines` shows what the two engines carry for the current model — counting only; reading it
evaluates nothing:

```text
> engines
Reactive engines — Regenerative Village — Ecosystem Model
  Range evaluation        2924 ranges      3999 edges      3,5 MB
  Reactive computation       0 derived properties     0 members    0 B
  Total est. memory     3,5 MB

Drill in: engines ranges | engines derived
```

`engines ranges` lists each range with its owner, what it watches and its footprint; `engines
derived` lists each derived value with its owner, what it watches and how it is declared — a total
over a path (`Sum(area) over SolarArray reached by <-is`) or a formula. The memory figures are
arithmetic over documented per-unit costs: a trend to watch, not a measurement of the process.

`snapshots` shows what subscription snapshots have cost against the writers: how many were served,
how many had to be taken again because a writer changed the model's structure mid-walk, and how
many gave up and took the lock. The totals run from the server's start and are not per model, so
measuring one run means reading before and after it.

### 66. Services from the shell
```text
> list services
Microservices (2):
  consumes connection [Running]
    Endpoint: http://localhost:5620
    Health: Healthy
  WaterReserve [Stopped]
    Endpoint: http://localhost:5630
    Health: Unknown

> start service WaterReserve
> stop service WaterReserve
```

`list handlers` shows every connection bound to a service with the executable, run mode and trigger
the platform resolves for it. A service the model declares is shown stopped rather than removed
while its process is not running; a service that announced itself from outside is removed once its
health check fails three times. `stop service` ends a process the server started, or asks a process
started elsewhere to stop. `shutdown` stops the server and every service, and the shell loses its
connection.

### 67. Import, export, fragments and building models
```text
> serialize backup                # writes backup.json; the .json is added when missing
> deserialize mymodel.json        # replaces the model
Model loaded from mymodel.json
  Things: 15
  Relationships: 8
> plant seed.json RingBuffer --ringbuffer=50    # import and set every property's retention
> apply changes.json              # merge a fragment into the live model
Fragment applied from changes.json: 3 thing(s) created, 1 updated, 2 relationship(s) created.
> ingest building.ifc --url=http://localhost:6100 --name=Village
Ingested building.ifc: 1240 thing(s) created, 0 updated, 3180 relationship(s) created.
```

A fragment file is `{ "Name", "Things": [ … ], "Relationships": [ … ] }`. Applying it again
adds no second copy and is not refused, and the server resolves inheritance, so a
Thing may carry a value for a name it will inherit. An exported model carries each Thing's own
properties and its overrides keyed by the kind each overrides; loading one restores inheritance
without re-running any service. `ingest` uploads a building model to the Xylem service, merging by
default and replacing with `--new`, and waits for as long as the import takes; where the service
could not say how many Things and relationships it wrote, the line says that instead of printing
zero. `pwd` and `cd` say where files are read and written.

### 68. Seeds, models, retention and accounts from the shell
```text
> seeds list                 # the seed files in the server's seeds directory
Library seeds:
  {"name":"MarthasVineyard.seed.json","sizeMb":34.8}
  {"name":"PipelinePlayground.seed.json","sizeMb":0.1}
  {"name":"village.seed.json","sizeMb":2.4}
> seeds status               # how far the startup load has got
> seeds load village         # replace the current model with that seed
> seeds save backup          # write the current model there as backup.seed.json
> seeds reload               # discard the current model and load the directory again
> model list                 # every model the server holds
Available models:
  PipelinePlayground (905abcab-913a-5941-a3e8-a24570de383a)
  MarthasVineyard (8e9bafbd-07b8-5a0c-9997-cac2e8ccba9e)
  Regenerative Village — Ecosystem Model (373be6a2-997e-4f5f-bad5-d3a9e1560a71)
> model switch MarthasVineyard
> config mode                # the default retention, its sizes, and what full history keeps in memory
Property Mode Configuration:
  Default Mode:     FullHistory
  Ring Buffer Size: 100
  Sample Rate:      100
  Sample Seconds:   60
  Full-History Versions In Memory: 10
  Full-History Seconds In Memory:  3600
> config mode RingBuffer --ringbuffer=100
> config mode FullHistory --versionsinmemory=20 --secondsinmemory=7200
> config mode set Home-1 temperature SampledByTime --sampleseconds=60
```

**Accounts.** An account holds one role — `admin`, `editor` or `viewer` — and enters only the
models it has been granted; an administrator enters every model and needs no grant. Every `user`
command but `change-password` goes through the platform's administration route, the same route the
console's Accounts page uses (chapter 54), so the command line and the console
say and refuse the same things, and a refusal is written in the route's own words. Every password is
prompted for rather than taken on the command line, so none is left in the shell's history. Nothing
acts on the caller's own account except `change-password`. The command line has no command for
keys: they are issued and revoked on the API keys page (chapter 54) or over the request interface.
An account added, granted a second model, promoted and removed, with a
refusal, as the console printed it:

```text
> user create bo viewer Regenerative Village — Ecosystem Model
First password: viewer-first-sign-in
Added bo as viewer; they must choose a password at their first sign-in
> user grant bo MarthasVineyard
bo may now enter MarthasVineyard
> user role bo editor
bo is now editor
> user list
Account   Role     May enter                                                Password                     Created
admin     admin    every model                                              set                          2026-09-20
bo        editor   Regenerative Village — Ecosystem Model, MarthasVineyard  must change at next sign-in  2026-09-20
> user revoke bo MarthasVineyard
bo may no longer enter MarthasVineyard
> user delete nobody
Error: 404 Not Found: {"error":"There is no account named nobody"}
> user delete bo
Deleted bo
```

### 69. Measuring the platform itself
The platform can measure what it costs — processor, memory, request timing, what each engine holds
— as Observations on Things a model makes measurable, shown on a page any model can install by
applying one fragment. Because a reading is an ordinary property value, history, retention,
thresholds and totals work on it with nothing more to set up. The read and write counts and average times leave out event
streams, which stay open for as long as their reader is connected. Sampling is off until a
deployment turns it on, and a server started
without it writes one line saying so; that line is what to search the log for when the page is
empty.

![The Platform performance page, drawn from the platform's own samples](assets/trellis-platform-performance.png)

### 70. When something looks wrong
| What you see | Where to look |
| --- | --- |
| Every request is refused as unavailable | The server is still rebuilding from its record or loading seeds; the console shows the progress, and `seeds status` reports it. If start-up failed, the progress reads *Failed* and the server's log says why |
| The console says *not signed in* over a plain `http` address | Sessions need a secure `https` origin; use the server's own secure address or the reverse proxy |
| The console's stream light is red and reads *Connection lost* | The stream has failed, or has sent nothing for thirty seconds while the browser still shows it open; the console retries on its own, waiting at most half a minute between tries. Amber *Connecting…* is a stream being opened and is not a fault. A red **Mycelium** light means the server itself does not answer |
| A created Thing never appears on a page | The page's subscription did not cover it. A narrowed page is sent a Thing later typed into one of its kinds, whether named, marked or bound by a role, or reached by one step of a walk, but not one named by identifier or name, or reached by a deeper walk, after the page opened; those arrive on the next open |
| The graph never settles | **Freeze layout** and read it as it stands |
| Search finds nothing | Check the case-sensitive, exact-match and pattern toggles; a pattern gives `.` and `(` special meaning |
| Taproot: *Could not connect* | The server is not running, or the address is wrong: `--mycelium-url=` |
| Taproot: *The SSL connection could not be established* | The server presents a certificate the machine does not trust — a development certificate. Set `VOS_INSECURE_TLS=true` for development only; install a trusted certificate for anything else |
| Taproot: *Unknown command* | Commands are case-insensitive; `help` lists them |
| A refused sign-in or key | Get a fresh key or pass; search the server log for the refusal, which names the key, the reason and the caller |
| A service reads *Unreachable* | Its last health check got no answer. Check the server's log, where a service the server launched has its error output written when it exits, that its port answers, and its executable path |
| A dashboard figure shows a dash (—) | Nothing has written that property yet, or the page names something the model does not hold |
| A balance reads *not assessed* | Its input is unknown. Look for the service or discovery run that should have written it |
| The seed will not load | Run the validator (chapter 76): it names every problem in one pass |
| A range never activates | `range validate` the criterion; check the property values and the relationships the path walks. A criterion over a property nothing can supply answers false forever |
| "Unexpected token at position …" | A slip in a criterion: a missing quote, or a missing `AND` between two comparisons |
| "Cannot delete inherited range" | Delete it from the kind that declares it |
| State updates are slow | Many ranges reading one frequently written property, deep paths in criteria, or an oscillation; look for the unresolvable-cycle message in the log |

Every error the server answers carries a title, a status, a plain description and a trace
identifier that matches a line in the server's log.

---

## Part VIII — Installing and running it

*For the person who installs, configures and operates the platform.*

### 71. Two ways to get it
**From a release archive.** A build of the private repository publishes one archive holding the
server with the console already built in, the simulator, and the in-process test host. It needs
only the .NET runtime:

```bash
tar -xzf vos.Mycelium-<version>.tar.gz
cd vos.Mycelium
Seeds__Directory=/path/to/seeds VOS_ADMIN_PASSWORD_FILE=/path/to/admin-password VOS_MASTER_KEY_FILE=/path/to/master-key \
  dotnet vos.Mycelium.dll --urls http://localhost:7343
```

**From source.** Clone the two repositories side by side; the shipped seeds reach the services by
a path that climbs out of one repository into the other.

### 72. What you need
| Requirement | Needed for |
| --- | --- |
| The .NET 10 software development kit | The server, the tools, the command line and the C# services |
| Node 20.19 or later | Building the console; the building-model converter the importer calls |
| Python 3 | The seed generators, the simulator, the documentation tools |
| A modern browser | The console. Safari has limits the 3D viewer notes |
| Go, Rust | Only the example services written in those languages |
| Google Chrome | Only for rendering a guide to a printable document |

### 73. Build from source
```bash
# The server and its tools
cd VillageOS
dotnet restore
dotnet build

# The services and the command line
cd ../VillageOS-API
dotnet restore
dotnet build

# The console, built straight into the server's static directory
cd vos.Trellis
npm ci
VOS_MYCELIUM_WWWROOT=/absolute/path/to/VillageOS/vos.Mycelium/wwwroot npm run build

# The building-model converter, once, if you will import building models
cd ../../VillageOS/bim-fragments-converter
npm ci && npm run build
```

Without the console built, the server still answers requests and streams, and answers any other
address with a message saying how to build it. During console development skip the build and run
`npm run dev` in `vos.Trellis`, which serves the console on port 5173 and passes requests through
to the server.

### 74. The first start
```bash
cd VillageOS/vos.Mycelium
umask 077
printf '%s' 'choose-one-of-fifteen-or-more' > ~/vos-admin-password
openssl rand -base64 32 > ~/vos-master-key
VOS_ADMIN_PASSWORD_FILE=~/vos-admin-password VOS_MASTER_KEY_FILE=~/vos-master-key dotnet run
```

Each secret is read from a file its setting names, never from a value in the environment, which
every child process can read. A named file must be readable by its owner only (`chmod 600`), or the
start is refused. `VOS_ADMIN_PASSWORD` or `VOS_MASTER_KEY` given as a value stops the start, and the
message names the file setting to use instead.

The server listens on `https://localhost:7243`. On a first start with no accounts it:

1. Generates the key pair it signs every pass with, and keeps the private half in its data
   directory.
2. Creates the `admin` account. Its password is the one in `VOS_ADMIN_PASSWORD_FILE` if set, at
   least 15 characters, or the start is refused; otherwise a random one that must be changed on first
   sign-in. There is no weak default.
3. Creates a first administrator key. If the store holds no accounts but still holds that key in use
   — its accounts were all deleted — the old key is revoked, and the new one is the key the credentials
   file names.
4. Writes both credentials to `bootstrap-credentials.txt` in the data directory, readable by the
   owner only. Secure the file and delete it; the first key can be revoked on the API keys page once
   nothing uses it.

The master key, named by `VOS_MASTER_KEY_FILE`, encrypts the account store and the signing key on
disk. Without it the start is refused, unless `Auth:AllowPlainTextSecrets=true` says plain text
is meant; then they are written in plain text and the log says so. Set it in any real deployment and back it
up in a secret store, because losing it means the encrypted files cannot be read. Either way, both
files are readable and writable by their owner only, and a signing key file that cannot be read
stops the start rather than being replaced.

Startup continues in the background while the server is already reachable: it rebuilds every model
it finds in its persistence directory, loads every seed file in the seeds directory, and only then
marks itself ready. On a blank system there is nothing to rebuild and, until you add one, nothing
to load. Stop it with `Ctrl+C`, or with the shutdown route, which stops every service first.

### 75. Giving it a model
![What happens the first time a seed loads](assets/field-guide-seed-load.svg)

Four ways, all reaching the same loader:

| Way | When |
| --- | --- |
| Put a seed file in the seeds directory and start the server | The usual way; every seed there loads at start, each as a model of its own |
| Load a seed from the library while running: Load a Seed in the console | To replace the model without restarting |
| `deserialize` in Taproot | From a terminal or a script |
| Create a model from a template | To add a model beside the ones loaded, built from a template in the `templates` folder under the seeds directory |

The seeds directory holds live models; `templates/` beneath it holds templates, which are copied
rather than loaded.

**The second start, and every one after.** The server finds each model's record on disk, loads its
newest checkpoint, applies every change recorded after it, and skips the seed file. Nothing about the seed
file matters any more; editing it changes nothing. To reload a changed seed, move the model's data
aside first.

### 76. Making a seed
| Way | Use it when |
| --- | --- |
| **By hand** (chapter 19) | The model is small, or you are learning what a seed is |
| **The demonstration generator** in the private repository's tools: a regenerative village with homes, energy, water, waste and transport, and a consumption simulation wired to the energy pool | A demonstration, or the pattern to copy for a generator of your own |
| **The building-model importer**: reads a building model in the Industry Foundation Classes format and writes a seed holding its spatial hierarchy, every element, type objects, materials and quantities, and optionally the render file the 3D viewer draws | A project that starts from a building model |
| **The importer with templates**: the same seed with the site analysis merged in — kinds matched onto elements by their class or name, the study with its assumptions, formulas and the ranges that judge each result, the connections the platform's own services are reached through, the page | A site to be analysed |
| **A template-only import**: the templates as a seed with no building model | A model whose facts arrive from submissions rather than a building model |
| **Export from a running model**: `serialize` in Taproot, or save in the console's seed library | Keeping a copy of a model you edited by hand, or moving one between servers |
| **The pipeline playground generator** in the public repository's tools | Exercising the pipeline editor |
| **The layout importer** in the public repository's tools: builds a containment tree — a site, its rooms, the places within — from a naming pattern and a list of names, and applies it as one fragment | A physical structure measured off a drawing |
| **The simulator** in the public repository's tools: plays a timeline of changes against a live server at a chosen speed | Animating a model as if people and sensors were acting on it |

```bash
# A seed from a building model, with the site analysis merged in
dotnet run --project vos.Tools.ModelIngest -- --ifc AlderHollow.ifc --name "Alder Hollow" --profile analysis \
  --template vos.Tools.ModelIngest/platform.template.json \
  --template vos.Tools.ModelIngest/site-analysis.template.json --template vos.Tools.ModelIngest/alder-hollow.analysis.template.json \
  --seed vos.Mycelium/seeds/AlderHollow.seed.json
dotnet run --project vos.SeedValidate -- --fix vos.Mycelium/seeds/AlderHollow.seed.json
```

Every generator ends with the validator's `--fix`, which moves a value a Thing holds under a name it
also inherits into that Thing's overrides, and then checks everything chapter 19 lists. A seed the validator accepts is a seed the server loads.

**Templates that ship.** The shared site analysis (the study kind with the technology's
assumptions, every output declared with its type and no value, the formulas and totals, the
ranges that judge each result, the water demands served in turn, the climate zones); the land-intake template (what
a submission is made of, and the vocabularies a form offers); the open-data sources every project
shares; and the basemaps a map may draw on. A project's own template adds its match rules, its
site-specific figures and its page, and is read after the shared one.

Exporting from a design tool: export in the IFC4 Reference View with base quantities, property sets
and type information included. Low coverage in the result almost always means an export setting
left off.

### 77. Services in a deployment
The server launches a service as a child process when something first needs it, or at load when
the service is marked to start automatically. Which program that is, and with which arguments, stands on
the service's **launch settings**, a Thing the service or its prototype names, which only an administrator
reads or changes. The executable path is stated once on the launch settings
kind as a template with a placeholder for the program's name, and each prototype's settings supply only the
name; a deployed layout changes that one value and nothing else. Every launched service listens only
on the local machine and is reachable only through the server. On shutdown the server stops every
service it started and asks every other known service to stop, and reports any that did not.

### 78. Serving it to people
![A deployment: one proxy hears the internet; everything else answers only on the machine itself](assets/field-guide-deployment.svg)

**One host, one proxy.** The reference deployment puts a reverse proxy in front: one hostname
sends `/feedback` to the feedback relay, `/intake/sites` to the intake service, so an editor can change a
submitted study from the console, and every other path to the server, over a secure connection
whose certificate the proxy checks; the server answers its API and serves the console and any further
console its settings name. A second hostname sends everything to the intake service. The proxy obtains its own
certificates. Every service answers only on the machine itself and is unreachable except through the
proxy; the server itself never reads a request's host name.

**The feedback relay** takes a bug report or an idea from a signed-in person's report panel and files
it as a work item in Azure DevOps, with the screenshot attached. It checks the caller by presenting the
caller's own pass to the server, on a route every signed-in caller may read, and accepts only a
person's pass — never a key's or a stream's — so a report cannot claim a model its pass does not
reach; the server is what decides, because the server replaces its signing keys over time. Where
reports are filed is read from its `appsettings.json`, or from the one in the folder `--contentRoot`
names for a deployment filing into another organisation: `DevOpsOrganization` is the organisation's
address, and the `Destinations` section names, per application, the project, the area path, the
work-item type a bug and an idea each become, and any tags; an application the section does not name
is refused. `DevOpsAccessToken`, a personal access token with work items read and write, comes from
configuration or the environment, never the command line. Reports are counted per address before the
caller is known, a report is capped in size, and `--allowedOrigin` names any page allowed to call it
across origins. `--pathPrefix=/feedback` makes it answer requests that still carry that prefix, for a
proxy that routes a path but cannot remove it, as a tunnel connector does; the example proxy removes
the prefix and needs no flag. The report panel is part of the console; it is also built on its own
(`npm run build:feedback-widget`) as one module a page with no build step can load.

**The intake service** is the one service that takes requests from strangers. It is started with
the addresses the public pages are served from, and with a mail host and sender, because a
submission is accepted only from somebody who answered a code sent to their address; it refuses to
start without either. Its credential is a service key with no expiry, confined to the intake model and naming
the intake service's Thing, so it carries that service's grants and reaches no project
model. The proxy passes the caller's address on, because submissions are rate
limited per source. `--pathPrefix=/intake` makes it answer requests that still carry that prefix, for a
proxy that cannot remove it.

**The public pages** are a build of their own that carries no sign-in to the console and no part of
the signed-in console. The build is the site study, whose `index.html` asks for an address and a
project name, sends a code to the address, and opens the study under the ticket the code is spent on:

```bash
cd vos.Trellis
VITE_INTAKE_URL=https://intake.example.org npm run build:public
```

The output directory is the whole deliverable and can be placed at any path on a public site. The
address the pages post to is fixed when they are built; the origins the intake service answers are
set when it starts; the two have to agree.

**A machine with no public address** — a laptop behind a router, a workstation on an office
network — serves the same hostnames through a tunnel: a small connector program keeps an outgoing
connection to a tunnel provider, requests for the hostnames come down that connection, and nothing
on the router is opened. The deployment guide beside this one walks the account holder through it.

### 79. What is on disk, and what to protect
| What | Why it matters |
| --- | --- |
| The data directory: the account store, the signing key, the first-start credentials | Every account and every key that can be trusted |
| The seeds directory, and `templates/` beneath it | The seed a model was planted from is not needed to restart it, but is needed to plant it again elsewhere |
| The persistence directory: per model, its record of changes, its checkpoints with the lifetimes of the Things and relationships they left out, and the closed history files | The record of every Fact, and the only copy of every reading, and of every deleted Thing once the part of the record that held it has been cleared |
| The asset directory: the bytes kept for every ticket a property holds | The only copy of each kept image or file; a property holding its ticket names it and does not hold it |
| The master key | Without it the encrypted files above cannot be read |

Back up the data directory, the persistence directory, the asset directory and the master key. A seed builds the model
once; a later version of it can be merged into the running model with
`POST /api/mycelium/library-seeds/{name}/merge`, which adds only what the model never held and changes
nothing it holds.

### 80. Hosting the real server in a test
The release carries a test host that starts the real server inside a test process — real routes,
the real engines, real inheritance, real write rules — in milliseconds, over no network, so a
project that uses the platform tests against the platform itself rather than an imitation of it.
One import wires a test project to it; the host loads a seed you name, creates its own
administrator account, and launches nothing.

### 81. An operating checklist
- [ ] Both repositories cloned side by side and built, or the release archive unpacked; the console built in
- [ ] `VOS_ADMIN_PASSWORD_FILE` and `VOS_MASTER_KEY_FILE` set, each naming a file only its owner can read; the first-start credentials file secured and deleted
- [ ] The seeds directory holds the models to serve, and `templates/` the templates to create from
- [ ] Every seed passed the validator before it was placed there
- [ ] The service kind's executable-path template matches the deployed layout
- [ ] The reverse proxy routes the server, the console and the intake service, and forwards the caller's address
- [ ] The intake service has its origins, its mail host and its confined key
- [ ] Backups cover the data directory, the persistence directory, the asset directory and the master key

---

## Part IX — Inside the console

*For engineers working on Trellis, and for anyone authoring the pages a model publishes. Denser by
design; the page-authoring contract is here in full.*

### 82. What it is built with
Trellis is a single-page web application written in TypeScript on React. The graph is drawn with a
renderer that draws on the graphics card, over a graph in which the same pair of Things may be joined
by several relationships, each with a direction. It is laid out by a simulation that pulls related
Things together and pushes the rest apart, running on a background thread of the browser so the page
never stalls while it settles. The building model is drawn with a 3D library over the fragments file the
importer writes. The map is drawn by a vector-tile map library. Page state lives in small stores;
sign-in state in a context. Everything reaches the server through one client that signs in, renews
its pass in the background at four-fifths of its lifetime, and asks for a pass for the new model
when the model changes.

The console reaches four addresses, each from a build-time setting: the server (`VITE_BROKER_URL`,
empty for same-origin through the development server's proxy), the building-model upload service
(`VITE_INGEST_URL`, without which the Model page's upload is hidden and the page points at the
command line), the intake service (`VITE_INTAKE_URL`, without which the land-intake form's submit
button stays disabled), and the feedback relay (`VITE_FEEDBACK_URL`, `/feedback` on the same host by
default; `off` hides the report button). An editor's change to a submitted study goes to the intake service
by a path on the console's own host, `/intake`, unless `VITE_SITE_CHANGES_URL` names another address.
Intake has its own address rather than the server's forwarding route on purpose:
that route resolves where to forward from data in the model, so anything the model named would be
within reach of whoever could call it.

### 83. How the code is organised
One directory, one job; tests sit beside the code they test.

```text
vos.Trellis/
├── index.html, vite.config.ts     the signed-in application, and its development proxy
├── public-study.html, vite.public.config.ts
│                                  the public pages, built on their own
└── src/
    ├── main.tsx, App.tsx          the root, the router, the sign-in gate, the theme
    ├── types/                     the wire shapes Tendril does not hold: basemaps,
    │                              connections, engine metrics, subscriptions
    ├── api/                       the client, one module per server area, and the
    │                              broker reads Tendril's binding reader asks through
    ├── hooks/                     the stream, the loaded model and its live updates
    ├── stores/                    selection, the live model, the feed, the map, the theme
    ├── utils/                     pure functions: the graph mapper, search, clustering,
    │                              formatters, parcel geometry, map links, the composer
    ├── pages/                     one component per route
    ├── intake/                    the land-intake wizard
    ├── publicPages/               what a public page reads its findings with, and the
    │                              test that keeps signed-in code out of the public build
    ├── feedback/                  the report panel, also built on its own
    ├── pipeline/                  the pipeline editor's model, validation, undo history
    ├── i18n/                      one file per language
    └── components/                layout, graph, panels, dashboard widgets, pipeline,
                                   model viewer, map, auth, common
```

The page reader and the widgets that write are a package of their own beside it, `vos.Tendril`,
so another application draws a model's pages the same way. The console uses its source from the
folder.

```text
vos.Tendril/
└── src/
    ├── types/                     the wire shapes: Things, relationships, ranges,
    │                              temporal answers, page descriptions
    ├── api/                       the page-binding resolver, the platform's roles, and
    │                              where a press posts
    ├── hooks/                     resolving a binding again when what its answer reads moves
    ├── widgets/                   the action list, the form and the fields they ask for
    ├── wording/                   a figure in words: numbers in a format, a verdict's
    │                              sentence, where a value came from, what each chart
    │                              draws, a widget read out
    ├── design/                    the page check and what it rests on: the binding kinds,
    │                              the kind of a row, the slots a widget still waits for,
    │                              whether a kind holds a property
    ├── utils/                     effective properties, a value's origin, finding a range
    └── i18n/                      Tendril's own words, in every language the console offers
```

### 84. Drawing the graph
The model is loaded once — the Things, narrowed to the properties the model's display settings say
its pages are drawn with, and the relationships — into the model store, and the stream keeps that
store current. The graph mapper turns the store into the renderer's graph:

- **Classification.** A Thing used as a predicate, or carrying a service's port, is a
  predicate node. A Thing that is the target of an `is` is a kind node. Everything else is a member.
- **Colour** is data-driven throughout. Members are coloured by the classifying property the
  display settings name (the building element class by default) through a fixed table, falling
  back to a colour worked out from the kind's name, so a new kind is distinct with no configuration.
  The classifying value is read through the override store, because a member that shares a name
  with its kind holds its value as an override rather than an own property. Relationship colours come
  from the display settings' predicate colours, else a colour worked out from the predicate's name, through one function shared with
  the predicate menu.
- **Size** follows incoming relationships only.
- **Logical Things** — those without geometry — are marked after the graph is built, each with the
  nearest geometry-bearing neighbour as its parent, and revealed on demand.
- **Layout** runs the simulation on its background thread for every graph, whatever its size, with the
  strengths read from the display settings (`LayoutRepulsion`, `LayoutGravity`,
  `ClusterRepulsion`). No simulation runs while the graph is empty: a thread with nothing to place
  exchanges messages as fast as it can and starves the page.
- **Clustering** uses the same layout: every node outside the active predicate is
  pinned, and only the active predicate's relationships pull, so members gather while the rest hold
  still.
- **Search** dims and hides through the renderer's display rules, without changing the graph; a match is widened to its direct
  neighbours and predicates so every visible relationship has both ends and a name.
- **Removals** clear the graph and load what remains in one step rather than removing one node at a
  time, because the renderer rebuilds its index of the whole graph on every single removal; hiding most of a large model one node at a
  time would lock the page for long enough to look like a crash.

The display settings live on the Thing the `DisplaySettings` role binds, which every seed binds: the layout strengths,
the predicate colours (a map from predicate name to colour), the classifying property, the flash
effects on a live change, the decimal precisions, and which properties a load sends.

### 85. The pages and their addresses
| Address | Page |
| --- | --- |
| `/` | The Dashboard page |
| `/operations/{page}` | A page the model publishes, one address each — the page's name run together, accents dropped, falling back to its identifier where two names collide — and, before them, the pages the platform declares for the signed-in account, read once per account on sign-in and drawn by the same renderer; `/operations` alone settles on the first |
| `/compose` | Compose |
| `/design`, `/design/{page}` | Design: a new page, or one of the model's opened for editing |
| `/intake` | The land-intake form |
| `/graph`, `/model`, `/temporal`, `/things`, `/properties`, `/logs` | As chapter 46 describes them |
| `/pipelines`, `/pipelines/{pipeline}` | The Pipelines page, open on the pipeline whose identifier the address names; `/pipelines` alone settles on the first pipeline in name order. An address naming no pipeline the model holds shows an empty canvas and says so, and a pipeline not yet saved shows `/pipelines` until its first save |
| `/pipelines/trace/{thing}` | The trace of a Thing on the Pipelines page (chapter 41) |
| `/requests` | The request log; `?connection=` narrows it to one connection and `?entry=` opens one request |
| `/consent` | A chat application's waiting request, named by `?request=`: the application by the name its administrator wrote, **Read only** and, where the server allows it, **Read and change**, with **Allow** and **Refuse**; the browser then goes where the server answers, and a refusal is shown in the server's words |
| `/connections` | The signed-in person's connections in use: what each was allowed, when, and when last used, each with **End**; linked beside sign-out. An ended connection is not listed |

Every address is drawn only after sign-in; a visitor who is not signed in sees the sign-in form whatever
they opened.

**The public pages are a build of their own** (`npm run build:public`), with their own entry pages,
reaching the intake service and nothing else. Its one page is the site study
(`public-study.html`, built as `index.html`), whose steps are Location, Data, Village, Layout and
Timeline in Pro and Location, Data, Village layout and Timeline in Lite. The edition is chosen in the
footer and kept per browser, Lite until Pro is chosen, and a step whose page is not built yet is
shown greyed. The steps, their order and the page each shows come from the land-intake template's
step chain. **Location**, the same in both editions, finds the site from one box that takes an
address or coordinates, then gives it a border in one of three ways: drawn on the map (a border that
crosses itself is refused), imported from a parcel file the intake reads (its largest polygon first;
a file of several lists each polygon by name and area, draws them all on the map, and adds the one
ticked in the list or pressed on the map to those chosen and makes it the border shown, named by it, while
unticking a chosen one or pressing it again leaves it out, the last one always staying; **Choose all** chooses every
polygon when the file holds no more than the form's most sites studied together, and a file holding
more says how many it holds and the most; a border
whose centre is more than 300 m from the site moves the site there, and the box then shows the site's
address, or its coordinates where it has none), or a plot pressed among the
register's plots in view from zoom 15. A drawn border is measured with the area method the form
names, an imported one reads the intake's own measure, and a plot reads the register's area. The
elevation is looked up for each finished border. **Confirm site** posts the submission, with the
email as the contact and no name, since the sign-in asks for none, and the site named after the parcel,
else the plot pressed, else the address, else the project, and keeps an imported file as a document of the submission.
With several polygons of a file chosen the button reads **Confirm 3 sites**, say, is greyed while more
are chosen than the most, and posts each chosen polygon in turn as its own submission, each keeping the
file. When one is refused part way, the page says how many sites were sent, and confirming again sends
only what is missing, under the same identifiers; loading the page again forgets what was sent. Where the
model declares no place for a file, the sites are confirmed and the page says that the file was not kept.
Once the site is confirmed, Location reads the page bound to the Location page role, and reads it
again every 15 seconds while a layer feature has no figure yet, or the site awaits discovery and
discovery has not stopped. The wait for figures lasts at most ten minutes; after that the bottom sheet
says "Figures have not arrived for some features." with a **Look again** button, which reads the page
once and waits another ten minutes. Sending a data layer or removing a sent one reads the page once and
starts the ten minutes again: a sent file's features are in the model as soon as the send is answered,
without figures, so the wait for figures takes them up. A drawer at the top right of the map
has three tabs: the page's title and subtitle; the layer kinds grouped by theme, each with a box that
hides its shapes when unticked and highlights them on hover; and each feature's figures under its kind,
nothing added up, with "not yet" where Watershed has written none. Until a data layer is added, that
tab says "No data layer has been added yet. Add one to see its features here." The map draws each
feature's shape.
The step's own content sits in a bottom sheet whose height the browser keeps; a double-click restores
the default.
**Data** opens in Pro once the site is confirmed and is not built in Lite. It reads the page bound to
the Pro Data page role once, under the ticket the study holds, which every step renews from each
answer and hands to the next. It draws the page's title, the section marked `facts` as one row of
figures, then the themed sections as cards with a strip under them (chapter 94). With several sites of
a file confirmed together, a row labelled "Sites studied" above the page names each, the first shown;
pressing another reads that site's page in its place, and the header names the site shown. A refusal is shown
in the service's words in place of the page. While the findings say the site awaits discovery, a line
under the title says discovery is still running and the step reads the findings again every 15
seconds; once they say discovery has stopped, the line says that some sources did not answer and
that missing values appear once someone asks for discovery again, and the step reads no more, as
the Land Intake guide describes. An input the page shows, such as a limit its figures are counted against, is
changed here as on the Village step.
**Village** opens in Pro once the model's step shows a page. It reads the page bound to the Pro Village
page role in the same way, and is the step where a person changes the study. An edit is drawn at once
and marked as not yet saved. The edits of one pause go to the intake as one request; the length of the
pause is the model's, and comes with the form options. Leaving the step sends what is still held. A
refused edit is dropped, the reason is shown beside its input, and the other edits of that request are sent
again. After an answered write the page reads the findings once, because the model works its figures out
again before it answers the write. A line says that the figures are being worked out until that read is
answered. If the read fails, the line says that they may be out of date, and the page tries again after 2, 4
and 8 seconds, until a read is answered. A drawer, closed at first, has a tab for each section the page
marks for it (chapter 89), and then the **Log** tab: every change to the study's inputs, newest first, each with its
time, the input in the page's language, and the value before and after. It is read when its tab is drawn and again after each answered write. Two buttons save
it: a table of the changes (CSV), and the changes with every input changed so far as it stood after each
step (JSON). The second holds inputs, not results, because the model works its figures out again from them.
**Sources and credits**, a button on every study page, opens a dialog listing the sources whose
properties the page's bindings read, each source once, however many of the site's Things it was called
about, each with the licence fields its `sources` part names
(`termsAddress`, `commercialUseAllowed`, `creditRequired`, each optional); each lookup the page called,
once, with its credit and licences from `GET /submissions/form`; each basemap's attribution; and the
libraries the console ships. The study page sets its own tab title, language, reading direction and
dark theme, since it is served with no application shell.
Every request after sign-in carries the ticket, renewed from each answer, so the page is counted
against the signed-in budget. The form's options are read once for each study and shared by its steps
and sites; reloading the page reads them again. A ticket lapses after 30 minutes without an answered request. A request
refused for its ticket brings back the sign-in, with the address and project filled in; the step and
topic stay open behind it, and the request is asked again once the person has signed in. A test reads the build's pages from `vite.public.config.ts` and walks every
import of every script they load, and fails if one leads to the server client, the signed-in state,
or anything behind sign-in. A public page can draw the model's own dashboard through the same
resolver and widgets the operations page uses, because the resolver opens no connection itself — the
reads a loaded model cannot answer (state membership, a Thing's ranges, the two temporal reductions,
a service) are asked of a small interface the application answers from the server and a public page
answers from the findings document it was handed (`src/publicPages/answeredFindings.ts`), through the
intake service under the page's ticket.

### 86. Reading properties in the client
The model store holds each Thing's **own** properties and its **stored overrides** — the shape the
list read returns — and not the inherited defaults a Thing never overrode; those are resolved on the
server.

- **Live pages** read own values and overrides merged in the browser, with the result kept per
  Thing, because it stays live with the stream and costs no request per Thing.
- **The detail panel and the property search** need the complete resolved view, inherited defaults
  included, and read it from the server: one Thing's resolved properties, or every Thing's in one
  call. The Pipelines page's call settings panel reads one connection's resolved view too, for the
  types alone (chapter 86a).
- **The declaration travels with the value.** Unwrapping a property keeps the write kind it was
  declared with beside the value, which is the client's only record of how a figure came to be one,
  and what the origin line reads. The server's *inherited* flag does not answer that question: a
  value a Thing wrote onto a name its kind declares is stored as an override and reported inherited.

Three rules a reader of the resolved view has to follow. Never treat the override store as the
whole inherited view — it omits every default the Thing never overrode. A resolved property is keyed
by its qualified path (`Submission.submittedAt`) where it is inherited, so match the last segment.
And where the last segment matches two keys — a name inherited from two kinds — refuse, naming
both, rather than take whichever arrived first; the platform refuses the bare read too.

Every write names a type from the platform's own set, checked when the code compiles; a type a
property *reports* arrives over the network and is narrowed against that set before a write, and a
property outside it is refused naming the type rather than sent to be refused without saying why. An edit
sends the type the platform reports for the property; nothing infers a type from the typed text.
A `vos.Grid` is read as Tendril's `GridValue`, which mirrors it: the origin, the steps, the cell
size, the rows and columns, and the values row by row from the south-west point, west to east, with
`null` for a value not known; `gridOf` reads one and refuses anything else.

### 86a. The call settings of a connection
A connection carries the settings of the calls it makes: whether a call waits for the service, when
a call counts as finished, how long it may take, and whether and how soon it is made again while its
Thing stays in the state. The Pipelines page shows them and lets you change them, without editing the
model by hand.

- **Open it.** In the catalysts rail on the left, find the state, for example
  *Catchment · OutOfDate*, and press **Call settings** under it. The panel opens over the canvas,
  titled with the connection's name, for example *Call settings of Estimate-Rainfall*. A state
  watched by several connections offers no **Call settings**, since there is no one connection to
  show.
- **Read where a value comes from.** Each line names a setting, shows the value that applies, and
  says where it comes from: *set on this connection*; *set on its service rainfall-estimator*;
  *set on rainfall-estimator prototype, the archetype of its service*; or *the platform's built-in
  value*, used when the model declares none.
- **Choose when the call is finished.** The first line, *When the call is finished*, offers the
  choices the model declares, each in the page's language: *When the service answers*, *When the
  Thing reaches its done state*, or *When the service reports it has finished*. Pick one and the
  choice is written on this connection in place of any it held, in one change, so the connection
  never holds two.
- **Change a value.** Type a new value and press Enter, or leave the field; tick or untick a true or
  false value. The value is written on this connection, and the line then says *set on this
  connection*. The service and its archetype are not changed, so other connections keep their value.
- **Remove a value set here.** On a line set on this connection, press **Remove from this
  connection**. The value then comes from the service, its archetype or the built-in value again.
- **Values are entered by their type.** A true or false value is a tick box, a whole number a
  number field, anything else text.
- **Who may change them.** An editor or an administrator. Anyone else sees the same panel with every
  value and nothing to change it with.

**How the panel reads and writes.** The panel reads
`GET /api/connections/{connectionId}/call-settings`, which answers each setting with its value and its
source — `connection`, `service`, `serviceArchetype` or `builtIn`, naming the Thing for the first
three — so the order the platform reads them in lives once, in the platform. A `404` (no connection
the caller may read) and a `403` (a Thing a setting comes from the caller may not read) are said in
plain words; any other refusal shows the platform's sentence. It reads again when the connection's or
its service's own values or choices change on the stream. The store carries no types, so the panel
still reads the connection's resolved properties once for the types it writes values with.

A change is the console's ordinary property write (`PUT /api/things/{id}/properties`) on the
connection, and removing a value is the property delete (`DELETE /api/things/{id}/properties/{name}`);
neither touches the store, and the change arrives on the stream. The choices are the members of the
archetype the `CallCompletion` role binds, each shown in its `wording` for the page language, or by
its name. Choosing one applies one fragment that retracts the connection's own relationship along the
predicate the `CompletesWhen` role binds and writes the new one; the platform applies a fragment whole
and refuses a second `completesWhen` on a Thing, so the old one is never kept beside the new. The
read-only rule is the one the dashboard uses: an editor or an administrator may change data.

### 87. Live updates
Two streams. The **object stream** carries changes to one subscription's membership, resumable
from the last sequence applied; the **events stream** carries operational events with no resume.
A browser cannot set a header on a stream, so both carry a short-lived **stream pass** in the
address, issued for every open and every reconnect — viewer role, minutes of life, refused on every route
that is not a stream — because an address is recorded in logs and history where a header is not.
Each stream sends a line saying it is still open every fifteen seconds, whatever else it sends. It is a comment line
unless the reader adds `heartbeatAsEvent=true` to the address, and then an event named `Heartbeat`;
a browser hands a page an event and never a comment, so the console asks for the event and counts a
stream silent for thirty seconds as failed. Every stream ends when the server begins to stop.

| Event | Carries | On |
| --- | --- | --- |
| `ThingCreated`, `RelationshipCreated` | The object whole, in the snapshot's shape | Object stream |
| `ThingEntered`, `RelationshipEntered` | A Thing a later `is` typed into a followed kind, and the relationships it already held | Object stream |
| `ThingLeft`, `RelationshipLeft`, `ThingDeleted`, `RelationshipDeleted` | The identifier | Object stream |
| `PropertyChanged`, `PropertyDeleted`, and the relationship pair | The name, and the value | Object stream |
| `PropertyObserved` | A reading, delivered to a subscription that asked for readings | Object stream |
| `StatesChanged`, `RelationshipStatesChanged` | The whole set of states the Thing now holds, never a difference, and `exitedStates`, the states this change left | Events stream |
| `ModelChanged`, `ModelCleared` | | Events stream |
| `ServiceHealthChanged`, `DaemonStatusChanged`, `ServiceRequestCompleted`, `EndpointServiceRequestCompleted` | The service, its status, the timing | Events stream |
| `ActivityEvent` | Every notable act, for the feed | Events stream |

**What each page subscribes to.** A subscription says which objects it covers, and the platform
streams changes to those and no others. A narrowed page is answered with a snapshot of what it
covers, and that snapshot is its load. A page that asks for the whole model declines the snapshot
(`"includeSnapshot": false`) and is filled by the model reads, so the whole model is not built, sent
and parsed twice. The declaration follows the
page: a page declares what it needs while it is shown and takes the declaration back when it leaves,
and the innermost declaration is the one in force. The application shell always asks for the pages
the navigation lists and the display-settings Thing. The graph, the two searches, the temporal page
and the Dashboard read across the model and ask for the whole of it. The pipeline editor asks for the
Things its pipeline roles reach: every role Thing by identifier, the members of the kinds it reads,
the Thing every other role binds, the built-in predicates by name, and one step along stands-for,
offers, compares-with, trigger and judged-kind, and keeps following all of it. While a choice searches
the wider list, the page adds the kinds the node's in ports offer to its subscription by identifier and
takes them out again when the search ends. While a node is selected, it adds in the same way the few
Things it names as what each offered choice applies to. The answer to such an addition can be older than what
the stream has already brought, so the page applies it and then opens its stream again from the change number
the answer carries; additions made together cause one reopening. The states of an added Thing are the exception,
because their changes come on a stream that cannot resume. The page sends one addition or removal at a time, so
a removal never overtakes the addition after it, and a Thing that both the wider list and the selected node name
stays until neither does. A
published page asks for what its description implies: the compare entities, the kinds its lists
draw, the Things it names, the selected entity, the name Things a page naming the inputs that would move a figure reads and
`namesPropertyOf` one step on from them, the same for a page that sets inputs, with who may set each, the figure that
limits it, its unit, its source status and its sources one step further, and one traversal rule per
relationship its bindings walk — asked for in the order the walk takes them, because the platform applies each rule to what
was selected before it — and it asks for readings too, so a figure bound to a reading moves without a
reload, each series held to the platform's cadence. Two platform rules shape this: in a narrowed subscription, the kinds it names by
name, by identifier or by a mark, the kinds a role binds, and what one step of a walk reaches keep matching
Things created later, while identifiers, names and deeper walks fix their part when the page opens and
are refreshed by asking again; and a
derived value that changed while the stream was away is sent when the stream opens again.

**How the store applies a change.** Deletions, entries and departures are applied from the event
with no request. A created Thing or relationship arrives whole and is applied from the event, so a
busy simulation costs no request per creation. A property change updates one value in place —
writing a property never reloads the model — and a retraction is its own event, so a deleted
property does not linger as an empty row. The retraction removes the name wherever the Thing held
it, among its own values or in its override store, so a value written on a name the kind declares
stops showing and the kind's value applies. Derived states are kept beside the model in their own map,
because a state moves far more often than the model's shape does. Applying a batch of changes costs
the size of the batch, not the size of the model: the store keeps identifier-keyed maps outside its state and
rebuilds only the arrays the pages read. Every open — the first, a reconnect, a page changing what
it covers — starts a load: a narrowed page is filled from its snapshot; a whole-model page re-reads
the model, which is the one path that honours the load narrowing the display settings declare. The
stream resumes from the last sequence applied, so after a drop the server sends again exactly what was
missed; the position is reset on a model switch and on a change of declaration. After each failed
reconnect the console waits longer before the next, up to thirty seconds. A page waits a moment before opening a subscription only when no page
holds a declaration — the hand-over between one page leaving and the next loading — so a subscription
is never opened for a reader that never arrives. Any subscription nothing will read is handed back
to the server, because nothing expires one.

When a service event arrives, the Dashboard page reads its service registry again, at most once
in any two seconds: the first event starts the two seconds, and the read at their end covers the
rest. So it keeps reading while a
simulation keeps completing requests. It also rereads the registry every fifteen seconds with no event
at all; that read is what turns the **Mycelium** light red when the server stops answering, and green
again when it answers.

### 88. The console and the command line
Almost every command has an equivalent on the graph page; where one has none, the table says why.

| Command | In the console |
| --- | --- |
| `create thing`, `create thing --archetype` | The **+** beside the search bar; the **Is a type** box beside the name is `--archetype` |
| `create property` | Editing mode, the row at the bottom of the property list |
| `create relation` | Editing mode, the row at the bottom of a relationship list |
| `set` on a relationship | Click the relationship, editing mode |
| `delete thing` | Right-click, **Delete** |
| `delete relationship` | The relationship panel, **Delete Relationship** |
| `delete property` | Editing mode, the bin on the row |
| `find thing` | The search bar, with its three toggles |
| `find relationships` | The Relationships tab |
| `query stats` | The Dashboard page's statistics |
| `list things`, `list relations`, `list predicates` | The graph itself; a page's type filter and container narrowing are `--type` and `--within` on `list things` |
| `get relationship`, `range list relationship`, `state relationship` | Click a relationship: its panel's properties, and its Ranges tab |
| `temporal snapshot`, `temporal history`, `temporal mutations` | The Temporal page |
| `range list`, `range get`, `state` | The Ranges tab |
| `state history` | The transitions timeline in a Thing's detail window, which names the ranges that keep no history under the list and says "No range of this Thing keeps state history." when that is why the list is empty |
| `list services`, `start service`, `stop service`, `shutdown` | The Dashboard page's services |
| `call endpoint` | What a page's writing widgets — an action on a row, a form — post to an endpoint |
| `pipeline list`, `pipeline run`, `pipeline cancel`, `pipeline history` | The Pipelines page: the palette, **Run**, **Cancel** and the history panel |
| `events watch` | The Dashboard page's activity feed, without the pause, the filters or the colours |
| `logs tail`, `logs follow`, `logs download` | The Logs page's tail, live stream and download |
| `requests latest`, `requests follow`, `requests download`, `requests show` | The Requests page's list, live stream, hour download and entry panel; the Pipelines history panel links a chosen run to its request |
| `submissions list` | The Submissions page the land-intake template declares; **Show decided** widens it |
| `submissions decide` | A disposition's button on a row |
| `submissions reject` | **Reject** on a row: the button of the disposition that names a retention period |
| `submissions promote` | **Promote** on a row, which asks its questions there: the template, what travels, and the name |
| `submissions dispose` | None, by design: the retention pass is not a decision a reviewer makes on a row |
| `retry call` | **Retry** beside a Failed or Blocked call in a Thing's detail window, for those who may change the model, with a box for the reason |
| `serialize`, `deserialize`, `clear model` | None; the command line and the request interface |

### 89. Authoring a page: the description and its navigation
A page is a Thing of the kind the `Page` role binds, which the platform's templates name
`Dashboard`, whose `specification` property holds a description in JSON: a title, an
optional subtitle and icon, an optional compare block, sections of widgets, an optional detail
block, and optional translations. The navigation lists the members of that kind, never a Thing of
another kind that only shares its name. The console discovers every such Thing, parses each once, and
draws one rail entry per page labelled with its translated title and the icon its description names
from the icon set the console renders with — any name in that set, with a generic icon for none or
an unknown one.

```jsonc
{ "title": "Catchments", "icon": "droplet",
  "compare": { "label": "site", "archetype": "<Site>" },
  "sections": [ { "title": "Reserves", "layout": "kpi-strip", "widgets": [ … ] } ] }
```

In this example and those that follow, a word in angle brackets such as `<Site>` stands for the
identifier of the Thing of that name: a page names a Thing, a kind and a relationship type by
identifier (chapter 90). The compare block draws a button for each Thing of its kind, or with
`"shownAs": "list"` one list to choose from, which suits a kind with many Things. The console names each by
its `wording` in the language of the page, or by its name where it has none.

Pages the platform itself declares for the signed-in account — an administrator's Accounts and API
keys pages — are read on sign-in and listed before the model's own, each at an address of its own,
drawn by the same widgets.

The widget kinds: a **kpi** figure with a unit, a target and a small trace, or a word its binding
answers, such as a climate class, with no unit and no target judgement; **funnel**, **bullet**,
**gantt**, **table**, **leaderboard**; **verdict** and **working** (chapter
90); an **exception bar**; the chart widgets (chapter 91); and the
widgets that write (chapter 93). A section may name a **theme** the model
declares and be drawn as a tile, or carry `facts: true` to mark its figures as facts about the page's
subject (chapter 94). A section with `popUpFor`, the identifier of a Thing, is not on the page until a
reader chooses that Thing; it then opens in a pop-up with every other section naming it, and the page
behind stays in use. A section with `drawer: true` is a tab of the page's drawer, named by the section's
title; a page without a drawer draws the section in its place. A section's `layout` sets how its widgets sit:
`kpi-strip` in equal columns,
`split` in two weighted columns, `single` at full width, `grid` each where its own placement says,
scrolling inside its place where it needs more height on a wide screen, and
`bulletin` one at a time, in order, as pages. In a bulletin each widget's title is the page's title
and its `hint` the line under it, with forward and back controls and which page of how many.
A bulletin holds the month shown for every page and keeps it when the reader turns the page. It may
declare an `overlayMap` as its `backdrop` (chapter 91): the pages lie over the map on a wide screen and
below it on a narrow one, each page lists in `overlays` the drawings the map shows while it is open and
in `overlayTag` the sentences of the map's tag, and a Play button steps through the year. On a page
that lists a drawing, Play shows each month for 1.5 seconds, from the month shown to the last; it
rests 6 seconds on a page that lists none. Each page Play turns to opens at the first month, and Play
stops after the last page. The map moves only while play runs, and never for a reader who asks for reduced
motion.

**When a description is wrong**, the reader gets something to act on rather than a blank page: a
`specification` that is not readable is still listed under the Thing's name and says so when opened; a
description with no sections draws its title and says the view is empty; a widget of a kind this
build does not know draws a card naming the kind, and every other widget draws; a widget written
without a part its kind requires, such as a `lineSeries` with no `series`, or with a required list
that holds an empty entry, asks nothing of the
platform and draws a card naming the kind and the part; a binding that
resolves to nothing draws a dash, never a zero. The seed validator resolves each identifier and full
property path a description holds against the model; the set of widget and binding kinds is declared in Tendril (`vos.Tendril`), the
package the console reads pages with, and the page check that holds a description to them is part of
Tendril too; the console runs it in the designer. It refuses a bulletin page that lists in `overlays` a
drawing an overlay map does not draw, naming the page and the word, and checks a `backdrop`'s bindings
and each `overlayTag` figure as it checks a widget's.
The console holds no domain word of its own — every noun a reader sees is the description's — and a
test over the source fails on a widget named for what one model measures.

**A word this build cannot answer.** A binding naming a kind this build does not implement, or
carrying a field the kind does not read, is not drawn; it renders the notice an unknown widget kind
renders, naming the word. Every field on a binding changes what is being asked, so an unread one
is refused; presentation lives on the widget, so a label or footnote this build does not know is
ignored and gives a plainer card, never a wrong number. The table of fields each kind reads is
keyed by every binding kind, so a kind added and left out of it fails the build.

**Navigation.** Where the rail shows a single **Operations** entry for a model that publishes no
page and the platform declares none, a model that publishes some gets one entry each in its place,
ordered by name as the page language orders names. The pages the platform declares for the signed-in account come first — they are
the same whichever model a session opens, and a page that moved when the model changed would be one
a reader loses — and the platform lists such a page only to the accounts it is for.

**Tables.** A `table` given `visibleRows` scrolls under a pinned header and renders only the rows
in view, so what a table puts in the page stops growing with the row count and a roster binding
needs no cap; sorting and searching still run over every row. Every table carries a **Download as
CSV** control beside its footnote, writing the rows as shown — the drawn columns in their order,
labels first, numbers as numbers, in the current sort and under the current search — to a file
named after the table. Every section column and every card declares a minimum width of zero, so a
wide table scrolls inside its card rather than pushing the page off the screen.

**An editable column.** A table column with `editable: true` sets an input in each row, and its `key` names the
property. Where a submitter may set that property on the row's own Thing, the cell sets it there. Otherwise the cell
sets the one input that the property's formula reads from another Thing, such as a share held on the study and shown on
each of its parts. The cell then shows, sorts by and downloads that input's value. A row whose formula reaches no such
input, or several, keeps a plain figure. While a cell is typed in, every row keeps its place (chapter 93).

**How a cell is drawn.** A column, and a list's detail field, may name a `render`: `text`, the
default, draws the value as it is; `badge` draws it in a coloured pill; `agebar` draws the number
with a short bar whose length and colour follow its share of the column's largest value; `id`
draws it in a fixed-width font; and `emphasis` draws text a source writes with light markup, words
between a pair of `**` bold and every other character as plain text, so nothing in the source's
text can add to the page. Either may also name a `fill`: its `words` are the source's unfilled
words in the text, such as the words "name of location", and each is drawn as the row's value at
`key`, or left out where the row holds none. The stored text stays as the source sent it; only its
drawing changes.

**A list with detail.** A `listDetail` draws the rows of its `rows` binding as a list of buttons, each
worded by the words in the page language from the cell `label.wordingKey` names, where it names one,
then the base language's words, then the cell `label.key` names, and carrying the cell its `badge` names in the colours of a table's
badge column. The first row is chosen when the widget is drawn; the chosen row's `detail` fields are
drawn beside the list as a group named the same way as the row, each described and formatted as a
table column is, a `wordingKey` included, and a field whose cell is
absent is left out. A field written without a `label` is drawn as its value alone. A field written
with `wording` and `figures` is a sentence: each `{name}` in the wording is replaced by the answer of
the binding `figures` holds under that name, in the field's `format`, and the field is left out while
any name the wording holds has no answer. A field written with `rows` lists the Things the chosen row
relates to: its binding is resolved with the row's Thing as `$scope`, each Thing is named by the cell
`nameKey` names, and each of its `lines` it holds a cell for is drawn beneath, a line's `link` making it a
web address, an email address or a telephone number to follow. A web address is a link only when it
starts with http or https, and the field is left out where the row relates to none. The sources of the
cells the fields show are credited under the topic, as a chart's are. Any field may state `shownWhere`, a row `key` and the value
it `equals`; it is then drawn only for a chosen row whose cell at that key is that value. A `listDetail` written without `label` or `detail` draws the card naming the part.

### 90. How a binding reads a value
A binding says where a widget's value comes from. Every binding reads **effective properties** —
own values plus inherited overrides, own winning — so a widget reads what a Thing inherits from its
kind. A binding that wants a number takes one only from a value that *is* a number, or a yes-or-no
counted as one or nothing; text is never parsed, however numeric it looks, so a comparison in a
description writes its number as a number.

**What a binding names.** A page names a Thing (`thing`), a kind (`archetype`, the compare block's
included) and a relationship type (`predicate`, `viaPredicate`) by its identifier, never by its name,
because two Things may share a name. It names a property by the full path of the kind that declares
it, `{identifier}.name`, so a Thing that is two kinds both declaring the name is read as the page
means; the Design page writes the path from the kind it offers the property under. A bare name stays
only where no kind declares the property, as on a class Thing holding its own bounds, or where one
binding reads across rows of different kinds. A bare name that two of the Thing's kinds declare reads
as absent: the widget draws a dash, `read_page` names the full path under each kind to write in the
page instead, and the Design page's checks flag the binding.

**The Thing a binding reads.** `property`, `related`, `stateOf`, `verdict`, `origin` and `working`
take a `thing`. `$scope` means the Thing selected in the compare switcher, and inside a computed column the
row's own Thing; a binding naming nothing reads `$scope`. Under *All* nothing is selected: a
`related`, `stateOf`, `verdict`, `origin`, `working` or `history` binding reading `$scope` has
nothing to start from, and its widget says to choose one, while a `$scope` property averages across
the compared Things instead, leaving out any that holds text. A reference matching neither resolves to nothing.

| Binding | Reads | Costs |
| --- | --- | --- |
| `property` | One property of one Thing: text as it is held, true and false as 1 and 0, and any other value as a number | Nothing: the loaded model |
| `const` | A fixed value | Nothing |
| `aggregate` | A function over a property across the members of an archetype, optionally narrowed by a scope and a comparison | Nothing: the loaded model |
| `ratio` | Two bindings divided | Nothing |
| `stateCount`, `stateList` | How many Things hold a state, and which; narrowed by archetype, scope, an excluded state and a cap, all sent on the request so the server answers the question asked | One request per distinct question per refresh, shared across every widget asking it |
| `thingList` | Every Thing of an archetype whatever state it is in or, with `via`, only those the walk reaches from the page's scope Thing, not narrowed while no scope Thing is chosen; on a submitter's page, a list with no `via` is answered only for a kind every site shares (see [What a submitter gets back](LAND_INTAKE.md#what-a-submitter-gets-back)); ordered by name as the page language orders names; a `limit` keeps the first rows in that order | Nothing: the loaded model, unless `inState` or a walk step names a state |
| `related`, `stateOf` | What a relationship says; which of several states a Thing holds | Nothing |
| `value` | One Thing's property as it is held, reached through `thing` and `via` as `related` reaches it: a value declared `vos.GeoJson`, or a derived value that passes one on, as its parsed geometry (nothing when its text is not a shape), a value declared `vos.ChartShape`, a shape in a chart's own units, as its geometry under `inChartUnits`, so no map draws it on the ground, whether the Thing holds the value itself, among its overrides or through its kind, the type being the one the value arrives with, an object as it is, a number or text as it is; nothing unless exactly one Thing is reached | Nothing, unless a walk step names a state |
| `timeseries`, `latest`, `history` | The two temporal reductions (chapter 91) | One request per distinct question per refresh |
| `verdict`, `working`, `origin` | A judged value as a sentence; a figure's formula and inputs; where a figure came from | One range read per judged Thing; nothing; nothing |
| `service` | A model-side service's answer | One request per distinct question per refresh, shared while it waits for its answer and never answered again from an earlier reply, because the writing widgets post through the same request path and a press answered from an earlier reply would record nothing and say it had |

**When a figure is asked again.** A figure read from the loaded model — `const`, `property`,
`aggregate`, `thingList`, a walk naming no state — resolves again when the model index is rebuilt.
A figure the platform answers — `stateCount`, `stateList`, `stateOf`, `verdict`, `timeseries`,
`latest`, `service`, `history`, a `ratio` with either side among these, a walk step naming a state,
a computed column doing any of these — resolves again when a state change names a state it reads, on
the description's `refreshSeconds`, on a model reload, after a press one of the page's writing
widgets took, and each time a load replaces the page's Things; not on a property change, and a live
batch changing them does not count. A page stating no `refreshSeconds` is asked again only on those events.
A `thingList` narrowed to a state, by its `inState` or by a walk step, follows both: the platform says which
rows are in the state, and the rows carry the loaded model's values. With a computed column the platform
answers it does not follow the loaded model, because each change would ask that column again for every row.
A `history` question has one more: it is asked again when the loaded model gives another value for a step
parameter bound to it, such as a limit a person has just changed. In a widget with several bindings only the
ones with something new to ask are asked, and any that failed; the others keep their answers.

**Which Things.** Archetype membership is resolved through the whole `is` chain and counts members
only — a kind declared as a kind never appears as a row, even before it has members. A `stateCount`
sends `countOnly` and gets a number with no member list, so a figure of four hundred costs what a
figure of four costs. A `stateList` names the columns its table draws and the server sends them
beside each identifier, reading a full path through the kind it names and a bare name own-first and
then up the `is` chain, each keyed as the page asked; a name the Thing does not hold is absent from
the row, and a name held by two inheritance paths fails the read
naming the Thing and the name. A press that names its row by identifier, on a `stateList` with no
`limit`, asks the platform for that one row, and then for the decided row the same way; an identifier
matching neither is refused, not tried as a name. A row named by name, or on a capped list, is found
by reading the list whole, because a capped list holds a row only while it is among the first by name.
An inbound scope — a walk pointing the other way — has no server
expression and is narrowed in the browser, its cap applied afterwards.

**Columns beyond a Thing's own properties.** Every row-producing binding takes `computed`, a list of
`{ key, value }` resolved once per row with that row's Thing as `$scope`. `related` follows `via`,
a path of steps — each a `predicate`, a `direction` (`out` to targets, `in` to subjects), an
`archetype` to keep, an `inState` to keep and a `notInState` to drop — and reads the name of what it
reaches or its `property`, or with `identifier: true` its identifier; several matches resolve to their
names joined, or to their words in the page language where the `property` holds the words of each, and
none to nothing. `stateOf`
returns the first of its `states` the Thing holds, in priority order, because derived states nest
and a status cell has to be single-valued. A `thingList` keeps its rows, for a widget that draws rows
under a row, such as `criteriaList` (chapter 91); a table's `columns` never name such a column, because a cell cannot show rows.

```jsonc
{ "type": "table",
  "columns": [ { "key": "name", "label": "Pump" }, { "key": "feeds", "label": "Feeds" },
               { "key": "condition", "label": "Condition", "render": "badge" } ],
  "rows": { "kind": "thingList", "archetype": "<Pump>",
    "computed": [
      { "key": "feeds", "value": { "kind": "related", "via": [ { "predicate": "<feeds>" } ] } },
      { "key": "condition",
        "value": { "kind": "stateOf", "states": ["failed", "running", "idle"] } } ] } }
```

A column may name a `wordingKey`, a cell holding the Thing's `wording` (a `related` walk with
`"property": "wording"`). The column then shows, sorts by and exports its words in the page language,
then the base language's words, then its own cell.

A column whose cells hold one of a few fixed names states the words for each under `reads`, such as
`{ "inUse": "in use" }`. The page's `translations` hold those words in the other languages. The column shows,
sorts by, finds and exports the words, and shows a name with no words as it is. `tones` states each name's
badge colour: `good`, `warning` or `critical`. In a column stating `reads` or `tones`, a name with no colour
is neutral; in any other badge column the colour is worked out from the word shown. A `fill` puts another of
the row's values into the words, in the download too.

A table sorts by the cell its `sortKey` names, which need not be a shown column — a computed cell
reading a class's `order`, for example — or by its first column when it names none, largest first
unless `sortDirection` is `ascending`. Two cells holding numbers compare as numbers and any other pair
as text, capitals ignored, so 9 and 10 are ordered as numbers, not as text, even in a cell the table
does not show. A column marked `numeric` sorts every cell as a number, and a cell that is not a number
counts as 0. A reader can sort by another column by pressing its header.

`markedWhere` names a cell and the value it `equals`, and every row that holds that value is drawn as a chosen
one. The cell need not be a shown column. `{ "key": "isChosen", "equals": 1 }` marks the row whose formula
answers 1.

### 91. Series and charts
**`timeseries`** reduces the members of an archetype over equal time periods across a window
ending now, with `happenedAt` naming the property each member carries its instant on and
`property` the value reduced (left out for a count). A window one period wide is a number a tile
shows; wider, it is the series a chart draws, so a tile and its trace are one question at two
widths. `buckets` is how many points the line holds and `bucketsPerPoint` how many periods each
point covers — a figure covering an hour plotted every quarter hour — so the
window is `bucketSeconds × (buckets + bucketsPerPoint − 1)`; an average over several periods is
refused rather than approximated. **`latest`** holds a series and resolves to its newest point, so
the tile above a line asks the same question as the line. An outgoing `scope` narrows the members;
an inbound one is refused; a refused question resolves to nothing rather than to an empty series.
Only `useBinding` and `useBindings` hear a refused `history` question: the binding's state holds
`error`, and `failure` holds the refusal in the service's words. Every other caller of the resolver
gets nothing for it, a page read as words among them.

```json
{ "type": "kpi", "title": "Water pumped", "format": "integer",
  "value": { "kind": "latest", "series": { "kind": "timeseries", "archetype": "<PumpRun>",
             "happenedAt": "{<PumpRun>}.finishedAt", "property": "{<PumpRun>}.litres", "reduction": "sum",
             "bucketSeconds": 900, "buckets": 32, "bucketsPerPoint": 4 } } }
```

**`history`** is the reduction over one property's reading series on the page's scope Thing, in
steps: the first step groups the readings, each later one the previous step's groups. A step's
`fold` is a calendar period (`hour`, `day`, `month`, `year`), a place in a repeating cycle (`hourOfDay`,
`dayOfYear`, `monthOfYear`, `hourOfDay,dayOfYear`, `monthOfYear,hourOfDay`) or `all`; a function is
`Min`, `Max`, `Average`, `Sum`, `Count`, `Percentile`, `ShareWithin` (`from`, `to`), `CountAtOrBelow`,
`CountAbove` and `CountAtOrAbove` (`threshold`), `SumAbove` and `SumBelow` (`threshold`; degree days).
A step may state `minimumCount`: a group of fewer values is dropped before the next step, so a day of too few
hours takes no part in a year's average. A step after a cycle may only use `all`. Two more pairs of `fold` values group the readings by what
they read, count only, and may only be the first step: `value` and `monthOfYear,value` key a reading by itself (a
whole number as written, or a Thing's identifier in lower-case form), and `cell` and
`monthOfYear,cell` key an instant by the bins its reading and a second property's reading fall in. A
`cell` step carries `bins: { width, upTo? }` and `pairedWith: { property, bins }`, and its keys are the
two bins' lower bounds, such as `21,14`. A binding with `answer: 'coverage'` resolves the same
question to one row, `{ samples, unpairedSamples, unusableSamples }`, asked once. A binding with
`answer: 'countedYears'` resolves the same question to the calendar years the platform counted, in
order, and to nothing over `windowSeconds`. A parameter may itself be a binding — a study's setpoint read
across `studies`, a class Thing's bound — so a chart's thresholds are the model's; a bound parameter
the model answers nothing for leaves the binding unanswered rather than asking with zero. The
calendar is taken in the offset the scope Thing states as `utcOffsetSeconds`. While the scope Thing
states none, a `calendarYears` binding is left unanswered in the same way and nothing is asked, so
the tile draws the chart with nothing in it rather than the platform's refusal.

A `history` binding reads over one window: `windowSeconds` back from now, or `calendarYears`, the
last whole years in the scope Thing's offset, leaving out a year holding fewer than
`minimumDaysPerYear` days of readings. A binding stating both windows, or `minimumDaysPerYear`
without `calendarYears`, is not asked and its widget names the fields; one stating no window names
`history`. A calendar window cannot be read by a `cell` fold, which reads over `windowSeconds`. Each
chart over a history words its window beside its title. Over calendar years it also names the first
and the last year its own question counted, "last 10 calendar years · 2016–2025", and it names none
where no year was complete or the platform states none.

A `history` binding names its property by full path, as every binding does. Readings are kept under
the property's name alone, so the platform checks that the kind the path names declares that name,
refusing the read and naming the path when it does not, then reduces the series kept under the name.

```json
{ "kind": "history", "property": "{<Site>}.temperature", "windowSeconds": 31536000,
  "steps": [ { "fold": "day", "function": "Max" },
             { "fold": "monthOfYear", "function": "Average" } ] }
```

The chart widgets each draw `history` bindings, or rows, and share what every chart carries: the
window read off its bindings as the card's hint, a tooltip for the bar or point under the pointer or
the keyboard focus, a legend, colours from the chart tokens validated for both themes, and a table of
every value it draws, opened from its **Table** button, so nothing a chart shows can only be seen.

| Widget | Draws |
| --- | --- |
| `rangeBar` | Twelve monthly bars and one annual bar, each stacked from seven statistics (`recordedHigh`, `designHigh`, `averageHigh`, `mean`, `averageLow`, `designLow`, `recordedLow`) on a diverging scale about the mean, against `bands` whose bounds are bindings, a band whose stated bound the model does not answer left out; `floor` and `ceiling` fix the axis |
| `lineSeries` | Several `series` on one axis and one scale, up to as many as the chart colours, each grouped by a calendar period, labelled by year, or by `monthOfYear`, drawn January to December and named by month; a series the platform answered nothing for is left out. A series may state a `scale`, a number each of its values is multiplied by for display in the chart's `unit`, such as 3.6 for metres a second drawn as kilometres an hour; a scale on a chart stating no unit is refused by name. Optional `bands` are drawn behind the lines, their bounds bindings, and the axis fits them; a band whose stated bound the model does not answer is left out |
| `columns` | One bar per group, its parts stacked from zero in the order `series` lists them, parts under zero stacked downwards. Each part has a `label`, a `history` binding in `value` and an optional `colour`, and every binding is folded the same way. The bars stand in the order the platform answers the groups; a part it answers nothing for is left out of that bar. A legend names the parts where there is more than one. A fold by `monthOfYear` names its bars by month, any other by its key |
| `historyTable` | One row per period and one column per entry of `series`. Each column has a `label`, a `history` binding in `value` and an optional `format` and `unit`, the unit written after the label, and every binding ends in the same fold. The rows stand in the order the platform answers the periods; `month` names them by month and year, `monthOfYear` by month, any other fold by its key. A period a column's question answers nothing for shows a dash in that column. A question that fails leaves its column of dashes, with the platform's words under the table |
| `boxPlot` | Twelve boxes, one a month, each from `boxLow` to `boxHigh` with the `median` across it and a line from `whiskerLow` to `whiskerHigh` (usually percentiles 5, 25, 50, 75 and 95), with an optional `annual` box beside them and `bands` behind; a band whose stated bound the model does not answer is left out |
| `heatmap` | Every hour of every day as one cell — the `hourOfDay,dayOfYear` fold — or a column a month — the `monthOfYear,hourOfDay` fold — painted on a canvas because thousands of drawn rectangles would outweigh the page, with sunrise and sunset curves over the month fold where `sun` binds them: `rows` answers one row a month, its number from one under `monthKey` and the hours the sun rises and sets under `sunriseKey` and `sunsetKey`, and a month with no hours breaks the curves. Optional `classes` (a label, bounds from and to, a colour) paint each cell by the first class holding its value, the legend giving each class's share of the cells. A class whose stated bound the model does not answer is left out, and a chart none of whose classes is answered paints no cell. Its table, on the day fold, is built only when asked for |
| `monthStrip` | Twelve bars, one a month, each from `low` (or zero) to `value`, both `history` bindings grouped last by `monthOfYear`, each times `scale` where given. A bar takes the colour of the first of `classes` holding its value, a class's bounds bound to lines on the study. `note` writes a second monthly figure under each month; `bearing` draws an arrow under each month its rows name, pointing the way its `bearingKey` gives in degrees, zero north, clockwise; `icon` sits on each bar; `monthWords` names the months by the model's own words, and left out the page language names them. Inside a bulletin each month is a button that shows that month on every page, by pointer, Enter or Space, and the month shown is marked |
| `overlayMap` | Declared only as a bulletin's `backdrop` (chapter 89). The page Thing's border, read through `outline`, a `value` binding on the page's own Thing as a grid map's is, on the page's basemap, or on a plain ground where the page gives no sources. Over it, for the month shown, the drawings the open page lists in `overlays`, each from `history` bindings folded last by `monthOfYear`: `classTint` takes the colour of the first of `classes` holding the month's value, stronger the higher the month stands in the year; `bearingLines` run along the month's bearing at its `speed`, straight from `straightAt`; `leaningDrops` fall more thickly the higher the month's value, leaning along the lines' bearing fully from `fullLeanAt`; `arcDisc` crosses the month's arc once in 4 seconds, then rests at the top, larger the higher the month's value. Its `arc` is a row binding, one row a month under `monthKey`, giving in degrees the bearings the arc starts and ends at (`startBearingKey`, `endBearingKey`) and the height of its top (`topHeightKey`). `straightAt` and `fullLeanAt` are in the speed's unit after its `scale`. A month with no figure for a drawing draws nothing for it. The page's `overlayTag` sentences are written on the map in the page language |
| `stackedShares` | Twelve bars stacked from the `share` of each of the `classes` listed, each a `ShareWithin` per month, colours and bounds bound to the class Things; a class may bind an `annual` share, the same question grouped by `all`, drawn as a column after December. Nothing is scaled to a hundred, so classes that do not sum to one draw a bar that stops short. Alternatively `counted` takes the classes from the model: `groups` is a row binding, one row per group Thing, with its order, label and colour under `orderKey`, `labelKey` and `colourKey`, and `wordingKey` optionally naming a column whose words in the page language label the group; `counts` is grouped by `monthOfYear,value` and counted, `annual` by `value`; each share is a group's hours over the hours counted under a declared group, so these bars reach the top. With `counted`, `classes` is not read |
| `pie` | The parts of a whole. `rows` is a row binding, one row per part; `shareKey` names the column holding its share in percent, `labelKey` and `colourKey` its label and colour, `orderKey` optionally its place, and `wordingKey` optionally a column whose words in the page language label it. What the shares leave of 100 is listed as not used, unless a share is not known. A row whose `laidOverKey` column is above nought is laid over the others, so it is listed and has no slice. `amountKey` and `wholeKey`, in `unit`, are what the part and the whole measure, shown for the part a reader points at |
| `shareBoxes` | A box for each part of a whole. `rows` is a row binding, one row per part, and `property` the property of each row's Thing that holds the share a person set, in percent; until it holds one, the box shows the figure that property falls back to. Label, colour, place, `laidOverKey` and `amountKey` are as for a `pie`. On a page that takes edits, a part whose share the submitter may set has controls to move it by the model's step, up to the most the model leaves for it, less what the other parts took since. `popUpKey` names a column holding an identifier: choosing the box opens the sections whose `popUpFor` is that identifier (chapter 89) |
| `checkList` | Items a reader ticks and unticks, listed under their groups. `rows` is a row binding, one row per item, and `property` the yes-or-no property of each row's Thing that holds a person's choice; until it holds one, the box shows the `inForceKey` column, 1 for an item the model includes and 0 for one it leaves out, and neither where the model has not decided. `groupKey` names the column holding the identifier of the item's group, and `groups` the groups listed, in order; an item of any other group is not drawn. `reasons` names states: the words of each one an item holds stand beside it. An item whose `availableKey` column holds 0 cannot be ticked, and one already ticked can still be unticked. `labelKey` and `wordingKey` are as for a `pie`. The boxes can be changed only on a page that takes edits, where the submitter may set the property |
| `criteriaList` | What one Thing is judged on, one entry per criterion, with its result and the reason. `rows` is a row binding, one row per criterion, and `judged` answers the identifier of the Thing judged. `answersKey` names a computed `thingList` column holding the Things named after the states that answer the criterion. The state the judged Thing holds gives the reason in its own words, and that answer's `resultKey` column holds the wording of the result. A criterion none of whose states is held shows a dash. `orderKey` optionally names a column to list the criteria by; `labelKey` and `wordingKey` are as for a `pie` |
| `polarShares` | A rose of the hours counted under each cell Thing: `counts` is a `history` binding grouped by `value` (one rose) or `monthOfYear,value` (a rose a month, all on one scale) and counted; `cells` is a row binding, one row per cell Thing, whose `id` the counts are keyed by. Each cell sits in the sector its row's `bearingKey` names (degrees, zero north, clockwise) and stacks outward by `classOrderKey`, labelled and coloured by `classLabelKey` and `classColourKey`; `classWordingKey` optionally names a column holding the class Thing's wording, whose words in the page language label the class. A wedge's reach is its share of the hours counted under a declared cell. A rose of shares the model already holds states `shareKey` in place of `counts`: it names the column of `cells` holding a row's own share in percent, each row is one petal as long as its share, and the list under the rose gives every row's share by `classOrderKey`, a row with no bearing among them |
| `densityGrid` | The hours two readings of one Thing spent in each cell of their bins, shaded by each cell's share of the hours counted. `cells` is a `history` binding whose first step is `cell`, counted; `across` and `up` name the two properties and their units. `outlines` draw a value declared `vos.ChartShape`, a GeoJSON Polygon (filled faintly) or LineString (unfilled) in the chart's own units; a shape declared `vos.GeoJson` is on the ground and is not drawn. An outline's `label` names it in the list under the chart; a line that states `percentAtEnd` instead is drawn thin, with that percentage written at its last point, and is not in the list. `coverage` is the same binding with `answer: 'coverage'`, and a note says how many readings had no partner at their instant |
| `depthProfile` | A `rows` binding drawn one row a layer, top down by `orderKey`, each named by its words in the page language from the `wordingKey` cell where the widget names one, then by `labelKey`; several `parts` stack across a row, and one part draws a bar from the floor |
| `divergingBar` | Twelve months, `up` rising and `down` falling from one line on one scale — cooling and heating degree days — each side's `threshold` bound to the model's value for the legend |
| `smallMultiples` | Twelve monthly panels, each `bars` by hour on one scale and a `line` through the hours on another, with a `band` behind the line, left out where the model does not answer a bound it states; each scale shared across the panels |
| `placesMap` | Places on the page's basemap, inside the border `outline` reads through a `value` binding. Each entry of `circles` and `places` has a `label`, a `colour` and a row binding in `rows`, with the columns of the position under `latitudeKey` and `longitudeKey`; a row without a position is left out. A circle's `radiusKey` column is in metres, so the circle keeps its size on the ground at every zoom. A place is drawn as its `numberKey` number, filled where its `filledKey` column holds something and as an outline where it does not. An entry of `places` with `markedAsEntrances` holds the entrances of the study: on a page that takes edits, a person marks one by a press on the map or, with the keyboard, at the middle of the map, drags one to move it, and removes one with its button, and the intake puts each on the border of the site. Where such an entry has a `mobilityHubLabel`, and its `mobilityHubKey` column holds 1 or 0 for an entrance, a switch with those words says whether that entrance has a mobility hub, and changes it. Over the circles it draws, in this order, `outlines`, each a Polygon under `shapeKey`, its holes left free; `lines`, each a LineString under `lineKey`, as wide on the ground as `widthKey` says in metres, or, for a line too narrow to be seen, as the entry's own `widthMetres` says for all its rows; and `plots`, rectangles around their position, `widthKey` metres along the direction under `bearingKey` and `depthKey` metres across it, filled at full strength, so their colours can be told apart on any ground. The white edge of a plot gets thinner with the plot as the reader zooms out, and a plot of a few pixels has none, because an edge of one width would hide the colour of a small plot. A plot's `colourKey` and `wordingKey` columns, where they hold something, stand for the entry's `colour` and `label`, so a kind in the model gives its plots their colour and words. A plot that several entries list is drawn once, by the last of them, so an entry for a kind can be followed by entries for narrower kinds. The label of a shape shows where the reader points at it or presses it, and an entry of the legend marks its shapes while it has the focus, is pointed at or is pressed, so no reader depends on colour alone. Marked plots keep their colour and get a dark edge, and the ground shows through all other plots. `groups` lists what a reader switches on and off, each with a `key` and a `label`; an entry belongs to the group its `group` names. Each group that has something to draw has a switch in the legend, followed by its kinds while it is on. A group that `startsOff` is drawn once a reader switches it on, and the browser keeps each switch a reader used. Entrances belong to no group and are always drawn. `arrow` stands at the north-west of the site and points away from the direction `fromDegrees` answers, as a wind blows. `zones` draws the areas a person states rules for: each row of its `rows` whose `layerKindKey` column holds `layerKind`, with the Polygon or MultiPolygon under `shapeKey`, in `colour` and under the row's own name. `usesNotAllowedKey` names the column with the identifiers of the uses a zone does not allow, and `uses` lists every use, worded by `wordingKey`. `limits` names what a person may limit, each with the Thing in `codeLimit`, a `label` and a `unit`. `limitsStated` lists the limits that are stated, with their zone, what they limit, the figure and its source in the columns under `zoneKey`, `limitKey`, `figureKey` and `limitSourceKey`. On a page that takes edits, a person draws a zone corner by corner, by a press on the map or at its middle with the keyboard, ticks the uses it allows, types its limits and their sources, and removes it. On every other page the same rules stand as text. What nobody stated reads as not known. Without a border the page says so and draws no map. A page drawn outside the console says that the console shows it |
| `gridMap` | A `vos.Grid` as cells on a Web Mercator map with no imagery, an outline dashed over them. `grid` and `outline` are `value` bindings, and the outline is a shape on the ground, never a `vos.ChartShape`. `over` draws a second grid's cells at or above `atLeast` in one colour over the first grid's, and `point` marks one place by its `latitude` and `longitude`; the `label` of each is in the legend. `classes` colour each cell by the first class holding its value, a class whose stated bound the model does not answer left out, and a map none of whose classes is answered paints no cell; otherwise one hue runs from `floor` to `ceiling`, `linear` or `logarithmic`. An unknown cell is blank. A grid of more than 10,000 cells is not drawn: the widget says how many cells it holds and the most it draws, and its table follows the same rule. A reader with no screen is answered how many cells the grid holds, whether it is drawn and the legend's two ends, in numbers and in words, from the same functions the widget draws with; a map in `classes` has no legend ends, its legend being the classes' labels |
| `profileLine` | A grid's values along a line, from a one-row (west to east) or one-column (south to north) `vos.Grid` the page's own Thing holds, read through a `value` binding, each point a cell's size further along. The stretch from `span.from` to `span.to` metres is shaded, and its lowest, highest and difference are written under the chart; with no span, the whole line's. A value not known leaves a gap. A grid of more than one row and more than one column is not drawn, and the widget says it reads one row or one column. What the values are is the page's to say, in its title and `unit` |
| `raisedSurface` | A `vos.Grid` the page's own Thing holds, read through a `value` binding, as a raised surface in 3D, shaded on one hue from the lowest value to the highest. Each point rises by its value above the lowest, times `exaggeration` (one when left out); the box stays between eight hundredths and four tenths of the grid's larger side. A value not known leaves a hole. A grid of one row or one column is not drawn, and the widget says it needs two of each; a grid with no known value is not drawn, and the widget says so. Where the browser gives no WebGL 2 context, or the 3D drawing cannot be loaded, the widget says it could not be shown, and its lowest and highest values and its table stay. The 3D drawing loads only when shown, and its table follows the grid map's limit of cells. A reader with no screen is answered how many cells the grid holds and its lowest and highest known values, in numbers and in words, from the same function the widget shades with |

### 92. Verdicts, the inputs that would move them, origins and working
**A judged value as a sentence.** The `verdict` widget lists rows, each with a `verdicts` binding
naming the states a balance can hold and a wording for each; a candidate with no wording of its own
reads the held state's range `wording` in the page language, then in English. The target comes from the range that
judges the value — a range written as criteria reports the comparison it makes, and the binding
reads the property, operator and number out of it — so moving a threshold in the model moves the
sentence with no change to the description. The verdict comes from the states the Thing holds;
the binding never compares the value itself, and reports every candidate held. `via` walks from the
scope Thing to the judged Thing, since a page about a site is judged on the study that studies it.
A range whose criteria compare nothing reports no comparison, and the row carries no figure, so a
balance nobody assessed reads in its own words and never as zero. Where there is no wording there is
no line.

**More figures in one sentence.** `{value}` and `{target}` are the judged figure and its limit. Any other
name in braces is a property of the judged Thing, so a sentence can show several figures, and a range that
compares nothing can show some too: `{springs:integer} springs feed the reservoir`. After the colon stands a number
format; without one the figure takes the row's format, and it never takes the row's `unit`. A property that
holds a translated `wording` shows its words in the reader's language, else in English, and any other text shows
as it stands. A property with
no value yet shows a dash. A name that no property has stays in the sentence as written, braces included, so
the mistake is seen. These figures follow the loaded model without asking for the state again; `{value}` and
`{target}` change when the verdict is asked again (chapter 90).

```jsonc
{ "type": "verdict", "title": "Balances", "rows": [
  { "label": "Water", "format": "decimal1", "unit": "days",
    "verdicts": { "kind": "verdict",
      "via": [ { "predicate": "<studies>", "direction": "in" } ],
      "states": [
        { "state": "WaterResilient",
          "reads": "{value} of supply — clears the {target} target" },
        { "state": "WaterShortOfTarget",
          "reads": "{value} of supply — short of the {target} target",
          "levers": { "raise": "more {term}", "lower": "less {term}" } },
        { "state": "WaterNotAssessed",
          "reads": "not assessed — no rainfall figure was resolved for this site" } ] } } ] }
```

**The inputs that would move it.** A state entry with `levers` wording offers, under its sentence, the inputs at the bottom
of the figure's derivation and which way each would have to move. The direction the result must
move comes from the held state's own comparison; the direction each input moves the result comes
from the derived definition, which declares what it rises and falls with. The console composes the
two and parses nothing. Inputs with definitions of their own are expanded to the leaves a person
could actually change; an input whose direction the definition does not settle is dropped with every
input under it, because under a shortfall a wrong direction is worse than none. Each input is named by the
words the model declares for it — a Thing of the archetype the `PropertyName` role binds, reached
through `namesPropertyOf` from the archetype holding the property — in the reader's language, else
English, else the property's own name; a declared name is shown without the archetype beside it.

**Origins.** The `origin` binding, in a kpi's `origin` slot, says where a figure came from, read
from the declaration and never from the name: `stated` where the Thing holds the value and the
property takes Facts only, `measured` where it takes Observations only, `assumed` where the kind
supplies the value to every member, and `unknown` otherwise. A `source` walk from the Thing holding
the value names what produced the figure and which property records when it was last resolved.
Every origin the description words is drawn in its own tone; one it leaves unworded draws no line;
a placeholder with nothing to fill it is dropped with the space beside it, so write the wording to
read without either. Word only the origins the declaration can produce, and where the model records
where values came from per source rather than per property, name no source at all.

**Working.** The `working` widget and binding show the model's own derived definition for a figure
and every input it reads: a formula once per run of rows, with each input's value on the computing
Thing; a reduction with no formula and the archetype its input is read off each member of, because
the members hold it and a same-named property on the computing Thing would be a different property.
An input the Thing does not carry shows no value; a figure the model does not derive resolves to no
rows and the widget says the model was given the figure. Formula and input names are never
translated. No request: the definition travels with the Thing.

**Who the platform ran on a Thing.** The detail window's *Handled by* section lists every service
called on a Thing — the connection, when the platform last tried, the call's state, and what the
service said — read from the handled relationships and call records the platform leaves in the
model. A connection's service is the Thing it reaches along the predicate the `runsOn` role binds
(`has` in every shipped template), never a Service it reaches along another predicate. A call is in one of these states, some still going (Pending, Sent, Received), then Completed,
Failed, Refused or Blocked; a Failed or Blocked one also shows the reason the platform recorded.
Anyone who may change the model (an editor or an administrator) sees **Retry** beside a Failed or
Blocked call: press it, type why if you want to, and press **Send the retry**. The reason is kept in
the record's history, and the window reads the call again and shows it Pending; if the platform
refuses the retry, nothing is sent and the window says why. The retry posts to
`POST /api/relationships/{recordId}/retry` with `{ "reason": "…" }`, or `{}` when the box is empty,
and reads that window's call records again at once rather than waiting for the next model change. A
`403` is said in plain words under the call; any other refusal shows the platform's `error`
sentence after "The call was not retried". The connections, services, the call-record predicate and
the `notifies` predicate are the Things the `Connection`, `Service`, `CallRecord` and
`NotifiedConnection` roles bind. The window also
reads the Things waiting for this one, along the predicate the `AwaitedThing` role binds, with what
they are, because a waiting Thing or its archetype names the connection it is answered through. A page's
subscription carries none of them, so the window reads them once when it opens on a Thing, in one
request, and keeps reading the Thing's relationships from the page. Only the subject of a
relationship counts as handled. The platform announces no change to a call's state on the live
stream, so each handled relationship is read back in the same request round as the states.

**Why a service decided about a Thing.** For a Thing a service decided about, the card opens a second
block: the kind of decision, the instant, what was chosen and the rule it was decided under. Both halves
come from one renderer — a consideration held through the support predicate reads *for* the choice, one
held through the refusal predicate reads *against* it, naming the candidates it turned away and, where it
turned away more than it names, how many in total. Every property a constraint names is read at the
decision's own instant, through the things route's timestamp, never live: a value the platform cannot
answer for that instant reads as *not recorded*, and a Thing retracted since the decision still answers,
because that route resolves before the active filter. Where more than one decision was taken about a
Thing, the latest opens the block and the earlier ones are one click away, each with its own instant; a
decision's own card opens on the same block. Nothing here names a predicate or an archetype: each is
found through the role that binds it.

**A figure opens to show what it is made of.** A dotted rule under a kpi appears only where the
binding's shape says the model derived the figure, and opens to the same narrowed question asked for
its rows: the Things a count counted, the members an aggregate reduced with each one's contribution,
both sides of a ratio, the periods a window covered. Nothing is resolved until a reader opens it.

### 93. The widgets that write, and translation
Two widgets write. Unless they change the model itself, as described below, both write to the route the description names under the console's session — a service
endpoint by its name through the server's forwarding route, or, written as a path beginning with
`/`, a route on the platform itself: **`action`** decides about a row it lists — a choice names either the
Thing the act is about (a reason, a verdict, a disposition) by its identifier in `target`, or the act itself,
sent as `view`; that Thing is sent as `reason`, by its identifier to a route on the platform and by its name to a
service endpoint; a row may ask for a value first, typed (a `secret` is typed masked, for a password) or chosen by
name from a roster, and a row marked `repeatable` can be pressed again, with the answer to the last
press shown beside it — and **`form`** records something nothing on the page lists yet, with typed
or chosen fields and an optional preview act. What is sent is plain data: a number as a number, a multiple choice as the
names chosen, an optional field left empty not at all, no field naming an actor. A refusal is
shown in the endpoint's own words. A press the route accepted makes the page ask the platform again,
so a table on the same page shows what the press changed — a write the platform records outside the
model, an account, announces nothing on the stream. The platform's own administration route,
`POST /api/auth/administration`, takes these bodies for its Accounts, Chat applications and API keys pages; no shipped
service endpoint takes them, and one a model registers has to accept
`{ view | reason, record, …asked }` or `{ view, …fields }` and answer `{ said }` or `{ error }`.
A route on the platform is also sent the row's id as `recordId`.

An `action` widget can say more than its listed choices:

- **`writes.choicesFrom`** gives one button per Thing a binding returns, each related to the row
  along a predicate the description names, so the choices come from the model — the Submissions
  page's dispositions are offered this way. A listed choice whose `target` holds the identifier of one
  of those Things takes that Thing's button, and a press on a platform
  route sends that identifier as `reason`. **`offeredIn`** beside it names the predicate those Things
  reach states along: a Thing that reaches one or more states is offered only on a row in one of them,
  and a Thing that reaches none is offered on every row.
- **A choice's own `via` and `asks`** let one button post to its own route and ask its own questions;
  a choice with its own asks reads each roster when it is opened on a row, with that row as `$scope`,
  and says when a roster could not be read.
- **A refusal that carries `toChoose`** lists what the project and a submission hold differently, as the
  route that approves a submission answers. The widget shows both sides of each line, and once one is
  chosen for every line it sends the same press again with them as `choices`. A press that was taken
  and answers `keptInTheProject` has those lines shown above the list.
- **`writes.stamps`** sets a time on the row after a press, except where the press posts to a route on
  the platform, which records the time itself. **`decided`** puts the decided rows behind a
  **Show decided** switch.
- **`writes.carries`** declares `{ property, reads }` values the created Thing carries, read off the
  row. It is a declaration only: the endpoint decides what is written.
- **`changesSincePromotion`** shows on each row the inputs that changed since the row was last
  promoted, or since it was last decided where there was no promotion, each with its earlier figure and
  its figure now. The heading says which of the two it was compared with and when, and a figure the model
  kept no history of reads as not known. Its `follows` lists the predicates a promotion follows. One request
  covers a hundred rows. The page asks at once when other rows are listed, and otherwise no more than once a
  minute, because the platform reads the history of every Thing with an input. Only an editor or an
  administrator may ask; anyone else sees why it could not be read.
- **`reads`** states, for a key under `shows`, the words for each fixed name its cells hold, as a table
  column's `reads` does: `{ "standing": { "inUse": "in use" } }`.
- **`visibleRows`** caps the list at that many rows and scrolls the rest inside the card; every row
  stays in the page, unlike a table's. The list is never lower than its first row, however many lines
  its fields and buttons take, and shows its scroll bar while more rows follow.

**Changing the model with no route.** A form can add a Thing to the model, and a choice can correct the Thing of its
row. The page sends one fragment, so all of a press is written or none of it. Only an editor or an administrator sees
such a form or button; a viewer sees the rows alone, and the platform refuses the write of anyone else.

- **`writes.adds`** on a form, in place of `via` and `act`, names the `archetype` of the new Thing and, in `nameFrom`,
  the field that names it. `fields` says where each answer is written: `{ property, type }` for a value, or
  `{ predicate }` for a relationship to the chosen Thing. `relates` lists the relationships every added Thing gets, and
  a `target` of `$scope` is the Thing chosen on the page, without which nothing is added.
- **`changes`** on a choice has the same `fields`, for the values the choice itself asks. A field left empty changes
  nothing, and a chosen Thing takes the place of the one before it. `sets` lists values the press states itself, such as
  `{ "property": "{<Spring>}.isOpen", "type": "vos.Boolean", "value": false }`.
- **`worded`** beside a property keeps a text as words by language, under the language of the page. The words stand under
  English too until the Thing has English words of their own, because every reader falls back to English.
- **Two people at once.** A correction states which Thing it found chosen. Where somebody else has chosen another since,
  nothing is written and the page says so. For a value typed by both, the later one stands and the history holds both.

**Setting the inputs of a study.** On a page that takes edits, an `inputs` widget, a table's `editable` column
(chapter 89), `shareBoxes` and `checkList` (chapter 91) set what the model lets a submitter set, saving each change as it
is made.
The submitter's own pages take edits, and so does a console page for an editor or administrator while one site is chosen
on it. Such a console page waits the `pauseMilliseconds` of the Thing bound to the `PublicPagePostPause` role before it
sends an edit, and takes no edits where the model states none. A change made in the console returns a decided submission
to review, and the submitter's log says that the reviewing side made it.
On any other page, and in the console for a viewer, the fields of an `inputs` widget are greyed with the model's
values in them, and the other three show the same values without a way to change them. Each entry of an `inputs` widget's `fields` is about one
Thing, reached from `thing` along `via` as a `value` binding reaches it, and is one of two kinds:

- **A value** names its `property`. Its name, hint, limits, step, unit and sources come from the Thing that names the
  property, never from the page, and a red star marks a value with no source yet. Where the model gives both limits, a
  number outside them is not sent, and the field says what they are. `estimateLabel` words a button that takes a stated
  value back, so the model's own applies again. `readOnly` shows the value without a control, whatever the model lets a
  person set. `shownAs` with `slider` shows a number as a slider between the two limits of the model, which saves once it
  is let go; where the model gives fewer than two limits, the number field stays.
- **A choice** names a `predicate`, by identifier, and lists the Things that `choicesFrom` answers. Its `label` is the
  page's, because a predicate has no words of its own. `orderKey` names a column holding a number to list them by;
  left out, they are listed as the rows arrive. While the Thing has no relationship of its own along the predicate, the
  field shows the one its nearest kind states, because the model's formulas use that one, and a line says so.

A value the intake refuses is followed by the reason, beside its field.

**Translating a description.** Author in one base language, then add a top-level `translations`
map from language code to base string to translated string, keyed by language rather than region
(a regional block overlays its language's). Resolution is the regional entry, else the language's,
else the base text — never blank, never a raw key. Every human-facing label is looked up: titles,
subtitles, hints, the compare label, units, target labels, footnotes, column and row labels, stage
labels, a verdict's `reads` and `levers` wordings, an origin's wordings, a form's fields and
submit label, the `label` and `estimateLabel` of an `inputs` widget's fields, the `mobilityHubLabel` of a map's entrances, the detail block's labels,
an overlay map's class labels, and each `overlayTag` sentence
and its figures' units; the tag's `{month}` and `{bearing}` are the model's month words and the words of
the bearing row's Thing, read as model content. Model vocabulary is never looked up — binding values,
state names, archetypes, property names, predicate names, row keys, colours, formats, the page
Thing's own name — so a translation can never corrupt what a binding resolves; and resolved row data
is model content, shown in the model's own language. A row's label is shown in the page language where
the page names a `wordingKey` holding the Thing's `wording`: what the binding resolves stays the same in
every language, and only the drawing picks the language. The name of an input that would move a figure is the one exception, read
from the model's own words by language rather than from the page. A term a form or an asked field offers — a programme
category, a hazard, a predicate offered to travel with the site — states its words in a `wording` property the model carries, read in the reader's language, and
is submitted by its identifier, the `id` the form's options serve beside its name.

### 94. Tiles, and what a page is sent
A section may name a **theme** the model declares by its identifier — a Thing under the archetype the `Theme` role binds,
carrying `colour`, `icon`, `order` and `wording` — and a page that draws themes then draws the section
as a card in the theme's colour, named by the section's own title where the page gives one, then by the theme's words in the
page language, then by the theme's name. A click opens every widget of the section, its kpi widgets
among them, one page at a time where the section's layout is `bulletin` (chapter 89); a card over a
section with no widgets is not a button. A
section carrying `facts: true` marks its kpi widgets as facts about the page's subject rather than a
topic; the site study's Data step draws them as one row under the page title, each with its title and
its value in its format and unit. A section may also carry a `card`: a `reading` binding with its `format` and `unit`, a
`detail` (a `wordingKey` naming a sentence in the description's `translations`, and the `figures` the
sentence names, each a `key`, a `value` binding and a `format`), a `secondDetail` written the same way
and drawn under it, such as how many of a site's hazards are graded, a `tick`, a `verdict` binding, and a
`waiting`, a `verdict` binding. A figure that reads words rather than a number binds rows and names a
`wordingKey`, the cell holding each row's `wording`: it shows the words of every row in the page language,
in alphabetical order, and has no answer where there is no row.
The page asks the platform for every binding a card holds. The card shows the theme's icon beside its
name, the reading with its unit, and the detail sentence with each figure in place of its `{key}`, the
unit and the sentence worded through the description's `translations`. A reading with no answer reads
*waiting for its reading* while the `waiting` verdict holds a state, and *not assessed* otherwise, with
no detail line, as does a section with no card and no widgets; a detail line with
any figure unanswered is left out whole, and the other detail line stays. The card is ticked, in the verdict's own words, when the
`tick` verdict holds a state, whether or not the reading has an answer. Under the cards a strip holds
one entry per theme in the themes' order (a dot in the theme's colour, the name and the reading, or
the words the card shows for a reading with no answer), and is not drawn while a section or one of its widgets is open. An opened section is
headed by its name and the card's reading as the card showed it. A widget opened full width keeps that
heading, offers the way back to the section by its name and the way back to the cards, and lists the
page's facts beside the heading; the row of facts is drawn over the cards and over an opened section. Escape steps back from
a widget to its section and from a section to the cards. A chart opened full width shows its table in
place of the chart on its **Table** button and the chart again on the next press; everywhere else the
table opens under the chart. A bulletin section draws each chart in full as its page and offers no
tiles. **Words with figures.** Any widget may carry `figures`, each a `key` with a `value` binding
(one number, or a held state's words where it is a `verdict` binding) or, on a month strip, `months`
listing the months whose drawn value is at or above, or below, a bound; and `says`, sentences drawn
under the widget. Each `{key}` in the widget's title, hint and sentences is replaced by its figure in
the figure's `format` and `unit`, and a list of months reads as runs of months, such as "October to
May". A sentence whose list of months is empty reads its `whenEmpty` instead, or is left out; a text
with any figure unanswered is left out whole, as a card's detail line is. An opened section offers each chart as a tile: the chart's small picture
(its marks, with no legend, axis labels, tooltip or table), its title and the window its question
covers, in words. Pressing a tile opens the chart full width. A tile whose answers have not arrived
says it is waiting; one whose question failed says so, and pressing it asks the chart's questions again
instead of opening it; one whose answers arrived with nothing to draw, such as a soil chart whose
source gave up on every depth, reads *not assessed* in place of its picture. A widget that is not a
chart is drawn in full with its own button to open it. The chart colours meet WCAG 2.2 against the
tile in both themes: every series and both steps of each diverging arm 3 to 1, and the muted axis and
label text 4.5 to 1.
A page may write a `sources` part. It names its steps by the identifiers of the roles that bind their
predicates: `held`, which may be left out, from the page's subject to each Thing it has, such as each
hazard assessment and each soil horizon, because a source called once for each of those records its
call on that Thing and not on the subject; `coverage`, from the page's subject and from each of those
Things inbound to each coverage of it; `source`, from a coverage to its source; `variable`, from a
source to each variable it provides; and `licence`, from a source to its licence. It also names the
property read at each stop: `resolvedAt` on a coverage, `name` on a source (the source's wording,
translated), `propertyName` on a variable and `credit` on a licence. The console's page selector and
the intake service's findings reading both follow the coverage, source, variable and licence steps, one
step each, after the page's own walks; a Thing the subject has is looked at only when the page's own
walks reach it. On such a page a waiting tile names each source that provides a property its chart asks
the history of and whose coverage has not resolved (a source called once for each Thing the subject has
counts as resolved only when every one of its coverages has), by its words in
the page language, or by its name where it has none; and an opened section draws one line under its
widgets listing the credit line of the licence of each resolved source its charts read, each credit
line once. A page without the part draws no such line, and its waiting tiles say only that they are waiting.
A `format` may be `latitude` or `longitude`, which read signed degrees as "25.13° N" and "55.34° E",
or `utcOffset`, which reads a number of seconds as "UTC+5:30", rounded to the minute, so an offset
within half a minute of zero reads "UTC+0". A format may show the value it is given in another unit,
with that unit's label beside it; a figure worked out from several values, a judged threshold or an
aggregate comes from the model, never from the page. The signed-in pages draw no tiles, so a description naming a theme renders
there as a list of sections. The themes reach the public pages through the intake service's form
route, found through the role.

**What a page is sent.** A page opens the subscription its description implies (chapter
87), so a binding reaches its subject either by naming it or by walking to it; a
Thing the description never mentions is not sent, and a binding over it resolves to nothing. A walk
of two steps is asked for as one path, because the second step applied to the scope Thing would
reach nothing.

### 95. The map and its basemap sources
The console ships the map; the model supplies what it draws. No provider address, tile-server name
or attribution text appears in the console, so changing a deployment's imagery is a model edit. The
Data and Operations pages hand their basemap sources to an overlay map (chapter 91), which offers them
as every map does; with no source, or a border of fewer than three corners, it draws a plain ground. It
paints its drawings on a canvas over the map, not onto the map's style.

A model declares an archetype that the `BasemapSource` role binds, and Things of that archetype; the
role binding and the property names are the whole contract, and the archetype may carry any name.

| Property | Required | Meaning |
| --- | --- | --- |
| `styleUrl` or `tileUrl` | one of the two | A map style file the map loads whole, or the address of picture tiles carrying `{z}`, `{x}` and `{y}` |
| `attribution` | yes | The credit the source's licence requires |
| `maximumZoom` | no | The deepest zoom the picture tiles exist for |
| `terrainTileUrl`, `terrainEncoding` | together | The address of height tiles, and how each packs a height into a pixel (`terrarium` or `mapbox`); the encoding is stated, never guessed |
| `terrainExaggeration` | no | How far to raise what the tiles describe |
| `buildingSourceLayer` | no | The layer inside the source's own tiles holding building footprints |
| `order` | no | Where the source stands in the layer switch |

The Thing's name is what the layer switch shows. Sources are offered by the order each states, then
by name, those stating none last, and a map opens on the first, unless the reader picked one before,
which the browser keeps. A source declaring the terrain
properties draws land in three dimensions — the ground raised, the basemap's buildings raised out
of it, a tilt control offered, the camera lifted far enough to see the horizon — and one declaring
none draws flat. The globe and the sky need no declaration. A source is dropped rather than drawn
when it carries no attribution, no address, or both a style and a tile address. Discovery reads
effective properties, because a loaded seed keeps a source's address as an override of what the
archetype declares, not as the source's own value. The platform repository ships a basemap template declaring a keyless street-map source and a
**Satellite** source, offered first, whose tiles come from the `EoxSatelliteTiles` registration
through the platform's own tile route rather than the provider's address. The map shows each
source's credit in full at every width and never shortens it, because a source's terms can require it
whenever its imagery is shown. A relative `tileUrl` — a path such as
`/basemaps/EoxSatelliteTiles/{z}/{x}/{y}` — is asked of
the server that served the page: the intake service for the public pages, the server itself for the
signed-in console. A signed-in map sends its sign-in with tile requests to its own server and to no
other, so no map provider is ever handed a pass. Anything put onto the
style — the boundary, an approximate area's dashed circle, a register's plots, the ground, the globe,
the sky — goes on once the map has settled, and once only, because each repaints the map. The map
draws a border's handles and reports each edit: a corner placed, the border closed on its first
corner, a corner moved, a corner dragged out of a side. A dragged handle goes back where it was, and
the page decides whether the edit stands, so the study's Location page refuses a border that crosses
itself while the intake pages take every corner where it is put. The page gives the border's
colours; the console keeps its green. A label the page gives, such as the study's "parcel · area",
sits at the middle of a border that encloses land. The map library is a separate download, loaded when a map
first appears, and the background script that reads its tiles is named in the source so the build
includes it; without the name, no tile is ever read and nothing says so.

### 96. Verifying a change
`npm run dev` serves the console, passing `/api` and `/basemaps` through to the server, `/feedback`
to the relay and `/intake/sites` to the intake service, each on its default port; `npm run lint`, `npm test` and `npm run build` (which type-checks)
are what the build runs, and a failure in any of them fails it. `npm test`, in the console and
in Tendril, fails a test during which React drew an update after the test stopped waiting, which
React reports as "not wrapped in act(...)": make the test wait, with `findBy…` or `waitFor`, for
what that update shows, rather than silencing the message. `npm run
test:integration` needs a running server and checks what only one can answer: that the
property type names the console holds are the ones the platform's write routes accept. Walk a
change through the model: load a seed, confirm every Thing and relationship draws, search, select a
Thing and a relationship, create a Thing from the command line and watch it appear without a reload,
cluster by `is`, open a member's inherited properties, and switch seeds.

A claim about how much the console asks of the platform — one read per completed request, a fetch
for every Thing the stream already delivered — is settled by counting, and only a tab can count.
`npm run count-requests -- --url <console> --page / --seconds 60 --out counts.json` signs in, opens
the page, watches, and writes how many requests the tab made per route (identifiers taken out, so a
hundred Things read one by one count as one route a hundred times) and how many stream events it
handled per kind. Point it at a broker that serves the built console, or at `npm run dev`.

---

## Part X — Using it from a chat application

*For anyone who wants an assistant in a chat application to read a model, or change it, with their
own account.*

### 97. Asking an assistant about a model

An assistant in a chat application can read the platform's models for you and, if you allow it, change
them. It does this through **Hypha**, the platform's server for chat applications. Hypha offers the
assistant tools: each tool is one thing the assistant can ask the platform to do, such as finding
Things or reading a page. The chat application and Hypha follow the Model Context Protocol, a published
standard that lets an assistant call other programs.

**What you need.** An account on the platform, the same one you sign in to the console with. From the
platform's administrator, Hypha's address, which ends `/mcp`, and the application's identifier and
secret. The administrator gets those by registering the application. Your chat application must be
able to add a server; some call it a connector or an integration.

**Connecting.**

1. In your chat application, add a server and give it Hypha's address, such as
   `https://example.org/mcp`. Enter the identifier and secret your administrator gave you. Some chat
   applications keep these two fields under advanced settings. Without them the sign-in cannot start,
   because the platform does not let a chat application register itself.
2. Your browser opens the platform's sign-in page. Sign in with your own account.
3. The page **An application asks to connect** names the application. Under **What it may do**,
   choose **Read only**, or **Read and change** if you want the assistant to make changes. **Read and
   change** is offered only to an administrator or an editor
   ([54. The Accounts, Chat applications and API keys pages](#54-the-accounts-chat-applications-and-api-keys-pages)). Press **Allow**, or
   **Refuse** to send the application away with nothing.
4. Your browser goes back to the chat application, which now lists Hypha's tools. Start a new
   conversation: one begun before you connected does not see them. Some chat applications also need
   the server switched on in each conversation, in the menu of tools beside the message box.
5. Ask your question. The chat application may ask you before the assistant uses a tool; Hypha marks
   which of its tools only read and which change something, and many chat applications ask only before
   a change.

The application holds a pass that lasts fifteen minutes and renews it without asking you.

**What the assistant sees.** Only what your account may see: the models you may enter, and in them the
Things, their relationships, the pages the model publishes and their figures. Every change it makes is
recorded under your account, as a change you make in the console is. What the assistant reads, it sends
to your chat application, and so to whoever runs that application. The assistant never reads what the
model marks as personal details: the Things of the kind the model binds to the role `personalDetail`,
such as the contacts who sent its submissions, with their names, email addresses and phone numbers. A
relationship, a walk or a service call that reaches one says "a personal detail, withheld" in place of its
name. A search leaves it out, and a search for that kind itself is refused. One asked for by name is
answered as a name no Thing holds; one asked for by its identifier is refused as withheld. A page
leaves it out, with every figure about it. A figure a service works out for a page reaches the assistant as the
service sends it, less any entry that names a withheld Thing by its identifier. A model that binds
no kind to that role marks nothing, and then nothing is withheld. Ask only about what you may share
with them.

**What to ask.** Ask in your own words. Questions like these work well:

| Ask | What the assistant does |
| --- | --- |
| Which models can you reach? | Lists the models your account may enter |
| Find the sites in this model and give me each one's name. | Finds Things by their kind |
| What pages does this model publish? Read me the first one for this site. | Lists the pages, then reads one in the words the console shows: each figure with its value, its unit and where it came from |
| Explain where this figure came from and what judges it. | Gives the figure's value, what it was worked out from, its inputs and the ranges that judge it |
| Which inputs behind this figure could I correct, and what are they now? | Lists each input, its value, whether a person can set it, and its limits |
| Compare these two buildings. | Sets the Things side by side in one table |
| Which services did the platform call for this site, and did each finish? | Lists each service call with its state, where the model connects services |

Ask about one kind or one Thing at a time. A question about everything in a large model at once can
need an answer too large for the chat application to hold.

**A page drawn in the chat.** Some chat applications can draw a page in the conversation when the
assistant reads it. You then see the page's cards, charts and tables as the console draws them, with the
figures as they were when the page was read. To see newer figures, ask the assistant to read the page
again. An action list, a form, a map with a backdrop or a 3D drawing shows its title and a sentence saying
that it is in the console. Under **Refused** and **Not read** the page lists the addresses of reads that gave no answer,
so a dash in a card that needed one of them does not mean that the model holds nothing. In other chat
applications, and for a page too large to draw, the assistant tells you in words what the page says. A page
that compares several sites is smaller to draw when you ask for one site by name.

On a **Read and change** connection you can also ask the assistant to set an input, to press a choice
on a page, to send a page's form, or to publish a page. Before each change it shows you what will be
written and asks you, where your chat application can ask. A choice pressed on a page is not undone by
any tool. Where a submission and its project both changed the same figure, an approval through the assistant
writes nothing: the assistant lists the figures, and you decide them on the Submissions page.

**Submitting land through the assistant.** Where your platform's administrator has set it up, you can
submit a piece of land from the conversation, on a **Read and change** connection:

1. Tell the assistant you want to submit land. It reads the form and asks you for the answers.
2. Give it your own email address. The platform mails you a code, and the assistant gives you the address
   of a page. Type the code on that page, never in the conversation. If the page names an address that is
   not yours, or you did not ask for a code, close it.
3. On the same page you may add one boundary file and tick the sites it is about. The file goes straight
   to the platform and not through the assistant. Where the platform has no place for files, the sites are
   still sent but the file itself is not kept, and the page and the assistant both tell you. Without a file,
   give the assistant the corners of the boundary.
4. The assistant shows you what will be sent: each site with its area and its number of corners, and your
   answers. Check them, because no tool takes a submission back. One submission is sent for each site.
5. Ask the assistant what the platform found. You can ask while the page's thirty minutes last; after
   that, read the result on the public page with a new code.

What you tell the assistant for the form, your name and email address included, goes to whoever runs your
chat application. Without an account, with a viewer's account, or on a **Read only** connection, use the
public form.

**When something is refused.**

| What you see | Why | What to do |
| --- | --- | --- |
| A tool that changes something is refused | The connection is **Read only** | End the connection and connect again, choosing **Read and change** |
| **Read and change** is not offered | Your account may only read | Ask an administrator for the editor role |
| A tool you expect is not listed | Your account may not use it, or the model has nothing it works on, such as no published pages or no connections to services | Ask the administrator |
| "The person has not typed the code on the page yet" | The code goes on the page the assistant gave you, not in the conversation | Open the page, type the code, then ask again |
| "This submission was open too long" | Thirty minutes passed since the code was asked for | Ask the assistant for a new code |
| "The platform refused the write, and nothing was written", with a reason | The platform's own checks refused the change | Read the reason and ask again differently |
| "This model cannot be described yet" | The platform is still preparing the model after a start | Ask again shortly |
| "A name holding a comma cannot be asked for by name" | A name with a comma cannot be looked up | Ask for the Thing's identifier first, then use it |
| The answer says more exist | A list answers a limited number of entries | Ask a narrower question, or ask for more |
| The chat application asks you to connect again | The connection was ended, or not used for thirty days | Connect again from step 1 |
| The browser shows "client_id names no registered client in use" instead of the sign-in page | The identifier entered is not one your administrator registered, or the application was withdrawn | Check the identifier with your administrator |
| The browser shows "redirect_uri is not a return address registered for this client" | The chat application sends people back to an address its registration does not hold | Ask your administrator to register the return address the chat application's own documentation gives |

**Seeing and ending your connections.** In the console, choose **Connected applications**, beside
**Log out**. Each row names an application, what it is allowed, when you allowed it and when it was last
used. Press **End** to disconnect it: its calls are refused from then on, and connecting again starts
at step 1. To remove the server from the chat application too, remove it in the chat application's own
settings.

**Setting it up.** An administrator registers a chat application on the console's **Chat
applications** page ([54. The Accounts, Chat applications and API keys pages](#54-the-accounts-chat-applications-and-api-keys-pages)).
Its return addresses are the ones the chat application's own documentation gives for adding a server
by hand. A sign-in whose return address differs by one character is refused; only the port of an
address to `127.0.0.1` or `[::1]` may differ. For example, Anthropic's page
[Authentication for connectors](https://claude.com/docs/connectors/building/authentication) gives
`https://claude.ai/api/mcp/auth_callback` for claude.ai and the Claude desktop and mobile apps. Check
that page before you register.
How to run Hypha, and every tool Hypha offers, are in [vos.Hypha/README.md](../vos.Hypha/README.md).

---

## Appendix A — Where each word is explained

| Word | Explained in |
| --- | --- |
| **Binding** | [27. Bindings, guards and deviations](#27-bindings-guards-and-deviations) |
| **Call record** | [28. When a state starts work](#28-when-a-state-starts-work) |
| **Checkpoint** | [31. Where every value comes to rest](#31-where-every-value-comes-to-rest) |
| **Connection** | [33. Three ways a service is started](#33-three-ways-a-service-is-started) |
| **Criterion** | [24. The criteria language](#24-the-criteria-language) |
| **Dashboard** | [20. Pages the model publishes](#20-pages-the-model-publishes) |
| **Derived value** | [25. Derived values: totals and formulas](#25-derived-values-totals-and-formulas) |
| **Fact**, **Observation** | [4. Two kinds of knowledge](#4-two-kinds-of-knowledge) |
| **Fragment**, **Seed**, **Template** | [19. Seeds, templates and fragments](#19-seeds-templates-and-fragments) |
| **Kind**, **Override**, **Effective properties** | [15. Things, kinds and inheritance](#15-things-kinds-and-inheritance) |
| **Mark**, **Role** | [18. Roles: how the platform finds what it needs without names](#18-roles-how-the-platform-finds-what-it-needs-without-names) |
| **Model** | [Part III — The model](#part-iii--the-model) |
| **Model clock** | [29. The clock](#29-the-clock) |
| **Mycelium**, **Trellis**, **Taproot**, **Rings** | [8. The names, and why they come from a forest](#8-the-names-and-why-they-come-from-a-forest) |
| **Pipeline** | [Part VI — Pipelines](#part-vi--pipelines) |
| **Predicate**, **Relationship** | [16. Relationships and predicates](#16-relationships-and-predicates) |
| **Range**, **State** | [23. Ranges: a named condition](#23-ranges-a-named-condition) |
| **Property**, **Retention**, **Write kind** | [17. Properties: type, write kind and retention](#17-properties-type-write-kind-and-retention) |
| **Selector** | [34. Reading live data: subscriptions](#34-reading-live-data-subscriptions) |
| **Service** | [32. What a service is](#32-what-a-service-is) |
| **Step 0, 1, 2** | [22. The journey of one change, in order](#22-the-journey-of-one-change-in-order) |
| **Study** | [9. From a piece of land to a living village](#9-from-a-piece-of-land-to-a-living-village) |
| **Thing** | [3. Three ideas, and everything else assembled from them](#3-three-ideas-and-everything-else-assembled-from-them) |
| **Watch** | [28. When a state starts work](#28-when-a-state-starts-work) |

## Appendix B — The criteria language on one page

| Element | Written as | Example |
| --- | --- | --- |
| A property of this Thing | its name | `quantity` |
| A property across a relationship | `[predicate].property`; steps joined by dots; `<-` walks a predicate backwards; a kind after a step narrows | `[feeds].quantity`, `[<-contains.Site.contains].area` |
| Comparison | `=`, `!=`, `<`, `<=`, `>`, `>=` | `daysOfSupply >= 14` |
| Arithmetic | `+`, `-`, `*`, `/`, parentheses | `storedM3 / dailyDemandM3 > 14` |
| Logic | `AND`, `OR`, `NOT` | `NOT (maintenance = true)` |
| Membership and pattern | `IN (…)`, `MATCHES 'pattern'` | `status IN ('open', 'held')` |
| Known or unknown | `IS KNOWN`, `IS UNKNOWN` | `percentOfConsumption IS UNKNOWN` |
| A state, own or across a relationship | `self.state HAS 'name'`, `[predicate].state HAS 'name'`, `NOT HAS` | `[poweredBy].state HAS 'Running'` |
| Quantifiers over related Things | `ANY` (default), `ALL`, `NONE` | `ALL [feeds].quantity > 0` |
| Totals over related Things | `MIN`, `MAX`, `SUM`, `AVG`, `COUNT` over `[path.Kind].property`, on the left of a comparison | `SUM [<-is.SolarArray].area > 5000` |
| A trailing window | `OVER instant LAST seconds` after a total | `COUNT [feeds] OVER flowed_at LAST 900 > 20` |
| A property's readings, grouped (in a formula) | `HISTORY series LAST seconds` then `BY fold function [parameter]` per step, the last `BY all`; a parameter is arithmetic, so `TO comfortHighCelsius * 1.1` ends a band at that product. A parameter ends at the next `BY`, `FROM` or `TO`, a comparison or a closing bracket, so scaling the whole term takes brackets: `(HISTORY … TO comfortHighCelsius) * 100` | `HISTORY [studies].temperature LAST 31536000 BY day Min BY all CountAtOrBelow frostCelsius` |
| The clock | `elapsed(x)` in seconds, `Now()` | `elapsed(lastInspected) > 86400` |
| The smaller of two figures | `min(a, b)`; unknown when either is | `min(harvestM3PerYear, demandM3PerYear)` |
| The larger of two figures | `max(a, b)`; unknown when either is | `max(countryKwhPerPersonPerDay, buildingKwhPerPersonPerDay)` |
| e raised to a figure | `exp(x)`; unknown when the figure is, or when the answer is too large for the platform's numbers; good to about fifteen significant figures | `(1 - exp(-1.5 * aerosolOpticalThicknessMean)) * 100` |
| A figure rounded up | `roundUp(x)`, the smallest whole number not below the figure, read to eight decimal places; unknown when the figure is | `roundUp(population / residentsPerNeighbourhood)` |
| The square root of a figure | `squareRoot(x)`; unknown when the figure is negative or unknown; good to about fifteen significant figures | `squareRoot(plotSquareMetres / plotDepthToWidthRatio)` |
| A figure only if a condition holds | `onlyIf(condition, figure)`; unknown when the condition fails or any figure in it is unknown; the condition is comparisons joined by `AND`, `OR` and `NOT` | `onlyIf(energyCover >= 1 AND foodCover >= 1, monthsToSelfSufficiency)` |
| The distance between two points | `DISTANCE(latitude, longitude, latitude, longitude)` in kilometres, by the model's area method; unknown when a coordinate is, or when the method cannot be read; in a formula, not in a range's criteria or a reduction's condition | `DISTANCE(latitude, longitude, climateDataLatitude, climateDataLongitude)` |
| The first figure with a number | `firstKnown(a, b, …)`, in the order written; an unknown, a text or a path reaching several Things is passed over, and zero is an answer | `firstKnown(measuredPopulation, plannedPopulation)` |

A criterion over a property nothing can supply answers false; the validator refuses it before it
ships. A total in a criterion answers zero over an empty set; a derived total that requires members
stays unknown over one, which is how a study says a figure is not measured yet. `IS KNOWN` answers
whether anything produced a value at all.

## Appendix C — The guides beside this one

| Guide | What it holds |
| --- | --- |
| Pipeline Playground | The example pipelines and how to use the editor |
| Relationship Services | How a relationship triggers a service; the connection and service model; the built-in `is` |
| Authoring a service; the service contract; the C# service host | Writing a service in any language: the routes, the credentials, subscriptions, writing back |
| Metabolism, Delta, Tributary, Forage, ModelBridge | One service each |
| Temporal Reads | How now and then are served, retention, the model clock, the two reductions |
| Land Intake | Taking in a piece of land and analysing it: the model, the intake, discovery, the calculations worked through, the public pages |
| Deployment, and the tunnel | The reverse proxy, what every service must bind, and reaching a machine with no public address |
| Hypha | Running the server chat applications connect to, registering a chat application, and every tool it offers |

## Appendix D — How every site figure is worked out

**Every figure the site analysis shows is worked out by the model, from a formula or a sum declared
once on the shared study kind. This appendix lists each one: how it is worked out, and why.** The
Land Intake guide works the same figures through with numbers for an invented site.

Four rules hold for every figure:

- **A missing input leaves the figure unknown, never zero.** A site nobody has assessed reads as
  *not assessed*, not as a site that failed.
- **An input takes the first of its sources that has a value**, always in the same order: measured from
  the building model, then stated by a person, then estimated from the land. A measured figure needs at
  least one object to measure, so with none it stays unknown and the next source is read.
- **Assumptions live on the shared study kind.** Every study inherits them. A project changes one by
  stating its own value on its study, and every figure that reads it recomputes.
- **Nothing is rounded where it is worked out.** Rounding belongs where figures are shown together, so
  two figures on one page cannot disagree.

In the tables, *first known of a, b* means the first of a and b that has a value. Names in `code` are
the property names in the model.

### The assumptions

An assumption is a value nobody measured. Each one below is a starting point, and a project overrides it
on its own study. Where no source for the value is recorded, the table says so.

| Assumption | Default | What it stands for | Why this value |
| --- | --- | --- | --- |
| `panelRatedPowerWatts`, `panelAreaSquareMetres` | 400 W, 2 m² | One solar panel's rated power and area, from which the study works out `moduleEfficiency`, the share of sunlight a panel turns into electricity under test conditions | A planning estimate for a common crystalline module; to be read from a module data sheet |
| `performanceRatio` | 0.75 | The share of the panel's output that reaches the meter, after the inverter, wiring, heat and downtime; dust is the soiling loss's | Set by the project owner; a ratio measured on a hot desert site is still to be found |
| `panelSoilingPercentPerDay` | 0.3 % | The solar output lost to dust each day after a cleaning | The middle of the 0.02 to 0.9 % a day a study of a 10 MW desert plant models |
| `dustEventSoilingPercent` | 2 % | The solar output a dust-event day takes until the next cleaning | A planning estimate |
| `panelCleaningIntervalDays` | 15 days | The days between two cleanings of the panels | A desert field study found 15 days the most practical interval |
| `estimatedDustEventDaysPerYear` | 0 days | The dust-event days a year read until the site's air quality record counts its own | No source yet |
| `solarSoilingLossCeilingPercent` | 50 % | The most of the solar output the soiling loss may take | No source recorded |
| `rooftopSolarSharePercent` | 100 % | The part of the solar that stands on roofs; the rest stands over crops | Panels over crops are a person's choice and never assumed |
| `agrivoltaicGroundCoverShare` | 0.35 | The share of the ground that panels over crops cover, by which the harvest under them falls | No source recorded |
| `networkLossPercent` | 3 % | The electricity lost in the village's own network, added to the demand | A power-flow calculation of one village gave 2.6 to 3.9 % |
| `hourlyBalanceYearsRequested` | 3 years | The latest complete years of climate the hourly balance reads | No source recorded |
| `unservedDemandPercent` | 1 % | The most of the demand that may go unserved before more panels and turbines are added | No source recorded |
| `largestGenerationOverbuild` | 3 | The most that is generated in a year, as a multiple of the demand and what the battery loses | No source recorded |
| `domesticWaterLitresPerResidentPerDay` | 163 litres | The household water one resident uses a day | A study of residential water demand in a desert city measured 155 to 171 litres a day |
| `irrigationDemandM3PerHectarePerYear` | 5,000 m³ | The water a hectare of growing land takes in a year | No source recorded |
| `roofRainCollectedPercent` | 80 % | The share of the rain falling on roofs that can be collected | A runoff coefficient of 0.9 is published for waterproofed roofs, and tiled roofs measure much lower; a rainwater harvesting standard is still to be found |
| `peopleFedPerHectareBaseline` | 2.5 | The people a hectare of growing land feeds in the baseline climate | Regenerative mixed farming that produces a full diet supports roughly two to three people a hectare. It is a proposal, not a sourced figure |
| `householdSize` (on the site) | 2.4 | The people who share one home | A planning norm every site starts from. A submission states its own. No source recorded for the value |
| `frostCelsius` | 0 °C | A day at or below this is a frost day | Water freezes at 0 °C |
| `hotDayCelsius` | 30 °C | A day above this is a hot day | No source recorded |
| `degreeDayBaseCelsius` | 18 °C | The daily mean temperature heating and cooling degree days count from | No source recorded |
| `wetBulbFatalCelsius` | 35 °C | The last line the wet-bulb chart marks. Wet-bulb temperature combines heat and humidity; the heat-stress bands themselves are the `WetBulbClass` Things, from 22, 25, 28 and 31 °C, one kind every site shares | No source recorded |
| `whoDailyLimitParticulateMatterTenMicrogramsPerCubicMetre` | 45 µg/m³ | A day whose mean passes it counts as a day over the limit for the coarser particles | No source recorded |
| `whoDailyLimitParticulateMatterTwoAndAHalfMicrogramsPerCubicMetre` | 15 µg/m³ | A day whose mean passes it counts as a day over the limit for the finer particles | No source recorded |
| `dustEventLevelMicrogramsPerCubicMetre` | 100 µg/m³ | A day whose mean reaches it is a dust-event day | No source recorded |
| `heavyHazeOpticalThickness` | 0.5 | An hour at or above it is a heavy-haze hour | No source recorded |
| `frostOccursFromDaysPerYear` | 1 day | The frost days a year from which the study says frost occurs | A judgement; no standard found |
| `hotDaysAreCommonFromDaysPerYear` | 30 days | The hot days a year from which the study says hot days are common | A judgement; no standard found |
| `heatStressOccursFromDaysPerYear` | 1 day | The heat-stress days a year from which the study says heat stress occurs | A judgement; no standard found |
| `dustEventsAreCommonFromDaysPerYear` | 10 days | The dust-event days a year from which the study says dust events are common | A judgement; no standard found |
| `heavyHazeIsCommonFromHoursPerYear` | 438 hours | The heavy-haze hours a year from which the study says heavy haze is common: 5 % of a year | A judgement; no standard found |
| `mostlyComfortableWithoutASystemFromPercent` | 50 % | The share of hours comfortable without a system from which the study says the site mostly is | A judgement; no standard found |
| `windowsCanUsuallyBeOpenFromPercent` | 75 % | The share of hours with windows open on the hourly air from which the study says windows can usually be open | A judgement; no standard found |
| `oftenComfortableInClothingFromPercent` | 20 % | The share of hours comfortable in summer clothing from which the study says the site often is | A judgement; no standard found |
| `strongSolarResourceFromKilowattHoursPerSquareMetrePerDay` | 4.5 kWh per m² a day | The mean daily sunlight on a flat surface from which the study says the solar resource is strong | A judgement; no standard found |
| `daysOverADailyParticulateLimitAllowedPerYear` | 3.65 days | The days a year over a daily particle limit the study allows before it says the limit is passed | The WHO global air quality guidelines of 2021 state their 24-hour levels as the 99th percentile, so 1 % of a year |
| `stormForceGustKilometresPerHour` | 89 km/h | The yearly peak gust from which the study says the site sees storm-force gusts | Force 10 on the Beaufort scale; that scale is for sustained wind and is read here against gusts |
| `windWorthHarvestingFromKilometresPerHour` | 12.3 km/h | The mean wind speed from which the study says the wind is worth harvesting | The US Department of Energy's small-wind guidance of 4.0 m/s at about 30 m, scaled to 10 m by the one-seventh power rule |
| `hyperAridBelowAridityIndex`, `aridBelowAridityIndex`, `semiAridBelowAridityIndex`, `drySubHumidBelowAridityIndex` | 0.05, 0.2, 0.5, 0.65 | The `aridityIndex` under which a site is hyper-arid, arid, semi-arid and dry sub-humid; each class starts where the one before ends | The UNEP World Atlas of Desertification, 1992 |
| `hazeAirMass` | 1.5 | The air mass the direct sunlight lost at the mean haze is worked out at: (1 − e^(−air mass × mean optical thickness)) × 100 % | No source recorded |

The class sets the climate charts colour by (`TemperatureClass`, `RelativeHumidityClass`,
`CloudCoverClass`, `RadiationClass`, `DaylightClass`, `WetBulbClass` and `WindSpeedClass`) are
shared Things, each class with its lower and upper bounds, so a deployment changes a band in the
model.

### Land

| Figure | How it is worked out | Why |
| --- | --- | --- |
| `totalSharePercent` (each allocation) | Every `sharePercent` on the same site, added up, without the categories laid over the others | |
| `normalisedSharePercent` (each allocation) | `sharePercent ÷` the larger of 100 and `totalSharePercent`, `× 100`; as stated for a category laid over the others | Shares that add to less than 100 leave the rest of the parcel free, and shares that add to more are scaled down to fit it |
| `parcelAreaHectares` (each allocation) | The `measuredAreaHectares` of the site's parcel | |
| `allocatedAreaHectares` (each allocation) | `normalisedSharePercent ÷ 100 × parcelAreaHectares` | The areas of a site's allocations never add up to more than its parcel |
| `sharePercent` (each `SystemLand`) | first known of `statedSharePercent`, `shareByDefaultPercent` | A study holds one Thing each for the land of energy, food, urban space and water, so a person can set a share whether or not the form gave one |
| `shareByDefaultPercent` (each `SystemLand`) | The form's shares of its categories, added up; the study's recommended share where the form gave none | Energy has no recommended share, so without one on the form it stays unknown |
| `mostSharePercent` (each `SystemLand`) | 100 less what the others take; energy, which is laid over the others, has none | Together the shares never pass the parcel. A share that is not known counts as no land taken |
| `landHectares` (each `SystemLand`) | Its share, scaled down where together they pass 100, `÷ 100 ×` the parcel's area | |
| `statedAreaHectares` (the parcel) | The area stated on the site, read back onto the parcel | So the parcel can compare the two areas itself |
| `statedAreaDivergencePercent` (the parcel) | `(measuredAreaHectares − statedAreaHectares) ÷ statedAreaHectares × 100` | What a person said the land measures and what the drawn boundary encloses are two different claims. Showing how far apart they are stops a wrong area being carried silently into every figure that grows with it. Unknown when nobody stated an area |
| `productiveFootprintHectares` | The `landHectares` of the food land | The form's share for food is that of the categories that are a `ProductiveFootprintCategory`. That is a kind each category is, through `is`, not a list of names in code, so a project whose land divides differently changes those relationships and no code |
| `urbanLandHectares` | The `landHectares` of the urban land | |
| `allocatedBuiltFootprintHectares` | `urbanLandHectares ×` the part of the form's urban shares whose category is a `BuiltFootprintCategory`; without urban shares on the form, the part of the urban land needed that is not services land; the whole urban land where neither is known | It moves with the urban share a person sets |
| `measuredRoofAreaM2` | The area of every roof in the building model, added up | |
| `builtFootprintHectares` | first known of `measuredRoofAreaM2 ÷ 10,000`, `allocatedBuiltFootprintHectares` | The order every input follows: the roofs once the building model holds any, the land set aside for building until then. 10,000 square metres make a hectare |
| `builtFootprintDivergencePercent` | `(measuredRoofAreaM2 ÷ 10,000 − allocatedBuiltFootprintHectares) ÷ allocatedBuiltFootprintHectares × 100` | Shows how far the building model's roofs are from the land the programme set aside for building |
| Dwellings (worked out by the page) | `population ÷ householdSize` | |
| People a hectare (worked out by the page) | `population ÷` the parcel's measured area | |

### Population

| Figure | How it is worked out | Why |
| --- | --- | --- |
| `statedPopulation` | The population stated on the site | |
| `measuredPopulation` | The occupancy number of every space in the building model, added up | |
| `population` | first known of `measuredPopulation`, `statedPopulation` | The order every input follows: measured before stated |

### Energy

| Figure | How it is worked out | Why |
| --- | --- | --- |
| `measuredArrayAreaM2` | The area of every solar array in the building model, added up | Where the model holds any, that area is balanced as it stands and nothing is sized |
| `solarResourceKwhPerM2PerYear` | The site's value, fetched by discovery | Sunlight belongs to the site, not to the study |
| `moduleEfficiency` | `panelRatedPowerWatts ÷ (panelAreaSquareMetres × 1,000)` | A panel is rated under a test light of 1,000 watts a square metre, so its rated power over that light on its area is the share of sunlight it turns into electricity |
| `dustEventDaysPerYear` | The site's `dustMicrogramsPerCubicMetre` readings over the latest ten complete calendar years in the site's own time, averaged for each day with at least 20 readings; the days at or above `dustEventLevelMicrogramsPerCubicMetre` counted for each year; the yearly counts averaged | |
| `solarSoilingLoss` | The smaller of `solarSoilingLossCeilingPercent` and `panelSoilingPercentPerDay × panelCleaningIntervalDays ÷ 2 +` first known of `dustEventDaysPerYear`, `estimatedDustEventDaysPerYear` `× dustEventSoilingPercent × panelCleaningIntervalDays ÷ 2 ÷ 365`, divided by 100 | Dust builds up from one cleaning to the next, so the panels carry half the interval's dust on an average day. A dust-event day's loss lasts until the next cleaning, half an interval on average |
| `otherGenerationMwhPerYear` | `annualGenerationMwhPerUnit` of every generator in the building model, added up | Only a yearly figure is known, so it is spread evenly over the hours |
| `countryElectricityPerPersonKilowattHoursPerYear` | The largest `nationalElectricityPerPersonKilowattHoursPerYear` that a Place the site is in has | A country without a figure leaves this unknown, never nought |
| `electricityPerPersonKilowattHoursPerYear` | The larger of the country's figure and what the buildings use for each person | The country's figure counts all of its electricity, so it also holds some of what the parts below add |
| `electricityDemandKilowattHoursPerYear` | `(` first known of `statedConsumptionMwhPerYear × 1,000`, `population × electricityPerPersonKilowattHoursPerYear +` the cars, the shuttle, the desalination, the wells, the fish, the farming under cover and the sensors, less what the cisterns save by cooling `) × (1 + networkLossPercent ÷ 100)` | A stated consumption takes the place of the sum |
| `solarGeneratedMeanKilowattHoursPerYear`, `windGeneratedMeanKilowattHoursPerYear`, `electricityGeneratedMeanKilowattHoursPerYear` | EnergyBalance adds up the hours of the latest complete years and writes what a mean year gives | See below |
| `demandMetShare`, `surplusShare` | The part of the demand met from the generation or the battery, and the part of the generation left over, both from the same hours | A village can generate enough over a year and still go short on winter evenings |
| `percentOfConsumption` | `electricityGeneratedMeanKilowattHoursPerYear ÷ electricityDemandKilowattHoursPerYear × 100` | |
| `peoplePowered` | `electricityGeneratedMeanKilowattHoursPerYear ÷ electricityPerPersonKilowattHoursPerYear` | |

**What an hour of sunlight gives.** The step works out the radiation on the tilted panels from the site's
radiation and the height of the sun. It multiplies that by the panels' rated power, `performanceRatio` and
`1 − solarSoilingLoss`. The rated power, what is lost between panel and meter, and what dust takes stay
separate inputs, so leaving a loss out is a visible omission.

**What is built.** Where the building model holds no arrays and no generators, the step sizes the
battery from the demand, then adds panels and turbines until no more than `unservedDemandPercent` of the
demand goes unserved, or until `largestGenerationOverbuild` is reached. What the roofs cannot carry
is not built elsewhere and shows as a shortfall. Panels stand over crops only where
`rooftopSolarSharePercent` is set below 100.

**Verdict.** Net positive at 100% or more, short of target below it, not assessed while unknown. A
site that generates at least what it uses is net positive by definition. Three ranges on the study
judge `percentOfConsumption`, so no service writes the verdict.

### Water

| Figure | How it is worked out | Why |
| --- | --- | --- |
| `precipitationMillimetresPerYear` | The site's hourly `precipitationMillimetres` readings over the latest ten complete calendar years in the site's own time, totalled for each year; the yearly totals averaged | The rain a typical year brings, from what was measured hour by hour, not one stated yearly figure |
| `harvestM3PerYear` | `builtFootprintHectares × precipitationMillimetresPerYear × roofRainCollectedPercent ÷ 100 × 10` | The 10 is two unit changes at once: a hectare is 10,000 square metres and a millimetre is a thousandth of a metre |
| `domesticConsumptionM3PerYear` | `population × domesticWaterLitresPerResidentPerDay × 365 ÷ 1,000` | |
| `irrigationConsumptionM3PerYear` | `productiveFootprintHectares × irrigationDemandM3PerHectarePerYear` | |
| `totalWaterDemandM3PerYear` | Every demand's `demandM3PerYear`, added up | |
| `percentOfWaterDemand` | `harvestM3PerYear ÷ totalWaterDemandM3PerYear × 100` | |
| `peopleWatered` | `harvestM3PerYear × 1,000 ÷ (domesticWaterLitresPerResidentPerDay × 365)` | Reads no population, so a submission carrying only a boundary still gets an answer |

**Each demand on the harvest works out its own share.** Each demand states its `servingOrder`:
drinking water 1, irrigation 2. Both the demands and their order are declared in the model, not
written into a service. A demand whose `servingOrder` is not a whole number, such as text or `true`,
counts as stating no order and is served first; demands with the same order are served by name.

| Figure (each demand) | How it is worked out | Why |
| --- | --- | --- |
| `takenBeforeThisM3PerYear` | What every demand served before this one took, added up | |
| `takenM3PerYear` | The smaller of `harvestM3PerYear − takenBeforeThisM3PerYear` and `demandM3PerYear` | One harvest serves every demand. Measuring it against each demand on its own counts the same cubic metre twice |
| `percentOfDemand` | `takenM3PerYear ÷ demandM3PerYear × 100` | Each demand is judged on its own. A site with plenty of drinking water and too little for irrigation reads the same combined figure as a site short on both, and the two call for opposite decisions |
| `shortfallM3PerYear` | `demandM3PerYear − takenM3PerYear` | The water that has to come from somewhere else |

**Storage — how long the tanks last.**

| Figure | How it is worked out | Why |
| --- | --- | --- |
| `measuredStorageCapacityM3` | The nominal capacity of every tank in the building model, added up | |
| `storageCapacityM3` | first known of `measuredStorageCapacityM3`, `statedStorageCapacityM3` | Storage has no estimate, so it is never worked out from the target it is judged against |
| `emergencyReserveM3` | `storageCapacityM3` | The analysis assumes the whole store is held back for an emergency. The formula is where that assumption lives: a project that holds back only part of its storage writes the fraction here, and nothing else changes |
| `percentOfAnnualConsumption` | `emergencyReserveM3 ÷ domesticConsumptionM3PerYear × 100` | |
| `daysOfSupply` | `emergencyReserveM3 ÷ domesticConsumptionM3PerYear × 365` | |

**Verdicts.** Water resilient at 14 days of supply or more; no source is recorded for 14 days. Each
demand is covered at 100%: a demand is met by the harvest or it is not.

### Food

| Figure | How it is worked out | Why |
| --- | --- | --- |
| `peopleFedPerHectarePerYear` | `peopleFedPerHectareBaseline ×` the climate factor of the class the site is classified as | Growing land feeds more people in some climates than in others. Every class's factor is listed under [The climate factor for each class](#the-climate-factor-for-each-class) |
| `peopleFed` | `productiveFootprintHectares × peopleFedPerHectarePerYear` | Reads no population, so a submission carrying only a boundary still gets an answer |
| `percentOfPopulationFed` | `peopleFed ÷ population × 100` | |

**Verdict.** Target met when a quarter of the population or more is fed. A quarter is a proposal, not a
sourced figure, like the yield it is worked out from. It is set where one site can be told from another,
rather than at a level of self-sufficiency no site reaches.

### Climate

Each figure is worked out from the last ten years of hourly readings: those discovery fetched for the site,
and those Stomata works out from them.

| Figure | How it is worked out | Why |
| --- | --- | --- |
| `comfortableWithoutASystemPercent`, `airMovementPercent`, `evaporativeCoolingPercent`, `directEvaporativeCoolingPercent`, `dehumidificationPercent`, `heatingPercent`, `coolingSystemPercent` | The share of the hours whose design strategy is of each kind: each hourly `designStrategyGroup` reading counts 1 when it names a Thing of that kind and 0 when not, averaged for each year and then across the years. Stomata writes one reading for each hour with a temperature and a humidity, naming the first group, by its `order`, whose tests the hour all passes. Each group holds its tests in the model, so a project changes, reorders or adds a group by editing Things. The shared template's groups, in order: comfortable as it is (inside the summer or the winter zone in still air, at or under `comfortHumidityRatioLimitGramsPerKilogram`); with air movement (the same at `airMovementMetresPerSecond`); dehumidification needed (inside a zone, above the humidity limit); heating needed (colder than the winter zone); direct evaporative cooling (warmer than the summer zone, at or under the humidity limit, with a wet-bulb at or below that of the summer zone's hot, humid corner, the Climate Consultant rule); two-stage evaporative cooling (the same once an indirect stage has taken `indirectEvaporativeStageShare` of the wet-bulb depression at constant humidity); cooling system needed (every other hour). A zone is the air temperatures where the predicted mean vote is −0.5 to +0.5, for `summerClothingClo` or `winterClothingClo` at `metabolicRateMet`. The vote is Fanger's, as ASHRAE 55-2017 gives it. Above 0.2 m/s, that edition's limit for its elevated air speed method, it is worked in still air at a temperature lowered by the cooling effect: the drop at which still air gives the same standard effective temperature, by the standard's two-node model at the site's air pressure. The cooling effect is worked without the convection the body's own activity makes, which the standard effective temperature otherwise counts above 0.85 met | A strategy group weighs humidity and air movement as well as temperature. The site's history holds no radiant temperature, so mean radiant temperature is taken to equal the air's |
| `windowsOpenOnHourlyAirPercent`, `windowsOpenOnDailyAirPercent` | The share of the hours the hourly `windowsOpenOnHourlyAirHours` and `windowsOpenOnDailyAirHours` readings mark, averaged for each year and then across the years. Stomata writes both; its README names the limits each reads | An hour's air and a day's air are judged against different limits, so each has its own share |
| `frostDaysPerYear` | Each day's lowest temperature; the days at or below `frostCelsius`, counted for each year; the yearly counts averaged | The figure describes a typical year, not any single one |
| `hotDaysPerYear` | Each day's highest temperature; the days above `hotDayCelsius`, counted for each year; the yearly counts averaged | As above |
| `referenceEvaporationMillimetresPerYear` | The site's reference evaporation, totalled for each year; the yearly totals averaged | As above |
| `aridityIndex` | `precipitationMillimetresPerYear` divided by `referenceEvaporationMillimetresPerYear` | The rain a year set against the water the air could take up, which the aridity classes read |

Stomata also draws the study's outlines each time it works out the study's climate, so they always
come from the inputs of that run: `comfortZoneInStillAirOutline`, `comfortZoneWithAirMovementOutline`,
`directEvaporativeCoolingOutline` and `twoStageEvaporativeCoolingOutline`. Each is a GeoJSON Polygon in the
psychrometric chart's own units, air temperature in °C across and humidity ratio in g/kg up, its corners
rounded to a hundredth. An evaporative outline is drawn over the temperatures and humidity ratios the site
recorded. An empty outline, `{"type":"Polygon","coordinates":[]}`, means no hour qualified: that cooling
brings no air in the site's recorded range into the summer zone.

Over the same chart it draws a curve of constant relative humidity at each 10 %, from
`relativeHumidityTenPercentOutline` to `relativeHumidityOneHundredPercentOutline`, at the site's air pressure.
Each is a GeoJSON LineString with a point at each whole degree from the site's coldest hour to its hottest,
rounded outward, and it ends where it reaches the whole gram above the site's dampest hour. A curve wholly
above that is written with no points. The curves need only the site's elevation and hours, so a study that
lacks a comfort input still gets them.

Two more outlines, `comfortZoneInSummerClothingOutline` and `comfortZoneInWinterClothingOutline`, are
drawn against relative humidity: air temperature in °C across and relative humidity in percent up, one
row at each 5 % where the predicted mean vote in that clothing is −0.5 and +0.5 in still air, each row cut
off where its air holds `comfortHumidityRatioLimitGramsPerKilogram` at the site's air pressure. In the
same run Stomata also writes `summerComfortLowerCelsius`, `summerComfortUpperCelsius`,
`winterComfortLowerCelsius` and `winterComfortUpperCelsius`: the temperatures where the vote in that
clothing is −0.5 and +0.5 in still air at the study's `comfortBandRelativeHumidityPercent`. The humidity
ratio limit does not cut these four, and a study that declares no such humidity gets no limit. For each
hour with a temperature and a humidity it writes `comfortableInSummerClothingHours` and
`comfortableInWinterClothingHours`: 1 when the vote at that hour's own temperature and humidity, in still
air and in that clothing, is within −0.5 to +0.5 and its humidity ratio is within the limit, else 0. A study
that loses an input keeps the limits and outlines it was last given.

Stomata also relates each month of the study to the WindDirectionSector its wind prevails from. For
each month in the site's own time, every hour the site holds with both a direction and a speed adds its
speed times the unit vector of its direction, which is the rule of the yearly
`prevailingWindFromDegrees`. Every paired hour is read, not only complete years; on a site holding
exactly ten complete years, as Tributary fetches, both figures read the same hours. The bearing goes to
its sector by `centreDegrees`, by the rule the wind rose cells use, and a month whose steadiness is
under `prevailingWindLeastSteadiness` holds no sector. One write per run makes the study's
MonthlyPrevailingWind Things that are missing, relates each changed sector along `prevailsFrom`, and
retracts the sector it replaces; a run that changes nothing writes nothing. A read of the model at an
earlier instant holds the replaced sector only with `retracted=true`. With the limit or the site's
`utcOffsetSeconds` unknown, no month is written; with the vocabulary missing, or the months not each
stating a different `order` from 1 to 12, a warning names what is missing. Either way, the rest of
the run goes on.

Stomata also writes the site's sun for each month, worked out from the site's latitude and longitude for
the month's fifteenth day: its height at noon, and the bearings and hours at which it rises and sets. The
Lite Data page's sun crosses the month's own arc from these figures, and the heat map by month draws its
sunrise and sunset from them. Each hour's snow is written as millimetres of water,
`snowfallWaterMillimetres`, the hour's precipitation less its rain, so rain and snow stack on one scale.

Stomata writes `climateWorkedOutAt` as the model time it read before it read the study's inputs,
so a correction made during a run is later than that time and calls the step again. A model clock
Stomata cannot read fails the call before anything is read or written, as one the orchestrator may
try again. Stomata answers the call once it has found the study, and works the study out after the
answer, one piece of work for each study, since ten years of hourly readings take longer than the
call may wait. A failure after the answer is logged with the study, the run and the step and writes
no stamp, so the run sees it only when its wait for the stamp passes its limit.

Every threshold these read is an assumption on the study, so nothing that reads one holds a number of
its own. A study that moves its frost threshold recomputes its frost days.

### The climate factor for each class

A site's climate class is a Köppen-Geiger code, fetched by discovery. The first letter is the climate
group: A tropical, B dry, C mild, D continental, E polar. In the C and D groups the second letter says
when rain falls (`f` all year, `w` dry winter, `s` dry summer) and the third says how warm the summer is
(`a` hot, `b` warm, `c` cool, `d` very cold winter).

The factor comes from an estimate table that gives each climate a **growing-days factor** (how long the
growing season is) and a **rainfall factor** (how much rain falls), and multiplies them. The baseline
climate, hot-summer continental, has a factor of 1. A class the table has no row for takes its factor by
one of the rules in the next section.

| Class | Climate | Growing days × rainfall | Factor | Where it comes from |
| --- | --- | --- | --- | --- |
| Af | Tropical rainforest | 2.0 × 1.1 | 2.2 | Table |
| Am | Tropical monsoon | 2.0 × 1.1 | 2.2 | Table |
| As, Aw | Tropical savanna | 1.6 × 1.0 | 1.6 | Table, one row for both |
| BWh | Hot desert | 1.8 × 0.3 | 0.54 | Table |
| BWk | Cold desert | 1.0 × 0.3 | 0.3 | Table |
| BSh | Hot semi-arid | 1.4 × 0.6 | 0.84 | Table |
| BSk | Cold semi-arid | 1.0 × 0.6 | 0.6 | Table |
| Cfa | Humid subtropical | 1.4 × 1.1 | 1.54 | Table |
| Cfb, Cfc | Oceanic | 1.2 × 1.0 | 1.2 | Table, one row for both |
| Csa, Csb | Mediterranean | 1.3 × 0.8 | 1.04 | Table, one row for both |
| Csc | Cool-summer Mediterranean | 1.3 × 0.8 | 1.04 | Rule 2: the Mediterranean row |
| Cwa | Dry-winter humid subtropical | 1.4 × 1.1 | 1.54 | Rule 1: as Cfa |
| Cwb | Subtropical highland | 1.2 × 1.0 | 1.2 | Rule 1: as Cfb |
| Cwc | Cold subtropical highland | 1.2 × 1.0 | 1.2 | Rule 1: as Cfc |
| Dfa, Dwa | Hot-summer continental | 1.0 × 1.0 | 1.0 | Table, one row for both |
| Dfb, Dwb | Warm-summer continental | 0.8 × 1.0 | 0.8 | Table, one row for both |
| Dfc, Dfd | Subarctic | 0.4 × 0.6 | 0.24 | Table, one row for both |
| Dwc, Dwd | Dry-winter subarctic | 0.4 × 0.6 | 0.24 | Rule 1: as Dfc and Dfd |
| Dsa | Dry-summer hot continental | 1.0 × 0.8 | 0.8 | Rule 3 |
| Dsb | Dry-summer warm continental | 0.8 × 0.8 | 0.64 | Rule 3 |
| Dsc, Dsd | Dry-summer subarctic | 0.4 × 0.6 | 0.24 | Rule 3 |
| ET | Tundra | 0.1 × 0.4 | 0.04 | Table |
| EF | Ice cap | — | 0 | Rule 4 |

### Why each rule for a class the table has no row for

1. **A dry winter counts the same as rain all year.** The table already does this: it puts Dwa in one
   row with Dfa, and Dwb with Dfb. The same grouping gives Cwa, Cwb and Cwc the factors of Cfa, Cfb and
   Cfc, and Dwc and Dwd the factor of Dfc and Dfd. The rule takes both factors from one row, as the
   table always does, rather than mixing a row's growing days with another row's rainfall. If a highland site deserves more credit, that is a
   farming judgement for the table, not for this rule.
2. **Csc joins the Mediterranean row.** That row already covers both a hot summer (Csa) and a warm
   one (Csb). What defines it is the dry summer, which Csc shares.
3. **A dry-summer continental class takes its all-year class's growing days, times the lower of that
   class's rainfall factor and the Mediterranean row's 0.8.** The table has no dry-summer continental
   row and no grouping to extend. A dry summer falls in the growing season, so it costs more than a dry
   winter, when continental ground is frozen anyway. The table charges the Mediterranean climates 0.8 for
   it, so the same charge applies here. Taking the lower of the two keeps a dry-summer class from
   scoring above its all-year class: Dfc and Dfd already have a rainfall factor of 0.6, below 0.8, so Dsc
   and Dsd keep it.
4. **EF is zero.** Permanent ice grows nothing. Zero is an assessed answer; leaving the figure
   unknown would read as *not assessed*.

A class a project adds without a factor still reads its food figures as unknown, rather than borrowing
the factor of some other climate.
