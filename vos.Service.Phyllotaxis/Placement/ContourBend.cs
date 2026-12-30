namespace vos.Service.Phyllotaxis.Placement;

// Moves each point of a street across the grid to where the ground is as high as that street is on average, so the street runs level.
internal sealed class ContourBend
{
    private readonly double[,] _shiftMetres;
    private readonly double _stepMetres;
    private readonly int _samples;
    private readonly int _middleSample;

    private ContourBend(double reachMetres, double stepMetres)
    {
        _stepMetres = stepMetres;
        _middleSample = Math.Max(1, (int)Math.Floor(reachMetres / stepMetres));
        _samples = 2 * _middleSample + 1;
        _shiftMetres = new double[_samples, _samples];
    }

    public static ContourBend Of(Func<StreetPoint, double> heightAt, double reachMetres, ContourStreetAssumptions assumptions)
    {
        var bend = new ContourBend(reachMetres, assumptions.SampleStepMetres);
        bend.MoveToMeanHeights(heightAt, assumptions.MostShiftMetres);
        for (var pass = 0; pass < assumptions.SmoothingPasses; pass++) bend.Smooth();
        bend.EaseOut(reachMetres, assumptions.EaseOutMetres);
        return bend;
    }

    public double ShiftAt(StreetPoint point)
    {
        var along = point.Along / _stepMetres + _middleSample;
        var across = point.Across / _stepMetres + _middleSample;
        if (along < 0 || across < 0 || along >= _samples - 1 || across >= _samples - 1) return 0;

        var (alongBefore, acrossBefore) = ((int)along, (int)across);
        var (alongShare, acrossShare) = (along - alongBefore, across - acrossBefore);
        return _shiftMetres[alongBefore, acrossBefore] * (1 - alongShare) * (1 - acrossShare)
            + _shiftMetres[alongBefore + 1, acrossBefore] * alongShare * (1 - acrossShare)
            + _shiftMetres[alongBefore, acrossBefore + 1] * (1 - alongShare) * acrossShare
            + _shiftMetres[alongBefore + 1, acrossBefore + 1] * alongShare * acrossShare;
    }

    private double MetresAt(int sample) => (sample - _middleSample) * _stepMetres;

    private void MoveToMeanHeights(Func<StreetPoint, double> heightAt, double mostShiftMetres)
    {
        var heights = new double[_samples, _samples];
        for (var along = 0; along < _samples; along++)
            for (var across = 0; across < _samples; across++)
                heights[along, across] = heightAt(new(MetresAt(along), MetresAt(across)));

        for (var across = 0; across < _samples; across++)
        {
            var mean = Enumerable.Range(0, _samples).Select(along => heights[along, across]).Where(double.IsFinite).DefaultIfEmpty(double.NaN).Average();
            for (var along = 0; along < _samples; along++)
                _shiftMetres[along, across] = Math.Clamp(ShiftToHeight(heights, along, across, mean), -mostShiftMetres, mostShiftMetres);
        }
    }

    // Nought where the ground never reaches that height, or is level, or is not known.
    private double ShiftToHeight(double[,] heights, int along, int across, double height)
    {
        double? nearest = null;
        for (var before = 0; before + 1 < _samples; before++)
        {
            var (from, to) = (heights[along, before], heights[along, before + 1]);
            if (from == to || !((from - height) * (to - height) <= 0)) continue;
            var shift = MetresAt(before) + (height - from) / (to - from) * _stepMetres - MetresAt(across);
            if (nearest is null || Math.Abs(shift) < Math.Abs(nearest.Value)) nearest = shift;
        }

        return nearest ?? 0;
    }

    private void Smooth()
    {
        var before = (double[,])_shiftMetres.Clone();
        for (var along = 1; along < _samples - 1; along++)
            for (var across = 1; across < _samples - 1; across++)
            {
                var sum = 0.0;
                for (var alongBy = -1; alongBy <= 1; alongBy++)
                    for (var acrossBy = -1; acrossBy <= 1; acrossBy++)
                        sum += before[along + alongBy, across + acrossBy];
                _shiftMetres[along, across] = sum / 9;
            }
    }

    private void EaseOut(double reachMetres, double easeOutMetres)
    {
        for (var along = 0; along < _samples; along++)
            for (var across = 0; across < _samples; across++)
            {
                var fromMiddle = Math.Sqrt(Math.Pow(MetresAt(along), 2) + Math.Pow(MetresAt(across), 2));
                _shiftMetres[along, across] *= Math.Clamp((reachMetres - fromMiddle) / easeOutMetres, 0, 1);
            }
    }
}
