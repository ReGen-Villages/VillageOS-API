using vos.Service.Shared.Roles;

namespace vos.Service.Forage.Tests;

// Each binding as the platform's templates declare it, so a model built here is bound the way a live one is.
internal static class CoverageWords
{
    public const string Covers = "covers";
    public const string IsIn = "isIn";
    public const string ResolvedBy = "resolvedBy";
    public const string ResolvesOnto = "resolvesOnto";
    public const string Studies = "studies";
    public const string Has = "has";
    public const string Assesses = "assesses";
    public const string AppliesTo = "appliesTo";
    public const string SourcedFrom = "sourcedFrom";

    public static readonly IReadOnlyList<(Role Role, string Word)> Bindings =
    [
        (LandIntakeRoles.Covers, Covers),
        (LandIntakeRoles.PlaceNesting, IsIn),
        (LandIntakeRoles.ResolvedBy, ResolvedBy),
        (LandIntakeRoles.ResolvesOnto, ResolvesOnto),
        (LandIntakeRoles.StudiedSite, Studies),
        (PlatformRoles.Holding, Has),
        (LandIntakeRoles.Assesses, Assesses),
        (LandIntakeRoles.AppliesTo, AppliesTo),
        (LandIntakeRoles.SourcedFrom, SourcedFrom),
    ];

    public static Role RoleBinding(string word) => Bindings.Single(binding => binding.Word == word).Role;
}
