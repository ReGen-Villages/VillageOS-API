using System.Text.Json;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.Service.Watershed.LandCover;
using vos.Service.Watershed.Terrain;

namespace vos.Service.Watershed.Services;

public sealed record GroundReading(
    SnapshotThing Study, SnapshotThing? Site, IReadOnlyList<Position>? Border, SnapshotThing? HeightsSource,
    IReadOnlyList<SlopeClassBand> SlopeClasses, IReadOnlyList<AspectSector> Aspects, IReadOnlyDictionary<Guid, Guid> ShareAssessing,
    IReadOnlyList<SnapshotThing> LayerFeatures, string? LandCoverTileAddress, IReadOnlyList<LandCoverClassCode> LandCoverClasses,
    RunoffInputs? RunoffInputs, double? HollowLeastDepthMetres)
{
    public const string BoundaryProperty = "boundary";
    private const string TileAddressProperty = "tileAddress";
    private const string WorldCoverCodeProperty = "worldCoverCode";

    private static readonly Role[] Roles =
    [
        LandIntakeRoles.StudiedSite, LandIntakeRoles.Assesses, LandIntakeRoles.Parcel, LandIntakeRoles.SlopeClassShare,
        LandIntakeRoles.AspectShare, LandIntakeRoles.BorderElevation, LandIntakeRoles.SiteLayerFeature,
        LandIntakeRoles.LandCoverShare, LandIntakeRoles.LandCoverRaster, PlatformRoles.Holding, LandIntakeRoles.SiteStudy,
    ];

    // The bindings are followed last, so the walk along `has` does not spread from the kinds the roles bind.
    public static SubscriptionSelector Selector(Guid study) => new()
    {
        Ids = [study, .. RoleBindings.Identifiers(Roles)],
        Names = [RoleBindings.BindsPredicateName, PlatformPredicates.Is],
        Traverse =
        [
            new TraverseRule { PredicateRole = LandIntakeRoles.StudiedSite.Id, Direction = "outgoing", Depth = 1 },
            new TraverseRule { PredicateRole = PlatformRoles.Holding.Id, Direction = "outgoing", Depth = 1 },
            new TraverseRule { PredicateRole = LandIntakeRoles.Assesses.Id, Direction = "outgoing", Depth = 1 },
            RoleBindings.FollowBindings,
        ],
    };

    public static GroundReading Read(SnapshotDocument snapshot, Guid studyId)
    {
        var things = snapshot.Things.DistinctBy(thing => thing.Id).ToDictionary(thing => thing.Id);
        if (!things.TryGetValue(studyId, out var study))
            throw new NodeFailedException($"The model holds no SiteStudy {studyId}, so there is no ground to work out.");

        Guid? Only(Role role) => snapshot.Bound(role) is [var bound] ? bound.Id : null;
        Guid? Named(string name) => snapshot.Things.FirstOrDefault(thing => thing.Name == name)?.Id;
        IEnumerable<Guid> Along(Guid subject, Guid? predicate) => snapshot.Relationships
            .Where(edge => edge.SubjectId == subject && edge.PredicateId == predicate).Select(edge => edge.TargetId);
        bool IsA(Guid thing, Guid? kind) => kind is not null && Along(thing, Named(PlatformPredicates.Is)).Contains(kind.Value);

        var studyKinds = Along(studyId, Named(PlatformPredicates.Is)).Select(id => things.GetValueOrDefault(id)).OfType<SnapshotThing>().ToList();
        // A submitted study states none of its inputs: it takes them from its SiteStudy kind until a planner corrects one on the study.
        double? Input(string name) =>
            study.StatedNumber(name) ?? studyKinds.Select(kind => kind.StatedNumber(name)).FirstOrDefault(value => value is not null);

        var runoffInputs = RunoffInputsOf(Input);
        var hollowLeastDepth = Input("hollowLeastDepthMetres");

        var site = Along(studyId, Only(LandIntakeRoles.StudiedSite)).Select(id => things.GetValueOrDefault(id)).FirstOrDefault(thing => thing is not null);
        if (site is null) return new GroundReading(study, null, null, null, [], [], new Dictionary<Guid, Guid>(), [], null, [], runoffInputs, hollowLeastDepth);

        var held = Along(site.Id, Only(PlatformRoles.Holding)).ToArray();
        var parcel = held.FirstOrDefault(thing => IsA(thing, Only(LandIntakeRoles.Parcel)));
        var border = things.GetValueOrDefault(parcel) is { } parcelThing ? BorderOf(parcelThing) : null;
        var source = snapshot.Bound(LandIntakeRoles.BorderElevation).OrderBy(thing => thing.Name, StringComparer.Ordinal).FirstOrDefault();
        var tileAddress = snapshot.Bound(LandIntakeRoles.LandCoverRaster).OrderBy(thing => thing.Name, StringComparer.Ordinal)
            .Select(thing => thing.StatedText(TileAddressProperty)).FirstOrDefault(address => address is not null);

        var shareAssessing = new Dictionary<Guid, Guid>();
        var slopeClasses = new List<SlopeClassBand>();
        var aspects = new List<AspectSector>();
        var landCoverClasses = new List<LandCoverClassCode>();
        foreach (var share in held)
        {
            if (Along(share, Only(LandIntakeRoles.Assesses)).Select(id => things.GetValueOrDefault(id)).FirstOrDefault(term => term is not null) is not { } term)
                continue;
            if (IsA(share, Only(LandIntakeRoles.SlopeClassShare)))
            {
                slopeClasses.Add(new SlopeClassBand(term.Id, term.StatedNumber("atLeastPercent"), term.StatedNumber("belowPercent")));
                shareAssessing[term.Id] = share;
            }
            else if (IsA(share, Only(LandIntakeRoles.AspectShare)))
            {
                aspects.Add(new AspectSector(term.Id, term.StatedNumber("centreDegrees")));
                shareAssessing[term.Id] = share;
            }
            else if (IsA(share, Only(LandIntakeRoles.LandCoverShare)) && term.StatedNumber(WorldCoverCodeProperty) is { } code)
            {
                landCoverClasses.Add(new LandCoverClassCode(term.Id, (int)code));
                shareAssessing[term.Id] = share;
            }
        }

        var layerFeatures = held.Where(thing => IsA(thing, Only(LandIntakeRoles.SiteLayerFeature)))
            .Select(id => things.GetValueOrDefault(id)).OfType<SnapshotThing>().ToList();

        return new GroundReading(study, site, border, source, slopeClasses, aspects, shareAssessing, layerFeatures, tileAddress, landCoverClasses, runoffInputs, hollowLeastDepth);
    }

    private static RunoffInputs? RunoffInputsOf(Func<string, double?> input) =>
        input("openGroundRunoffCoefficient") is { } open
        && input("roofAndPavingRunoffCoefficient") is { } roofAndPaving
        && input("plantedGroundRunoffCoefficient") is { } planted
        && input("imperviousShareOfBuiltGround") is { } impervious
        && input("sheetFlowManningRoughness") is { } sheetRoughness
        && input("channelManningRoughness") is { } channelRoughness
        && input("shortestTimeOfConcentrationMinutes") is { } shortest
        && input("sheetFlowLengthMetres") is { } sheetLength
        && input("smallestOverlandSlope") is { } overlandSlope
        && input("smallestChannelSlope") is { } channelSlope
            ? new RunoffInputs(open, roofAndPaving, planted, impervious, sheetRoughness, channelRoughness, shortest, sheetLength, overlandSlope, channelSlope)
            : null;

    private static IReadOnlyList<Position>? BorderOf(SnapshotThing parcel)
    {
        if (parcel.StatedValue(BoundaryProperty) is not { } stated) return null;
        try
        {
            var polygon = stated.Value.ValueKind == JsonValueKind.String ? JsonDocument.Parse(stated.Value.GetString()!).RootElement : stated.Value;
            if (!polygon.TryGetProperty("type", out var type) || type.GetString() != "Polygon"
                || !polygon.TryGetProperty("coordinates", out var rings) || rings.ValueKind != JsonValueKind.Array || rings.GetArrayLength() == 0)
                return null;
            var corners = rings[0].EnumerateArray().Select(position => new Position(position[1].GetDouble(), position[0].GetDouble())).ToList();
            if (corners.Count > 1 && corners[0] == corners[^1]) corners.RemoveAt(corners.Count - 1);
            return corners.Count >= 3 ? corners : null;
        }
        catch (Exception unreadable) when (unreadable is JsonException or InvalidOperationException or IndexOutOfRangeException)
        {
            return null;
        }
    }
}
