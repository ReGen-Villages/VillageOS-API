using vos.Service.Intake.Helpers;
using vos.Service.Intake.Models;
using vos.Service.Shared;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Intake.Services;

public static class StudyChangeHistoryReader
{
    public static SubscriptionSelector StudySelector(string submissionId, AdjustableInputs inputs) => new()
    {
        Ids =
        [
            .. new[]
            {
                SubmissionFragmentComposer.SiteRole, SubmissionFragmentComposer.StudyRole,
                SubmissionFragmentComposer.SubmissionRole, SubmissionFragmentComposer.ContactRole,
            }.Select(role => StableIdentity.Derive(submissionId, role)),
            inputs.ReviewingSide.Id,
        ],
        Names = [PlatformPredicates.Is, SubmissionFragmentComposer.HasPredicateName],
        Traverse = [new TraverseRule { Predicate = SubmissionFragmentComposer.HasPredicateName, Depth = int.MaxValue }],
        Relationships =
        [
            new RelationshipRule { Predicate = PlatformPredicates.Is },
            new RelationshipRule { Predicate = SubmissionFragmentComposer.HasPredicateName },
            new RelationshipRule { Predicate = inputs.LastChangedBy.Id.ToString() },
        ],
    };

    public static (IReadOnlyList<Guid> Things, IReadOnlyList<string> Properties, IReadOnlyList<Guid> Predicates) MarkedIn(
        AdjustableInputs inputs, HeldStudy study)
    {
        var things = new List<Guid>();
        var properties = new HashSet<string>(StringComparer.Ordinal);
        var predicates = new HashSet<Guid>();
        foreach (var thing in study.OwnedThings)
        {
            var kinds = study.KindsOf(thing);
            var named = inputs.Properties.Values.Where(property => property.Kinds.Overlaps(kinds)).Select(property => property.Name).ToList();
            var chosenAlong = inputs.Choices.Values.Where(choice => IsMadeBy(kinds, choice)).Select(choice => choice.Predicate).ToList();
            if (named.Count + chosenAlong.Count == 0) continue;
            things.Add(thing);
            properties.UnionWith(named);
            predicates.UnionWith(chosenAlong);
        }
        if (things.Count > 0)
        {
            things.Add(study.SubmissionId);
            predicates.Add(inputs.LastChangedBy.Id);
        }
        return (things, [.. properties], [.. predicates]);
    }

    public static StudyChangeHistory Read(AdjustableInputs inputs, HeldStudy study, ModelChanges answered)
    {
        var reviewingSide = FormOptionsReader.WordsByLanguage(inputs.ReviewingSide.StatedText(FormOptionsReader.WordingProperty));
        var sideAt = SideAtEachInstant(inputs, study, answered.Changes);
        var steps = answered.Changes.GroupBy(change => change.At)
            .Select(together => new StudyChangeStep(
                together.Key, sideAt(together.Key) == ChangingSide.Reviewing ? reviewingSide : null,
                [.. ValuesIn(together, inputs, study), .. ChoicesIn(together, inputs, study)]))
            .ToList();
        // The limit may have cut the oldest step in two.
        return new StudyChangeHistory(
            answered.More, [.. steps.Skip(answered.More && steps.Count > 1 ? 1 : 0).Where(step => step.Changes.Count > 0)]);
    }

    // The limit may have cut older switches, so the side before the oldest one answered is the side it took over from.
    private static Func<DateTime, ChangingSide> SideAtEachInstant(AdjustableInputs inputs, HeldStudy study, IReadOnlyList<ModelChange> changes)
    {
        var switches = changes.Where(change => change.Relationship?.PredicateId == inputs.LastChangedBy.Id)
            .Select(change => (change.At, IsToReviewing: !change.Relationship!.Withdrawn))
            .OrderBy(change => change.At).ToList();
        if (switches.Count == 0)
        {
            var sinceTheStart = study.LastChangedBy(inputs);
            return _ => sinceTheStart;
        }
        return instant =>
        {
            var passed = switches.TakeWhile(change => change.At <= instant).ToList();
            var isReviewing = passed.Count > 0 ? passed[^1].IsToReviewing : !switches[0].IsToReviewing;
            return isReviewing ? ChangingSide.Reviewing : ChangingSide.Submitter;
        };
    }

    private static bool IsMadeBy(IReadOnlySet<Guid> kinds, AdjustableChoice choice) =>
        choice.Rules.Any(rule => rule.RequiredBy.Overlaps(kinds));

    // The model was asked for every marked name on every Thing, so a name marked only on another kind is left out here.
    private static IEnumerable<StudyInputChange> ValuesIn(IEnumerable<ModelChange> together, AdjustableInputs inputs, HeldStudy study)
    {
        foreach (var change in together)
            if (change.Property is { } name && inputs.Properties.Values.FirstOrDefault(property =>
                    property.Name == name && property.Kinds.Overlaps(study.KindsOf(change.ThingId))) is { } input)
                yield return new StudyInputChange(change.ThingId, change.ThingName, input.Id, change.Before, change.After)
                {
                    InputWording = input.Wording,
                };
    }

    private static IEnumerable<StudyInputChange> ChoicesIn(IEnumerable<ModelChange> together, AdjustableInputs inputs, HeldStudy study)
    {
        foreach (var choice in together.Where(change => change.Relationship is not null)
                     .GroupBy(change => (change.ThingId, change.ThingName, change.Relationship!.PredicateId)))
        {
            if (inputs.Choices.GetValueOrDefault(choice.Key.PredicateId) is not { } input || !IsMadeBy(study.KindsOf(choice.Key.ThingId), input))
                continue;
            ChosenThing? Chosen(bool withdrawn) => choice.Select(change => change.Relationship!)
                .Where(relationship => relationship.Withdrawn == withdrawn)
                .Select(relationship => new ChosenThing(relationship.TargetId, relationship.TargetName)).LastOrDefault();
            yield return new StudyInputChange(
                choice.Key.ThingId, choice.Key.ThingName, choice.Key.PredicateId, Chosen(withdrawn: true), Chosen(withdrawn: false))
            {
                InputWording = input.Wording,
            };
        }
    }
}
