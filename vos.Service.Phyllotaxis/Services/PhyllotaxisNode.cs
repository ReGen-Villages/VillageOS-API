using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;

namespace vos.Service.Phyllotaxis.Services;

// Works out the first places on the ground of the SiteStudy on its `subject` input, and why something has none.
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
        var inputs = PlacementInputs.Read(await InputsOfAsync(studyId, ServiceName, cancellationToken), reading.Reservoirs.Count);

        var (ground, stormWaterNotLookedAt) = SiteGround.Of(reading, inputs.WaterDeeperThanMetres, inputs.WatercourseSetbackMetres, Logger);
        List<Role> notKnown = [];
        if (ground is null) notKnown.Add(PhyllotaxisRoles.GroundNotKnown);
        if (inputs.Village is null) notKnown.Add(PhyllotaxisRoles.VillageSizeNotKnown);
        var places = ground is not null && inputs.Village is { } village
            ? FirstPlaces.WorkOut(ground, village, inputs, reading.Reservoirs.Count)
            : FirstPlaces.None(notKnown);

        await ApplyAsync(PlacesFragment.Of(reading, ground?.Frame, places, stormWaterNotLookedAt, modelNow), "the places", cancellationToken);
        return NodeResult.Ok(new Dictionary<string, object?> { [SubjectPort] = subject });
    }
}
