namespace vos.Service.WaterReserve.Services;

// The place of the nearest value in an ordered list, so a percentile is always a year that happened.
public static class Rank
{
    public static int Of(double share, int count) => (int)Math.Floor(share * (count - 1) + 0.5);
}
