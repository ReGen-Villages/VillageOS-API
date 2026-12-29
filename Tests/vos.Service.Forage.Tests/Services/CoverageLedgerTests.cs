using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Forage.Helpers;
using vos.Service.Forage.Services;
using Microsoft.Extensions.Time.Testing;
using Xunit;
using vos.Service.Shared;
using vos.Tests.Shared;

namespace vos.Service.Forage.Tests.Services;

// What a run records about each call, and which calls it makes at all.
//
// Counting `observed` relationships to decide whether a site needs a run would discover a site exactly
// once ever: the first source to answer would end the occupancy for every source, so a partial failure
// would never be retried and a source added later would never reach an existing site. The coverage Things
// are counted instead, and this decides what goes on them.
//
// Both halves fail quietly if they are wrong. A call skipped when its answer never landed leaves a value
// missing with nothing saying why; a call made when the answer already stands calls a provider that has
// nothing new to give.
public class CoverageLedgerTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 27, 9, 0, 0, TimeSpan.Zero);

    private readonly RecordingWriter _writer = new();
    private readonly ModelClock _clock = new(new FakeTimeProvider(Now));

    // The instants a run stamps come from the clock it is given, never from the machine's: a stamp read
    // off DateTime.UtcNow is one no test can pin and no replay can reproduce.
    private CoverageLedger Ledger() => new(_writer, _clock, NullLogger<CoverageLedger>.Instance);

    private static readonly Guid SiteId = Guid.NewGuid();
    private static readonly CoverageVocabulary Vocabulary =
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

    private static CoveringSource SourceCalling(Guid sourceId, params Guid[] subjects) => new(
        sourceId, "ThinkHazard", "ThinkHazardEndpoint",
        [.. subjects.Select(subject => new SourceCall(subject, "subject", new Dictionary<string, string>()))]);

    private static SiteCoverage Coverage(
        IReadOnlyList<CoveringSource> covering,
        IReadOnlyList<RecordedCoverage>? recorded = null) =>
        new(covering, [], recorded ?? [], Vocabulary, null, new Dictionary<string, string>());

    // Spelled out rather than defaulted through the helper above: "no vocabulary" is the case under
    // test, and a helper that filled one in would pass it for the wrong reason.
    private static SiteCoverage CoverageWithoutVocabulary(IReadOnlyList<CoveringSource> covering) =>
        new(covering, [], [], null, null, new Dictionary<string, string>());

    // A writer that answers and remembers, so a test reads as what the ledger decided rather than as
    // what a gateway happened to do.
    private sealed class RecordingWriter : ICoverageWriter
    {
        public readonly List<(Guid Subject, Guid Predicate, Guid Target)> Edges = new();
        public readonly List<(Guid Thing, string Property, object? Value)> Facts = new();
        public readonly List<IReadOnlyList<CoverageRecord>> RecordWrites = new();
        public readonly List<string> FactsAsked = new();

        public IReadOnlyList<CoverageRecord> Records => [.. RecordWrites.SelectMany(write => write)];

        public bool RecordSucceeds { get; set; } = true;
        public string? RefusedProperty { get; set; }
        public int RefusalsLeft { get; set; }

        public Task<bool> WriteCoverageAsync(IReadOnlyList<CoverageRecord> records, CancellationToken cancellationToken)
        {
            if (RecordSucceeds) RecordWrites.Add(records);
            return Task.FromResult(RecordSucceeds);
        }

        public Task<bool> RelateAsync(Guid subjectId, Guid predicateId, Guid targetId, CancellationToken _)
        {
            Edges.Add((subjectId, predicateId, targetId));
            return Task.FromResult(true);
        }

        public Task<bool> WriteFactAsync(Guid thingId, string property, object? value, CancellationToken _)
        {
            FactsAsked.Add(property);
            if (property == RefusedProperty && RefusalsLeft > 0)
            {
                RefusalsLeft--;
                return Task.FromResult(false);
            }
            Facts.Add((thingId, property, value));
            return Task.FromResult(true);
        }
    }

    // The whole of "a source that already answered is not called again while its answer stands".
    [Fact]
    public async Task ACallWhoseAnswerAlreadyLandedIsNotOutstanding()
    {
        var source = Guid.NewGuid();
        var coverage = Coverage(
            [SourceCalling(source, SiteId)],
            [new RecordedCoverage(Guid.NewGuid(), SiteId, source, Resolved: true, Attempts: 1)]);

        (await Ledger().OutstandingAsync(coverage, default)).Should().BeEmpty();
        _writer.Records.Should().BeEmpty("a coverage already recorded is not written a second time");
    }

    [Fact]
    public async Task ACallThatFailedBeforeIsOutstandingAgainstTheCoverageItAlreadyHas()
    {
        var source = Guid.NewGuid();
        var existing = Guid.NewGuid();
        var coverage = Coverage(
            [SourceCalling(source, SiteId)],
            [new RecordedCoverage(existing, SiteId, source, Resolved: false, Attempts: 2)]);

        var outstanding = (await Ledger().OutstandingAsync(coverage, default)).Should().ContainSingle().Subject;

        outstanding.CoverageId.Should().Be(existing);
        outstanding.Attempts.Should().Be(2);
        _writer.Records.Should().BeEmpty();
    }

    // A source that resolves onto an archetype is called once per Thing the site has of it. One
    // assessment answered and another not has to leave exactly the second outstanding.
    [Fact]
    public async Task OneSourceAnsweringForOneSubjectAndNotAnotherLeavesOnlyTheOtherOutstanding()
    {
        var source = Guid.NewGuid();
        var answered = Guid.NewGuid();
        var silent = Guid.NewGuid();
        var coverage = Coverage(
            [SourceCalling(source, answered, silent)],
            [
                new RecordedCoverage(Guid.NewGuid(), answered, source, Resolved: true, Attempts: 1),
                new RecordedCoverage(Guid.NewGuid(), silent, source, Resolved: false, Attempts: 1),
            ]);

        var outstanding = await Ledger().OutstandingAsync(coverage, default);

        outstanding.Should().ContainSingle().Which.Call.SubjectId.Should().Be(silent);
    }

    [Fact]
    public async Task ACallNothingHasRecordedGetsACoverageWrittenUnderItsSubjectAndSourceAndRelatedBothWaysInOneWrite()
    {
        var source = Guid.NewGuid();

        var outstanding = (await Ledger().OutstandingAsync(Coverage([SourceCalling(source, SiteId)]), default))
            .Should().ContainSingle().Subject;

        var expected = CoverageLedger.RecordIdentifierFor(SiteId, source);
        outstanding.CoverageId.Should().Be(expected);
        var record = _writer.Records.Should().ContainSingle().Subject;
        record.Id.Should().Be(expected);
        record.Relationships.Should().BeEquivalentTo(new[]
        {
            (Vocabulary.Is, Vocabulary.Archetype),
            (Vocabulary.AppliesTo, SiteId),
            (Vocabulary.SourcedFrom, source),
        });
        _writer.Edges.Should().BeEmpty("the relationships go in the record's own write");
    }

    [Fact]
    public async Task EveryRecordARunHasNoneForGoesInOneWrite()
    {
        var (first, second) = (SourceCalling(Guid.NewGuid(), SiteId, Guid.NewGuid()), SourceCalling(Guid.NewGuid(), SiteId));

        var outstanding = await Ledger().OutstandingAsync(Coverage([first, second]), default);

        _writer.RecordWrites.Should().ContainSingle().Which.Select(record => (Guid?)record.Id)
            .Should().Equal(outstanding.Select(call => call.CoverageId)).And.HaveCount(3).And.NotContainNulls();
    }

    [Fact]
    public async Task ACallPlannedTwiceBeforeItsAnswerIsRecordedWritesTheSameRecordBothTimes()
    {
        var coverage = Coverage([SourceCalling(Guid.NewGuid(), SiteId)]);

        var first = (await Ledger().OutstandingAsync(coverage, default)).Single().CoverageId;
        var second = (await Ledger().OutstandingAsync(coverage, default)).Single().CoverageId;

        second.Should().Be(first);
        _writer.Records.Select(record => record.Id).Distinct().Should().ContainSingle();
    }

    [Fact]
    public void ARecordIdentifierBelongsToOneSubjectAndOneSource()
    {
        var (subject, source) = (Guid.NewGuid(), Guid.NewGuid());

        CoverageLedger.RecordIdentifierFor(subject, source).Should().Be(CoverageLedger.RecordIdentifierFor(subject, source));
        CoverageLedger.RecordIdentifierFor(subject, source).Should().NotBe(CoverageLedger.RecordIdentifierFor(source, subject));
        CoverageLedger.RecordIdentifierFor(subject, source).Should().NotBe(CoverageLedger.RecordIdentifierFor(subject, Guid.NewGuid()));
    }

    // A model that never read the template declaring the vocabulary still has sources worth fetching, and
    // dropping the call would discover nothing at all, so it is made and left unrecorded.
    [Fact]
    public async Task AModelWithNoVocabularyStillMakesTheCallAndRecordsNothing()
    {
        var coverage = CoverageWithoutVocabulary([SourceCalling(Guid.NewGuid(), SiteId)]);

        var outstanding = (await Ledger().OutstandingAsync(coverage, default)).Should().ContainSingle().Subject;

        outstanding.CoverageId.Should().BeNull();
        _writer.Records.Should().BeEmpty();
    }

    [Fact]
    public async Task ARecordTheModelRefusedLeavesTheCallToBeMadeAndUnrecorded()
    {
        _writer.RecordSucceeds = false;

        var outstanding = (await Ledger().OutstandingAsync(Coverage([SourceCalling(Guid.NewGuid(), SiteId)]), default))
            .Should().ContainSingle().Subject;

        outstanding.CoverageId.Should().BeNull();
    }

    [Fact]
    public async Task AResolvedCallStampsWhenItsAnswerLanded()
    {
        var coverageId = Guid.NewGuid();
        var call = new OutstandingCall(SourceCalling(Guid.NewGuid(), SiteId), Call(SiteId), coverageId, 0);

        await Ledger().RecordAsync(call, new SourceOutcome("ThinkHazard", true, null), default);

        _writer.Facts.Should().Contain((coverageId, "resolvedAt", Now.UtcDateTime));
        _writer.Facts.Should().NotContain(fact => fact.Property == "failureReason");
    }

    [Fact]
    public async Task ACallSettledWithNothingToAskAboutKeepsItsReasonBeforeItIsStampedAnswered()
    {
        var coverageId = Guid.NewGuid();
        var call = new OutstandingCall(SourceCalling(Guid.NewGuid(), SiteId), Call(SiteId), coverageId, 0);

        await Ledger().RecordAsync(call, new SourceOutcome("ThinkHazard", true, "no division matches"), default);

        _writer.Facts.Select(fact => fact.Property).Should().ContainInOrder("failureReason", "resolvedAt");
        _writer.Facts.Should().Contain((coverageId, "failureReason", (object?)"no division matches"));
    }

    [Fact]
    public async Task ACopiedAnswerKeepsTheInstantItsSourceWasAskedWhileTheAttemptIsNow()
    {
        var coverageId = Guid.NewGuid();
        var asked = new DateTime(2026, 3, 1, 9, 0, 0, DateTimeKind.Utc);
        var call = new OutstandingCall(SourceCalling(Guid.NewGuid(), SiteId), Call(SiteId), coverageId, 0);

        await Ledger().RecordAsync(call, new SourceOutcome("ThinkHazard", true, null, AnsweredAt: asked), default);

        _writer.Facts.Should().Contain((coverageId, "resolvedAt", asked));
        _writer.Facts.Should().Contain((coverageId, "lastAttemptAt", Now.UtcDateTime));
    }

    [Theory]
    [InlineData("resolvedAt", true)]
    [InlineData("lastAttemptAt", true)]
    [InlineData("attempts", true)]
    [InlineData("failureReason", false)]
    public async Task AStampTheBrokerRefusedOnceIsWrittenAgainAndLands(string stamp, bool resolved)
    {
        var coverageId = Guid.NewGuid();
        var call = new OutstandingCall(SourceCalling(Guid.NewGuid(), SiteId), Call(SiteId), coverageId, 0);
        _writer.RefusedProperty = stamp;
        _writer.RefusalsLeft = 1;

        await Ledger().RecordAsync(call, new SourceOutcome("ThinkHazard", resolved, "503 from the provider"), default);

        _writer.Facts.Should().ContainSingle(fact => fact.Thing == coverageId && fact.Property == stamp);
        _writer.FactsAsked.Count(property => property == stamp).Should().Be(2);
    }

    [Fact]
    public async Task AStampRefusedTwiceIsGivenUpOnAndTheCoverageIsNamed()
    {
        var coverageId = Guid.NewGuid();
        var call = new OutstandingCall(SourceCalling(Guid.NewGuid(), SiteId), Call(SiteId), coverageId, 0);
        _writer.RefusedProperty = "resolvedAt";
        _writer.RefusalsLeft = 2;
        var logger = new CapturingLogger<CoverageLedger>();

        await new CoverageLedger(_writer, _clock, logger)
            .RecordAsync(call, new SourceOutcome("ThinkHazard", true, null), default);

        _writer.Facts.Should().NotContain(fact => fact.Property == "resolvedAt");
        _writer.FactsAsked.Count(property => property == "resolvedAt").Should().Be(2);
        logger.ErrorLines.Should().ContainSingle()
            .Which.Should().Contain("resolvedAt").And.Contain("subject by ThinkHazard");
    }

    // A run of a simulated day stands a year from the machine playing it. What the ledger writes is
    // read beside what the platform wrote, so it is the model's instant or the two cannot be compared.
    [Fact]
    public async Task AStampIsTheModelsInstant_NotTheMachinesWallClock()
    {
        var modelInstant = new DateTimeOffset(2025, 9, 20, 3, 0, 0, TimeSpan.Zero);
        var clock = new ModelClock(new FakeTimeProvider(Now));
        clock.AnchorTo(modelInstant, rate: 60);
        var coverageId = Guid.NewGuid();
        var call = new OutstandingCall(SourceCalling(Guid.NewGuid(), SiteId), Call(SiteId), coverageId, 0);

        await new CoverageLedger(_writer, clock, NullLogger<CoverageLedger>.Instance)
            .RecordAsync(call, new SourceOutcome("ThinkHazard", true, null), default);

        _writer.Facts.Should().Contain((coverageId, "resolvedAt", modelInstant.UtcDateTime));
    }

    // The provider's own words, kept where a planner reaches them from the gap they explain rather than in
    // a response body the broker discards and a log line nobody reads.
    [Fact]
    public async Task AFailedCallKeepsTheProvidersReasonAndStaysUnresolved()
    {
        var coverageId = Guid.NewGuid();
        var call = new OutstandingCall(SourceCalling(Guid.NewGuid(), SiteId), Call(SiteId), coverageId, 0);

        await Ledger().RecordAsync(call, new SourceOutcome("ThinkHazard", false, "503 from the provider"), default);

        _writer.Facts.Should().Contain((coverageId, "failureReason", (object?)"503 from the provider"));
        _writer.Facts.Should().NotContain(fact => fact.Property == "resolvedAt");
    }

    // Added to, not overwritten: the count is what a reader uses to tell a provider that failed once
    // from one that has failed every run since the site was submitted.
    [Fact]
    public async Task AnAttemptIsAddedToWhatEarlierRunsRecorded()
    {
        var coverageId = Guid.NewGuid();
        var call = new OutstandingCall(SourceCalling(Guid.NewGuid(), SiteId), Call(SiteId), coverageId, 4);

        await Ledger().RecordAsync(call, new SourceOutcome("ThinkHazard", false, "still down"), default);

        _writer.Facts.Should().Contain((coverageId, "attempts", (object?)5L));
        _writer.Facts.Should().Contain((coverageId, "lastAttemptAt", Now.UtcDateTime));
    }

    [Fact]
    public async Task ACallWithNoCoverageRecordsNothingRatherThanFailing()
    {
        var call = new OutstandingCall(SourceCalling(Guid.NewGuid(), SiteId), Call(SiteId), null, 0);

        await Ledger().RecordAsync(call, new SourceOutcome("ThinkHazard", true, null), default);

        _writer.Facts.Should().BeEmpty();
    }

    // Stamped whatever the run found, including nothing: a Thing no source covers was looked at, and
    // saying so is what tells it apart from one still waiting to be.
    [Fact]
    public async Task WorkingOutCoverageIsStampedOnTheThingItWasWorkedOutFor()
    {
        await Ledger().StampWorkedOutAsync(SiteId, default);

        _writer.Facts.Should().ContainSingle()
            .Which.Should().Be((SiteId, CoverageLedger.CoverageMatchedAtProperty, (object?)Now.UtcDateTime));
    }

    private static SourceCall Call(Guid subject) => new(subject, "subject", new Dictionary<string, string>());
}
