using vos.Service.Forage.Helpers;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Forage.Services;

// Relates a site to every Place whose building rules reach it: the Place it is in and each one that contains it. The
// root Place is left out, because a rule that applies everywhere names no Place, and a site under the root alone is
// one whose country is not known yet.
//
// It reads the nesting after the region step has written the site's Place, so the first run already relates them all.
public sealed class SitePlacesWriter
{
    private static readonly Role[] RolesRead = [LandIntakeRoles.PlaceNesting, LandIntakeRoles.RulesBinding, LandIntakeRoles.RootPlace];

    private readonly ISubscriptionClient _subscriptions;
    private readonly MyceliumRelationshipClient _mycelium;
    private readonly ILogger<SitePlacesWriter> _logger;

    public SitePlacesWriter(ISubscriptionClient subscriptions, MyceliumRelationshipClient mycelium, ILogger<SitePlacesWriter> logger)
    {
        _subscriptions = subscriptions;
        _mycelium = mycelium;
        _logger = logger;
    }

    public async Task RelateAsync(Guid siteId, CancellationToken cancellationToken)
    {
        SnapshotDocument snapshot;
        try
        {
            snapshot = (await _subscriptions.ReadSnapshotAsync(SelectorFor(siteId), cancellationToken)).Snapshot;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "Could not read the places site {SiteId} is in; the next discovery run relates them", siteId);
            return;
        }

        if (snapshot.Bound(LandIntakeRoles.RulesBinding).FirstOrDefault() is not { } rulesBinding) return;

        var nesting = snapshot.Bound(LandIntakeRoles.PlaceNesting).Select(predicate => predicate.Id).ToList();
        var roots = snapshot.Bound(LandIntakeRoles.RootPlace).Select(place => place.Id);
        var places = CoveringSourceResolver.PlacesByDepth(snapshot, siteId, nesting).SelectMany(level => level).Except(roots).ToList();
        var related = snapshot.Relationships
            .Where(edge => edge.SubjectId == siteId && edge.PredicateId == rulesBinding.Id)
            .Select(edge => edge.TargetId)
            .ToList();

        var added = places.Except(related).ToList();
        var removed = related.Except(places).ToList();
        if (added.Count == 0 && removed.Count == 0) return;

        var outcome = await _mycelium.WriteTargetsAsync(
            $"The places whose rules reach site {siteId}", siteId, rulesBinding.Id, added, removed, cancellationToken);
        if (outcome.Answer != WriteAnswer.Written)
            _logger.LogError(
                "Site {SiteId} could not be related to the places whose rules reach it; the next discovery run tries again: {Reason}",
                siteId, outcome.Reason);
    }

    public static SubscriptionSelector SelectorFor(Guid siteId) => new()
    {
        Ids = [siteId, .. RoleBindings.Identifiers(RolesRead)],
        Names = [RoleBindings.BindsPredicateName],
        Traverse =
        [
            RoleBindings.FollowBindings,
            new TraverseRule { PredicateRole = LandIntakeRoles.PlaceNesting.Id, Depth = CoveringSourceResolver.PlaceNestingDepth },
        ],
        IncludeRelationships = true,
        Relationships = [new RelationshipRule { Direction = "outgoing" }],
    };
}
