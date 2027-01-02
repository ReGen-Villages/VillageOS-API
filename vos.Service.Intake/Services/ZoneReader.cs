using vos.Service.Intake.Models;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Intake.Services;

public sealed record ZoneDeclarations(
    Guid Is, Guid Holding, DeclaredTerm Feature, Guid OfLayerKind, DeclaredTerm PlanningZone, DeclaredTerm DoesNotAllow, DeclaredTerm ZoneLimit,
    DeclaredTerm Limits, IReadOnlyDictionary<Guid, string> Uses, IReadOnlyDictionary<Guid, string> WhatCanBeLimited);

public static class ZoneReader
{
    private static readonly Role[] Roles =
    [
        PlatformRoles.Holding, LandIntakeRoles.SiteLayerFeature, LandIntakeRoles.OfLayerKind, LandIntakeRoles.PlanningZone, LandIntakeRoles.DoesNotAllow,
        LandIntakeRoles.ZoneLimit, LandIntakeRoles.Limits, LandIntakeRoles.ZoneUse, LandIntakeRoles.CodeLimit,
    ];

    public static SubscriptionSelector Selector() => new()
    {
        Ids = RoleBindings.Identifiers(Roles),
        Names = [PlatformPredicates.Is, RoleBindings.BindsPredicateName],
        BoundTypes = RoleBindings.Identifiers(LandIntakeRoles.ZoneUse, LandIntakeRoles.CodeLimit),
        Traverse = [RoleBindings.FollowBindings],
        IncludeRelationships = true,
    };

    public static ZoneDeclarations Read(SnapshotDocument snapshot)
    {
        var missing = Roles.Where(role => snapshot.Bound(role).Count != 1).Select(role => role.Word).ToList();
        if (missing.Count > 0)
            throw new ModelNotSeededError(
                $"the model binds no single Thing to {string.Join(", ", missing)}, so a zone cannot be changed. Seed the model from the analysis templates.");

        DeclaredTerm Bound(Role role) => new(snapshot.Bound(role)[0].Name ?? role.Word, snapshot.Bound(role)[0].Id);
        IReadOnlyDictionary<Guid, string> Under(Role kind) =>
            DeclaredVocabularyReader.TermsUnder(snapshot, Bound(kind).Id).ToDictionary(term => term.Id, term => term.Name);

        return new ZoneDeclarations(
            snapshot.Things.First(thing => thing.Name == PlatformPredicates.Is).Id, Bound(PlatformRoles.Holding).Id, Bound(LandIntakeRoles.SiteLayerFeature),
            Bound(LandIntakeRoles.OfLayerKind).Id, Bound(LandIntakeRoles.PlanningZone), Bound(LandIntakeRoles.DoesNotAllow), Bound(LandIntakeRoles.ZoneLimit),
            Bound(LandIntakeRoles.Limits), Under(LandIntakeRoles.ZoneUse), Under(LandIntakeRoles.CodeLimit));
    }
}
