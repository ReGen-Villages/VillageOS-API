using System.Text.Json;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.Service.Tributary.Helpers;

namespace vos.Service.Tributary.Tests;

public static class HazardRelatedModel
{
    public const string SourceRole = "hazardAssessmentDataSource";
    public const string ContactRole = "hazardAssessmentContact";
    public const string TextType = "vos.String";

    public static readonly Guid Is = Guid.NewGuid();
    public static readonly Guid Binds = Guid.NewGuid();
    public static readonly Guid GradedFrom = Guid.NewGuid();
    public static readonly Guid ContactedThrough = Guid.NewGuid();
    public static readonly Guid AssessmentKind = Guid.NewGuid();
    public static readonly Guid SourceKind = Guid.NewGuid();
    public static readonly Guid ContactKind = Guid.NewGuid();
    public static readonly Guid Assessment = Guid.NewGuid();

    public static SnapshotThing Thing(Guid id, string name) =>
        new(id, name, false,
            new Dictionary<string, SnapshotProperty>(), new Dictionary<string, InheritedPropertySet>(), [], []);

    private static SnapshotThing KindDeclaring(Guid id, string name, params string[] textValues) =>
        Thing(id, name) with
        {
            Properties = textValues.ToDictionary(
                value => value,
                _ => new SnapshotProperty(JsonSerializer.SerializeToElement<string?>(null), TextType, null)),
        };

    public static SnapshotRelationship Edge(Guid subject, Guid predicate, Guid target) =>
        new(Guid.NewGuid(), null, subject, predicate, target,
            new Dictionary<string, SnapshotProperty>(), new Dictionary<string, InheritedPropertySet>(), []);

    public static SnapshotDocument Model(params SnapshotRelationship[] more) =>
        new(0,
            [
                Thing(Is, PlatformPredicates.Is), Thing(Binds, RoleBindings.BindsPredicateName),
                Thing(GradedFrom, "gradedFrom"), Thing(ContactedThrough, "contactedThrough"),
                Thing(RoleIdentity.Of(SourceRole), SourceRole), Thing(RoleIdentity.Of(ContactRole), ContactRole),
                Thing(AssessmentKind, "HazardAssessment"),
                KindDeclaring(SourceKind, "HazardDataSource", "ownerOrganisation", "detailAddress"),
                KindDeclaring(ContactKind, "HazardContact", "webAddress", "phoneNumber", "emailAddress"),
                Thing(Assessment, "Flood at the site"),
            ],
            [
                Edge(Assessment, Is, AssessmentKind),
                Edge(RoleIdentity.Of(SourceRole), Binds, GradedFrom),
                Edge(RoleIdentity.Of(ContactRole), Binds, ContactedThrough),
                Edge(AssessmentKind, GradedFrom, SourceKind),
                Edge(AssessmentKind, ContactedThrough, ContactKind),
                .. more,
            ]);

    public static readonly IReadOnlyDictionary<string, RelatedKind> Kinds = new Dictionary<string, RelatedKind>
    {
        [SourceRole] = new(GradedFrom, SourceKind),
        [ContactRole] = new(ContactedThrough, ContactKind),
    };
}
