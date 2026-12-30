using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using vos.Service.Forage.Helpers;
using vos.Service.Forage.Services;
using vos.Service.Shared.DagNode;
using Xunit;

namespace vos.Service.Forage.Tests.Services;

// What a run does with the two division calls: when it makes them, what it writes, and what it leaves
// alone. Both providers are fakes here, so a test reads as the decision rather than as a network.
//
// The failure every case guards is a site whose hazard calls are all refused for an unfilled placeholder,
// which reaches a planner as an empty hazards table and reads as "no hazards here".
public class DivisionResolverTests
{
    private const string CodeProperty = "hazardPortalDivision";
    private const string NameProperty = "hazardPortalDivisionName";
    private const string AreaNameEndpoint = "AreaNameAtPosition";
    private const string LocalAreaNameEndpoint = "LocalAreaNameAtPosition";
    private const string SearchEndpoint = "HazardDivisionSearch";
    private const string AreaNameParameter = "areaName";

    private static readonly DivisionLookup Lookup = new(
        AreaNameEndpoint, SearchEndpoint, AreaNameParameter, CodeProperty, NameProperty);

    private static readonly DivisionLookup LookupWithLocalNames =
        Lookup with { LocalAreaNameEndpoint = LocalAreaNameEndpoint };

    private const string InPortugal = """
        {"address": {"county": "Santarem", "country": "Portugal"}}
        """;

    private const string InPortugalWithItsCode = """
        {"address": {"county": "Santarem", "country": "Portugal", "country_code": "pt"}}
        """;

    private const string InPortugalAsTheGeocoderWritesIt = """
        {"address": {"county": "Santarém", "country": "Portugal", "country_code": "pt"}}
        """;

    private const string InPolandLocally = """
        {"address": {"county": "powiat warszawski zachodni", "state": "województwo mazowieckie",
                     "ISO3166-2-lvl4": "PL-14", "country": "Polska", "country_code": "pl"}}
        """;

    private const string OnMarthasVineyard = """
        {"address": {"county": "Dukes County", "state": "Massachusetts", "country": "United States"}}
        """;

    private const string DivisionsNamedSantarem = """
        {"data": [
          {"code": 2409, "admin0": "Portugal", "admin1": "Santarem"},
          {"code": 8836, "admin0": "Brazil", "admin1": "Para", "admin2": "Santarem"},
          {"code": 24889, "admin0": "Portugal", "admin1": "Santarem", "admin2": "Santarem"}]}
        """;

    private const string DivisionsNamedMassachusetts = """
        {"data": [{"code": 3235, "admin0": "United States of America", "admin1": "Massachusetts"}]}
        """;

    private const string NoDivisionOfThatName = """{"data": []}""";

    private const string InPoland = """
        {"address": {"county": "Warsaw West County", "state": "Masovian Voivodeship",
                     "ISO3166-2-lvl4": "PL-14", "country": "Poland", "country_code": "pl"}}
        """;

    private const string DivisionsNamedMazowieckie = """
        {"data": [
          {"code": 2376, "admin0": "Poland", "admin1": "Mazowieckie"},
          {"code": 24511, "admin0": "Poland", "admin1": "Podlaskie", "admin2": "Wysokie Mazowieckie"}]}
        """;

    private const string DivisionsNamedDukes = """
        {"data": [{"code": 29898, "admin0": "United States of America", "admin1": "Massachusetts", "admin2": "Dukes"}]}
        """;

    private static readonly Guid SiteId = Guid.NewGuid();
    private static readonly Guid NestingPredicateId = Guid.NewGuid();
    private static readonly Guid PolandId = Guid.NewGuid();
    private static readonly Guid MazowieckieId = Guid.NewGuid();
    private static readonly Guid PortugalId = Guid.NewGuid();

    private static readonly DivisionLookup LookupWithCodedPlaces = Lookup with { PlaceCodeProperty = "iso3166Code" };

    private static SiteCoverage CoverageOf(
        DivisionLookup? lookup, params (string Name, string Value)[] address) =>
        new(
            [
                new CoveringSource(Guid.NewGuid(), "ThinkHazard", "HazardGrading",
                [
                    new SourceCall(Guid.NewGuid(), "River flood",
                        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                        {
                            ["hazardPortalCode"] = "FL",
                        }),
                ]),
            ],
            [], [], null, lookup,
            address.ToDictionary(stated => stated.Name, stated => stated.Value, StringComparer.OrdinalIgnoreCase));

    private static SiteCoverage AtWillowBend() =>
        CoverageOf(Lookup, ("latitude", "39.5012"), ("longitude", "-8.4137"));

    private static SiteCoverage AtWillowBendWithNoLookupDeclared() =>
        CoverageOf(null, ("latitude", "39.5012"), ("longitude", "-8.4137"));

    private static CodedPlace Poland(string? division = null, bool siteIsIn = false) =>
        new(PolandId, "Poland", "PL", siteIsIn, ValuesOf(division));

    private static CodedPlace Mazowieckie(string? division = "2376", bool siteIsIn = false) =>
        new(MazowieckieId, "Mazowieckie", "PL-14", siteIsIn, ValuesOf(division));

    private static Dictionary<string, string> ValuesOf(string? division) =>
        division is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [CodeProperty] = division };

    private static SiteCoverage AtKirsztajnowAmong(params CodedPlace[] places) =>
        CoverageOf(LookupWithCodedPlaces, ("latitude", "52.2833"), ("longitude", "20.3439"))
            with { CodedPlaces = new CodedPlaces(NestingPredicateId, places) };

    private static SiteCoverage AtKirsztajnowWithLocalNames() =>
        CoverageOf(LookupWithLocalNames, ("latitude", "52.2833"), ("longitude", "20.3439"));

    private static CodedPlace Portugal(string? division = null) =>
        new(PortugalId, "Portugal", "PT", false, ValuesOf(division));

    private static SiteCoverage AtWillowBendAmong(params CodedPlace[] places) =>
        CoverageOf(LookupWithCodedPlaces, ("latitude", "39.5012"), ("longitude", "-8.4137"))
            with { CodedPlaces = new CodedPlaces(NestingPredicateId, places) };

    private static readonly PassedOnRequestDeadline NoLimit = PassedOnRequestDeadline.None(CancellationToken.None);

    private static DivisionResolver ResolverOver(ScriptedReader reader, RecordingWriter writer) =>
        new(reader, writer, NullLogger<DivisionResolver>.Instance);

    private static string DivisionAddressing(SiteRegion region) => region.Values.GetValueOrDefault(CodeProperty, string.Empty);

    private sealed class ScriptedReader : IEndpointBodyReader
    {
        private readonly Queue<string?> _searchAnswers;
        private readonly string? _position;

        public readonly List<(string Endpoint, string? AreaName)> Asked = new();
        public readonly List<TimeSpan?> AskedToAnswerWithin = new();
        public string? LocalPosition { get; init; }
        public Action? OnEachAnswer { get; init; }

        public ScriptedReader(string? position, params string?[] searchAnswers)
        {
            _position = position;
            _searchAnswers = new Queue<string?>(searchAnswers);
        }

        public Task<EndpointReply> ReadAsync(
            string endpointName,
            IReadOnlyDictionary<string, string> addressParameters,
            TimeSpan? answerWithin,
            CancellationToken cancellationToken)
        {
            Asked.Add((endpointName, addressParameters.GetValueOrDefault(AreaNameParameter)));
            AskedToAnswerWithin.Add(answerWithin);
            OnEachAnswer?.Invoke();
            var answer = endpointName switch
            {
                AreaNameEndpoint => _position,
                LocalAreaNameEndpoint => LocalPosition,
                _ => _searchAnswers.Count > 0 ? _searchAnswers.Dequeue() : null,
            };
            return Task.FromResult<EndpointReply>(answer is null
                ? new EndpointReply.Refused($"{endpointName} was answered 502.")
                : new EndpointReply.Answered(answer));
        }
    }

    private sealed class RecordingWriter : ICoverageWriter
    {
        public readonly List<(Guid Thing, string Property, object? Value)> Facts = new();
        public readonly List<(Guid Subject, Guid Predicate, Guid Target)> Related = new();
        public string? RefusedProperty { get; init; }
        public bool RefusesRelating { get; init; }

        public Task<bool> WriteCoverageAsync(IReadOnlyList<CoverageRecord> records, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<bool> RelateAsync(
            Guid subjectId, Guid predicateId, Guid targetId, CancellationToken cancellationToken)
        {
            if (RefusesRelating) return Task.FromResult(false);
            Related.Add((subjectId, predicateId, targetId));
            return Task.FromResult(true);
        }

        public Task<bool> WriteFactAsync(
            Guid thingId, string property, object? value, CancellationToken cancellationToken)
        {
            if (property == RefusedProperty) return Task.FromResult(false);
            Facts.Add((thingId, property, value));
            return Task.FromResult(true);
        }
    }

    [Fact]
    public async Task EachLookupIsGivenOnlyTheTimeTheStepHasLeft()
    {
        var clock = new FakeTimeProvider();
        using var deadline = PassedOnRequestDeadline.Start(TimeSpan.FromSeconds(30), clock, CancellationToken.None);
        var reader = new ScriptedReader(InPoland, DivisionsNamedMazowieckie)
        {
            LocalPosition = InPolandLocally,
            OnEachAnswer = () => clock.Advance(TimeSpan.FromSeconds(5)),
        };

        await ResolverOver(reader, new RecordingWriter())
            .RegionAsync(SiteId, AtKirsztajnowWithLocalNames(), deadline, CancellationToken.None);

        reader.Asked.Take(3).Select(asked => asked.Endpoint).Should().Equal(AreaNameEndpoint, LocalAreaNameEndpoint, SearchEndpoint);
        reader.AskedToAnswerWithin.Take(3).Should().Equal(
            TimeSpan.FromSeconds(28), TimeSpan.FromSeconds(23), TimeSpan.FromSeconds(18));
    }

    [Fact]
    public async Task TheFinestDivisionOfTheSitesCountryIsWrittenOntoIt()
    {
        var writer = new RecordingWriter();
        var resolver = ResolverOver(new ScriptedReader(InPortugal, DivisionsNamedSantarem), writer);

        await resolver.RegionAsync(SiteId, AtWillowBend(), NoLimit, CancellationToken.None);

        writer.Facts.Should().Contain((SiteId, CodeProperty, "24889"));
        writer.Facts.Should().Contain((SiteId, NameProperty, "Portugal / Santarem / Santarem"));
    }

    // The geocoder writes "Santarém" even in English and the portal holds "Santarem"; read as different
    // names, every Portuguese site keeps no division.
    [Fact]
    public async Task ACountyTheGeocoderWritesWithAnAccentIsGradedAtTheDivisionThePortalWritesWithout()
    {
        var writer = new RecordingWriter();
        var reader = new ScriptedReader(InPortugalAsTheGeocoderWritesIt, DivisionsNamedSantarem);

        await ResolverOver(reader, writer).RegionAsync(SiteId, AtWillowBend(), NoLimit, CancellationToken.None);

        reader.Asked.Select(asked => asked.AreaName).Should().Equal(null, "Santarém");
        writer.Facts.Should().Contain((SiteId, CodeProperty, "24889"));
    }

    // On this run, not the next: a site graded only after a whole service call had been waited out would sit
    // ungraded for as long as the platform allows a run to take.
    [Fact]
    public async Task TheResolvedDivisionIsAnsweredForTheSitesCalls()
    {
        var resolver = ResolverOver(
            new ScriptedReader(InPortugal, DivisionsNamedSantarem), new RecordingWriter());

        var region = await resolver.RegionAsync(SiteId, AtWillowBend(), NoLimit, CancellationToken.None);

        DivisionAddressing(region).Should().Be("24889");
    }

    // Found by the standard's code rather than by a name: the geocoder answers English, the portal holds
    // the division's own language, and neither matches a Polish site, while `PL-14` is the same on every
    // side. The Place's own division then addresses the gradings, so the portal is not searched at all.
    [Fact]
    public async Task ASiteIsRelatedToThePlaceCarryingTheCodeTheGeocoderAnsweredAndGradedAtItsDivision()
    {
        var reader = new ScriptedReader(InPoland, DivisionsNamedMazowieckie);
        var writer = new RecordingWriter();

        var addressed = await ResolverOver(reader, writer)
            .RegionAsync(SiteId, AtKirsztajnowAmong(Poland(), Mazowieckie()), NoLimit, CancellationToken.None);

        writer.Related.Should().Equal((SiteId, NestingPredicateId, MazowieckieId));
        DivisionAddressing(addressed).Should().Be("2376");
        reader.Asked.Should().ContainSingle().Which.Endpoint.Should().Be(AreaNameEndpoint);
        writer.Facts.Should().BeEmpty();
    }

    // The region's Place says more about the site than its country's, whichever the model lists first.
    [Fact]
    public async Task TheFinestCodedPlaceWins()
    {
        var writer = new RecordingWriter();

        var addressed = await ResolverOver(new ScriptedReader(InPoland), writer)
            .RegionAsync(SiteId, AtKirsztajnowAmong(Mazowieckie(), Poland("185")), NoLimit, CancellationToken.None);

        writer.Related.Should().Equal((SiteId, NestingPredicateId, MazowieckieId));
        DivisionAddressing(addressed).Should().Be("2376");
    }

    // The relationship is worth writing on its own: the next run reads the Place's values through it.
    [Fact]
    public async Task APlaceCarryingTheCodeButNoDivisionIsRelatedAndThePortalIsStillSearched()
    {
        var reader = new ScriptedReader(InPortugalWithItsCode, DivisionsNamedSantarem);
        var writer = new RecordingWriter();

        var addressed = await ResolverOver(reader, writer)
            .RegionAsync(SiteId, AtWillowBendAmong(Portugal()), NoLimit, CancellationToken.None);

        writer.Related.Should().Equal((SiteId, NestingPredicateId, PortugalId));
        reader.Asked.Select(asked => asked.AreaName).Should().Equal(null, "Santarem");
        DivisionAddressing(addressed).Should().Be("24889");
        writer.Facts.Should().Contain((SiteId, CodeProperty, "24889"));
    }

    private const string InHongKong = """
        {"address": {"suburb": "Tsuen Wan District", "region": "New Territories", "city": "Hong Kong",
                     "ISO3166-2-lvl3": "CN-HK", "country": "China", "country_code": "cn"}}
        """;

    private static readonly Guid HongKongId = Guid.NewGuid();

    [Fact]
    public async Task ASiteWhoseReplyNamesNoAreaIsRelatedToItsCodedPlaceAndThePortalIsNotSearched()
    {
        var reader = new ScriptedReader(InHongKong, DivisionsNamedSantarem);
        var writer = new RecordingWriter();

        var addressed = await ResolverOver(reader, writer).RegionAsync(
            SiteId,
            AtWillowBendAmong(new CodedPlace(HongKongId, "Hong Kong", "CN-HK", false, ValuesOf(null))),
            NoLimit, CancellationToken.None);

        writer.Related.Should().Equal((SiteId, NestingPredicateId, HongKongId));
        reader.Asked.Should().ContainSingle().Which.Endpoint.Should().Be(AreaNameEndpoint);
        addressed.Values.Should().BeEmpty();
        addressed.Missing!.IsSettled.Should().BeTrue();
        writer.Facts.Should().BeEmpty();
    }

    [Fact]
    public async Task ASiteWhoseReplyNamesNoAreaIsGradedAtTheDivisionItsCodedPlaceCarries()
    {
        var writer = new RecordingWriter();

        var addressed = await ResolverOver(new ScriptedReader(InHongKong), writer).RegionAsync(
            SiteId,
            AtWillowBendAmong(new CodedPlace(HongKongId, "Hong Kong", "CN-HK", false, ValuesOf("1137"))),
            NoLimit, CancellationToken.None);

        writer.Related.Should().Equal((SiteId, NestingPredicateId, HongKongId));
        DivisionAddressing(addressed).Should().Be("1137");
    }

    [Fact]
    public async Task ASiteAlreadyStandingInTheCodedPlaceIsNotRelatedAgain()
    {
        var writer = new RecordingWriter();

        await ResolverOver(new ScriptedReader(InPoland, DivisionsNamedMazowieckie), writer)
            .RegionAsync(SiteId, AtKirsztajnowAmong(Mazowieckie(division: null, siteIsIn: true)), NoLimit, CancellationToken.None);

        writer.Related.Should().BeEmpty();
    }

    // A refused relationship is the model's to explain; the search still grades the site on this run.
    [Fact]
    public async Task ARelationshipTheModelRefusedLeavesTheSearchToResolveTheDivision()
    {
        var writer = new RecordingWriter { RefusesRelating = true };

        var addressed = await ResolverOver(new ScriptedReader(InPortugalWithItsCode, DivisionsNamedSantarem), writer)
            .RegionAsync(SiteId, AtWillowBendAmong(Portugal("185")), NoLimit, CancellationToken.None);

        writer.Related.Should().BeEmpty();
        DivisionAddressing(addressed).Should().Be("24889");
        writer.Facts.Should().Contain((SiteId, CodeProperty, "24889"));
    }

    // Two Places claiming one code cannot both be where the site is, and relating it to either would be a guess.
    [Fact]
    public async Task TwoPlacesCarryingTheSameCodeAreNeitherTaken()
    {
        var writer = new RecordingWriter();
        var twice = new CodedPlace(Guid.NewGuid(), "Masovia", "PL-14", false, ValuesOf("99"));

        var addressed = await ResolverOver(new ScriptedReader(InPoland, DivisionsNamedMazowieckie), writer)
            .RegionAsync(SiteId, AtKirsztajnowAmong(Mazowieckie(), twice, Poland("185")), NoLimit, CancellationToken.None);

        writer.Related.Should().Equal((SiteId, NestingPredicateId, PolandId));
        DivisionAddressing(addressed).Should().Be("185");
    }

    [Fact]
    public async Task NoPlaceCarryingAnAnsweredCodeLeavesTheSearchAsItWas()
    {
        var writer = new RecordingWriter();

        var addressed = await ResolverOver(new ScriptedReader(InPortugalWithItsCode, DivisionsNamedSantarem), writer)
            .RegionAsync(SiteId, AtWillowBendAmong(), NoLimit, CancellationToken.None);

        writer.Related.Should().BeEmpty();
        DivisionAddressing(addressed).Should().Be("24889");
    }

    // The geocoder answers English and the portal holds the division's own name, so neither the English
    // nor the whole local name finds the voivodeship; one word of the local name does, and the district
    // whose name merely contains it is passed over. The local reply says "Polska", which the portal's
    // "Poland" matches nowhere, so the country has to have come from the English reply.
    [Fact]
    public async Task APolishSiteIsGradedAtTheVoivodeshipOneWordOfItsLocalNameFinds()
    {
        var reader = new ScriptedReader(InPoland,
            NoDivisionOfThatName, NoDivisionOfThatName, NoDivisionOfThatName, NoDivisionOfThatName,
            NoDivisionOfThatName, NoDivisionOfThatName, NoDivisionOfThatName, NoDivisionOfThatName,
            NoDivisionOfThatName, NoDivisionOfThatName, NoDivisionOfThatName, DivisionsNamedMazowieckie)
        {
            LocalPosition = InPolandLocally,
        };
        var writer = new RecordingWriter();

        var addressed = await ResolverOver(reader, writer)
            .RegionAsync(SiteId, AtKirsztajnowWithLocalNames(), NoLimit, CancellationToken.None);

        reader.Asked.Select(asked => asked.AreaName).Should().Equal(
            null, null,
            "Warsaw West County", "powiat warszawski zachodni", "powiat", "warszawski", "zachodni", "Warsaw", "West", "County",
            "Masovian Voivodeship", "województwo mazowieckie", "województwo", "mazowieckie");
        DivisionAddressing(addressed).Should().Be("2376");
        writer.Facts.Should().Contain((SiteId, NameProperty, "Poland / Mazowieckie"));
    }

    [Fact]
    public async Task ALocalLookupThatWasRefusedLeavesTheEnglishNamesToBeSearched()
    {
        var reader = new ScriptedReader(OnMarthasVineyard, NoDivisionOfThatName, DivisionsNamedDukes);
        var writer = new RecordingWriter();

        await ResolverOver(reader, writer)
            .RegionAsync(SiteId, CoverageOf(LookupWithLocalNames, ("latitude", "41.4"), ("longitude", "-70.6")), NoLimit, CancellationToken.None);

        reader.Asked.Select(asked => asked.Endpoint).Take(3).Should().Equal(AreaNameEndpoint, LocalAreaNameEndpoint, SearchEndpoint);
        writer.Facts.Should().Contain((SiteId, CodeProperty, "29898"));
    }

    [Fact]
    public async Task AModelDeclaringNoLocalLookupSearchesByTheEnglishNamesAlone()
    {
        var reader = new ScriptedReader(InPortugal, DivisionsNamedSantarem);

        await ResolverOver(reader, new RecordingWriter()).RegionAsync(SiteId, AtWillowBend(), NoLimit, CancellationToken.None);

        reader.Asked.Select(asked => asked.Endpoint).Should().Equal(AreaNameEndpoint, SearchEndpoint);
    }

    // A project that coded its own Place decides, and a site that needs no lookup costs two providers
    // nothing on every run.
    [Fact]
    public async Task ASiteWhoseModelAlreadySuppliesADivisionIsLeftAlone()
    {
        var reader = new ScriptedReader(InPortugal, DivisionsNamedSantarem);
        var writer = new RecordingWriter();
        var coverage = CoverageOf(Lookup, ("latitude", "39.5012"), (CodeProperty, "2409"));

        await ResolverOver(reader, writer).RegionAsync(SiteId, coverage, NoLimit, CancellationToken.None);

        reader.Asked.Should().BeEmpty();
        writer.Facts.Should().BeEmpty();
    }

    // The geocoder answers "Dukes County" where the portal holds "Dukes", so the whole name finds nothing
    // and one word of it finds the county.
    [Fact]
    public async Task AWordOfTheAreaNameFindsTheDivisionTheWholeNameDoesNot()
    {
        var reader = new ScriptedReader(OnMarthasVineyard, NoDivisionOfThatName, DivisionsNamedDukes);
        var writer = new RecordingWriter();

        await ResolverOver(reader, writer).RegionAsync(SiteId, AtWillowBend(), NoLimit, CancellationToken.None);

        reader.Asked.Should().Equal(
            (AreaNameEndpoint, null),
            (SearchEndpoint, "Dukes County"),
            (SearchEndpoint, "Dukes"));
        writer.Facts.Should().Contain((SiteId, CodeProperty, "29898"));
    }

    [Fact]
    public async Task AnAreaNameThePortalHoldsNoDivisionForFallsBackToTheCoarserName()
    {
        var reader = new ScriptedReader(OnMarthasVineyard,
            NoDivisionOfThatName, NoDivisionOfThatName, NoDivisionOfThatName, DivisionsNamedMassachusetts);
        var writer = new RecordingWriter();

        await ResolverOver(reader, writer).RegionAsync(SiteId, AtWillowBend(), NoLimit, CancellationToken.None);

        reader.Asked.Select(asked => asked.AreaName).Should().Equal(
            null, "Dukes County", "Dukes", "County", "Massachusetts");
        writer.Facts.Should().Contain((SiteId, CodeProperty, "3235"));
    }

    // A search that was refused is not a name the portal holds nothing for, and asking a coarser question
    // would turn one provider's outage into a coarser grading nobody chose.
    [Fact]
    public async Task ARefusedSearchStopsTheRunRatherThanAskingACoarserName()
    {
        var reader = new ScriptedReader(OnMarthasVineyard, null, DivisionsNamedMassachusetts);
        var writer = new RecordingWriter();

        await ResolverOver(reader, writer).RegionAsync(SiteId, AtWillowBend(), NoLimit, CancellationToken.None);

        reader.Asked.Should().HaveCount(2);
        writer.Facts.Should().BeEmpty();
    }

    [Fact]
    public async Task ASiteWhoseCountryHoldsNoDivisionOfTheNameKeepsNoCode()
    {
        var writer = new RecordingWriter();
        var reader = new ScriptedReader(InPortugal, """{"data": [{"code": 8836, "admin0": "Brazil", "admin1": "Para", "admin2": "Santarem"}]}""");

        var addressed = await ResolverOver(reader, writer).RegionAsync(SiteId, AtWillowBend(), NoLimit, CancellationToken.None);

        writer.Facts.Should().BeEmpty();
        DivisionAddressing(addressed).Should().BeEmpty();
    }

    // The provider was not reached, so nothing is known about where the site is — searching the portal for
    // a name nobody gave would ask about nowhere.
    [Fact]
    public async Task ARefusedAreaNameLookupSearchesForNothing()
    {
        var reader = new ScriptedReader(null, DivisionsNamedSantarem);
        var writer = new RecordingWriter();

        await ResolverOver(reader, writer).RegionAsync(SiteId, AtWillowBend(), NoLimit, CancellationToken.None);

        reader.Asked.Should().ContainSingle().Which.Endpoint.Should().Be(AreaNameEndpoint);
        writer.Facts.Should().BeEmpty();
    }

    [Fact]
    public async Task AGeocoderThatNamedNoAreaLeavesTheDivisionUnresolved()
    {
        var reader = new ScriptedReader("""{"error": "Unable to geocode"}""", DivisionsNamedSantarem);
        var writer = new RecordingWriter();

        await ResolverOver(reader, writer).RegionAsync(SiteId, AtWillowBend(), NoLimit, CancellationToken.None);

        reader.Asked.Should().ContainSingle();
        writer.Facts.Should().BeEmpty();
    }

    private static async Task<MissingDivision> MissingAsync(SiteCoverage coverage, ScriptedReader reader, RecordingWriter? writer = null) =>
        (await ResolverOver(reader, writer ?? new RecordingWriter()).RegionAsync(SiteId, coverage, NoLimit, CancellationToken.None)).Missing!;

    [Fact]
    public async Task ALookupThatWasRefusedLeavesTheDivisionUnsettledWithWhatItWasAnswered()
    {
        (await MissingAsync(AtWillowBend(), new ScriptedReader(null)))
            .Should().Be(new MissingDivision("AreaNameAtPosition was answered 502.", IsSettled: false));
        (await MissingAsync(AtWillowBend(), new ScriptedReader(InPortugal, searchAnswers: [null])))
            .Should().Be(new MissingDivision("HazardDivisionSearch was answered 502.", IsSettled: false));
    }

    [Fact]
    public async Task AnAnswerThatCannotBeReadLeavesTheDivisionUnsettled()
    {
        (await MissingAsync(AtWillowBend(), new ScriptedReader("<html>maintenance</html>"))).IsSettled.Should().BeFalse();
        (await MissingAsync(AtWillowBend(), new ScriptedReader(InPortugal, "<html>maintenance</html>"))).IsSettled.Should().BeFalse();
    }

    [Fact]
    public async Task ASearchAnsweredWithoutAMatchIsSettledAndNamesWhatWasSearched()
    {
        (await MissingAsync(AtWillowBend(), new ScriptedReader(InPortugal, NoDivisionOfThatName)))
            .Should().Be(new MissingDivision("HazardDivisionSearch holds no single division in Portugal named Santarem.", IsSettled: true));
    }

    [Fact]
    public async Task ASearchWithoutAMatchIsUnsettledWhereTheLocalNamesCouldNotBeAsked()
    {
        var coverage = CoverageOf(LookupWithLocalNames, ("latitude", "39.5012"), ("longitude", "-8.4137"));

        (await MissingAsync(coverage, new ScriptedReader(InPortugal, NoDivisionOfThatName)))
            .Should().Be(new MissingDivision("LocalAreaNameAtPosition was answered 502.", IsSettled: false));
    }

    [Fact]
    public async Task ASearchWithoutAMatchIsUnsettledWhereTheSiteCouldNotBeRelatedToItsPlace()
    {
        var missing = await MissingAsync(
            AtWillowBendAmong(Portugal("185")), new ScriptedReader(InPortugalWithItsCode, NoDivisionOfThatName),
            new RecordingWriter { RefusesRelating = true });

        missing.Should().Be(new MissingDivision("The site could not be related to Portugal.", IsSettled: false));
    }

    [Fact]
    public async Task ADivisionWhoseCodeCouldNotBeWrittenIsUnsettled()
    {
        var missing = await MissingAsync(
            AtWillowBend(), new ScriptedReader(InPortugal, DivisionsNamedSantarem), new RecordingWriter { RefusedProperty = CodeProperty });

        missing.IsSettled.Should().BeFalse();
        missing.Reason.Should().Contain("Portugal / Santarem / Santarem");
    }

    [Fact]
    public async Task NoDivisionIsMissingWhereTheModelSuppliesOneOrOneWasFound()
    {
        (await MissingAsync(CoverageOf(Lookup, (CodeProperty, "2409")), new ScriptedReader(InPortugal))).Should().BeNull();
        (await MissingAsync(AtWillowBend(), new ScriptedReader(InPortugal, DivisionsNamedSantarem))).Should().BeNull();
    }

    [Fact]
    public async Task AModelDeclaringNoLookupIsAddressedWithWhateverItsPlacesCarry()
    {
        var reader = new ScriptedReader(InPortugal, DivisionsNamedSantarem);

        var addressed = await ResolverOver(reader, new RecordingWriter())
            .RegionAsync(SiteId, AtWillowBendWithNoLookupDeclared(), NoLimit, CancellationToken.None);

        reader.Asked.Should().BeEmpty();
        DivisionAddressing(addressed).Should().BeEmpty();
    }

    // Addressed anyway, the gradings would resolve and be stamped against a division the model never
    // recorded, and nothing would ever resolve one again.
    [Fact]
    public async Task ACodeTheModelRefusedAddressesNothing()
    {
        var writer = new RecordingWriter { RefusedProperty = CodeProperty };

        var addressed = await ResolverOver(new ScriptedReader(InPortugal, DivisionsNamedSantarem), writer)
            .RegionAsync(SiteId, AtWillowBend(), NoLimit, CancellationToken.None);

        writer.Facts.Should().BeEmpty();
        DivisionAddressing(addressed).Should().BeEmpty();
    }

    // The code is what addresses a grading, so a name that would not go leaves the gradings resolvable
    // rather than holding the whole site back for a label.
    [Fact]
    public async Task ANameTheModelRefusedStillLeavesTheGradingsAddressed()
    {
        var writer = new RecordingWriter { RefusedProperty = NameProperty };

        var addressed = await ResolverOver(new ScriptedReader(InPortugal, DivisionsNamedSantarem), writer)
            .RegionAsync(SiteId, AtWillowBend(), NoLimit, CancellationToken.None);

        writer.Facts.Should().Contain((SiteId, CodeProperty, "24889"));
        DivisionAddressing(addressed).Should().Be("24889");
    }
}
