using System.Text.Json;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;

namespace vos.Service.WaterReserve.Services;

// The WaterReserve analysis as a pipeline node, and the only form left: population +
// litres a resident uses a day + stored volume in; emergency reserve, days-of-supply, and % annual consumption out.
// A site analysis works all four out for itself, so nothing calls this for a study — a pipeline run
// supplies the three inputs on wired ports and takes the answer back.
public sealed class WaterReserveNode : DagNodeService
{
    public WaterReserveNode(IHttpClientFactory httpClientFactory, ILogger<WaterReserveNode> logger,
        string myceliumUrl, LaunchToken? launchToken = null, string? apiKey = null)
        : base(httpClientFactory, logger, myceliumUrl, launchToken, apiKey: apiKey)
    {
    }

    public override IReadOnlyList<PortDescriptor> Ports { get; } = new[]
    {
        PortDescriptor.Input("population", "number", required: true),
        PortDescriptor.Input("domesticWaterLitresPerResidentPerDay", "number", required: true),
        PortDescriptor.Input("storageCapacityM3", "number", required: true),
        PortDescriptor.Output("emergencyReserveM3", "number"),
        PortDescriptor.Output("domesticConsumptionM3PerYear", "number"),
        PortDescriptor.Output("percentOfAnnualConsumption", "number"),
        PortDescriptor.Output("daysOfSupply", "number"),
    };

    protected override Task<NodeResult> ExecuteNodeAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var result = WaterReserveCalculator.Compute(new WaterReserveInputs(
            Number(context, "population"),
            CubicMetresAYear(Number(context, "domesticWaterLitresPerResidentPerDay")),
            Number(context, "storageCapacityM3")));

        return Task.FromResult(NodeResult.Ok(
            ("emergencyReserveM3", (object?)result.EmergencyReserveM3),
            ("domesticConsumptionM3PerYear", result.DomesticConsumptionM3PerYear),
            ("percentOfAnnualConsumption", result.PercentOfAnnualConsumption),
            ("daysOfSupply", result.DaysOfSupply)));
    }

    private static double CubicMetresAYear(double litresADay) => litresADay * 365 / 1000;

    // Matched on the value kind rather than read straight through: a port wired to a withheld derived property
    // arrives present-but-null, and GetDouble() answers that with .NET's own message, which names no port.
    private static double Number(NodeContext context, string port) =>
        context.Input(port) is { ValueKind: JsonValueKind.Number } value
            ? value.GetDouble()
            : throw new InvalidOperationException($"WaterReserve node requires a numeric '{port}' input.");
}
