using vos.Service.Phyllotaxis.Placement;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;

namespace vos.Service.Phyllotaxis.Services;

// Works out the places on the ground of the SiteStudy on its `subject` input, draws its village there, and says why something has no place.
public sealed class PhyllotaxisNode(
    IHttpClientFactory httpClientFactory, ILogger<PhyllotaxisNode> logger, string myceliumUrl, LaunchToken? launchToken = null, string? apiKey = null)
    : StudyStepService(httpClientFactory, logger, myceliumUrl, launchToken, apiKey: apiKey)
{
    private const string ServiceName = "Phyllotaxis";
    private const string NoSubject =
        "Phyllotaxis works out the places of the SiteStudy on its 'subject' input: its identifier, or an object naming it by \"id\".";

    public override IReadOnlyList<PortDescriptor> Ports { get; } =
        [PortDescriptor.Input(SubjectPort, "object", required: true), PortDescriptor.Output(SubjectPort, "object")];

    protected override async Task<NodeResult> ExecuteNodeAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var subject = context.Input(SubjectPort);
        var studyId = StudyOf(subject) ?? throw new NodeFailedException(NoSubject);

        // Read before the study, so a request made during the run is later than the stamp and starts the step again.
        var modelNow = await ReadModelTimeAsync(cancellationToken)
            ?? throw new FailureCanBeTriedAgainException("The model's clock could not be read, so the places are worked out later.");
        var reading = PlacementReading.Of(await ReadAsync(PlacementReading.Selector(studyId), cancellationToken), studyId);
        var study = await InputsOfAsync(studyId, ServiceName, cancellationToken);
        var inputs = PlacementInputs.Read(study, reading.Reservoirs.Count);
        var figures = await InputsOfEachAsync(
            [.. reading.Elements.Select(element => element.Id)], ServiceName, cancellationToken);

        var (ground, notLookedAt) = SiteGround.Of(reading, inputs.WaterDeeperThanMetres, inputs.WatercourseSetbackMetres, Logger);
        List<Role> notKnown = [];
        if (ground is null) notKnown.Add(PhyllotaxisRoles.GroundNotKnown);
        if (inputs.Village is null) notKnown.Add(PhyllotaxisRoles.VillageSizeNotKnown);
        var places = ground is not null && inputs.Village is { } village
            ? FirstPlaces.WorkOut(ground, village, inputs, reading.Reservoirs.Count)
            : FirstPlaces.None(notKnown);

        var drawing = VillageDrawing.None();
        if (ground is not null && inputs.Village is { } size && places.VillageCore is { } core)
        {
            drawing = DrawingOf(reading, figures, study, inputs, ground, size, core, places.Reservoirs);
            if (drawing.ReservoirsAfterTheVillage is { } reservoirs) places = places.WithReservoirs(reservoirs, reading.Reservoirs.Count, ground, size, inputs);
            places = places.WithWindTurbines(ground, inputs, drawing.Layout);
        }

        await ApplyAsync(PlacesFragment.Of(reading, ground?.Frame, places, drawing, notLookedAt, modelNow), "the places", cancellationToken);
        return NodeResult.Ok(new Dictionary<string, object?> { [SubjectPort] = subject });
    }

    private static VillageDrawing DrawingOf(
        PlacementReading reading, IReadOnlyDictionary<Guid, StudyInputs> figures, StudyInputs study, PlacementInputs inputs, SiteGround ground,
        VillageSize size, PlaceOnTheGround core, IReadOnlyList<PlaceOnTheGround> reservoirPlaces)
    {
        IReadOnlyList<Point> entrances = [.. reading.Entrances.Select(entrance => ground.Frame.At(entrance.At)).Select(point => new Point(point.X, point.Y))];
        if (VillageRequest.Of(reading, figures, study, inputs.Drawing.Parks, entrances) is not { } request)
            return VillageDrawing.None(PhyllotaxisRoles.VillageSizeNotKnown);
        if (request.AsksForNothing) return VillageDrawing.None();

        var downwind = inputs.WindFromDegrees is { } windFrom
            ? WastePlant.Downwind(
                core.Centre, size.BuiltRadiusMetres, size.BuiltWithGreenhousesRadiusMetres, inputs.WastePlantFromHomesMetres, windFrom, inputs.WastePlant)
            : (Point?)null;
        var facilities = FacilityRequest.Of(reading, figures, study, inputs.Facilities, downwind);

        // Only the places the study's own reservoirs stand on. The others are shown to choose from.
        IReadOnlyList<KeepClear> reservoirs =
        [
            .. reservoirPlaces.Take(reading.Reservoirs.Count)
                .Select(place => new KeepClear(place.Centre, size.ReservoirRadiusMetres + inputs.Reservoir.ClearOfVillageMetres)),
        ];
        var studyId = reading.Model.Study.Id;
        if (reading.NearestAmong(studyId, PhyllotaxisRoles.HasPlacingOrder, PhyllotaxisRoles.PlacingOrders) == PhyllotaxisRoles.VillageFirst)
        {
            reservoirs = [];
            var wanted = new ReservoirsWanted(core.Centre, size.BuiltRadiusMetres, size.ReservoirRadiusMetres, reading.Reservoirs.Count, inputs.Reservoir);
            facilities = facilities with { Wanted = facilities.Wanted with { ReservoirsAfterTheVillage = wanted } };
        }

        var firstBesideTheVillage = reading.NearestAmong(
            studyId, PhyllotaxisRoles.HasPlacingOrderBesideTheVillage, PhyllotaxisRoles.PlacingOrdersBesideTheVillage);
        facilities = facilities with { Wanted = facilities.Wanted with { PlantsBeforeParks = firstBesideTheVillage == PhyllotaxisRoles.PlantsFirst } };

        var chosen = reading.NearestAmong(studyId, PhyllotaxisRoles.HasStreetLayout, PhyllotaxisRoles.StreetLayouts);
        var streetLayout = chosen == PhyllotaxisRoles.OrganicStreets ? StreetLayout.Organic
            : chosen == PhyllotaxisRoles.AlongTheSiteBorder ? StreetLayout.AlongTheSiteBorder
            : StreetLayout.GridOfBlocks;
        return VillageDrawing.Of(ground, reservoirs, core, size.BuiltRadiusMetres, request, facilities, streetLayout, inputs.WindFromDegrees, inputs.Drawing);
    }
}
