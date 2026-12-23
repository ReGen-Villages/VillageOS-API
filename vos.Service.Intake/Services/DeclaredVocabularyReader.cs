using vos.Service.Intake.Models;
using vos.Service.Shared;
using vos.Service.Shared.Geometry;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Intake.Services;

// The vocabularies a submitted word is resolved against, read from the model that declares them: what a
// programme allocation is for, how a parcel boundary was obtained, and what a hazard assessment is about.
//
// Nothing here names an archetype or a predicate. Each vocabulary is found through the role Thing that binds
// its archetype and each relationship through the role that binds its predicate, so a model that renamed
// either keeps answering — and a model that declares a term this service has never heard of resolves it
// anyway, which is the whole reason the terms are Things.
//
// The alternative fails quietly rather than loudly: selecting by name, a renamed archetype answers with
// an empty vocabulary, and every submission is then refused for naming a term the model was still
// holding.
public static class DeclaredVocabularyReader
{
    // The demands on the water a site harvests are not a vocabulary a submitted word is resolved against —
    // nothing in a submission names a demand — but are read the same way and for the same reason: a project
    // adding a third demand declares it in the analysis and this service is not redeployed.
    public const string ServingOrderProperty = "servingOrder";

    private static readonly (Role Role, string IdentityPrefix)[] RolesOfKindsEachStudyHolds =
    [
        (LandIntakeRoles.VillageElement, "element"), (LandIntakeRoles.AnimalHerd, "herd"), (LandIntakeRoles.Reservoir, "reservoir"),
        (LandIntakeRoles.ApartmentType, "apartmentType"), (LandIntakeRoles.FoodCoverageLevel, "foodCoverageLevel"),
        (LandIntakeRoles.SystemLand, "systemLand"),
    ];

    // The archetypes whose members a vocabulary is; the Things under them are what a submitted word resolves to.
    private static readonly Role[] TermArchetypeRoles =
    [
        LandIntakeRoles.AllocationCategory, LandIntakeRoles.BoundarySource, LandIntakeRoles.HazardType,
        LandIntakeRoles.HazardLevel, LandIntakeRoles.SoilDepth,
        LandIntakeRoles.LandCoverClass, LandIntakeRoles.SlopeClass, LandIntakeRoles.AspectDirection,
    ];

    private static readonly Role[] KindRoles =
        [LandIntakeRoles.WaterDemandComponent, .. RolesOfKindsEachStudyHolds.Select(held => held.Role)];

    private static readonly RelationshipRule CarryTheChosenAreaMethod = new() { PredicateRole = LandIntakeRoles.MeasuresAreaWith.Id };

    // The predicates a relationship to a term is written with, the archetype a study `is`, and where a site
    // sits: the root Place and the predicate that relationship is written with. Each is one Thing whose
    // identifier a relationship is written to, asked for without any members.
    private static readonly Role[] SingleThingRoles =
    [
        LandIntakeRoles.CategorizedAs, LandIntakeRoles.ObtainedBy, LandIntakeRoles.Assesses,
        LandIntakeRoles.ReportedLevel, LandIntakeRoles.SiteStudy, LandIntakeRoles.RootPlace,
        LandIntakeRoles.PlaceNesting, LandIntakeRoles.OverlayCategory,
    ];

    // Every vocabulary in one read. The role Things are asked for by identifier and their bindings followed, so
    // the snapshot says which bound Thing plays which role; the term archetypes come with their members, and
    // `is` is named so the walk from an archetype to its terms can recognise the relationships the snapshot
    // carries. Every study holds a Thing of each kind and relates to the terms, so the kinds come without their
    // members and no relationship into a term or a kind is carried.
    public static SubscriptionSelector Selector() => new()
    {
        Ids = RoleBindings.Identifiers([.. TermArchetypeRoles, .. KindRoles, .. SingleThingRoles, .. AreaMethodReader.Roles]),
        Names = [PlatformPredicates.Is, RoleBindings.BindsPredicateName],
        BoundTypes = RoleBindings.Identifiers(TermArchetypeRoles),
        BoundKinds = RoleBindings.Identifiers(KindRoles),
        Traverse = [RoleBindings.FollowBindings],
        Relationships = [new RelationshipRule { Predicate = PlatformPredicates.Is }, RoleBindings.CarryBindings, CarryTheChosenAreaMethod],
    };

    public static SubscriptionSelector AreaMethodSelector() => new()
    {
        Ids = RoleBindings.Identifiers(AreaMethodReader.Roles),
        Names = [RoleBindings.BindsPredicateName],
        Traverse = [RoleBindings.FollowBindings],
        Relationships = [RoleBindings.CarryBindings, CarryTheChosenAreaMethod],
    };

    public static DeclaredVocabulary Read(SnapshotDocument snapshot) => new(
        AllocationCategories(snapshot),
        TermsBound(snapshot, LandIntakeRoles.BoundarySource, LandIntakeRoles.ObtainedBy,
            "how a parcel boundary was obtained"),
        HazardTypes(snapshot),
        HazardLevels(snapshot),
        PlaceNesting(snapshot),
        WaterDemands(snapshot),
        Term(OneBound(snapshot, LandIntakeRoles.SiteStudy, "what a study of a site is")),
        AreaMethod(snapshot),
        TermsWhereBound(snapshot, LandIntakeRoles.SoilDepth, "the depths a site's soil is read at"),
        TermsWhereBound(snapshot, LandIntakeRoles.LandCoverClass, "the classes a site's land cover is read in"),
        TermsWhereBound(snapshot, LandIntakeRoles.SlopeClass, "the classes a site's slope is read in"),
        TermsWhereBound(snapshot, LandIntakeRoles.AspectDirection, "the directions a site's ground faces"))
    {
        KindsEachStudyHolds = KindsEachStudyHolds(snapshot),
    };

    // Every route answers a model with no usable area method as it answers any model that was never seeded.
    public static AreaMethodChoice AreaMethod(SnapshotDocument snapshot)
    {
        try
        {
            return AreaMethodReader.Read(snapshot);
        }
        catch (AreaMethodNotDeclaredException refused)
        {
            throw new ModelNotSeededError(refused.Message);
        }
    }

    // None where the model declares no such vocabulary, so a submission into it is still composed, as with water demands.
    private static DeclaredTerms? TermsWhereBound(SnapshotDocument snapshot, Role archetypeRole, string whatItDeclares) =>
        snapshot.Bound(archetypeRole).Count == 0
            ? null
            : TermsBound(snapshot, archetypeRole, LandIntakeRoles.Assesses, whatItDeclares);

    // The demands one harvest is served over, in the order it serves them. Empty where the model
    // declares none: a study then holds no demand and every coverage reads unassessed, which is the honest
    // answer for a model that does no water analysis — unlike a submitted word naming a term nothing
    // holds, where something has to say the word means nothing.
    internal static IReadOnlyList<DeclaredDemand> WaterDemands(SnapshotDocument snapshot)
    {
        var vocabulary = snapshot.Bound(LandIntakeRoles.WaterDemandComponent).SingleOrDefault();
        if (vocabulary is null) return [];

        var isEdge = PredicatesNamedIs(snapshot);
        var under = snapshot.Relationships
            .Where(edge => edge.TargetId == vocabulary.Id && isEdge.Contains(edge.PredicateId))
            .Select(edge => edge.SubjectId)
            .ToHashSet();

        return [.. snapshot.Things
            .Where(thing => thing.IsArchetype && under.Contains(thing.Id))
            .Select(thing => new DeclaredDemand(thing.Name ?? string.Empty, thing.Id, ServingOrderOf(thing)))
            .OrderBy(demand => demand.ServingOrder)
            .ThenBy(demand => demand.Name, StringComparer.Ordinal)];
    }

    // An analysis stating no order anywhere leaves every demand at nought, which serves them in the order
    // it declared them — a poor answer, and better than refusing every submission into that model.
    private static long ServingOrderOf(SnapshotThing demand) => demand.StatedWholeNumber(ServingOrderProperty) ?? 0;

    // Kinds that others refine only group the kinds below them, so a study holds none of them.
    public static IReadOnlyList<KindEachStudyHolds> KindsEachStudyHolds(SnapshotDocument snapshot)
    {
        var isEdge = PredicatesNamedIs(snapshot);
        var archetypes = snapshot.Things.Where(thing => thing.IsArchetype).Select(thing => thing.Id).ToHashSet();
        var refined = snapshot.Relationships
            .Where(edge => isEdge.Contains(edge.PredicateId) && archetypes.Contains(edge.SubjectId))
            .Select(edge => edge.TargetId)
            .ToHashSet();

        return
        [
            .. RolesOfKindsEachStudyHolds.SelectMany(held => snapshot.Bound(held.Role)
                .SelectMany(bound => ThingsBeneath(snapshot, bound.Id).Prepend(bound))
                .Where(thing => thing.IsArchetype && !refined.Contains(thing.Id))
                .DistinctBy(kind => kind.Id)
                .Select(kind => new KindEachStudyHolds(kind.Name ?? string.Empty, kind.Id, held.IdentityPrefix))
                .OrderBy(kind => kind.Name, StringComparer.Ordinal)),
        ];
    }

    private static HashSet<Guid> PredicatesNamedIs(SnapshotDocument snapshot) =>
        [.. snapshot.Things.Where(thing => string.Equals(thing.Name, PlatformPredicates.Is, StringComparison.Ordinal)).Select(thing => thing.Id)];

    // What a hazard assessment is about, offered by a form so somebody marks what they have
    // seen rather than nominating hazards from memory.
    internal static DeclaredTerms HazardTypes(SnapshotDocument snapshot) =>
        TermsBound(snapshot, LandIntakeRoles.HazardType, LandIntakeRoles.Assesses, "what a hazard assessment is about");

    // How bad a hazard is, in the words the model holds — the set a submitter picks from and
    // the set the portal's own grading resolves against.
    internal static DeclaredTerms HazardLevels(SnapshotDocument snapshot) =>
        TermsBound(snapshot, LandIntakeRoles.HazardLevel, LandIntakeRoles.ReportedLevel, "how bad a hazard is");

    // The terms where the model declares that vocabulary, and none where it does not. What a form
    // asks for: a deployment declaring no hazards draws one step fewer, the way one declaring no imagery
    // draws no map — where a submission naming a term the model does not hold is still refused, because
    // there the word is already written and something has to say it means nothing.
    internal static IReadOnlyList<DeclaredTerm> HazardTypesOrNone(SnapshotDocument snapshot) =>
        TermsOrNone(() => HazardTypes(snapshot));

    internal static IReadOnlyList<DeclaredTerm> HazardLevelsOrNone(SnapshotDocument snapshot) =>
        TermsOrNone(() => HazardLevels(snapshot));

    private static IReadOnlyList<DeclaredTerm> TermsOrNone(Func<DeclaredTerms> read)
    {
        try
        {
            return read().Terms;
        }
        catch (ModelNotSeededError)
        {
            return [];
        }
    }

    // What a programme allocation is for, which is the one vocabulary a form has to offer before anybody can fill it
    // in. A use laid over the others takes no land from them, so it has no share of the land to state.
    internal static DeclaredTerms AllocationCategories(SnapshotDocument snapshot)
    {
        var categories = TermsBound(snapshot, LandIntakeRoles.AllocationCategory, LandIntakeRoles.CategorizedAs,
            "what a programme allocation is for");
        var laidOver = snapshot.Bound(LandIntakeRoles.OverlayCategory)
            .SelectMany(kind => TermsUnder(snapshot, kind.Id))
            .Select(term => term.Id)
            .ToHashSet();
        return categories with { Terms = [.. categories.Terms.Where(term => !laidOver.Contains(term.Id))] };
    }

    // No terms to walk: a submission names no Place, so this reads the two Things a relationship is written from
    // and to. The same one-binding rule applies — two roots would put a site under a different one on
    // different submissions, and the sources selected for it would differ by run.
    private static DeclaredPlace PlaceNesting(SnapshotDocument snapshot)
    {
        const string whatItDeclares = "where a site sits";
        return new DeclaredPlace(
            Term(OneBound(snapshot, LandIntakeRoles.PlaceNesting, whatItDeclares)),
            Term(OneBound(snapshot, LandIntakeRoles.RootPlace, whatItDeclares)));
    }

    private static DeclaredTerms TermsBound(
        SnapshotDocument snapshot, Role archetypeRole, Role predicateRole, string whatItDeclares)
    {
        var archetype = OneBound(snapshot, archetypeRole, whatItDeclares);
        if (!archetype.IsArchetype)
            throw new ModelNotSeededError(
                $"the Thing the role {archetypeRole.Word} binds is not a type, so nothing can `is` it and "
                + $"{whatItDeclares} has no terms under it.");

        return new DeclaredTerms(Term(OneBound(snapshot, predicateRole, whatItDeclares)), TermsUnder(snapshot, archetype.Id));
    }

    private static DeclaredTerm Term(SnapshotThing thing) => new(thing.Name ?? string.Empty, thing.Id);

    // A model binding one role to two Things leaves nothing able to say which vocabulary a submitted word
    // belongs to, and picking either would resolve the same word two ways on two submissions.
    internal static SnapshotThing OneBound(SnapshotDocument snapshot, Role role, string whatItDeclares)
    {
        var bound = snapshot.Bound(role);
        return bound.Count switch
        {
            1 => bound[0],
            0 => throw new ModelNotSeededError(
                $"this model binds nothing to the role {role.Word}, so {whatItDeclares} is a word here and cannot be "
                + "resolved. Seed the model from the analysis templates before submitting into it."),
            _ => throw new ModelNotSeededError(
                $"this model binds the role {role.Word} to more than one Thing — "
                + string.Join(", ", bound.Select(thing => $"'{thing.Name}'"))
                + $" — so nothing can say which of them {whatItDeclares} is declared under."),
        };
    }

    // Ordered by name so two submissions refused for the same unknown word are refused in the same
    // words, whatever order the snapshot happened to carry the terms in.
    internal static List<DeclaredTerm> TermsUnder(SnapshotDocument snapshot, Guid archetypeId) =>
    [
        .. ThingsBeneath(snapshot, archetypeId)
            .Where(thing => !thing.IsArchetype)
            .Select(Term)
            .OrderBy(term => term.Name, StringComparer.Ordinal),
    ];

    private static List<SnapshotThing> ThingsBeneath(SnapshotDocument snapshot, Guid archetypeId)
    {
        var thingsById = snapshot.Things.ToDictionary(thing => thing.Id);
        var isEdge = PredicatesNamedIs(snapshot);
        var subjectsByTarget = snapshot.Relationships
            .Where(edge => isEdge.Contains(edge.PredicateId))
            .ToLookup(edge => edge.TargetId, edge => edge.SubjectId);

        var reached = new HashSet<Guid> { archetypeId };
        var frontier = new Queue<Guid>([archetypeId]);
        var beneath = new List<SnapshotThing>();

        while (frontier.Count > 0)
        {
            foreach (var subject in subjectsByTarget[frontier.Dequeue()].Where(reached.Add))
            {
                frontier.Enqueue(subject);
                if (thingsById.TryGetValue(subject, out var thing)) beneath.Add(thing);
            }
        }

        return beneath;
    }
}
