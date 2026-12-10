using FluentAssertions;
using vos.Service.Forage.Helpers;
using vos.Service.Shared.Roles;
using Xunit;

namespace vos.Service.Forage.Tests.Helpers;

// What a run reads out of the model before it can work a site's administrative division out: the two
// registrations to call, what the search's address calls the name it takes, and the properties to write
// what it settled on into.
//
// Every one of them is read rather than named here, and half a declaration is no declaration: a run that
// made the first call and could not make the second would have asked a provider for nothing.
public class DivisionLookupTests
{
    private const string AreaNameAddress =
        "https://example.test/reverse?lat={latitude}&lon={longitude}&accept-language=en";

    private const string SearchAddress = "https://example.test/administrativedivision?q={areaName}";

    private static ModelBuilder WithBothLookups() => new ModelBuilder()
        .Bound(CoveringSourceResolver.AreaNameLookupRole, "AreaNameAtPosition")
        .Stating("AreaNameAtPosition", "url", AreaNameAddress)
        .Bound(CoveringSourceResolver.HazardDivisionLookupRole, "HazardDivisionSearch")
        .Stating("HazardDivisionSearch", "url", SearchAddress)
        .Stating("HazardDivisionSearch", "divisionCodeProperty", "hazardPortalDivision")
        .Stating("HazardDivisionSearch", "divisionNameProperty", "hazardPortalDivisionName");

    [Fact]
    public void BothRegistrationsAreFoundThroughTheRoleThatBindsThem()
    {
        var lookup = CoveringSourceResolver.DivisionLookupIn(WithBothLookups().Build());

        lookup!.AreaNameEndpoint.Should().Be("AreaNameAtPosition");
        lookup.SearchEndpoint.Should().Be("HazardDivisionSearch");
    }

    // Read from the address rather than declared beside it, so the name a run fills and the placeholder it
    // fills cannot disagree.
    [Fact]
    public void TheAreaNameIsTakenFromTheSearchesOwnAddress()
    {
        CoveringSourceResolver.DivisionLookupIn(WithBothLookups().Build())!
            .SearchAreaNameParameter.Should().Be("areaName");
    }

    [Fact]
    public void TheSearchNamesThePropertiesARunWritesWhatItSettledOnInto()
    {
        var lookup = CoveringSourceResolver.DivisionLookupIn(WithBothLookups().Build())!;

        lookup.CodeProperty.Should().Be("hazardPortalDivision");
        lookup.NameProperty.Should().Be("hazardPortalDivisionName");
    }

    [Theory]
    [InlineData("HazardDivisionSearch", "url")]
    [InlineData("HazardDivisionSearch", "divisionCodeProperty")]
    [InlineData("HazardDivisionSearch", "divisionNameProperty")]
    public void AModelMissingAnyHalfOfTheDeclarationOffersNoLookup(string registration, string property)
    {
        var model = WithBothLookups().Without(registration, property).Build();

        CoveringSourceResolver.DivisionLookupIn(model).Should().BeNull();
    }

    public static IEnumerable<object[]> EitherLookupRole() =>
    [
        [CoveringSourceResolver.AreaNameLookupRole],
        [CoveringSourceResolver.HazardDivisionLookupRole],
    ];

    [Theory]
    [MemberData(nameof(EitherLookupRole))]
    public void AModelBindingEitherLookupRoleToNothingOffersNoLookup(Role role)
    {
        var model = WithBothLookups().Unbound(role).Build();

        CoveringSourceResolver.DivisionLookupIn(model).Should().BeNull();
    }

    [Fact]
    public void AModelDeclaringNeitherLookupOffersNone()
    {
        CoveringSourceResolver.DivisionLookupIn(new ModelBuilder().Build()).Should().BeNull();
    }

    // One name is all a run has to fill, and a call left with an unfilled placeholder is refused before the
    // provider is contacted — so a second placeholder is a declaration this cannot honour rather than one
    // to guess at.
    [Theory]
    [InlineData("https://example.test/administrativedivision")]
    [InlineData("https://example.test/administrativedivision?q={areaName}&in={country}")]
    public void ASearchAddressTakingAnythingButOneNameOffersNoLookup(string address)
    {
        var model = WithBothLookups().Stating("HazardDivisionSearch", "url", address).Build();

        CoveringSourceResolver.DivisionLookupIn(model).Should().BeNull();
    }

    // No relationship reaches any of them: none covers a Place, so a coverage walk finds nothing to traverse to them.
    [Fact]
    public void TheSitesReadAsksForEveryLookupRoleAndWhatItBindsModelWide()
    {
        var selector = CoveringSourceResolver.SelectorFor(Guid.NewGuid());

        foreach (var role in new[]
                 {
                     CoveringSourceResolver.AreaNameLookupRole, CoveringSourceResolver.LocalAreaNameLookupRole,
                     CoveringSourceResolver.HazardDivisionLookupRole,
                 })
        {
            selector.BoundArchetypes.Should().Contain(role.Id, role.Word);
            selector.Ids.Should().Contain(role.Id, role.Word);
        }
    }

    [Fact]
    public void TheLocalAreaNameLookupIsReadWhereTheModelDeclaresOne()
    {
        var model = WithBothLookups()
            .Bound(CoveringSourceResolver.LocalAreaNameLookupRole, "LocalAreaNameAtPosition")
            .Build();

        CoveringSourceResolver.DivisionLookupIn(model)!.LocalAreaNameEndpoint.Should().Be("LocalAreaNameAtPosition");
    }

    // The English lookup and the search are a whole declaration on their own.
    [Fact]
    public void AModelDeclaringNoLocalLookupStillOffersTheLookup()
    {
        var lookup = CoveringSourceResolver.DivisionLookupIn(WithBothLookups().Build());

        lookup.Should().NotBeNull();
        lookup!.LocalAreaNameEndpoint.Should().BeNull();
    }

    // With its members: the Place a site is about to be related to is one no walk from the site reaches.
    [Fact]
    public void TheSitesReadAsksForEveryPlaceModelWide()
    {
        var selector = CoveringSourceResolver.SelectorFor(Guid.NewGuid());

        selector.BoundTypes.Should().Contain(CoveringSourceResolver.PlaceArchetypeRole.Id);
        selector.Ids.Should().Contain(CoveringSourceResolver.PlaceArchetypeRole.Id);
    }

    [Fact]
    public void TheAreaNameLookupNamesThePropertyAPlaceStatesItsCodeIn()
    {
        var model = WithBothLookups().Stating("AreaNameAtPosition", "placeCodeProperty", "iso3166Code").Build();

        CoveringSourceResolver.DivisionLookupIn(model)!.PlaceCodeProperty.Should().Be("iso3166Code");
    }

    // The search alone is a whole declaration, for a model whose Places carry no code.
    [Fact]
    public void AModelNamingNoPlaceCodePropertyStillOffersTheLookup()
    {
        var lookup = CoveringSourceResolver.DivisionLookupIn(WithBothLookups().Build());

        lookup.Should().NotBeNull();
        lookup!.PlaceCodeProperty.Should().BeNull();
    }

    private static ModelBuilder WithCodedPlaces() => WithBothLookups()
        .Stating("AreaNameAtPosition", "placeCodeProperty", "iso3166Code")
        .Archetype("Place")
        .Bound(CoveringSourceResolver.PlaceArchetypeRole, "Place")
        .Bound(CoveringSourceResolver.PlaceNestingRole, "isIn")
        .Relate("Poland", "is", "Place")
        .Relate("Mazowieckie", "is", "Place")
        .Relate("Earth", "is", "Place")
        .Relate("WillowBend", "isIn", "Earth")
        .Stating("Poland", "iso3166Code", "PL")
        .Stating("Mazowieckie", "iso3166Code", "PL-14")
        .Stating("Mazowieckie", "hazardPortalDivision", "2376");

    [Fact]
    public void EveryPlaceStatingACodeIsOfferedWithWhatItStates()
    {
        var model = WithCodedPlaces();

        var coded = CoveringSourceResolver.CodedPlacesIn(
            model.Build(), model.Id("WillowBend"), CoveringSourceResolver.DivisionLookupIn(model.Build()));

        coded!.NestingPredicateId.Should().Be(model.Id("isIn"));
        coded.Places.Select(place => (place.Name, place.Code)).Should().BeEquivalentTo(
            [("Poland", "PL"), ("Mazowieckie", "PL-14")]);
        coded.Places.Single(place => place.Name == "Mazowieckie").Values["hazardPortalDivision"].Should().Be("2376");
    }

    // Relating a site to a Place it already stands in would be refused as a second copy on every run.
    [Fact]
    public void APlaceTheSiteAlreadyStandsInIsMarkedSo()
    {
        var model = WithCodedPlaces().Relate("WillowBend", "isIn", "Poland");

        var coded = CoveringSourceResolver.CodedPlacesIn(
            model.Build(), model.Id("WillowBend"), CoveringSourceResolver.DivisionLookupIn(model.Build()));

        coded!.Places.Single(place => place.Name == "Poland").SiteIsIn.Should().BeTrue();
        coded.Places.Single(place => place.Name == "Mazowieckie").SiteIsIn.Should().BeFalse();
    }

    [Fact]
    public void AModelBindingNoPlaceArchetypeOffersNoPlaces()
    {
        var model = WithCodedPlaces().Unbound(CoveringSourceResolver.PlaceArchetypeRole);

        CoveringSourceResolver.CodedPlacesIn(
                model.Build(), model.Id("WillowBend"), CoveringSourceResolver.DivisionLookupIn(model.Build()))
            .Should().BeNull();
    }

    [Fact]
    public void AModelNamingNoCodePropertyOffersNoPlaces()
    {
        var model = WithCodedPlaces().Without("AreaNameAtPosition", "placeCodeProperty");

        CoveringSourceResolver.CodedPlacesIn(
                model.Build(), model.Id("WillowBend"), CoveringSourceResolver.DivisionLookupIn(model.Build()))
            .Should().BeNull();
    }

    // A site related through any other predicate would stand in a Place no coverage walk follows, so a model
    // binding no nesting predicate offers no Places to relate it to.
    [Fact]
    public void AModelBindingNoNestingPredicateOffersNoPlaces()
    {
        var model = WithCodedPlaces().Unbound(CoveringSourceResolver.PlaceNestingRole);

        CoveringSourceResolver.CodedPlacesIn(
                model.Build(), model.Id("WillowBend"), CoveringSourceResolver.DivisionLookupIn(model.Build()))
            .Should().BeNull();
    }

    // The address a run asks both for the site's coordinates and for whether anything already supplies a
    // division code, so a project that coded its own Place keeps a run from resolving over it.
    [Fact]
    public void APlacesDivisionCodeReachesTheSitesAddress()
    {
        var builder = new ModelBuilder()
            .Bound(CoveringSourceResolver.PlaceNestingRole, "isIn")
            .Relate("WillowBend", "isIn", "Portugal")
            .Stating("WillowBend", "latitude", "39.5")
            .Stating("Portugal", "latitude", "39.9")
            .Stating("Portugal", "hazardPortalDivision", "2409");

        var address = CoveringSourceResolver.AddressOf(builder.Build(), builder.Id("WillowBend"));

        address["hazardPortalDivision"].Should().Be("2409");
        address["latitude"].Should().Be("39.5", "the site's own value decides a name a Place also holds");
    }

    // Under, because a value the call's subject states is about that subject and this one is about the site.
    [Fact]
    public void AWorkedOutValueAddressesEveryCallWithoutBeatingASubjectsOwn()
    {
        var subject = Guid.NewGuid();
        var covering = new[]
        {
            new CoveringSource(Guid.NewGuid(), "ThinkHazard", "HazardGrading",
            [
                new SourceCall(subject, "River flood", new Dictionary<string, string>
                {
                    ["hazardPortalCode"] = "FL",
                    ["hazardPortalDivision"] = "already stated",
                }),
            ]),
        };

        var addressed = CoveringSourceResolver.AlsoAddressedWith(covering, new Dictionary<string, string>
        {
            ["hazardPortalDivision"] = "24889",
            ["hazardPortalDivisionName"] = "Portugal / Santarem / Santarem",
        });

        var values = addressed.Single().Calls.Single().Values;
        values["hazardPortalCode"].Should().Be("FL");
        values["hazardPortalDivision"].Should().Be("already stated");
        values["hazardPortalDivisionName"].Should().Be("Portugal / Santarem / Santarem");
    }
}
