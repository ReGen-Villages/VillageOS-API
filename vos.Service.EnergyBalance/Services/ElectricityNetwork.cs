namespace vos.Service.EnergyBalance.Services;

public sealed record NetworkAssumptions
{
    public required double HomePowerFactor { get; init; }
    public required double CableResistanceOhmsPerKilometre { get; init; }
    public required double CableReactanceOhmsPerKilometre { get; init; }
    public required double TransformerKilovoltAmperes { get; init; }
    public required double TransformerLoadLossPercent { get; init; }
    public required double TransformerShortCircuitVoltagePercent { get; init; }
    public required double RingVoltageDropPercent { get; init; }
    public required double VoltageDropAllowedPercent { get; init; }
    public required double SubstationSquareMetres { get; init; }
}

// A medium-voltage ring, one transformer for each group of homes, and two low-voltage feeders on each with the homes spread along them.
public sealed record ElectricityNetwork(
    int Transformers,
    double HomesPerTransformer,
    double FeederMetres,
    double RingKilometres,
    double VoltageDropPercent,
    double TransformerLoadingPercent,
    double SubstationsSquareMetres)
{
    private const int FeedersPerTransformer = 2;
    private const double LowVoltageVolts = 400;
    private const double SidesOfTheRing = 4;
    private const double RingDetour = 1.2;
    private const double SquareMetresPerHectare = 10_000;

    // Homes spread evenly along a feeder pull about half of what they would at its end; two thirds leaves a margin for uneven spreading.
    private const double SpreadLoadShareOfLength = 2.0 / 3;

    private static readonly int[] HomesPerTransformerTried = [120, 100, 80, 60, 50, 40, 30, 25, 20, 15, 10];

    public static ElectricityNetwork For(
        double homes, double homePeakKilowatts, double streetKilometres, double builtHectares, NetworkAssumptions assumptions)
    {
        var tried = HomesPerTransformerTried.Select(Sized);
        return tried.FirstOrDefault(network => network.VoltageDropPercent <= assumptions.VoltageDropAllowedPercent)
            ?? Sized(HomesPerTransformerTried[^1]);

        ElectricityNetwork Sized(int homesPerTransformer)
        {
            var transformers = Math.Max(1, (int)Math.Ceiling(homes / homesPerTransformer));
            var feederKilometres = streetKilometres / (FeedersPerTransformer * transformers);
            return new ElectricityNetwork(
                transformers,
                homes / transformers,
                feederKilometres * 1000,
                SidesOfTheRing * Math.Sqrt(builtHectares * SquareMetresPerHectare) / 1000 * RingDetour,
                DropPercent(homesPerTransformer, homePeakKilowatts, feederKilometres, assumptions),
                LoadingShare(homesPerTransformer, homePeakKilowatts, assumptions) * 100,
                transformers * assumptions.SubstationSquareMetres);
        }
    }

    public static double DropPercent(
        double homesPerTransformer, double homePeakKilowatts, double feederKilometres, NetworkAssumptions assumptions)
    {
        var powerFactor = assumptions.HomePowerFactor;
        var reactiveFactor = Math.Sqrt(1 - powerFactor * powerFactor);

        var feederWatts = homesPerTransformer / FeedersPerTransformer * homePeakKilowatts * 1000;
        var feederAmperes = feederWatts / (Math.Sqrt(3) * LowVoltageVolts * powerFactor);
        var ohmsPerKilometre = assumptions.CableResistanceOhmsPerKilometre * powerFactor + assumptions.CableReactanceOhmsPerKilometre * reactiveFactor;
        var feederVolts = Math.Sqrt(3) * feederAmperes * ohmsPerKilometre * feederKilometres * SpreadLoadShareOfLength;

        var transformerPercent = LoadingShare(homesPerTransformer, homePeakKilowatts, assumptions)
            * (assumptions.TransformerLoadLossPercent * powerFactor + assumptions.TransformerShortCircuitVoltagePercent * reactiveFactor);

        return feederVolts / LowVoltageVolts * 100 + transformerPercent + assumptions.RingVoltageDropPercent;
    }

    private static double LoadingShare(double homesPerTransformer, double homePeakKilowatts, NetworkAssumptions assumptions) =>
        homesPerTransformer * homePeakKilowatts / (assumptions.TransformerKilovoltAmperes * assumptions.HomePowerFactor);
}
