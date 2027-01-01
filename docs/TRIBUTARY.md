# Tributary

Tributary is the VillageOS service that fetches data from outside sources over HTTP. Given an endpoint registered
in Mycelium, it resolves that endpoint's effective properties, performs the HTTP call
(with optional authentication and paging), optionally reshapes the response with a JSONata
expression, and writes the readings onto each entity's time series.

It also answers the orchestrator's step request, so a fetch, or a request to have a Thing's history
judged, can be a box on a pipeline canvas. The service's `callParameters` choose which: the
`FetchesSourceService` holds `{"step":"fetch"}` and the `HistoryChangedService` holds
`{"step":"historyChanged"}`, and `GET /manifest/{step}` declares each one's ports. `GET /manifest` still answers
the fetch step's ports. A box naming no step is fetched.

The fetch step's `call` input is a collection, so a list runs once per item, and holds `endpointName`,
`subjectId` and `addressParameters`; its `outcome` output holds the call as handed plus `written`, or
`reason` on a failure. As a step, a refusal is a `fail` answer whose error is `<status>: <words>`,
followed by `: <detail>` when the refusal carries one, such as why a reshape failed; the detail is cut
at the same length as a provider's words. It may be tried again — `retry`, with the provider's
`Retry-After` as `afterSeconds` — for 408, 425, 429, every 5xx, the provider-away 404, and a provider
that could not be reached or did not answer in time. Any other refusal, and a registration whose
settings will not do, is final.

The `historyChanged` step takes one Thing on its `subject` input, as its id or an object naming it by
`id`, and asks the broker to judge that Thing's stored history
(`POST /api/things/{id}/history/changed`): its current values move to the newest stored readings and
the derived values reading those series are worked out again. The step passes `subject` on. A refusal
below 500, such as a Thing the broker does not find or may not write, fails it for good. A 408, a 429, a
5xx (a busy broker's 503 with its `Retry-After`), a broker that cannot be reached, or no answer in time
fails it so it may be tried again. `subject` is a collection marked `eachItemOnce`: a list runs once per Thing, and
a Thing that several wires hand on is judged once in a run.

It is deliberately **the same for every source** — there is no code for any one provider. A specific source
(ArcGIS/ESRI, an OAuth2 REST API, a plain JSON endpoint, a map-tile server) is expressed
entirely as an endpoint *template* plus a registration, never as a branch in Tributary.
This page is the reference for the token-exchange, offset-paging, and
non-text-payload *mechanics* and the `EsriEndpoint` and tile templates,
alongside the model the service sits on and the boundary it respects. `SERVICES.md`
section 14 summarizes how Mycelium hosts Tributary as an endpoint service and points
back here.

## The endpoint-template graph

Endpoints are not free-form. The seed declares a **tree of templates with one root**, bound
by the `Endpoint` role, and Delta checks every registration against it (see
[`DELTA.md`](DELTA.md) and `SERVICES.md`). A registration `is` a template, which `is` the
root — the properties it may state are every key declared along that chain, and a value
resolves to the closest ancestor that declares it:

```mermaid
flowchart TB
    Endpoint["<b>Endpoint</b> (root)<br/>reaches no kind"]
    Esri["<b>EsriEndpoint</b> (source type)<br/>ArcGIS field names fixed by the source type"]
    Tile["<b>TileEndpoint</b> (source type)"]
    Reg["<b>a registration</b><br/>fills the required blanks:<br/>url, tokenUrl, tokenRequest"]
    Auth["<b>TokenExchangeAuthentication</b> (kind)<br/>requires tokenUrl, tokenRequest, tokenPath"]
    Page["<b>OffsetPaging</b> (kind)<br/>requires offsetParameter, hasMorePath, itemsPath"]
    Bin["<b>BinaryResponse</b> (kind)<br/>requires nothing"]
    Reg -->|is| Esri -->|is| Endpoint
    Tile -->|is| Endpoint
    Esri -->|authenticatesBy| Auth
    Esri -->|pagesBy| Page
    Tile -->|readsBodyAs| Bin
```

The shape:

- **How an endpoint authenticates, pages, and reads its body is not a property — it is a
  kind the endpoint reaches.** A kind is a Thing related through a role relationship
  (`authenticatesBy`, `pagesBy`, `readsBodyAs`); its own property keys are what an
  endpoint using it must supply, checked before anything is called. A role reaching no
  kind means the plain behaviour; the nearest declaration up the `is` chain wins; and a
  kind written as a property (`authKind`, `pagingKind`, `responseKind`) is refused by the
  platform's seed validation.

- Templates are Things; inheritance is written in the model as `is` relationships
  (`EsriEndpoint is Endpoint`), never as a property.
- The graph has one root (`Endpoint`) and no loops. A registration names
  a template through an `is` relationship (or defaults to the root); the properties it may state
  are **every property key declared along that template's chain**, and Delta refuses a
  registration stating any other key.
- A property's effective value is **closest-ancestor-wins**: the nearest template in the
  chain that declares a non-blank value for the key. A key declared blank may be stated by a registration, but
  gives no value to inherit.
- Tributary never walks the template graph itself. It reads the **resolved properties** for
  the endpoint Thing (Mycelium merges the `is`-chain) and resolves each property by
  the end of its name (`EffectivePropertyResolver` in `vos.Service.Shared`, which Delta uses
  the same way, so a Mycelium key like
  `Esri.itemsPath` matches a lookup for `itemsPath`).
- Mycelium's resolved view reports a key **once per declaring template**, qualified by the path
  from the endpoint Thing. A key a descendant narrows appears **once**, at the ancestor that
  declares it, holding the narrowed value — the seed stores a narrowing as an override of the
  ancestor's declaration rather than an own property, and the platform refuses a Thing owning a
  name it also inherits.
- A key therefore reaches Tributary once. Two matches mean two genuinely different declarations
  (`http.url` against `resource.url`), and the call fails naming both in its message and in
  a `conflicts` list, rather than picking one arbitrarily. A setting the endpoint's kind
  requires is answered the same way when it is stated twice.

## Who supplies each property

Every endpoint property is one of the kinds below. The kind says who supplies the
value and whether a registration is expected to change it.

| Kind | Meaning | Examples |
|------|---------|----------|
| **Required; a registration fills it** | Declared blank on a template, so a registration may state it and must. A call that needs it and finds none is refused. | `url`; `tokenUrl`, `tokenRequest` (unless it states a `token` issued beforehand); `assetProperty`, `assetSubject` (when keeping retrievals) |
| **Set by the source type** | A value a *child* template fixes because it makes the source type what it is; a registration does not normally change it. | `tokenPath`, `expiryPath`, `expiryUnit`; `offsetParameter`, `pageSizeParameter`, `hasMorePath`, `itemsPath` |
| **Defaults to the standard value** | Has a fallback, in code or on a general template; an endpoint often changes it. | `enabled` (true; a Boolean on the root `Endpoint` template that a registration inherits, read on every call), `httpMethod` (GET), `requestContentType` (application/json), `timeout` (seconds, a number above zero, own or inherited: the root `Endpoint` template gives 10, and nothing in code does, so an endpoint whose model gives none, or one that is not a number, is refused with `400` naming the endpoint and nothing is fetched; one not shorter than `--passedOnRequestLimitSeconds` is warned about once, the first time it is used, naming both numbers and the property to change), `tokenParameter` (token), `unavailableAnswer` and `unavailableRetryAfter` (the words and the wait a proxy's 404 is read with — see *404 is the exception* below) |
| **Optional** | May be absent entirely; the feature is then off. | `responseTransform` (absent → the body is returned unchanged, nothing is ingested), `headers`, `queryParams`, `acceptHeader`, `token` (one issued beforehand), `tokenHeader` / `tokenScheme`, `pageSize`, `observedAtParameter` |

Which *mechanisms* apply is not in the table because it is not a property: an endpoint
reaches `TokenExchangeAuthentication`, `OffsetPaging`, or `BinaryResponse` through its template's
role relationships, and the mechanisms themselves name the required keys above.

The `EsriEndpoint` template is the worked example: it restates only the keys it narrows
(`httpMethod=POST`, form-encoded `requestContentType`), reaches `TokenExchangeAuthentication` and
`OffsetPaging`, and fixes the ArcGIS field names, which a registration does not change
(`tokenPath=token`, `expiryUnit=epochMillis`, `hasMorePath=exceededTransferLimit`,
`itemsPath=features`, …). A registration then supplies only the required
blanks (`url`, and `tokenUrl` with `tokenRequest`, or a `token` issued beforehand). The full template JSON is below.

## An endpoint switched off

`enabled` false refuses a call with `409` naming the endpoint, before the provider is called, a token
is asked for or a body kept on disk is served. A drawn run does not try it again. No `enabled` means
the endpoint is called, and a value neither true nor false is refused with `400`. `EsriEndpoint` and
`EsriTileEndpoint` set it false, so every registration beneath them ships switched off.

## Per-call address parameters

A `url` may carry named placeholders in braces, which the caller fills through
`addressParameters` on the `/handle` request. One registration then serves every address in a
set — a tile pyramid, or a point query at each site's coordinates — instead of one registration
per address:

```jsonc
// registration:  "url": "https://tiles.example/tile/{z}/{y}/{x}.png"
{ "endpointName": "ExampleTiles",
  "addressParameters": { "z": "9", "y": "271", "x": "301" } }
// called:  https://tiles.example/tile/9/271/301.png
```

The substitution is **generic**: it knows the placeholder names only as text, so nothing about
tiles, zoom levels or coordinates appears in the code. The rules:

- A placeholder with no supplied value **refuses the call before the source is contacted**, naming
  every unfilled placeholder rather than the first. An address still carrying a placeholder is
  never called — the fill runs before the address is parsed, so it cannot become a URL that merely
  looks valid.
- A supplied value that no placeholder names is **ignored**. One caller passes a shared set of
  values to sources whose addresses take different placeholders, so an unused value is ordinary
  rather than a mistake.
- Names match case-insensitively, like every other property map here.
- Values are **escaped as they are substituted**, so a value carrying a reserved character cannot
  add a query parameter or a path segment of its own.
- Like the reshape override, parameters belong to **that call alone** — nothing is written back, and
  the catalogue does not grow a registration per address.
- Paging walks the *filled* address, so placeholders work with `OffsetPaging`.

## Naming the subject a call is about

**A call that varies its address must also say whose reading it is fetching.** The address is
per-call, but a reshape expression belongs to the registration, so the entity name it produces is
fixed. Left there, one registration reaches every site's coordinates correctly and then writes every
site's reading onto whichever Thing its expression happens to name — plausible values, plausible
timestamps, attributed to the wrong site. `subjectId` on the request closes that:

```jsonc
{ "endpointName": "SolarResource",
  "subjectId": "3f0e…",                         // the Thing this call is about
  "addressParameters": { "lat": "39.4", "lon": "-8.2" } }
```

- **Every reading from that call is observed onto that Thing**, and the reading's own `name` is not
  used to find or create anything. A registration serving many subjects can therefore stop carrying
  a name that fits only one of them — `{"properties": {…}}` with no `name` is enough.
- **An id, not a name.** The caller already holds the Thing it asked about. A name would have to be
  resolved, and names are not unique: a name matching two Things is refused as ambiguous.
- **The subject is never created.** It exists already, so nothing is created from the reading's name.
  A reading may carry `related` entries, each `{ role, key, name, properties }`: each is written as a
  Thing of the kind the subject's kind relates to along the predicate that role binds, found by its
  `key`, created where missing and updated where held, and the subject is related to it along that
  predicate. An entry whose role the model does not bind is left out, and the log names it. The `observed` relationship back to the registration is still written — see *Which registration wrote a
  value* below.
- **Without it, the reading's name decides.** A registration serving one subject names it in the
  expression, and the Thing is the one whose identifier is derived from the registration's entity kind
  and that name (see *Ingest* below). A reading that names no subject, on a call that names none
  either, is refused rather than written onto a guess.

## Which registration wrote a value

**Every ingest that puts values on a Thing relates the registration to that Thing through `observed`.**
A number nothing can be walked back from reads exactly as trustworthy as one with a provider behind
it, which is the confusion land intake exists to remove: an estimate and a measurement must not
look the same once they are in the model.

- **The relationship names the registration, not the provider.** Tributary knows the endpoint it
  called and nothing about who publishes it. The provider is one hop further along the `OpenDataSource
  resolvedBy Endpoint` relationship the model already holds, so a value still leads to the source, and
  none of the
  discovery service's terms — `OpenDataSource`, `covers` — has to be read here.
- **Written on every ingest, not only the one that created the Thing.** A Thing that already exists is
  the ordinary case: every run after the first, and every second registration writing onto a Site some
  other registration created. A relationship written only by whichever fetch happened to be first
  leaves every value after it with no source at all.
- **One relationship per registration per Thing.** Running discovery twice leaves one. The scoped read
  the call already makes for the endpoint's kinds also asks for the endpoint's observed relationships,
  through the `Observed` role, so the check costs no second call. Two calls writing onto one Thing at
  once can both read it as not yet observed, so both write the relationship. It goes through the
  broker's fragment route, which leaves a relationship already held alone, so both calls succeed and
  the Thing still carries one. A relationship the model really refuses still fails the call before any
  value is written.
- **An ingest that writes nothing relates nothing.** A source answering for a site it holds no values
  about leaves no relationship claiming otherwise. The relationship is written before the values, so a
  refused relationship leaves nothing behind that cannot be traced back.
- **The predicate is the one the `Observed` role binds**, read from the snapshot the call already
  takes, so a model may give it another name. A model whose role binds nothing gets the `observed`
  predicate, the role Thing, its `is Role` relationship and its `binds` relationship in one fragment,
  the first time an ingest needs them. The predicate takes the identifier the platform's open-data
  template declares for it, so a model that imports that template afterwards still holds one
  predicate, and the role still binds one. Where the model's `Predicate` role binds a root, the same
  fragment relates `observed` to it through `is`, so the created predicate is listed with the model's
  other predicates.
- **Which registration produced a particular property is a different question.** A Site fed rainfall by
  one source and solar resource by another carries a relationship to each, and nothing says which value
  came from which. A property is not a Thing here, so there is nothing for a per-property relationship
  to point at.

## Token-exchange authentication and offset paging

Tributary stays the same for every source: it has **generic** capabilities — a token-exchange
authentication provider, an offset paginator, and a binary body reader — each selected by the
kind an endpoint reaches and driven entirely by the endpoint templates' settings. There is no
ArcGIS vocabulary in the code; ESRI is one configuration among others (see *The `EsriEndpoint`
template* below).

**Authentication.** An endpoint that reaches no kind through `authenticatesBy` makes a
plain REST call (a *static* key needs no authentication kind — configure it directly as a
`queryParams` entry or header). Reaching **`TokenExchangeAuthentication`** selects the
token-exchange mechanism:

- a `token` issued beforehand is used directly and stands in for `tokenUrl`, `tokenRequest` and
  `tokenPath`, which may then stay blank; otherwise a token is asked for
  by POSTing the configured `tokenRequest` form fields to `tokenUrl`, reading the token
  out at the simple dotted `tokenPath` (and optional `expiryPath` + `expiryUnit` of
  `epochMillis`/`epochSeconds`/`seconds`). Tokens live in a per-process
  `TokenExchangeCache` keyed by `(tokenUrl, request-fields)`, reused until three quarters of
  its lifetime has passed on the service's clock, then refreshed. The credential attaches as a
  query parameter (`tokenParameter`, default `token`) or, if `tokenHeader` is set, a request
  header (`tokenScheme` + value). A missing mint setting is a 400; a token-endpoint failure
  surfaces as a **generic** 502 (the provider's message may name the credential and is not
  echoed to the caller — it is logged).

**Offset paging.** When the endpoint reaches **`OffsetPaging`** through `pagesBy`,
`OffsetPaginator` loops the query
advancing `offsetParameter` (by `pageSize` via `pageSizeParameter`, else by the returned item
count) while the page's `hasMorePath` boolean is true, and concatenates every page's
array at `itemsPath` into the first page's body. Aggregation happens **before** the
JSONata `responseTransform` runs, so the transform sees the complete result, not page
one. Paths are simple dotted keys (such as `data.features`). A page answered outside 2xx ends
the walk and is what the caller gets, status and body — see below.

**The `EsriEndpoint` template.** The template ships in the platform's shared site
template, with the predicates `authenticatesBy` and `pagesBy` beside it. The kinds are Things whose
property keys are what a registration must supply. ESRI is expressed purely as settings on a child
template that extends `Endpoint` and restates only the keys it narrows. In outline:

```json
{
  "things": [
    { "name": "Endpoint", "properties": {
        "enabled": true, "url": "", "httpMethod": "GET", "responseTransform": "",
        "headers": "", "queryParams": "", "requestContentType": "",
        "timeout": 10 } },
    { "name": "EsriEndpoint", "properties": {
        "enabled": false, "httpMethod": "POST", "requestContentType": "application/x-www-form-urlencoded",
        "token": "", "tokenUrl": "", "tokenRequest": "",
        "tokenPath": "token", "expiryPath": "expires", "expiryUnit": "epochMillis",
        "offsetParameter": "resultOffset",
        "pageSizeParameter": "resultRecordCount", "hasMorePath": "exceededTransferLimit",
        "itemsPath": "features", "pageSize": "" } }
  ],
  "kinds": [
    { "name": "TokenExchangeAuthentication", "requires": ["tokenUrl", "tokenRequest", "tokenPath"] },
    { "name": "OffsetPaging", "requires": ["offsetParameter", "hasMorePath", "itemsPath"] }
  ],
  "relationships": [
    { "subject": "EsriEndpoint", "predicate": "is", "target": "Endpoint" },
    { "subject": "EsriEndpoint", "predicate": "authenticatesBy", "target": "TokenExchangeAuthentication" },
    { "subject": "EsriEndpoint", "predicate": "pagesBy", "target": "OffsetPaging" }
  ]
}
```

A registration under `EsriEndpoint` supplies the blanks (`url`, `tokenUrl`,
`tokenRequest` = `{username, password, referer, f, client}`, optional `pageSize`), or a `token`
in place of `tokenUrl` and `tokenRequest`. An
OAuth2 source reuses the same code with `tokenPath=access_token`,
`expiryPath=expires_in`, `expiryUnit=seconds`, `tokenHeader=Authorization`,
`tokenScheme=Bearer`. A key declared blank may be stated by a registration, but
gives no value to inherit. The template's shape is checked by the platform's own tests of
its seed templates; behavior by `EsriHandleTests`,
`TokenExchangeCacheTests`, and `OffsetPaginatorTests` (Tributary).

## Non-text payloads and map tiles

Endpoints are not all JSON. ESRI/ArcGIS map tiles and imagery — PNG/JPEG cached tiles,
`image/tiff` from an ImageServer, LERC elevation, PBF vector tiles, WebP — are binary
payloads a text read would destroy: decoding non-UTF-8 bytes to a string replaces byte
sequences with U+FFFD, which is lossy and irreversible. An endpoint whose body is bytes
therefore reaches the **`BinaryResponse`** kind through `readsBodyAs`, which selects a
byte-level read (`ReadAsByteArrayAsync`) wrapped in a base64 JSON envelope:

```json
{ "contentType": "image/jpeg", "dataBase64": "/9j/4AAQSkZJRg…", "byteLength": 14401 }
```

- The provider's `Content-Type` is carried through unchanged (absent → `application/octet-stream`),
  and `byteLength` equals the decoded length — the bytes round-trip exactly.
- The envelope itself stays `application/json`, so it flows through Mycelium's
  pass-through endpoint proxying with **no broker change**. Decoding is the caller's move
  (`Convert.FromBase64String` and write the file).
- Combinations that presuppose a decodable string body are rejected up front with a 400:
  a binary body cannot be combined with a `responseTransform` (declared on the endpoint
  or supplied on the request), nor with `OffsetPaging`. The root template leaves
  `responseTransform` blank, so a tile registration inherits no expression to clash with.
- Reaching no kind through `readsBodyAs` keeps the plain text body; `JsonResponse` is the
  explicit spelling of the same default.

**A zip archive of lines.** Some providers publish one large file for the whole world: a zip archive whose
files hold one JSON document in each line. An endpoint that reaches the **`ZippedLinesResponse`** kind through
`readsBodyAs` states in `keepsLinesHolding` the text a line must hold to be kept. Tributary reads the archive
line by line and answers a JSON array of the lines it kept, which the `responseTransform` reshapes like any other
JSON answer. With `cachesBy → DiskCache` the kept lines are what is stored, not the archive. A body that is no
archive fails the call and is not stored, and a provider's refusal is passed on in its own words.
`BulkFileHandleTests` checks this.

**Accept negotiation.** The optional `acceptHeader` key sets the outbound `Accept`
header for providers that answer in the format asked for (an ImageServer answering `image/tiff`, or
`https://httpbin.org/image` answering with the format the caller asks for). The dedicated
key wins over any `Accept` in the generic `headers` map — exactly one value goes on the
wire — and q-value lists (`image/tiff, image/png;q=0.8`) are carried intact. It works
with `BinaryResponse`: ask for the format, then keep the bytes as they came.

**The tile templates.** A map tile is a plain unauthenticated GET whose body is bytes, so
`TileEndpoint` descends from the root directly — none of `EsriEndpoint`'s token exchange or
paging — and adds only the kind relationship and the optional negotiation blank.
`CachedTileEndpoint` is a `TileEndpoint` that caches by `DiskCache`, and `EsriTileEndpoint` is a
`CachedTileEndpoint` that only sets `enabled` false:

```json
{
  "things": [
    { "name": "TileEndpoint", "properties": { "acceptHeader": "" } },
    { "name": "CachedTileEndpoint", "properties": { "cacheTtl": "" } },
    { "name": "EsriTileEndpoint", "properties": { "enabled": false } }
  ],
  "kinds": [
    { "name": "BinaryResponse", "requires": [] },
    { "name": "DiskCache", "requires": ["cacheTtl"] }
  ],
  "relationships": [
    { "subject": "TileEndpoint", "predicate": "is", "target": "Endpoint" },
    { "subject": "TileEndpoint", "predicate": "readsBodyAs", "target": "BinaryResponse" },
    { "subject": "CachedTileEndpoint", "predicate": "is", "target": "TileEndpoint" },
    { "subject": "CachedTileEndpoint", "predicate": "cachesBy", "target": "DiskCache" },
    { "subject": "EsriTileEndpoint", "predicate": "is", "target": "CachedTileEndpoint" }
  ]
}
```

`BinaryResponse` requires nothing — reading bytes needs no configuration — so a
registration owes only the `url`, whose `{z}/{y}/{x}` placeholders the caller fills per
request (see *Per-call address parameters*), so one registration serves the whole
pyramid. Tile **metadata** endpoints (`f=json` service descriptions) are ordinary JSON
endpoints and need none of this.

**By default the model keeps nothing of a tile.** A tile is passed through to the caller.
Reaching no kind through `keepsBy`, it is never stored as a Thing, an
observation, or a Fact — bytes cannot be a single-value observation, and a base64 Fact would
make the replay log far larger. The model keeps nothing by default; when a deployment wants repeated
fetches answered without contacting the source again, that is the `DiskCache` kind below —
a file on the service's disk, not model state — and when the model itself must remember
what was retrieved, that is the `ModelAsset` kind below, which persists a reference and
never the bytes, exactly because of those two constraints.

**Caching to local disk.** An endpoint that reaches the **`DiskCache`** kind through
`cachesBy` serves a repeated fetch from the service's disk while the entry is younger
than **`cacheTtl`** (seconds — the kind requires it, so caching without a stated
retention is refused; this retention is also where Esri's terms-of-use retention limit lives).
The cache key is the fully-resolved address — placeholders filled, query attached — plus
the Accept header, since the same address can answer with different formats. Entries are
**real files with real extensions** under `cache/{endpointName}/` (`.png`, `.jpg`,
`.webp`, `.tif`, `.pbf`, `.json` via a generic media-type map; an unknown type falls back
to `.bin` plus a `.meta.json` sidecar carrying the exact Content-Type), so a cached tile
opens in any viewer. An expired entry is not served. A write to an endpoint's folder removes that
folder's entries past the endpoint's `cacheTtl`, at most once an hour. All entries together stay within
**`CacheLimitInBytes`**, 2 GB by default: a write that passes it removes the entries written longest ago,
in every folder, until nine tenths of it are left. An answer larger than a tenth of it is served and not
kept. A limit that is not a whole number above nought stops the service from starting. A read never meets a
half-written entry, because each is written beside its place and moved there. `DiskResponseCacheTests`
checks this. Combinations the cache cannot answer honestly are refused up front: offset
paging, a credentialed (`TokenExchangeAuthentication`) call, and a request with an outbound body
(none of which are part of the key). The cache root is deployment configuration
(`CacheDirectory`, default `cache/` under the service's working directory), and so are the limit and the
`ProviderUnavailable` section below; the service reads `appsettings.json` beside its executable
whatever the working directory, because Mycelium starts a service in its own.

**A call that takes longer than a request may wait.** Where a registration keeps its answers on disk and
states a `timeout` longer than 20 seconds, a call its source has not answered within 20 seconds goes on after
Tributary has answered the request. The answer is `503` with `Retry-After: 15`. A step answers it as try again
after 15 seconds with `nothingSent`, so a pipeline does not count it as one of the box's attempts. The call's
answer is written to the disk, and the request that comes back reads it there. One that comes back while the
call still runs joins it, and no second call is sent. The call keeps its place in the request budgets until it
ends, and may wait up to 20 seconds for that place. A call that fails or passes its `timeout`, and an answer
too large for the disk, are held in memory for the next request that asks, for ten minutes at most. A restart
loses the calls under way, and the next request asks again. An endpoint whose body is bytes, or that keeps its
response as an asset, is cut off at the deadline as any other. Behaviour is checked by
`CallThatRunsOnHandleTests` and `RunningCallsTests`.

**Keeping what was retrieved: `keepsBy` → `ModelAsset`.** The cache above saves time and
the model cannot see it; an endpoint that reaches the **`ModelAsset`** kind through `keepsBy`
gives the model memory of the retrieval itself. On a fetch from the provider answered 2xx,
Tributary posts the response bytes — Content-Type and all — to the broker's asset route
(`POST /api/assets`), reads the ticket the broker answers with
(`{ "hash": "sha256:<64-hex>" }`, a name made from the content), then writes that ticket string
onto the model through the ordinary observation route. The bytes never enter the model: the
ticket is an ordinary ~71-character scalar on a property series, so property history and as-of
reads work unchanged. Content identity, not a location pointer, is what
[`TEMPORAL_READS.md`](TEMPORAL_READS.md)'s no-stubs rule permits: the key is the address.

What the broker promises about what it keeps:

- **The bytes come back as they went in.** `GET /api/assets/{ticket}` answers the exact bytes under
  the Content-Type they were deposited with, to any caller who may read the model; a deposit with no
  Content-Type is kept as `application/octet-stream`.
- **Nothing is deleted**, so a ticket anywhere in a property's history always names its bytes.
- **A second deposit of the same bytes** answers the same ticket and stores nothing new — `201` the
  first time, `200` after — and keeps the Content-Type of the first.

A ticket the store does not hold answers `404`, and anything not shaped `sha256:<64 hex digits>`
answers `400`. The console draws a property whose value is a ticket as the image it names, and lets a
series of them be stepped through on its Temporal page.

No template the platform ships declares `ModelAsset` or `keepsBy`. A model that keeps responses declares
both itself, with the required keys below on the kind.

The kind requires some keys and allows another — all of them names the model supplies,
none of them meaningful to this service:

- **`assetProperty`** (required) — the property that receives tickets.
- **`assetSubject`** (required) — the name of the Thing that carries them, resolved when
  the ticket is written. A lookup the broker refuses, two Things sharing the name included, fails
  the call with the broker's words.
- **`observedAtParameter`** (optional) — the name of an `addressParameters` key whose value
  is the time the content is *about* (valid time, not save time): the value that selected a
  historical image also timestamps it, so depositing a 1998 archive today lands a point at
  1998. A supplied value that cannot be read as a time is refused before anything is
  fetched. When nothing names the time, the sample is submitted without one and the broker
  stamps the model clock — the same discipline every reading follows.

The write path is the ingest's own: the `observed` relationship goes in before the
ticket, so a kept value can be walked back to the registration that produced it like any
other. A keep the broker refuses — the deposit, the subject resolution, or the ticket
write — fails the call with a 502 rather than answering as though something was kept.

It works with the kinds above. `readsBodyAs → BinaryResponse` supplies the bytes
unchanged (the ordinary pairing for imagery); a plain text body deposits its UTF-8 bytes.
`cachesBy → DiskCache` serves repeats locally, and **a cache hit deposits nothing** — no
new retrieval happened. `OffsetPaging` is refused: the aggregate is assembled by this
service, so keeping it would deposit bytes the provider never served. Reaching no kind
through `keepsBy` is the transient default above.

The templates' shape is checked by the platform's own tests of its seed templates; behavior by
`BinaryResponseKindTests`,
`AcceptHeaderTests`, `DiskCacheHandleTests`, and `ModelAssetHandleTests` (Tributary).

## What the caller gets when the provider does not answer with a reading

**A refusal is carried out with the provider's own status and words.** A call answered
anything outside 2xx — other than the one case below — comes back to the caller with that
status and that body — and the provider's `Retry-After` when it set one — and nothing is reshaped or
ingested. One rule for all three paths:
a plain call, a binary one, and a paged walk, where any page outside 2xx ends the walk and
is the answer the caller gets. Answering 200 with a refusal inside it would let a run
count a call resolved, stamp its coverage and move on, leaving a reading unassessed for a
reason nobody was told.

**404 is the exception, because it is an answer.** A portal holding no entry for a
division answers 404 (see the hazard grading below): the reshape is skipped, nothing is
written, the subject stays honestly unassessed, and the call counts as done — asking again
would never get a different answer. A 404 carrying the words configured
under `ProviderUnavailable` in `appsettings.json` (`404 page not found` by default), or the endpoint's
own `unavailableAnswer`, is the proxy's answer while the provider restarts, not the provider's:
Tributary asks once more after `RetryAfterSeconds` (15 by default; the endpoint's
`unavailableRetryAfter` overrides it) and, if it comes again, relays it as a refusal with the status
and body as they came. **A page answering 404 is not
that**, and is carried out like any other refusal: the caller asked for the whole walk, and
a walk that cannot reach its last page has no aggregate to reshape. Which page it was goes
to the log — that is about the walk, not about the provider, and the caller gets the
provider's words undisturbed.

**Every call names the caller.** Some providers answer 403 to a request carrying no
`User-Agent`, in a tenth of the time a real answer takes, so Tributary sends one on every
outbound call. A registration naming its own in the `headers` map wins over it, so a
provider that issues per-caller identifiers is served from the model with no change here.

**A provider that asks how to reach its callers is given a contact.** `ProviderContacts` in the
service's configuration lists a `Host` and a `Contact` for each such provider:

```json
{ "ProviderContacts": [ { "Host": "map.example.org", "Contact": "https://example.org/contact" } ] }
```

The contact is added to the `User-Agent` of every call to exactly that host and to no other, and a redirect
from that host is not followed, because it could lead to another one. A provider with no entry gets no
contact, and a host listed twice stops the service from starting. It is a setting and not part of the registration, because a contact can be a person's address and
the model keeps its history.

## A provider's request budgets

A provider that limits how often it may be called says so in the model: its licence holds one
`RequestBudget` for each limit, stating `requestCount` calls in `windowSeconds`. Open Topo Data's licence
holds two: one call a second, and 1,000 calls a day. Tributary finds them in the read it already makes for
each call: from the registration and its templates through the `Licence` role to the licences they need,
then through the `Holding` role to what each licence holds. It names neither predicate.

**One count for the platform.** Tributary keeps one count per budget, keyed by the budget's identifier,
for its one process. Every registration and every model that reaches a budget spends the same count, so
the intake's border read and Watershed's height calls share one count of calls to the provider. Turns are
given in the order they are asked for, and Watershed's height line estimates its calls from the same budgets.

**The window is counted from the answer.** A call counts against a budget from its start until the window
has passed since it ended. It ends when the provider has answered, or when Tributary gives up on it, at the
latest at the endpoint's `timeout`. The provider had the call by the time it answered, so a delay on the way
cannot bring the next one closer than the window. Under a budget of one call a second, a call answered in
0.3 seconds lets the next start 1.3 seconds after it did. Under a budget of eight calls a minute, eight may
be under way at once, and the ninth starts a minute after the first of them has ended.

**Wait or try again.** Every request that leaves for the provider takes a turn first: each page of a paged
walk, and the second ask to a provider that answered as unavailable. A cached answer takes none. A call
waits for its turn only while the endpoint's whole `timeout` still fits in the request's time left
afterwards (see *The deadline* below), so a call that has waited is not cut off before its provider could
answer. With no deadline it waits two minutes at most. Otherwise nothing is sent: Tributary answers
`429` with `Retry-After` in whole seconds and words naming the budgets. That wait counts every call under way
up to its `timeout`. The step answers it as try again after that wait, with `nothingSent`, so a pipeline does
not count it as one of the box's attempts (see [`SERVICES.md`](SERVICES.md)). A paged walk refused after a
page was answered does not say `nothingSent`. A request cut off while waiting leaves the line.

**Kept across a restart.** A budget whose window is longer than a minute is written to
`request-budgets/<budget identifier>.json` under `CacheDirectory`, the times its calls ended, so a
restart does not hand out another day's calls. A call under way is written with the time its `timeout` runs
out, and written again when it ends. Shorter windows live in memory only. The file is written
after the count is taken, never while other calls wait to take theirs.

**A budget that cannot be read** — a held Thing stating a count or a window that is not a whole number
above nothing — refuses the call with 502, rather than calling out past the provider's limits. A held Thing
stating neither is not a budget.

Behaviour is checked by `ProviderBudgetLedgerTests`, `KeptWindowFilesTests`, `ProviderBudgetsTests` and
`RequestBudgetHandleTests`.

## Fetch-and-shape, not derive — the Metabolism boundary

Tributary's contract is **fetch-and-shape**:

1. **Fetch** — one outbound HTTP call (authentication and paging as configured), aggregating any
   pages into a single body.
2. **Shape** — an optional JSONata `responseTransform` projects the response into the
   reading shape (`[{ name, properties, observedAt? }]`). JSONata here is *structural* —
   selecting, renaming, and restructuring fields — not a place to compute new domain quantities.
   A reading that names no `observedAt` is forwarded without one, so Mycelium stamps the batch
   from the model clock. Tributary never supplies its own: its wall clock is not the model's
   whenever a run has anchored time away from real time. An instant the expression itself writes
   — `$now()` or `$millis()` — is answered from the model clock too, because the expression is the
   model's rather than service code. `$now()` takes no arguments here; a transform wanting a
   formatted instant writes `$fromMillis($millis(), picture)`, which reads the same clock.
3. **Ingest** — readings are grouped by entity `name`. Each entity's identifier is derived from the
   registration's entity kind and its name, so a second run lands on the same Thing and a Thing of the
   same name made by anything else is never written onto. Tributary reads that identifier, never the
   name; a read the broker refuses stops that entity and reports it failed, so it is never taken for
   an entity that does not exist yet. Each entity is a
   Thing created **once**, in one fragment holding the Thing, its first reading's values as its observable
   properties and its `is` to the kind its registration names along the predicate the `entityKind` role
   binds; each of those properties is then bounded to the `SampledByTime` PropertyMode with a 60-second
   slot. A mode the broker refuses fails that entity with the property's name and the broker's words,
   before it is related or any reading is written. A registration that names no kind, or a model that binds no predicate to that role, writes nothing
   and reports the role unbound. The entity is related to the endpoint through an `observed` relationship — **one per
   entity**,
   written whether this call created it or found it already there;
   the values of every reading but the one the Thing was created with are then written as **observations** on
   that entity's property series (`POST /api/things/{id}/observations`). So Things scale with the number of entities, not
   readings — the readings live in the time-series tier (Canopy → Sapwood), not the structural graph.
   On a call that names its subject, a **history source's** readings that carry a time go to
   `POST /api/sediment` instead, into long-term storage without working anything out again, until the
   subject's history is judged (the discovery drawing's Judge history box, through the
   `historyChanged` step above). A reading without a time, and every reading from any other source,
   keeps the observations route. A history source is an endpoint beneath the Thing the
   `HistorySource` role binds.
   A broker whose readings queue is full refuses the batch whole with 503 and `Retry-After`; Tributary
   waits the seconds given and sends the same batch again, a bounded number of times, and only then
   drops it and reports the ingest as failed. A refusal that names no wait, or a wait too long for the
   retries to fit inside the call the broker is waiting on, is not sent again.
   Where the broker still had no room, Tributary answers the call with 503, and the step answers it as try
   again: nothing of the batch was written. Any other refused write of readings fails for good with 400, also
   where the broker was not reached, because a value could otherwise stand twice.

   **Readings about Things the model already holds.** A registration, or a template of its, can also name the
   property its entities are found by, along the predicate the `foundBy` role binds: the target is a Thing whose
   `namedProperty` holds the property's name. A reading then lands on the one Thing of the entity kind that states
   the reading's `name` in that property, and no Thing is created. A name that no Thing states, or that two
   state, is left out, and the names left out are logged. Such a call can be tried again after every failure that
   may pass, also where the broker was not reached. `BulkFileHandleTests` and `EntityKindTests` check this.

   **The deadline.** When Mycelium passes `--passedOnRequestLimitSeconds`, Tributary gives each request
   it is passed one deadline: that limit minus 2 seconds from when it arrives. It is the shared
   `PassedOnRequestDeadline` every .NET node service is handed (SERVICES.md §16.2). Every call made while
   answering gets the time left — the reads of the endpoint's settings, the token exchange, the fetch
   and its pages, reshaping the answer, the readings write, and keeping the response. A deadline that
   passes while the answer is reshaped is answered as "Tributary had not finished reshaping the answer
   within …", and nothing is written. A call that writes readings logs how long the reshape and the
   write took. At the deadline Tributary answers
   `504` with what it was still waiting on, for example "The broker had not accepted the readings
   within 88 of the 90 seconds the platform allows a passed-on request.", and logs the same. A call
   the deadline cuts off logs no error of its own, so that "Answered the request for endpoint … at its
   deadline" line is the one record; a failure not caused by the deadline still logs as an error. At
   a limit of 2 seconds or less the deadline is the whole limit, with no margin, and Tributary logs
   once at start-up "The platform allows N seconds for a passed-on request, too short to leave
   Tributary 2 seconds to answer with its own reason. Raise Mycelium's
   DaemonLauncher:PassedOnRequestLimitSeconds above 2." With no limit given there is no deadline.

**What decides ingest** is the expression *in effect*: the one on the registration, or the one it
inherits from its template. An endpoint with none fetches and returns the body unchanged — a plain
pass-through registration is a legitimate use, not a misconfiguration. A `responseTransform` on the
`/handle` request reshapes **that call only** and is never written back to the endpoint Thing, so one
caller's reshape cannot change what a later caller of the same source receives. Either way the
expression is compiled before the outbound call, so one that cannot parse costs the source nothing.

Every step runs under one token, so the endpoint Thing and the entities its readings name are always
in the same model. That is why a registration belongs to the project that fetches against it, and why
there is no catalogue shared between projects — see
[`DELTA.md`](DELTA.md#which-model-a-registration-lives-in).

Tributary keeps **no state about the data** and computes **no derived values**. Anything
time-evolving or calculated — simulations, rates, accumulations, consumes/produces
dynamics — is **Metabolism's** job: a long-running service that keeps state and runs loops over
relationships (see `METABOLISM.md`). The dividing line: if it can be expressed as "fetch
this URL and rename its fields," it is Tributary; if it requires remembering prior values
or computing over time, it is Metabolism. That is why Tributary keeps nothing from
one call to the next, and why the JSONata step is constrained to reshaping — derived
calculation deliberately lives on the other side of the boundary.

## Example: precipitation onto a Site

A weather endpoint (such as Open-Meteo) is registered with a `responseTransform` that reshapes the
hourly response into a reading on the Site Thing — no Tributary code changes, only settings:

```jsonc
// endpoint registration (descends from the root Endpoint template)
{ "name": "ExamplePrecipitation",
  "properties": {
    "url": "https://api.open-meteo.com/v1/forecast?latitude=<lat>&longitude=<lon>&hourly=precipitation",
    "responseTransform":
      "{\"name\": \"ExampleSite\", \"properties\": {\"precipitation\": hourly.precipitation[0]}, \"observedAt\": hourly.time[0]}"
  } }
```

Tributary fetches it and ingests `precipitation` (mm) as an observation on `ExampleSite` at the
observed time (see `PrecipitationEndpointTests`). That rainfall series feeds the catchment the study
works out for itself — real discovered data instead of a run parameter.

A solar-resource endpoint is discovered the same way, reshaping `hourly.shortwave_radiation` onto
the Site (see `SolarResourceEndpointTests`). The energy balance takes its two solar inputs from
different sources: the **solar resource** is *discovered* here, while the **panel area** is a total
the model works out over every Thing that `is SolarArray`. A fetched figure and a figure summed from
the building model both feed the same balance.

## Example: a climate zone onto a Site

The two examples above are per-address registrations written by hand. This one ships as **seed data**:
`open-data-sources.template.json` in the platform repository declares it, so every project created from
that seed can resolve a site against it without registering anything. A site's `climateZone` takes
observations only, so nobody can type it in and a fetch is the only thing that can write it.

```jsonc
// registration: ClimateClassification
{ "name": "ClimateClassification",
  "properties": {
    "url": "https://climate.mapresso.com/api/koeppen/?lat={latitude}&lon={longitude}",
    "httpMethod": "GET",
    "responseTransform": "{\"properties\": {\"climateZone\": data[short='KG' and text].code}}"
  } }
```

What to read off it:

- **The placeholders are the Site's own property names.** `{latitude}` and `{longitude}` are filled per
  call from the site's values, so one registration serves every site. Forage passes a site's whole
  value set to every source and the fill takes only the names the address uses.
- **The reading names no Thing.** Forage's Plan calls step supplies `subjectId`, so a name here would fit one
  site and be wrong for every other — see *Naming the subject a call is about* above.
- **The expression selects its classification scheme.** The provider answers with a code from every
  scheme it holds — Köppen-Geiger, Trewartha, Cannon, Whittaker and more — so `data[0].code` returns
  whichever happens to lead. `short='KG'` picks Köppen-Geiger, which is the scheme the codes on a Site
  belong to. A zone read against the wrong scheme is a plausible value nothing can tell apart from the
  right one.
- **And it takes only a class the provider was sure of.** That entry is itself read from three variants
  of the scheme, and where they disagree it answers with both codes joined — `As/Aw` — and **no
  description**. The missing description is the provider's own signal, so testing that field is what
  separates a class from a hedge — rather than anything this platform infers about the shape of a code.
  It is a plain truth test and not `$exists`, because a description present but empty is not a
  description, and `$exists` would let that hedge through.
  A hedge writes nothing, the same answer a coordinate the provider cannot classify already gets:
  writing either half would invent precision the source explicitly withheld, and writing the pair would
  put a value that is no class at all onto the Site (see `ClimateZoneEndpointTests`).

**Köppen-Geiger is the scheme, and it is recorded where a reader of the land intake guide finds it too** —
[`LAND_INTAKE.md`](LAND_INTAKE.md#what-the-catalogue-fetches), beside the registration's own comment in the
template. Its classes are Things of their own in the platform's templates.
The discovery run resolves the fetched code against them by the declaration the template carries,
and the code stays on the Site's series as the
record of what the provider answered, with the `classifiedAs` relationship carrying the classification.

## Example: a hazard grading onto an assessment

Seed data like the climate source, but its subject is never the site: the portal grades one hazard at
one administrative division per call, so the discovery run calls it once per assessment the site has,
naming that assessment as the `subjectId` — the source declares this by a `resolvesOnto` relationship to the
assessment archetype, read in [`FORAGE.md`](FORAGE.md#the-predicates-it-reads). An assessment's
`hazardLevel` and `assessedOn` take observations only, so a fetch is the only thing that can write them.
Its `reportedLevel` takes facts only, and is what a submitter said they had seen: a fetch cannot reach it,
so a grading never overwrites somebody's own account of their land, and the two disagreeing stays
readable rather than being settled by whichever was written last.

```jsonc
// registration: HazardGrading
{ "name": "HazardGrading",
  "properties": {
    "url": "https://www.thinkhazard.org/en/report/{hazardPortalDivision}/{hazardPortalCode}.json",
    "httpMethod": "GET",
    "responseTransform": "($level := hazard_category[hazard_level and $lowercase(hazard_level) != 'no data'].hazard_level; $level ? {\"properties\": {\"hazardLevel\": $join($map($split($level, \" \"), function($word) { $uppercase($substring($word, 0, 1)) & $lowercase($substring($word, 1)) })), \"assessedOn\": $now()}} : {\"properties\": {}})"
  } }
```

The expression the seed declares also keeps the portal's general recommendation and its
climate-change recommendation beside the level, as `recommendation` and
`climateChangeRecommendation`, and hands on the portal's data sources and contacts as `related` entries;
the one above is shortened to the level and the date.

- **Neither placeholder is a value the subject itself carries.** `{hazardPortalDivision}` sits on the
  site or on a Place it is in, `{hazardPortalCode}` on the `HazardType` Thing the assessment `assesses` —
  the run layers a call's address from its subject outward, so both arrive with no per-source code. A
  site whose model carries no division code has one worked out from its position before the fetches, and
  written onto it — see [`FORAGE.md`](FORAGE.md#resolving-the-hazard-division).
- **The grade is written as the vocabulary term.** `High` stays `High` and `Very low` becomes
  `VeryLow` — the names of the `HazardLevel` Things the model declares, so the word resolves against
  the vocabulary when a later step relates it instead.
- **"No data" writes nothing.** The portal answers 404 for a division it holds nothing about, which
  never reaches the expression; a body carrying the grade anyway is refused by the filter. Either way
  the assessment stays honestly unassessed — no level, and no date suggesting one was read.
- **The date is the fetch's own, on the model's clock.** The portal publishes no assessment date, so
  `assessedOn` records when the grade was read, and only beside a grade (see
  `HazardGradingEndpointTests`). The `$now()` that writes it is answered from the model clock, so on
  a simulated run the date is the model's, not the machine's.

## Pointers

- `SERVICES.md` section 14 — how Mycelium hosts Tributary as an endpoint service
  (how it is found, started and stopped, and how calls are passed on to it).
- [`DELTA.md`](DELTA.md) — how a registration is checked against the template tree the
  model holds.
- `METABOLISM.md` — the derived-calculation engine on the other side of the
  fetch-and-shape boundary.
- [`TEMPORAL_READS.md`](TEMPORAL_READS.md) — the tiered time-series store the ingested
  observations land in, and how historical / as-of reads are served from it.
