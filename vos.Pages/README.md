# vos.Pages

**A C# library that lists and reads a model's pages with the binding reader the console uses, so a program that is not a browser answers a page exactly as Trellis draws it.**

Tendril's reader is TypeScript. This library bundles it into one JavaScript file, embeds the file, and runs it in the V8 JavaScript engine inside the calling process. There is one reader, in Tendril, and no second one in C#.

## What it offers

| Call | Answers |
| --- | --- |
| `PageReader.ListPagesAsync` | Each page the model publishes: its identifier, its name, its title, the address the console gives it, and whether its description could be read. A page whose description cannot be read is still listed, with its name as its title |
| `PageReader.ListPagesTakingPressesAsync` | Each page that holds an action list or a form: its identifier and title, the states its action lists wait on, and the choices written on it |
| `PageReader.ScopesOfAsync` | The Things a page compares, each of which it can be read for |
| `PageReader.ReadPageAsync` | One page for each scope asked for, worded as the console words it. A figure comes with its value, its worded value, its unit and the lines saying where it came from; a verdict as its sentences and the inputs it offers; a worked figure with its formula and inputs. A chart comes back as its series: each with the name its legend shows, its unit, and each figure's key, its value converted as it is drawn, and its worded value. A heat map and a density grid state their unit once and give each cell's value without words. A history table and a month strip come back as columns of the same figures. A table comes back as its rows and the columns it declares. The sentences under a widget and the figures in its title come back filled in. The page's Things are fetched once for all the scopes, and the other Things the page compares are left out unless a widget lists them |
| `PageReader.ReadPageToDrawAsync` | The same words, and what a view needs to draw the page: every Thing the widgets looked up, the kinds above each and what the view finds the page through, with the relationships between them. Each Thing holds only the properties the page looked up on it or on a Thing below it, and each answer about a Thing's ranges only the ranges of the states the page asked for. Words kept in several languages are given in the language asked for, or in English where that language has none. It resolves the widgets' bindings a second time |
| `PageReader.InputsOfAsync` | The inputs at the bottom of a Thing's derived figures: where each value is held, which way the figure moves with it, and the way out of each state that judges it; the inputs with no direction are listed with the reason |
| `PageReader.OriginOfAsync` | Where one value came from: stated, measured, assumed from a kind, or unknown |
| `PageReader.ExplainAsync` | One figure from the model alone: its value, the ranges that judge it, what it was worked out from, and its inputs |
| `PageReader.ListInputsAsync` | The inputs at the bottom of a Thing's derived figures, each with how it is held, whether a person can state it, its bounds, the figure it feeds and the way out of each state the Thing holds |
| `PageReader.InputOfAsync` | One input of a Thing: its value and where the value comes from |
| `PageReader.FiguresOfAsync` | A Thing's derived figures and the states it holds |
| `PageReader.ComparePageAsync` | One page read for several Things at once and answered as one table, a row for each figure and verdict. The page's Things are fetched once for all the Things compared |
| `PageReader.ListActionsAsync` | The action lists and forms of a page. With a widget and a row named, that row alone with the Things every field is chosen from. Where the list shows what changed since a promotion, each row carries it as `sinceTheLastPromotion`, and `changesNotRead` says why where it could not be read. A widget is named by its title, and a row by its identifier or a name only one row has. A listed choice is keyed `listed:<n>`, which holds only while the description is unchanged, and a drawn choice by its Thing |
| `PageReader.CheckDescriptionAsync` | A page description checked as the console's designer checks it, against what a page knows and what the model holds: each refusal and warning, in words |
| `PageReader.ComposePressAsync` | The writes a press makes, sending nothing. It is refused for a choice or a form that asks a secret or changes the model itself, before the answers are read, and for an answer missing, not asked for, or naming a Thing its field does not offer |
| `PageReader.CheckFormAsync` | Posts a form's answers under the act of its check, through `IPageReads`, and answers what the service said or refused. An answer is refused for the same reasons as a press, before anything is posted |
| `PageReader.SendPressAsync` | Sends the composed writes through `IPageWrites`, stopping at the first one refused |

A null scope reads the page across every Thing it compares. `ListInputsAsync`, `InputOfAsync`,
`FiguresOfAsync`, `InputsOfAsync`, `OriginOfAsync` and `ExplainAsync` need no page, and they answer
data, not sentences.

## What it asks of its caller

The library speaks no HTTP. It asks every read of `IPageReads`, which the caller fills:

- `SelectAsync` takes a selector and answers the Things it reaches and the relationships between them. On Mycelium that is `POST /api/snapshots`.
- `GetAsync` takes a path on Mycelium, and `PostAsync` a path and a JSON body. The reader names each path. A page description is the model's data and a service binding names a route, so the caller sends only these and refuses every other path: `GET /api/states/{state}/things` with a query, `GET /api/things/{identifier}/ranges`, `POST /api/temporal/aggregate`, `POST /api/temporal/reduce`, `POST /api/model/promote/changes` and `POST /api/endpoints/{name}`.

A press is sent through `IPageWrites`. `PressAsync` posts to the route the choice or widget names, `RelateAsync` relates the row to a drawn Thing, `StampAsync` sets the stamped time, and `RecordAction` is told of each post. Its route and identifiers come out of the page description, so the caller decides whether to send each write.

## What it loads and keeps

- A page is read from only the Things its description implies, chosen by Tendril's selector, the rule the console uses for the page's subscription. The roles the console's detail card reads are not asked for.
- Nothing is kept between calls. The Things are indexed for one call and let go at its end.
- One engine serves every call. It lets one caller in at a time; a read that is waiting on `IPageReads` lets the others run.
- The engine's memory is capped by the constant `EngineMemoryCeilingMebibytes` in `PageReader`.
- Where a page description asks a question that cannot be asked, the reader resolves that binding to nothing and says why. In a browser that goes to the console; here it goes to `PageReaderOptions.Warned`.

## Language

- Every call that words or orders its answer takes a language. Names a page lists are ordered as that language orders them, and never by the machine's own language.
- Results are data.

## The engine

- The engine is the `Microsoft.ClearScript.V8` package, pinned to one exact version in the project file.
- The text an engine produces for a number or a date depends on the locale data that version carries. `Tests/vos.Pages.Tests/Wording` holds the text the pinned version produces; see the README there before changing the version.
- The engine is a native library, one package per operating system and processor.

| Platform | Native package referenced | Proven |
| --- | --- | --- |
| macOS arm64 | Yes | Yes: the library's tests, and every page of a full-size model against a running Mycelium |
| Linux x64 | Yes | Yes: every test of the library, the wording cases and the recorded pages included, on a Linux x64 machine. The native library needs C library 2.27 or later |
| Windows x64 | No | Not required yet |

The pipeline's agents are macOS, so no build proves Linux x64 again. Run the tests on a Linux x64 machine after changing the engine version.

## The bundle

`reader.bundle.js` is built from `bundle/readerHost.ts` and committed, so building the solution needs no Node.

```sh
cd vos.Tendril && npm ci && cd ..
node vos.Pages/bundle/build.mjs          # rebuild after changing the reader
node vos.Pages/bundle/build.mjs --check  # what the pipeline runs
```

- The pipeline rebuilds the bundle and fails when the committed file differs, so a change to the reader that is not rebuilt cannot merge.
- The pipeline also builds a second reader with `node vos.Pages/bundle/build.mjs --counting <file>`, which counts the lines of `bundle/readerHost.ts` that run, and builds the solution with the `ReaderBundle` property naming that file, so the C# tests run against it. `bundle/coverage-report.mjs` then writes the counts as one Cobertura coverage file. A local build leaves `ReaderBundle` unset and embeds the committed bundle.
- The bundle's code is not compressed, so a change to it can be read line by line.
- The bundle is built from Tendril's reader entry, `@tendril-ui/tendril/reader`, which loads no React. The pipeline type-checks `bundle/readerHost.ts` with no browser types, because the engine has none.

## The page view

`page-view.html` is the page Hypha serves to a chat application that draws views ([A page drawn in the chat](../vos.Hypha/README.md#a-page-drawn-in-the-chat)). It is one file, holding its own script and styles, built from Trellis's `src/pageView`, and `vos.Hypha` embeds it. Build it before Hypha:

```sh
cd vos.Trellis && npm ci && cd ..
node vos.Pages/bundle/buildPageView.mjs
```

- The file is not committed, because it is drawn with the console's own components, wording and styles, and most changes to the console change it.
- Where the file is missing, Hypha builds with a warning and answers a page in words only, and the tests that need the view are skipped and say why.
- With `-p:VosRequirePageView=true` a missing file fails the build. The pipeline and the deployment set it, so neither can leave the view out unnoticed.
- `bundle/buildPageView.test.mjs` checks that the built file loads nothing from another file or address.
- The map and the 3D scene are left out of the file, because the view never draws them.
