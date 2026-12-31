using System.Text.Json;
using FluentAssertions;
using vos.Service.EnergyBalance.Services;
using Xunit;

namespace vos.Service.EnergyBalance.Tests;

public class ElectricityNetworkTests
{
    private static readonly NetworkAssumptions Assumptions = new()
    {
        HomePowerFactor = 1,
        CableResistanceOhmsPerKilometre = 0.125,
        CableReactanceOhmsPerKilometre = 0.07,
        TransformerKilovoltAmperes = 1000,
        TransformerLoadLossPercent = 1,
        TransformerShortCircuitVoltagePercent = 5,
        RingVoltageDropPercent = 1,
        VoltageDropAllowedPercent = 5,
        SubstationSquareMetres = 20,
    };

    // 100 homes on a transformer need 4 of them and feeders of 500 m: 375 kW * 0.125 ohm * 333 m lose 3.906 %, the transformer 0.3 % and the ring 1 %,
    // which is 5.206 % and too much. 80 homes need 5 and feeders of 400 m: 2.5 + 0.24 + 1 = 3.74 %.
    [Fact]
    public void Each_transformer_serves_the_most_homes_whose_voltage_still_holds()
    {
        var network = ElectricityNetwork.For(homes: 400, homePeakKilowatts: 3, streetKilometres: 4, builtHectares: 25, Assumptions);

        network.Transformers.Should().Be(5);
        network.HomesPerTransformer.Should().BeApproximately(80, 1e-9);
        network.FeederMetres.Should().BeApproximately(400, 1e-9);
        network.VoltageDropPercent.Should().BeApproximately(3.74, 1e-9);
        network.TransformerLoadingPercent.Should().BeApproximately(24, 1e-9);
        network.RingKilometres.Should().BeApproximately(2.4, 1e-9);
        network.SubstationsSquareMetres.Should().BeApproximately(100, 1e-9);
    }

    [Fact]
    public void Where_no_size_holds_the_voltage_the_smallest_group_is_given_with_its_drop()
    {
        var network = ElectricityNetwork.For(homes: 400, homePeakKilowatts: 3, streetKilometres: 4, builtHectares: 25, Assumptions with { RingVoltageDropPercent = 6 });

        network.Transformers.Should().Be(40);
        network.VoltageDropPercent.Should().BeGreaterThan(5);
    }

    // Written by tools/energy-reference-cases/network_cases.py.
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void The_drop_agrees_with_a_load_flow_calculation(ReferenceCase reference)
    {
        var drop = ElectricityNetwork.DropPercent(
            reference.HomesPerTransformer, reference.HomePeakKilowatts, reference.FeederMetres / 1000,
            Assumptions with { HomePowerFactor = reference.PowerFactor, RingVoltageDropPercent = 0 });

        drop.Should().BeInRange(reference.VoltageDropPercent - 0.1, reference.VoltageDropPercent + 1,
            "the short calculation may ask for more transformers than needed and never for fewer");
    }

    public static TheoryData<ReferenceCase> ReferenceCases()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "ReferenceCases", "network.json");
        var cases = new TheoryData<ReferenceCase>();
        foreach (var reference in JsonSerializer.Deserialize<ReferenceCase[]>(File.ReadAllText(path), JsonSerializerOptions.Web)!)
            cases.Add(reference);
        return cases;
    }

    public sealed record ReferenceCase(
        double HomesPerTransformer, double HomePeakKilowatts, double FeederMetres, double PowerFactor, double VoltageDropPercent);
}
