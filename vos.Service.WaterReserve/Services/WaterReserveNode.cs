using System.Text.Json;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.WaterReserve.Services;

// Two steps, chosen by the `step` the service holds in callParameters. `reserve` takes the population, the litres a
// resident uses a day and the stored volume on wired ports; a site study works those figures out for itself. `fill`
// works out on a site study how long rain, with and without imported water, needs to fill its reservoirs.
public sealed class WaterReserveNode : StudyStepService
{
    public const string StepSetting = "step";
    public const string Reserve = "reserve";
    public const string Fill = "fill";

    private const string ServiceName = "WaterReserve";
    private const string NoSubject =
        "WaterReserve's fill step works out the SiteStudy on its 'subject' input: its identifier, or an object naming it by \"id\".";

    private static readonly IReadOnlyDictionary<string, IReadOnlyList<PortDescriptor>> PortsByStep = new Dictionary<string, IReadOnlyList<PortDescriptor>>
    {
        [Reserve] =
        [
            PortDescriptor.Input("population", "number", required: true),
            PortDescriptor.Input("domesticWaterLitresPerResidentPerDay", "number", required: true),
            PortDescriptor.Input("storageCapacityM3", "number", required: true),
            PortDescriptor.Output("emergencyReserveM3", "number"),
            PortDescriptor.Output("domesticConsumptionM3PerYear", "number"),
            PortDescriptor.Output("percentOfAnnualConsumption", "number"),
            PortDescriptor.Output("daysOfSupply", "number"),
        ],
        [Fill] = [PortDescriptor.Input(SubjectPort, "object", required: true), PortDescriptor.Output(SubjectPort, "object")],
    };

    public WaterReserveNode(IHttpClientFactory httpClientFactory, ILogger<WaterReserveNode> logger,
        string myceliumUrl, LaunchToken? launchToken = null, string? apiKey = null)
        : base(httpClientFactory, logger, myceliumUrl, launchToken, apiKey: apiKey)
    {
    }

    // A box naming no step is a reserve box.
    public override IReadOnlyList<PortDescriptor> Ports => PortsByStep[Reserve];

    public override IReadOnlyList<PortDescriptor>? PortsOfStep(string step) => PortsByStep.GetValueOrDefault(step);

    protected override Task<NodeResult> ExecuteNodeAsync(NodeContext context, CancellationToken cancellationToken) =>
        (context.Param(StepSetting) is { ValueKind: JsonValueKind.String } step ? step.GetString() : null) switch
        {
            null or Reserve => Task.FromResult(WorkOutTheReserve(context)),
            Fill => WorkOutTheFillAsync(context, cancellationToken),
            var named => throw new NodeFailedException(
                $"A WaterReserve box names its step in the '{StepSetting}' setting, one of: {string.Join(", ", PortsByStep.Keys)}; '{named}' is not one."),
        };

    private static NodeResult WorkOutTheReserve(NodeContext context)
    {
        var result = WaterReserveCalculator.Compute(new WaterReserveInputs(
            Number(context, "population"),
            CubicMetresAYear(Number(context, "domesticWaterLitresPerResidentPerDay")),
            Number(context, "storageCapacityM3")));

        return NodeResult.Ok(
            ("emergencyReserveM3", (object?)result.EmergencyReserveM3),
            ("domesticConsumptionM3PerYear", result.DomesticConsumptionM3PerYear),
            ("percentOfAnnualConsumption", result.PercentOfAnnualConsumption),
            ("daysOfSupply", result.DaysOfSupply));
    }

    private async Task<NodeResult> WorkOutTheFillAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var subject = context.Input(SubjectPort);
        var studyId = StudyOf(subject) ?? throw new NodeFailedException(NoSubject);

        // Read before the study, so a change made during the run is later than the stamp and starts the step again.
        var modelNow = await ReadModelTimeAsync(cancellationToken)
            ?? throw new FailureCanBeTriedAgainException("The model's clock could not be read, so the reservoir fill is worked out later.");
        var snapshot = await ReadAsync(Selector(studyId), cancellationToken);
        var study = snapshot.Things.FirstOrDefault(thing => thing.Id == studyId)
            ?? throw new NodeFailedException($"The model holds no study {studyId}, so there is no reservoir fill to work out.");

        var inputs = await InputsOfAsync(studyId, ServiceName, cancellationToken);
        var rain = SiteOf(snapshot, studyId) is { } siteId ? await RainOfAsync(siteId, inputs, cancellationToken) : null;

        await WriteAsync(study, modelNow, ReservoirFillFigures.Of(rain, inputs), cancellationToken);
        return NodeResult.Ok(new Dictionary<string, object?> { [SubjectPort] = subject });
    }

    private async Task<RainRecord?> RainOfAsync(Guid siteId, StudyInputs study, CancellationToken cancellationToken)
    {
        var site = await InputsOfAsync(siteId, ServiceName, cancellationToken);
        if (site.WaitingFor([ReservoirFillNames.UtcOffset]).Count > 0 || study.WaitingFor([ReservoirFillNames.RainRecordYearsRequested]).Count > 0)
            return null;

        return RainRecord.Over(
            await SeriesAsync(siteId, ReservoirFillNames.DailyRain, cancellationToken),
            TimeSpan.FromSeconds(site.Number(ReservoirFillNames.UtcOffset)),
            (int)study.Number(ReservoirFillNames.RainRecordYearsRequested));
    }

    private Task WriteAsync(
        SnapshotThing study, ModelTimeReading modelNow, IReadOnlyDictionary<string, double?> figures, CancellationToken cancellationToken)
    {
        var properties = new Dictionary<string, object>
        {
            [ReservoirFillNames.Stamp] = new { typeInfo = "vos.DateTime", value = modelNow.Now.UtcDateTime },
        };
        foreach (var (name, figure) in figures)
            properties[name] = ReservoirFillNames.WholeNumbers.Contains(name)
                ? new { typeInfo = "vos.LongInteger", value = (long?)figure }
                : new { typeInfo = "vos.Double", value = figure };

        return ApplyAsync(
            new
            {
                Name = $"{study.Name} reservoir fill worked out",
                Things = new[] { new { study.Id, Name = study.Name ?? study.Id.ToString(), Properties = properties } },
            },
            "the reservoir fill", cancellationToken);
    }

    public static SubscriptionSelector Selector(Guid studyId) => new()
    {
        Ids = [studyId, LandIntakeRoles.StudiedSite.Id],
        Names = [RoleBindings.BindsPredicateName],
        Traverse = [RoleBindings.FollowBindings],
        IncludeRelationships = true,
    };

    private static double CubicMetresAYear(double litresADay) => litresADay * 365 / 1000;

    // Matched on the value kind rather than read straight through: a port wired to a withheld derived property
    // arrives present-but-null, and GetDouble() answers that with .NET's own message, which names no port.
    private static double Number(NodeContext context, string port) =>
        context.Input(port) is { ValueKind: JsonValueKind.Number } value
            ? value.GetDouble()
            : throw new InvalidOperationException($"WaterReserve node requires a numeric '{port}' input.");
}
