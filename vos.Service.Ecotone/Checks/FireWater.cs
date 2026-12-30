namespace vos.Service.Ecotone.Checks;

// The area is the one the fire code counts for the building, null where it is not known.
public readonly record struct BuildingToProtect(bool IsAHome, double? AreaSquareMetres);

public readonly record struct FireFlowStep(double AreaUpToSquareMetres, double LitresPerSecond, double Hours);

public readonly record struct HydrantSpacingStep(double FlowUpToLitresPerSecond, int LeastHydrants, double SpacingMetres, double LongestDistanceMetres);

public sealed record FireFlowRules(
    FireFlowStep SmallHome, IReadOnlyList<FireFlowStep> OtherBuildings, bool OtherBuildingsHaveSprinklers,
    double ShareOfTheFlowWithSprinklers, double LeastFlowWithSprinklersLitresPerSecond);

public sealed record FireWater(double? LitresPerSecond, double? Hours, int BuildingsWithoutAKnownArea)
{
    // The building that asks for the highest flow decides, and among equals the one that asks for it longest. Without a table no flow is known.
    public static FireWater Of(IReadOnlyList<BuildingToProtect> buildings, FireFlowRules? rules)
    {
        var unknown = buildings.Count(building => building.AreaSquareMetres is null);
        if (rules is null) return new(null, null, unknown);

        var needs = buildings.Where(building => building.AreaSquareMetres is not null)
            .Select(building => NeedOf(building.IsAHome, building.AreaSquareMetres!.Value, rules))
            .OrderByDescending(need => need.LitresPerSecond).ThenByDescending(need => need.Hours).ToList();
        return new(
            needs.Count > 0 ? needs[0].LitresPerSecond : null,
            needs.Count > 0 ? needs[0].Hours : null,
            unknown);
    }

    public static HydrantSpacingStep? SpacingFor(double? litresPerSecond, IReadOnlyList<HydrantSpacingStep> steps)
    {
        if (litresPerSecond is null || steps.Count == 0) return null;

        var ordered = steps.OrderBy(step => step.FlowUpToLitresPerSecond).ToList();
        return ordered[FirstOrLast(ordered, step => litresPerSecond <= step.FlowUpToLitresPerSecond)];
    }

    private static (double LitresPerSecond, double Hours) NeedOf(bool isAHome, double areaSquareMetres, FireFlowRules rules)
    {
        if (isAHome && areaSquareMetres <= rules.SmallHome.AreaUpToSquareMetres) return (rules.SmallHome.LitresPerSecond, rules.SmallHome.Hours);

        var steps = rules.OtherBuildings.OrderBy(step => step.AreaUpToSquareMetres).ToList();
        var step = steps[FirstOrLast(steps, step => areaSquareMetres <= step.AreaUpToSquareMetres)];
        if (isAHome || !rules.OtherBuildingsHaveSprinklers) return (step.LitresPerSecond, step.Hours);

        var flow = Math.Max(rules.LeastFlowWithSprinklersLitresPerSecond, step.LitresPerSecond * rules.ShareOfTheFlowWithSprinklers);
        return (flow, steps[FirstOrLast(steps, other => flow <= other.LitresPerSecond)].Hours);
    }

    private static int FirstOrLast<T>(List<T> steps, Predicate<T> fits)
    {
        var first = steps.FindIndex(fits);
        return first >= 0 ? first : steps.Count - 1;
    }
}
