# vos.Hypha.Tests

**Tests of the MCP server, Hypha.**

## The recorded reads

`Recorded/show-calls.catchments.recorded.json` holds the reads `show_calls` makes for the catchment
Ålvik south slope of `Catchments.seed.json` (`Tests/vos.Tests.Shared/Fixtures`): the first
`POST api/snapshots` and its answer, the read for what the first named and did not carry together with
the connections those name along `notifies`, and each
relationship the tool read as `GET api/relationships/{id}` answered it. Before the reads, one
relationship was written from the catchment to a reservoir along `drainsInto`, a predicate that names the
connection `echo` along `notifies`, because the engine calls only the connection a predicate names that way.

It was answered on 2026-12-21 by a Mycelium built from the platform's develop of 2026-12-20. The seed
does not say where the echo service's program is, so the call a state started stays `Pending` and the
call a relationship started is `Failed` with the platform's own reason.
`ShowCallsAgainstTheRecordingTests` reads the recording and expects what the tool says about it.

Record it again after the seed, the tool's selectors or Mycelium change in a way that alters what the
tool says, and read the diff: a changed answer is a change in what the tool tells a person. Stage a
Mycelium with `./ci/stage-the-engine.sh`, then run the recorder from the repository's root:

```bash
VOS_SHOW_CALLS_RECORDING_FILE="$PWD/Tests/vos.Hypha.Tests/Recorded/show-calls.catchments.recorded.json" \
  dotnet test Tests/vos.BrokerContract.Tests --filter "FullyQualifiedName~TheReadsOfShowCallsAreRecordedTests"
```

It calls the tool itself against that Mycelium, so the recording holds the reads the tool makes now.
Mycelium gives each relationship it makes, and the key that writes it, a new identifier at every start.
The recorder writes an identifier derived from what the relationship joins in its place, and one fixed
identifier for the key. Only then does it put every list of Things, relationships and identifiers in the
order of their identifiers, so a second recording differs only where an answer did and in the time of the
failed call.
