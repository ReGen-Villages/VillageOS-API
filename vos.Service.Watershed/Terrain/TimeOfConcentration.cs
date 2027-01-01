namespace vos.Service.Watershed.Terrain;

public static class TimeOfConcentration
{
    // The kinematic wave equation for sheet flow in metric units, with rain in millimetres an hour.
    private const double KinematicWaveCoefficient = 6.943;

    // Shallow concentrated flow over unpaved ground: V = 0.305 √(100 S) metres a second.
    private const double ShallowFlowCoefficient = 0.305;

    private const int Rounds = 6;

    public static double MinutesOver(double lengthMetres, double slope, RunoffInputs inputs, RainfallIntensities rainfall)
    {
        var sheet = Math.Min(lengthMetres, inputs.SheetFlowLengthMetres);
        var shallowMinutes = (lengthMetres - sheet) / (60 * ShallowFlowCoefficient * Math.Sqrt(slope * 100));
        var minutes = inputs.ShortestTimeOfConcentrationMinutes;
        for (var round = 0; round < Rounds; round++)
        {
            var rain = rainfall.MillimetresPerHourOver(Math.Max(inputs.ShortestTimeOfConcentrationMinutes, minutes));
            minutes = Math.Max(inputs.ShortestTimeOfConcentrationMinutes,
                KinematicWaveCoefficient * Math.Pow(inputs.SheetFlowManningRoughness * sheet, 0.6) / (Math.Pow(rain, 0.4) * Math.Pow(slope, 0.3))
                + shallowMinutes);
        }

        return minutes;
    }
}
