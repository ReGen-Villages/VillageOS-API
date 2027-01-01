namespace vos.Service.Shared.Geometry;

public static class Rounding
{
    // Half goes up and not to the even neighbour, so every service takes the same one of two equally near grid points.
    public static int HalfUp(double value) => (int)Math.Floor(value + 0.5);
}
