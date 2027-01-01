using vos.Service.Shared;
using vos.Service.Shared.DagNode;

namespace vos.Service.Ecotone.Services;

// Checks the drawn village of the SiteStudy on its `subject` input: fire engines, fire water, the sewer, the sensors, the sky and the wildfire ring.
public sealed class EcotoneNode(
    IHttpClientFactory httpClientFactory, ILogger<EcotoneNode> logger, string myceliumUrl, LaunchToken? launchToken = null, string? apiKey = null)
    : StudyStepService(httpClientFactory, logger, myceliumUrl, launchToken, apiKey: apiKey)
{
    private const string ServiceName = "Ecotone";
    private const string NoSubject = "Ecotone checks the village of the SiteStudy on its 'subject' input: its identifier, or an object naming it by \"id\".";

    public override IReadOnlyList<PortDescriptor> Ports { get; } =
        [PortDescriptor.Input(SubjectPort, "object", required: true), PortDescriptor.Output(SubjectPort, "object")];

    protected override async Task<NodeResult> ExecuteNodeAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var subject = context.Input(SubjectPort);
        var studyId = StudyOf(subject) ?? throw new NodeFailedException(NoSubject);

        // Read before the study, so a village drawn during the run is later than the stamp and starts the step again.
        var modelNow = await ReadModelTimeAsync(cancellationToken)
            ?? throw new FailureCanBeTriedAgainException("The model's clock could not be read, so the village is checked later.");
        var snapshot = await ReadAsync(InfrastructureReading.Selector(studyId), cancellationToken);
        var study = await InputsOfAsync(studyId, ServiceName, cancellationToken);
        var village = InfrastructureReading.Of(snapshot, studyId, study);
        var figures = await InputsOfEachAsync(village.ElementsRead, ServiceName, cancellationToken);

        var results = InfrastructureChecks.WorkOut(village, study, figures);
        await ApplyAsync(InfrastructureFragment.Of(village, results, modelNow), "the checks of the village", cancellationToken);
        return NodeResult.Ok(new Dictionary<string, object?> { [SubjectPort] = subject });
    }
}
