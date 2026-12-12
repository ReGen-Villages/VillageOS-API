using System.Text.Json.Nodes;

namespace vos.Hypha.Tests.Pages;

internal static class HandMadePages
{
    public const string FirstPageId = "00000000-0000-4000-8000-000000000101";
    public const string SecondPageId = "00000000-0000-4000-8000-000000000102";

    public const string IsId = "00000000-0000-4000-8000-000000000001";
    public const string BindsId = "00000000-0000-4000-8000-000000000002";
    public const string PredicateKind = "00000000-0000-4000-8000-000000000012";

    private const string PageRoleId = "a18768bc-b4e7-513c-864f-842d674c1858";
    private const string PredicateRoleId = "86743302-6588-5a93-b6a5-0dde78b092c1";
    private const string RoleKind = "00000000-0000-4000-8000-000000000011";
    private const string PageKind = "00000000-0000-4000-8000-000000000013";

    public static string Selection(params (string Id, string Name, string Description)[] pages) =>
        Selected(bindsThePageRole: true, [], [], pages);

    public static string SelectionWith(
        IEnumerable<JsonObject> moreThings, IEnumerable<(string Subject, string Predicate, string Target)> moreRelationships,
        params (string Id, string Name, string Description)[] pages) =>
        Selected(bindsThePageRole: true, moreThings, moreRelationships, pages);

    public static string SelectionBindingNoKindToThePageRole() => Selected(bindsThePageRole: false, [], [], []);

    public static JsonObject Thing(string id, string name, bool isKind = false, JsonObject? properties = null) => new()
    {
        ["Id"] = id, ["Name"] = name, ["IsArchetype"] = isKind, ["Properties"] = properties ?? new JsonObject(),
        ["DerivedProperties"] = null, ["InheritedOverrides"] = null, ["States"] = new JsonArray(), ["Relationships"] = new JsonArray(),
    };

    private static JsonObject Relates(int number, string subject, string predicate, string target) => new()
    {
        ["Id"] = $"00000000-0000-4000-9000-{number:D12}", ["Name"] = null, ["SubjectId"] = subject, ["PredicateId"] = predicate,
        ["TargetId"] = target, ["Properties"] = new JsonObject(), ["InheritedOverrides"] = null, ["States"] = new JsonArray(),
    };

    private static string Selected(
        bool bindsThePageRole, IEnumerable<JsonObject> moreThings, IEnumerable<(string Subject, string Predicate, string Target)> moreRelationships,
        (string Id, string Name, string Description)[] pages)
    {
        var things = new JsonArray(
            Thing(PageRoleId, "Page"), Thing(PredicateRoleId, "Predicate"), Thing(IsId, "is"), Thing(BindsId, "binds"),
            Thing(RoleKind, "Role", isKind: true), Thing(PredicateKind, "Predicate", isKind: true), Thing(PageKind, "Page", isKind: true));
        var relationships = new JsonArray(
            Relates(1, PageRoleId, IsId, RoleKind), Relates(2, PredicateRoleId, IsId, RoleKind),
            Relates(4, PredicateRoleId, BindsId, PredicateKind),
            Relates(5, IsId, IsId, PredicateKind), Relates(6, BindsId, IsId, PredicateKind));
        if (bindsThePageRole) relationships.Add(Relates(3, PageRoleId, BindsId, PageKind));
        foreach (var (id, name, description) in pages)
        {
            things.Add(Thing(id, name, properties: new JsonObject { ["specification"] = new JsonObject { ["typeInfo"] = "vos.String", ["value"] = description } }));
            relationships.Add(Relates(relationships.Count + 1, id, IsId, PageKind));
        }
        foreach (var thing in moreThings) things.Add(thing);
        foreach (var (subject, predicate, target) in moreRelationships) relationships.Add(Relates(relationships.Count + 1, subject, predicate, target));
        return new JsonObject { ["things"] = things, ["relationships"] = relationships }.ToJsonString();
    }
}
