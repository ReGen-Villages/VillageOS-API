# vos.MyceliumClient

The library a program reaches the Mycelium through. Taproot and the MCP server, Hypha (`vos.Hypha`),
both use it, so a call to the Mycelium is written once. Its types are in the namespace
`vos.PlatformClient`.

## What it holds

- `MyceliumClient` — one method per Mycelium route it covers. It exchanges an API key for a token,
  takes a new one before the old one expires, and names the program it runs in to the Mycelium in the
  `X-Vos-Client` header. `ForPerson` answers a client that exchanges a person's access token instead,
  so its calls are that person's. A refusal is thrown as a `RequestRefusedException`, an
  `HttpRequestException` whose message carries the Mycelium's own reason and whose `Body` holds the
  answer as it came. A missing or refused key is thrown as `KeyRefusedException`. When the
  Mycelium refuses a key because it names no model while several are open, the exception is a
  `ModelNotNamedException`, whose `Models` lists each model the key may enter as
  `ReachableModel(Id, Name)`; its message is the same.
  `ForModel` answers a client for another model, with the same key and connection and a token of its
  own. `RequestAsync` asks a route by its path, for a route that has no method of its own. The path
  must begin `/api/`, hold no backslash and no empty step, and take no step up the path, written plainly or encoded; it
  is checked again after the address is built, so the token never goes to a route outside `/api/`
  (`PlatformRoute`). `ReadSelectionAsync` reads a selection once (`POST api/snapshots`). It takes the
  selector as a JSON tree and never as text, so a name the selector holds cannot change what is
  selected. `WriteFactAsync` states a value on a Thing's property as a fact, and `RetractPropertyAsync`
  removes the value a Thing states; each answers the sequence number of the write.
- `NameResolver` — a Thing by its identifier or its name. A name more than one Thing holds is
  refused, with the identifiers to choose from. `FindThingAsync` asks the Mycelium for the one name;
  `ResolveThingAsync` reads every Thing to find it. The Mycelium reads a comma as separating names, so
  `FindThingAsync` finds a name holding one by reading every Thing.
- `ThingSearch` — Things whose name contains a given text, without regard to case. The Mycelium is
  asked once with the text and does the matching, so the client compares nothing itself.
- `ThingReads` — one Thing by its identifier or name (`OneAsync`), and what it holds in whole
  (`WholeAsync`): its properties with their sources, what it inherits from, and its current states,
  read together.
- `ModelSnapshot` and `ModelReading` — a model read once, and the Thing a role binds read from it.
- `ConsoleOptions` — the Mycelium's address and the API key. The key is read only from the file the
  `VOS_API_KEY_FILE` environment variable names, never from the command line or the environment
  itself.
- `PropertyTypeNames`, `Timestamps`, `ServerSentEvents`, `OperatorMessage`, `JsonElementExtensions` —
  small helpers the client and its callers share.
- `ThingRelationships` — a Thing's relationships, along one predicate or all, in either direction
  (`OfAsync`), and a walk from a Thing along a list of predicates, step by step (`WalkAsync`). Each
  answer names the Things it reaches.
- `OperatorActivityRoles` — the identifiers of the role Things for a person signing in, signing out and
  taking an action, the same in every model.

## Calls made at the same time

A token is attached to each request as it leaves, and each model's client holds its own, so calls made
at the same time, for one model or several, write nothing they share.

**A call takes no cancellation, except a stream.** Every other request ends after thirty seconds, so a
read nobody is waiting for costs little. A write that was cut off would leave the person not knowing
whether it happened, so a caller cannot cancel one.

A promotion, an IFC upload and a route asked through `RequestWithNoTimeLimitAsync` have no time limit,
because the platform answers a promotion or an upload only when the work is done and stops the work when
the caller leaves. A promotion that was stopped is finished by promoting again.

## Adding a route

`MyceliumClient` is a partial class, so a method for one area of routes can go in a file of its own
beside `MyceliumClient.cs`. A plain read goes through `ReadAsync`, and a read whose answer may not exist
through `ReadUnlessNotFoundAsync`. Any other call passes its response through `AnsweredAsync`, or
through `EnsureSuccessCarryingTheReasonAsync` where the answer is not JSON, so a refusal keeps its reason.
