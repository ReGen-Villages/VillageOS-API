using System.Text.Json;
using vos.Service.Intake.Helpers;
using vos.Service.Intake.Models;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Intake.Services;

// The assumptions are the same for every study, so they are read apart from the one study that states values for them.
public static class StudySourcesReader
{
    private const string NamedProperty = "namedProperty";
    private const string Order = "order";
    private const string Explanation = "explanation";
    private const string WorkingNote = "workingNote";
    private const string Title = "title";
    private const string Address = "address";
    private const string RequiredLanguage = "en";

    private static readonly Role[] ReadThrough =
    [
        LandIntakeRoles.GroupedUnder, LandIntakeRoles.MeasuredIn, LandIntakeRoles.SourceStatus, LandIntakeRoles.RestsOn,
        LandIntakeRoles.Unsourced, LandIntakeRoles.NumberWithoutUnit, LandIntakeRoles.YesOrNo, LandIntakeRoles.InState, LandIntakeRoles.LicenceHeld,
    ];

    private static readonly Role[] KindsNoStudyOwns =
        [LandIntakeRoles.RunoffClass, LandIntakeRoles.RunoffClassAlternative, LandIntakeRoles.RainfallTable];

    public static SubscriptionSelector AssumptionsSelector() => new()
    {
        Ids = RoleBindings.Identifiers(ReadThrough),
        BoundTypes = RoleBindings.Identifiers([LandIntakeRoles.AssumptionGroup, LandIntakeRoles.LicenceState, .. KindsNoStudyOwns]),
        Names = [RoleBindings.BindsPredicateName, PlatformPredicates.Is, FindingsReader.NamesPropertyOfPredicate],
        IncludeIsAncestors = false,
        Traverse =
        [
            RoleBindings.FollowBindings,
            new TraverseRule { PredicateRole = LandIntakeRoles.GroupedUnder.Id, Direction = "incoming" },
            new TraverseRule { PredicateRole = LandIntakeRoles.MeasuredIn.Id },
            new TraverseRule { PredicateRole = LandIntakeRoles.SourceStatus.Id },
            new TraverseRule { PredicateRole = LandIntakeRoles.RestsOn.Id },
            new TraverseRule { PredicateRole = LandIntakeRoles.InState.Id, Direction = "incoming" },
        ],
        Relationships =
        [
            RoleBindings.CarryBindings,
            new RelationshipRule { Predicate = PlatformPredicates.Is },
            new RelationshipRule { Predicate = FindingsReader.NamesPropertyOfPredicate },
            new RelationshipRule { PredicateRole = LandIntakeRoles.GroupedUnder.Id },
            new RelationshipRule { PredicateRole = LandIntakeRoles.MeasuredIn.Id },
            new RelationshipRule { PredicateRole = LandIntakeRoles.SourceStatus.Id },
            new RelationshipRule { PredicateRole = LandIntakeRoles.RestsOn.Id },
            new RelationshipRule { PredicateRole = LandIntakeRoles.InState.Id },
        ],
    };

    public static SubscriptionSelector StudySelector(string submissionId) => new()
    {
        Ids =
        [
            .. new[] { SubmissionFragmentComposer.SiteRole, SubmissionFragmentComposer.StudyRole, SubmissionFragmentComposer.ContactRole }
                .Select(role => StableIdentity.Derive(submissionId, role)),
        ],
        Names = [PlatformPredicates.Is],
        Relationships = [new RelationshipRule { Predicate = PlatformPredicates.Is }],
    };

    public static StudySources Read(SnapshotDocument assumptions, HeldStudy study, string language)
    {
        Guid Bound(Role role) => assumptions.Bound(role) is [var only]
            ? only.Id
            : throw new ModelNotSeededError(
                $"the role {role.Word} binds no single Thing, so the sources of a study cannot be read. "
                + "Seed the model from the analysis templates.");
        ILookup<Guid, Guid> Along(params IEnumerable<Guid> predicates) => assumptions.Relationships
            .Where(edge => predicates.Contains(edge.PredicateId)).ToLookup(edge => edge.SubjectId, edge => edge.TargetId);
        ILookup<Guid, Guid> AlongNamed(string name) => Along([.. assumptions.Things.Where(thing => thing.Name == name).Select(thing => thing.Id)]);

        var things = assumptions.Things.DistinctBy(thing => thing.Id).ToDictionary(thing => thing.Id);
        var (units, statuses, publications) =
            (Along(Bound(LandIntakeRoles.MeasuredIn)), Along(Bound(LandIntakeRoles.SourceStatus)), Along(Bound(LandIntakeRoles.RestsOn)));
        var (unsourced, held) = (Bound(LandIntakeRoles.Unsourced), Bound(LandIntakeRoles.LicenceHeld));
        HashSet<Guid> withoutUnit = [Bound(LandIntakeRoles.NumberWithoutUnit), Bound(LandIntakeRoles.YesOrNo)];
        var describedKinds = AlongNamed(FindingsReader.NamesPropertyOfPredicate);
        var membersOf = AlongNamed(PlatformPredicates.Is)
            .SelectMany(member => member, (member, kind) => (Member: member.Key, Kind: kind))
            .ToLookup(membership => membership.Kind, membership => membership.Member);

        IEnumerable<SnapshotThing> Reached(ILookup<Guid, Guid> along, Guid from) =>
            along[from].Select(target => things.GetValueOrDefault(target)).OfType<SnapshotThing>();
        string? Words(SnapshotThing? thing, string property) =>
            FormOptionsReader.WordsByLanguage(thing?.StatedText(property)) is { } words
                ? words.GetValueOrDefault(language) ?? words.GetValueOrDefault(RequiredLanguage)
                : null;
        string NameOf(SnapshotThing thing) => Words(thing, FormOptionsReader.WordingProperty) ?? thing.Name ?? thing.Id.ToString();

        IReadOnlyList<AssumedValue> ValuesOf(SnapshotThing assumption)
        {
            if (assumption.StatedText(NamedProperty) is not { } property) return [];
            var kinds = describedKinds[assumption.Id].ToHashSet();
            var described = study.OwnedThings.Where(thing => study.KindsOf(thing).Overlaps(kinds)).Select(study.Owned).OfType<SnapshotThing>();
            if (described.FirstOrDefault() is { } own) return [new AssumedValue(null, study.ValueOf(own, property))];

            var stating = kinds.SelectMany(kind => membersOf[kind]).Distinct()
                .Select(member => things.GetValueOrDefault(member)).OfType<SnapshotThing>()
                .Where(member => HeldStudy.StatedOn(member, property) is not null)
                .OrderBy(member => member.StatedWholeNumber(Order) ?? long.MaxValue)
                .ToList();
            return [.. stating.Select(member => new AssumedValue(stating.Count > 1 ? NameOf(member) : null, HeldStudy.StatedOn(member, property)))];
        }

        ListedAssumption Listed(SnapshotThing assumption)
        {
            var status = Reached(statuses, assumption.Id).FirstOrDefault();
            return new ListedAssumption(
                NameOf(assumption), ValuesOf(assumption),
                Reached(units, assumption.Id).Where(unit => !withoutUnit.Contains(unit.Id)).Select(NameOf).FirstOrDefault(),
                status is null ? null : NameOf(status), status?.Id == unsourced,
                Words(assumption, Explanation), assumption.StatedText(WorkingNote),
                [
                    .. Reached(publications, assumption.Id)
                        .Select(publication => new ListedReference(
                            publication.StatedText(Title) ?? NameOf(publication), publication.StatedText(Address)))
                        .OrderBy(publication => publication.Title, StringComparer.InvariantCultureIgnoreCase),
                ]);
        }

        var groups = Along(Bound(LandIntakeRoles.GroupedUnder))
            .SelectMany(assumption => assumption, (assumption, group) => (Assumption: assumption.Key, Group: group))
            .GroupBy(grouped => grouped.Group, grouped => grouped.Assumption)
            .Where(group => things.ContainsKey(group.Key))
            .OrderBy(group => things[group.Key].StatedWholeNumber(Order) ?? long.MaxValue)
            .Select(group => new AssumptionGroup(NameOf(things[group.Key]),
            [
                .. group.Select(assumption => things.GetValueOrDefault(assumption)).OfType<SnapshotThing>()
                    .Select(Listed).OrderBy(assumption => assumption.Name, StringComparer.InvariantCultureIgnoreCase),
            ]));
        var states = Along(Bound(LandIntakeRoles.InState));
        var requests = states.Where(licence => things.ContainsKey(licence.Key))
            .SelectMany(licence => Reached(states, licence.Key).Where(state => state.Id != held),
                (licence, state) => new ListedDataRequest(
                    NameOf(things[licence.Key]), NameOf(state), things[licence.Key].StatedText(FormOptionsReader.TermsAddressProperty)))
            .OrderBy(request => request.Name, StringComparer.InvariantCultureIgnoreCase);
        return new StudySources([.. groups], [.. requests]);
    }
}
