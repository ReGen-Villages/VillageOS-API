namespace vos.Service.Phyllotaxis.Placement;

public enum StreetLayout
{
    GridOfBlocks,
    AlongTheSiteBorder,
    Organic,
}

public sealed record VillageSite(
    TerrainGrid Grid, Border Border, Point Middle, double RadiusMetres, double MeanSlopePercent, Point? FirstEntrance, double? WindFromDegrees);

public sealed record StreetLayoutAssumptions(double FollowsContoursFromSlopePercent, double ReachMetres, ContourStreetAssumptions Contours);

public sealed record VillageStreetFrame(StreetFrame Frame, bool TooFlatToFollowTheGround);

public static class StreetLayouts
{
    public static VillageStreetFrame FrameFor(StreetLayout layout, VillageSite site, StreetLayoutAssumptions assumptions)
    {
        var towardsTheEntrance = StreetDirection.OfTheGrid(site.Middle, site.FirstEntrance, site.WindFromDegrees, site.Border);
        return layout switch
        {
            StreetLayout.GridOfBlocks => new(StreetFrame.Straight(site.Middle, towardsTheEntrance), false),
            StreetLayout.AlongTheSiteBorder => new(StreetFrame.Straight(site.Middle, StreetDirection.AlongTheBorder(site.Border)), false),
            StreetLayout.Organic when site.MeanSlopePercent > assumptions.FollowsContoursFromSlopePercent =>
                new(StreetFrame.AlongContours(
                    site.Grid, site.Middle, StreetDirection.AlongTheContours(site.Grid, site.Middle, site.RadiusMetres) ?? towardsTheEntrance,
                    assumptions.ReachMetres, assumptions.Contours), false),
            StreetLayout.Organic => new(StreetFrame.Straight(site.Middle, towardsTheEntrance), true),
            _ => throw new ArgumentOutOfRangeException(nameof(layout), layout, null),
        };
    }
}
