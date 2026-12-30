using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.EnergyBalance.Services;

// Balances a site study's electricity hour by hour over its site's climate, sizes its panels, turbines and battery, and sizes the network of its homes.
public sealed class EnergyBalanceNode : StudyStepService
{
    private const string ServiceName = "EnergyBalance";
    private const string NoSubject =
        "EnergyBalance works out the SiteStudy on its 'subject' input: its identifier, or an object naming it by \"id\".";

    public EnergyBalanceNode(IHttpClientFactory httpClientFactory, ILogger<EnergyBalanceNode> logger,
        string myceliumUrl, LaunchToken? launchToken = null, string? apiKey = null)
        : base(httpClientFactory, logger, myceliumUrl, launchToken, apiKey: apiKey)
    {
    }

    public override IReadOnlyList<PortDescriptor> Ports { get; } =
        [PortDescriptor.Input(SubjectPort, "object", required: true), PortDescriptor.Output(SubjectPort, "object")];

    protected override async Task<NodeResult> ExecuteNodeAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var subject = context.Input(SubjectPort);
        var studyId = StudyOf(subject) ?? throw new NodeFailedException(NoSubject);

        // Read before the study, so a change made during the run is later than the stamp and starts the step again.
        var modelNow = await ReadModelTimeAsync(cancellationToken)
            ?? throw new FailureCanBeTriedAgainException("The model's clock could not be read, so the energy balance is worked out later.");
        var snapshot = await ReadAsync(EnergyStudyReading.Selector(studyId), cancellationToken);
        var reading = EnergyStudyReading.Of(snapshot, studyId);

        var inputs = await InputsOfAsync(studyId, ServiceName, cancellationToken);
        var climate = SiteOf(snapshot, studyId) is { } siteId
            ? await ClimateOfAsync(siteId, inputs, modelNow.Now.UtcDateTime, cancellationToken)
            : null;

        await WriteAsync(reading, modelNow, EnergyFigures.Of(climate, reading.Shape, inputs), cancellationToken);
        return NodeResult.Ok(new Dictionary<string, object?> { [SubjectPort] = subject });
    }

    private async Task<IReadOnlyList<ClimateHour>?> ClimateOfAsync(
        Guid siteId, StudyInputs study, DateTime modelNow, CancellationToken cancellationToken)
    {
        var site = await InputsOfAsync(siteId, ServiceName, cancellationToken);
        if (site.WaitingFor(EnergyBalanceNames.Place).Count > 0 || study.WaitingFor(EnergyBalanceNames.Climate).Count > 0) return null;

        var place = new SiteOnEarth(
            site.Number(EnergyBalanceNames.Latitude), site.Number(EnergyBalanceNames.Longitude), site.Number(EnergyBalanceNames.Elevation),
            TimeSpan.FromSeconds(site.Number(EnergyBalanceNames.UtcOffset)));
        var assumptions = EnergyFigures.AssumptionsOf(study);
        var yearsRequested = (int)study.Number(EnergyBalanceNames.YearsRequested);

        // A history ends with the last whole year, and its first hour in the site's own time may fall in the year before.
        var recent = await ClimateSinceAsync(new DateTime(modelNow.Year - yearsRequested - 1, 12, 31, 0, 0, 0, DateTimeKind.Utc));
        return YearsIn(recent) >= yearsRequested ? recent : await ClimateSinceAsync(null);

        async Task<IReadOnlyList<ClimateHour>?> ClimateSinceAsync(DateTime? since) => HourlyClimate.Of(
            new SiteReadings(
                Global: await SeriesAsync(siteId, EnergyBalanceNames.GlobalRadiation, since, cancellationToken),
                Direct: await SeriesAsync(siteId, EnergyBalanceNames.DirectRadiation, since, cancellationToken),
                Wind: await SeriesAsync(siteId, EnergyBalanceNames.Wind, since, cancellationToken),
                Temperature: await SeriesAsync(siteId, EnergyBalanceNames.Temperature, since, cancellationToken)),
            place, assumptions, yearsRequested);
    }

    private static int YearsIn(IReadOnlyList<ClimateHour>? climate) => climate?.Select(hour => hour.Year).Distinct().Count() ?? 0;

    private Task WriteAsync(EnergyStudyReading reading, ModelTimeReading modelNow, EnergyFigures figures, CancellationToken cancellationToken)
    {
        var onTheStudy = Values(figures.OnTheStudy);
        onTheStudy[EnergyBalanceNames.Stamp] = new { typeInfo = "vos.DateTime", value = modelNow.Now.UtcDateTime };

        return ApplyAsync(
            new
            {
                Name = $"{reading.Study.Name} energy balance worked out",
                Things = reading.Elements.Select(element => Written(element.Value, Values(figures.OnTheElements[element.Key])))
                    .Prepend(Written(reading.Study, onTheStudy)),
            },
            "the energy balance", cancellationToken);
    }

    private static object Written(SnapshotThing thing, Dictionary<string, object> properties) =>
        new { thing.Id, Name = thing.Name ?? thing.Id.ToString(), Properties = properties };

    private static Dictionary<string, object> Values(IReadOnlyDictionary<string, object?> figures) =>
        figures.ToDictionary(figure => figure.Key, figure => (object)new { typeInfo = TypeOf(figure.Key), value = figure.Value });

    private static string TypeOf(string figure) =>
        EnergyBalanceNames.WholeNumbers.Contains(figure) ? "vos.LongInteger"
        : EnergyBalanceNames.YesOrNo.Contains(figure) ? "vos.Boolean"
        : "vos.Double";
}
