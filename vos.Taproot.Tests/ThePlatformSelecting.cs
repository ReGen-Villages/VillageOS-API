using System.Text.Json;
using System.Text.Json.Nodes;
using Moq;

namespace vos.Taproot.Tests;

// What POST /api/snapshots answers for the two reads find relationships makes: the relationships touching the
// Things asked for, and then, where relationships are declined, exactly the Things asked for.
public static class ThePlatformSelecting
{
    private static readonly Guid APredicate = Guid.NewGuid();

    public static void Answers(Mock<MyceliumClient> mycelium, Func<string> relationships, Func<string> things) =>
        mycelium.Setup(client => client.ReadSelectionAsync(It.IsAny<JsonNode>()))
            .ReturnsAsync((JsonNode selector) => Answer(selector, relationships(), things()));

    public static JsonElement Answer(JsonNode selector, string relationships, string things)
    {
        var asked = selector["ids"]!.AsArray().Select(id => id!.GetValue<string>())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool IsAsked(JsonNode? holder, string field) => holder![field]?.GetValue<string>() is { } id && asked.Contains(id);

        var declinesRelationships = selector["includeRelationships"]?.GetValue<bool>() == false;
        var answeredThings = JsonNode.Parse(things)!.AsArray()
            .Where(thing => declinesRelationships && IsAsked(thing, "Id"))
            .Select(thing => thing!.DeepClone());
        var answeredRelationships = JsonNode.Parse(relationships)!.AsArray()
            .Where(each => !declinesRelationships && (IsAsked(each, "SubjectId") || IsAsked(each, "TargetId")))
            .Select(each =>
            {
                var answered = each!.DeepClone();
                answered["PredicateId"] ??= APredicate.ToString();
                return answered;
            });

        return JsonSerializer.SerializeToElement(new JsonObject
        {
            ["snapshot"] = new JsonObject
            {
                ["things"] = new JsonArray([.. answeredThings]),
                ["relationships"] = new JsonArray([.. answeredRelationships]),
            },
        });
    }
}
