using vos.Service.Intake.Helpers;
using vos.Service.Intake.Models;
using vos.Service.Shared.Geometry;

namespace vos.Service.Intake.Tests;

// The worked example from docs/LAND_INTAKE.md §7 — a fictional 24-hectare site in Portugal
// for 320 residents. The platform's own fixture applies the same figures, so the two can be read against
// each other.
public static class WillowBend
{
    // What a wizard generates: an identifier nobody else could arrive at, which is what keeps one
    // submission from landing on the Things another submission minted.
    public const string SubmissionId = "9f1c74d6-0b8e-4a52-bd31-6c7e5a92f048";

    public static readonly Guid StudiesPredicateId = new("11111111-1111-1111-1111-111111111111");
    public static readonly Guid HasPredicateId = new("22222222-2222-2222-2222-222222222222");
    public static readonly Guid IsPredicateId = new("33333333-3333-3333-3333-333333333333");
    public static readonly Guid ProposesPredicateId = new("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");
    public static readonly Guid ServedAfterPredicateId = new("0c0c0c0c-0c0c-0c0c-0c0c-0c0c0c0c0c0c");

    public static ResolvedPredicates KnownPredicates => new(
        new PredicateIdentity("studies", StudiesPredicateId, Minted: false),
        new PredicateIdentity("has", HasPredicateId, Minted: false),
        new PredicateIdentity("is", IsPredicateId, Minted: false),
        new PredicateIdentity("proposes", ProposesPredicateId, Minted: false),
        new PredicateIdentity("servedAfter", ServedAfterPredicateId, Minted: false));

    // A moment to stamp an arrival with. Fixed, because a test that read the real clock could
    // only assert that the value was close to it.
    public static readonly DateTime ArrivedAt = new(2026, 8, 22, 9, 30, 0, DateTimeKind.Utc);

    // The archetypes a model seeded from the shared analysis template and the land-intake
    // template holds. A submission points its Things at these rather than declaring their properties
    // again.
    public static readonly Guid SiteArchetypeId = new("44444444-4444-4444-4444-444444444444");
    public static readonly Guid SiteStudyArchetypeId = new("55555555-5555-5555-5555-555555555555");
    public static readonly Guid ParcelArchetypeId = new("66666666-6666-6666-6666-666666666666");
    public static readonly Guid ProjectArchetypeId = new("77777777-7777-7777-7777-777777777777");
    public static readonly Guid ContactArchetypeId = new("88888888-8888-8888-8888-888888888888");
    public static readonly Guid ProgrammeAllocationArchetypeId = new("99999999-9999-9999-9999-999999999999");
    public static readonly Guid HazardAssessmentArchetypeId = new("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    public static readonly Guid SubmittedSourceArchetypeId = new("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    public static readonly Guid SubmissionArchetypeId = new("ffffffff-ffff-ffff-ffff-ffffffffffff");
    public static readonly Guid SoilHorizonArchetypeId = new("50505050-5050-5050-5050-505050505050");

    public static readonly string[] SoilDepthNames = ["From0To5Centimetres", "From5To15Centimetres", "From15To30Centimetres"];
    public static readonly Guid LandCoverShareArchetypeId = new("60606060-6060-6060-6060-606060606060");

    public static readonly string[] LandCoverClassNames = ["TreeCover", "Cropland", "BuiltUp"];

    public static readonly Guid SlopeClassShareArchetypeId = new("70707070-7070-7070-7070-707070707070");

    public static readonly string[] SlopeClassNames = ["Under2Percent", "Flat"];

    public static readonly Guid AspectShareArchetypeId = new("80808080-8080-8080-8080-808080808080");

    public static readonly string[] AspectNames = ["NorthFacing", "Flat"];

    public static ResolvedArchetypes KnownArchetypes =>
        new(new("Site", SiteArchetypeId), new("Parcel", ParcelArchetypeId), new("Project", ProjectArchetypeId),
            new("Contact", ContactArchetypeId), new("ProgrammeAllocation", ProgrammeAllocationArchetypeId),
            new("HazardAssessment", HazardAssessmentArchetypeId), new("SubmittedSource", SubmittedSourceArchetypeId),
            new("Submission", SubmissionArchetypeId));

    public static readonly Guid CategorizedAsPredicateId = new("cccccccc-cccc-cccc-cccc-cccccccccccc");
    public static readonly Guid ObtainedByPredicateId = new("dddddddd-dddd-dddd-dddd-dddddddddddd");
    public static readonly Guid AssessesPredicateId = new("0a0a0a0a-0a0a-0a0a-0a0a-0a0a0a0a0a0a");
    public static readonly Guid ReportedAsPredicateId = new("0b0b0b0b-0b0b-0b0b-0b0b-0b0b0b0b0b0b");

    // The vocabularies the land-intake template declares, under the names it declares them with. A submission
    // sends each term's identifier, never its name or how it is displayed.
    public static readonly string[] AllocationCategoryNames =
    [
        "residential", "food-and-agriculture", "green-water-and-restoration", "commercial-and-retail",
        "community-education-and-health", "mobility-and-infrastructure",
    ];

    public static readonly string[] BoundarySourceNames =
        ["drawn-by-hand", "imported-from-file", "fetched-from-register", "generated-from-stated-area"];

    public static readonly string[] HazardTypeNames =
    [
        "river-flood", "landslide", "wildfire", "earthquake", "cyclone", "extreme-heat", "water-scarcity",
        "urban-flood",
    ];

    public static readonly string[] HazardLevelNames =
    [
        "high", "medium", "low", "very-low", "no-data",
    ];

    // The demands the shared analysis declares one harvest is served over, in the order it
    // serves them. A study holds one of its own under each.
    public static readonly (string Name, long ServingOrder)[] WaterDemandNames =
    [
        ("DomesticDemand", 1), ("IrrigationDemand", 2),
    ];

    // What a deployment's model says a map may draw on. The address and the credit are the
    // model's answer, which is why the ones here are invented rather than any provider's.
    public const string VectorBasemapName = "Streets";
    public const string VectorBasemapStyleUrl = "https://basemaps.example.test/styles/streets.json";
    public const string BasemapAttribution = "© the basemap provider";

    // What a source says about drawing land rather than a diagram. Invented, like the
    // address above: which elevation set a deployment shapes its ground from is the model's answer.
    public const string TerrainTileUrl = "https://elevation.example.test/{z}/{x}/{y}.png";
    public const string TerrainEncoding = "terrarium";
    public const double TerrainExaggeration = 1.4;
    public const string BuildingSourceLayer = "building";

    // The starting split each category Thing states for itself, as the shipped analysis
    // template states it: the worked example's programme, describing the whole parcel between them.
    public static readonly (string Category, double SharePercent)[] DefaultProgramme =
    [
        ("residential", 22), ("food-and-agriculture", 34), ("green-water-and-restoration", 20),
        ("commercial-and-retail", 8), ("community-education-and-health", 9),
        ("mobility-and-infrastructure", 7),
    ];

    // A parcel register and a place search as a model declares them. The reshapes are invented
    // alongside invented provider bodies, because what this service owns is applying whatever expression
    // the model declares — the shipped expressions are proven against provider-shaped bodies where they
    // ship, in the platform repository's template tests.
    public const string ParcelRegisterName = "ParcelAtPosition";
    public const string ParcelRegisterAttribution = "© the land register";
    public const string ParcelRegisterTransform = "{\"boundary\": ring}";
    public const string PlaceSearchName = "PlaceSearchLookup";
    public const string PlaceSearchAttribution = "© the gazetteer";
    public const string PlaceSearchTransform = "{\"places\": found}";

    // Inside the fixture register's bounds — a field outside Paris — where the Willow Bend
    // site itself is not, which is what the outside-the-bounds test reads on.
    public const double CoveredLatitude = 48.80;
    public const double CoveredLongitude = 2.30;

    public static readonly Guid IsInPredicateId = StableIdentity.Derive("isIn", "predicate");
    public static readonly Guid RootPlaceId = StableIdentity.Derive("Earth", "place");

    public static DeclaredVocabulary KnownVocabulary => new(
        Declared(CategorizedAsPredicateId, "categorizedAs", AllocationCategoryNames),
        Declared(ObtainedByPredicateId, "obtainedBy", BoundarySourceNames),
        Declared(AssessesPredicateId, "assesses", HazardTypeNames),
        Declared(ReportedAsPredicateId, "reportedAs", HazardLevelNames),
        new DeclaredPlace(new DeclaredTerm("isIn", IsInPredicateId), new DeclaredTerm("Earth", RootPlaceId)),
        [.. WaterDemandNames.Select(demand =>
            new DeclaredDemand(demand.Name, TermId(demand.Name), demand.ServingOrder))],
        new DeclaredTerm("SiteStudy", SiteStudyArchetypeId),
        MeasuredOnTheMeanSphere);

    public static readonly Guid AreaMeasuredWithPredicateId = StableIdentity.Derive("areaMeasuredWith", "predicate");

    public static AreaMethodChoice MeasuredOnTheMeanSphere => new(
        new AreaMethodThing("Mean sphere", TermId("Mean sphere")), AreaMethod.MeanSphere, "meanSphereAreaMethod",
        new AreaMethodThing("areaMeasuredWith", AreaMeasuredWithPredicateId),
        [new AreaMethodThing("WGS84 ellipsoid", TermId("WGS84 ellipsoid"))]);

    public static AreaMethodChoice MeasuredOnTheEllipsoid => new(
        new AreaMethodThing("WGS84 ellipsoid", TermId("WGS84 ellipsoid")), AreaMethod.Wgs84Ellipsoid, "wgs84EllipsoidAreaMethod",
        new AreaMethodThing("areaMeasuredWith", AreaMeasuredWithPredicateId),
        [new AreaMethodThing("Mean sphere", TermId("Mean sphere"))]);

    public static Guid TermId(string name) => StableIdentity.Derive(name, "term");

    public static string Word(string name) => TermId(name).ToString();

    private static DeclaredTerms Declared(Guid predicateId, string predicateName, IEnumerable<string> terms) =>
        new(new DeclaredTerm(predicateName, predicateId),
            [.. terms.Select(name => new DeclaredTerm(name, TermId(name)))]);

    public static Submission Submission() => new()
    {
        SubmissionId = SubmissionId,
        Project = new SubmittedProject
        {
            Name = "Willow Bend Regeneration",
            Country = "Portugal",
            NearestCity = "Santarém",
            ExistingDataNotes = "Rainfall figures held from a 2024 survey; no solar measurements.",
        },
        Contact = new SubmittedContact
        {
            Name = "Ana Ferreira",
            RelationshipToProject = "landowner",
            EmailAddress = "ana.ferreira@example.pt",
            PhoneNumber = "+351 200 000 000",
        },
        Site = new SubmittedSite
        {
            Name = "Willow Bend",
            Latitude = 39.5012,
            Longitude = -8.4137,
            StatedAreaHectares = 24.0,
            Population = 320,
            HouseholdSize = 2.4,
        },
        // The programme from LAND_INTAKE.md §8, each category sent as the identifier the model declares it
        // under. The shares add to 100 there, but nothing in the producer requires it — they are normalised
        // across the chosen categories further down the analysis.
        Allocations =
        [
            new SubmittedAllocation { Category = Word("residential"), SharePercent = 22 },
            new SubmittedAllocation { Category = Word("food-and-agriculture"), SharePercent = 34 },
            new SubmittedAllocation { Category = Word("green-water-and-restoration"), SharePercent = 20 },
            new SubmittedAllocation { Category = Word("commercial-and-retail"), SharePercent = 8 },
            new SubmittedAllocation { Category = Word("community-education-and-health"), SharePercent = 9 },
            new SubmittedAllocation { Category = Word("mobility-and-infrastructure"), SharePercent = 7 },
        ],
        // Two hazards read off one portal, so the source is one Thing both hang off. LAND_INTAKE.md §8
        // calls a level without a source a recollection rather than an assessment, so neither is here.
        Hazards =
        [
            new SubmittedHazard
            {
                HazardType = Word("river-flood"),
                Source = new SubmittedDataSource
                {
                    Name = "National flood portal",
                    CoverageDescription = "Mainland river catchments, updated yearly.",
                },
            },
            new SubmittedHazard
            {
                HazardType = Word("wildfire"),
                Source = new SubmittedDataSource { Name = "National flood portal" },
            },
        ],
        Parcel = new SubmittedParcel
        {
            BoundarySource = Word("drawn-by-hand"),
            // A boundary that encloses 23.4 hectares against the 24.0 the planner stated — the disagreement
            // the document's worked example turns on.
            Boundary =
            [
                new BoundaryPoint { Latitude = 39.4990248, Longitude = -8.4165190 },
                new BoundaryPoint { Latitude = 39.4990248, Longitude = -8.4108810 },
                new BoundaryPoint { Latitude = 39.5033752, Longitude = -8.4108810 },
                new BoundaryPoint { Latitude = 39.5033752, Longitude = -8.4165190 },
            ],
        },
    };
}
