using vos.Service.Forage.Helpers;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Forage.Services;

public sealed record CopiedAnswer(Guid SourceId, Guid CopiedFrom, Guid CopiedTo);

// Writes for a copied answer the relationships a fetch would have written beside its readings: the source's endpoint
// observed the Thing, and the Thing is related as the earlier one is to whatever that endpoint observed.
public sealed class CopiedRelationships
{
    private readonly ISubscriptionClient _subscriptions;
    private readonly MyceliumRelationshipClient _mycelium;
    private readonly ILogger<CopiedRelationships> _logger;

    public CopiedRelationships(
        ISubscriptionClient subscriptions, MyceliumRelationshipClient mycelium, ILogger<CopiedRelationships> logger)
    {
        _subscriptions = subscriptions;
        _mycelium = mycelium;
        _logger = logger;
    }

    public async Task WriteAsync(IReadOnlyList<CopiedAnswer> answers, CancellationToken cancellationToken)
    {
        if (answers.Count == 0) return;

        var relationships = RelationshipsFor(answers, await ReadAsync(answers, cancellationToken));
        if (relationships.Count == 0)
        {
            _logger.LogWarning("The model says of none of the {Count} copied answers which endpoint observed it, so no relationship is copied", answers.Count);
            return;
        }

        var outcome = await _mycelium.WriteRelationshipsAsync("what the copied answers are related to", relationships, cancellationToken);
        if (outcome.Answer == WriteAnswer.Unanswered)
            throw new FailureCanBeTriedAgainException($"Could not write what the copied answers are related to: {outcome.Reason}");
        if (outcome.Answer != WriteAnswer.Written)
            throw new InvalidOperationException($"The platform refused what the copied answers are related to: {outcome.Reason}");
    }

    private async Task<SnapshotDocument> ReadAsync(IReadOnlyList<CopiedAnswer> answers, CancellationToken cancellationToken)
    {
        try
        {
            return (await _subscriptions.ReadSnapshotAsync(
                new SubscriptionSelector
                {
                    Ids =
                    [
                        .. answers.SelectMany(answer => new[] { answer.SourceId, answer.CopiedFrom }).Distinct(),
                        .. RoleBindings.Identifiers(LandIntakeRoles.ResolvedBy, LandIntakeRoles.Observed),
                    ],
                    Names = [RoleBindings.BindsPredicateName],
                    Traverse = [RoleBindings.FollowBindings, new TraverseRule { PredicateRole = LandIntakeRoles.ResolvedBy.Id }],
                    IncludeIsAncestors = false,
                    Relationships = [new RelationshipRule { Direction = "outgoing" }],
                },
                cancellationToken)).Snapshot;
        }
        catch (Exception exception) when (exception is HttpRequestException || exception is TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new FailureCanBeTriedAgainException($"Could not read what the earlier answers are related to: {exception.Message}");
        }
    }

    private static List<(Guid Subject, Guid Predicate, Guid Target)> RelationshipsFor(
        IReadOnlyList<CopiedAnswer> answers, SnapshotDocument snapshot)
    {
        if (snapshot.Bound(LandIntakeRoles.Observed) is not [var observed]) return [];
        var resolvedBy = snapshot.Bound(LandIntakeRoles.ResolvedBy).Select(predicate => predicate.Id).ToHashSet();
        var from = snapshot.Relationships.ToLookup(edge => edge.SubjectId);

        var relationships = new HashSet<(Guid, Guid, Guid)>();
        foreach (var answer in answers)
            foreach (var endpoint in from[answer.SourceId].Where(edge => resolvedBy.Contains(edge.PredicateId)).Select(edge => edge.TargetId))
            {
                var observedByIt = from[endpoint].Where(edge => edge.PredicateId == observed.Id).Select(edge => edge.TargetId).ToHashSet();
                relationships.Add((endpoint, observed.Id, answer.CopiedTo));
                relationships.UnionWith(from[answer.CopiedFrom].Where(edge => observedByIt.Contains(edge.TargetId))
                    .Select(edge => (answer.CopiedTo, edge.PredicateId, edge.TargetId)));
            }
        return [.. relationships];
    }
}
