using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Web;
using FluentAssertions;
using vos.Hypha.Registry;
using Xunit;
using static vos.Hypha.Tests.AThingsRelationshipsAreListedAndWalkedTests;
using static vos.Hypha.Tests.ServerUnderTest;

namespace vos.Hypha.Tests;

public class AThingIsReadAsItWasTests
{
    private const string FirstOfMarch = "2026-03-01";

    // Answers a Thing at an instant as the platform does: its own values and the kinds' values it replaced, never a kind's own.
    internal sealed class APast
    {
        private readonly Dictionary<Guid, JsonObject> _held = [];
        private readonly HashSet<Guid> _deletedSince = [];
        private readonly Dictionary<Guid, JsonObject> _propertiesNow = [];
        private readonly List<(Guid Id, Guid Subject, Guid Predicate, Guid Target)> _everRelated = [];

        public bool LeavesOlderChangesOut { get; set; }

        public AModelHeld Now { get; } = new();

        public List<(Guid Thing, string At, bool Retracted)> Asked { get; } = [];

        public Guid Held(string name, params (string Property, JsonNode? Value)[] values)
        {
            var id = Now.Thing(name);
            _held[id] = Then(id, name, values);
            return id;
        }

        public Guid HeldAndDeletedSince(string name, params (string Property, JsonNode? Value)[] values)
        {
            var id = Guid.NewGuid();
            _held[id] = Then(id, name, values);
            _deletedSince.Add(id);
            return id;
        }

        public void Related(Guid subject, Guid predicate, Guid target) =>
            RelatedThen(subject, predicate, target, RelatedAtAnotherTime(subject, predicate, target));

        public void RelatedThenAndNotListedAsAChange(Guid subject, Guid predicate, Guid target) =>
            RelatedThen(subject, predicate, target, Guid.NewGuid());

        public Guid RelatedAtAnotherTime(Guid subject, Guid predicate, Guid target)
        {
            var id = Guid.NewGuid();
            _everRelated.Add((id, subject, predicate, target));
            return id;
        }

        private void RelatedThen(Guid subject, Guid predicate, Guid target, Guid id)
        {
            JsonObject Each() => new()
            {
                ["Id"] = id.ToString(), ["SubjectId"] = subject.ToString(),
                ["PredicateId"] = predicate.ToString(), ["TargetId"] = target.ToString(),
            };
            if (_held.TryGetValue(subject, out var from)) from["OutgoingRelationships"]!.AsArray().Add(Each());
            if (_held.TryGetValue(target, out var to)) to["IncomingRelationships"]!.AsArray().Add(Each());
        }

        private string Changes(JsonNode asked)
        {
            HashSet<Guid> Named(string list) => [.. asked[list]!.AsArray().Select(id => id!.GetValue<Guid>())];
            var (things, predicates) = (Named("Things"), Named("Predicates"));
            asked["Since"]!.GetValue<string>().Should().Be("0001-01-01T00:00:00.0000000Z");
            return new JsonObject
            {
                ["More"] = LeavesOlderChangesOut,
                ["Changes"] = new JsonArray([.. _everRelated
                    .Where(each => things.Contains(each.Subject) && predicates.Contains(each.Predicate))
                    .Select(each => new JsonObject
                    {
                        ["At"] = "2026-01-01T00:00:00Z", ["ThingId"] = each.Subject.ToString(), ["ThingName"] = "", ["Property"] = null,
                        ["Before"] = null, ["After"] = null,
                        ["Relationship"] = new JsonObject
                        {
                            ["Id"] = each.Id.ToString(), ["PredicateId"] = each.Predicate.ToString(),
                            ["TargetId"] = each.Target.ToString(), ["TargetName"] = "", ["Withdrawn"] = false,
                        },
                    })]),
            }.ToJsonString();
        }

        public void Replaced(Guid thing, Guid kind, string kindName, string property, JsonNode value) =>
            _held[thing]["InheritedOverrides"]![kind.ToString()] = new JsonObject
            {
                ["SourceId"] = kind.ToString(), ["SourceName"] = kindName,
                ["Properties"] = new JsonObject { [property] = value }, ["Inherited"] = new JsonObject(),
            };

        public void WorkedOut(Guid thing, string property)
        {
            if (!_propertiesNow.TryGetValue(thing, out var properties)) _propertiesNow[thing] = properties = [];
            properties[property] = new JsonObject { ["Value"] = 99, ["Type"] = "vos.DerivedDecimal", ["IsInherited"] = false };
        }

        private static JsonObject Then(Guid id, string name, (string Property, JsonNode? Value)[] values) => new()
        {
            ["Id"] = id.ToString(), ["Name"] = name,
            ["Properties"] = new JsonObject([.. values.Select(value => KeyValuePair.Create(value.Property, value.Value))]),
            ["InheritedOverrides"] = new JsonObject(),
            ["OutgoingRelationships"] = new JsonArray(), ["IncomingRelationships"] = new JsonArray(),
        };

        public HttpResponseMessage Answer(HttpRequestMessage request)
        {
            var segments = request.RequestUri!.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var asked = HttpUtility.ParseQueryString(request.RequestUri.Query);
            if (segments is ["api", "things", var thing] && asked["timestamp"] is { } at)
            {
                var id = Guid.Parse(thing);
                var retracted = asked["retracted"] == "true";
                Asked.Add((id, at, retracted));
                return _held.TryGetValue(id, out var held) && (retracted || !_deletedSince.Contains(id))
                    ? Json(held.ToJsonString())
                    : new HttpResponseMessage(HttpStatusCode.NotFound);
            }
            if (segments is ["api", "things", var holder, "properties"] && _propertiesNow.TryGetValue(Guid.Parse(holder), out var properties))
                return Json(properties.ToJsonString());
            if (segments is ["api", "temporal", "changes"])
                return Json(Changes(JsonNode.Parse(request.Content!.ReadAsStringAsync().Result)!));

            return Now.Answer(request) ?? new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }

    internal static Task<ServerUnderTest> ServerOn(APast past) => StartAsync(MyceliumFor(() => "viewer", past.Answer));

    private static Task<JsonElement> ReadAsync(ServerUnderTest server, params (string Name, object? Value)[] arguments) =>
        AskingATool.AnswerAsync(server, "read_at", arguments);

    private static Task<string> RefusalAsync(ServerUnderTest server, params (string Name, object? Value)[] arguments) =>
        AskingATool.RefusalAsync(server, "read_at", arguments);

    private static IEnumerable<(string? Name, string Value, string? From)> Values(JsonElement read) =>
        read.GetProperty("properties").EnumerateArray().Select(property => (
            property.GetProperty("name").GetString(), property.GetProperty("value").ToString(),
            property.GetProperty("inheritedFromName").GetString()));

    internal static (APast Past, Guid Reservoir) AReservoirOfTwoKinds()
    {
        var past = new APast();
        var store = past.Held("Water store", ("material", "earth"), ("capacityM3", 100));
        var kind = past.Held("Reservoir", ("capacityM3", 5000));
        var reservoir = past.Held("North reservoir", ("quantity", 1200));
        past.Related(kind, past.Now.Is, store);
        past.Related(reservoir, past.Now.Is, kind);
        return (past, reservoir);
    }

    [Fact]
    public async Task A_Thing_is_answered_with_its_own_values_and_those_of_each_kind_above_it_at_the_same_instant()
    {
        var (past, reservoir) = AReservoirOfTwoKinds();
        await using var server = await ServerOn(past);

        var read = await ReadAsync(server, ("thing", "North reservoir"), ("at", FirstOfMarch));

        read.GetProperty("id").GetGuid().Should().Be(reservoir);
        read.GetProperty("name").GetString().Should().Be("North reservoir");
        read.GetProperty("at").GetDateTime().ToUniversalTime().Should().Be(new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));
        Values(read).Should().BeEquivalentTo(
            [("quantity", "1200", null), ("capacityM3", "5000", "Reservoir"), ("material", "earth", "Water store")],
            "the nearest kind decides a value two kinds state");
        past.Asked.Should().HaveCount(3).And.OnlyContain(asked => asked.At == "2026-03-01T00:00:00.0000000Z" && !asked.Retracted);
    }

    [Fact]
    public async Task A_value_the_Thing_held_in_place_of_its_kinds_is_the_one_answered()
    {
        var (past, reservoir) = AReservoirOfTwoKinds();
        var kind = past.Held("Lined reservoir", ("lining", "clay"));
        past.Related(reservoir, past.Now.Is, kind);
        past.Replaced(reservoir, kind, "Lined reservoir", "lining", "concrete");
        await using var server = await ServerOn(past);

        var read = await ReadAsync(server, ("thing", reservoir.ToString()), ("at", FirstOfMarch));

        Values(read).Where(value => value.Name == "lining").Should().Equal(("lining", "concrete", "Lined reservoir"));
    }

    [Fact]
    public async Task A_worked_out_figure_is_named_and_never_given_a_value()
    {
        var (past, reservoir) = AReservoirOfTwoKinds();
        var full = past.Held("Filled store", ("fillPercent", 24));
        past.Related(reservoir, past.Now.Is, full);
        past.WorkedOut(reservoir, "fillPercent");
        await using var server = await ServerOn(past);

        var read = await ReadAsync(server, ("thing", reservoir.ToString()), ("at", FirstOfMarch));

        read.GetProperty("keepsNoPastValue").EnumerateArray().Select(name => name.GetString()).Should().Equal("fillPercent");
        Values(read).Should().NotContain(value => value.Name == "fillPercent");
    }

    [Fact]
    public async Task The_relationships_it_had_are_named_by_predicate_direction_and_far_end_and_cut_to_the_limit()
    {
        var (past, reservoir) = AReservoirOfTwoKinds();
        var feeds = past.Held("feeds");
        past.Related(past.Held("Upper spring"), feeds, reservoir);
        past.Related(past.HeldAndDeletedSince("Old spring"), feeds, reservoir);
        await using var server = await ServerOn(past);

        var whole = await ReadAsync(server, ("thing", reservoir.ToString()), ("at", FirstOfMarch));
        var cut = await ReadAsync(server, ("thing", reservoir.ToString()), ("at", FirstOfMarch), ("limit", 2));

        whole.GetProperty("relationships").EnumerateArray().Select(each => (
                each.GetProperty("predicate").GetString(), each.GetProperty("direction").GetString(), each.GetProperty("thingName").GetString()))
            .Should().BeEquivalentTo(
                new (string?, string?, string?)[]
                    { ("is", "outgoing", "Reservoir"), ("feeds", "incoming", "Upper spring"), ("feeds", "incoming", null) },
                "a Thing deleted since is not named");
        whole.GetProperty("moreRelationshipsExist").GetBoolean().Should().BeFalse();
        cut.GetProperty("relationships").GetArrayLength().Should().Be(2);
        cut.GetProperty("moreRelationshipsExist").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task A_Thing_deleted_since_is_found_only_when_deleted_Things_are_asked_for()
    {
        var (past, _) = AReservoirOfTwoKinds();
        var kind = past.Held("Pond", ("depth", 2));
        var pond = past.HeldAndDeletedSince("Mill pond", ("quantity", 40));
        past.Related(pond, past.Now.Is, kind);
        past.WorkedOut(kind, "fillPercent");
        await using var server = await ServerOn(past);

        var refusal = await RefusalAsync(server, ("thing", pond.ToString()), ("at", FirstOfMarch));
        var read = await ReadAsync(server, ("thing", pond.ToString()), ("at", FirstOfMarch), ("retracted", true));

        refusal.Should().Contain("retracted");
        Values(read).Should().BeEquivalentTo([("quantity", "40", (string?)null), ("depth", "2", "Pond")]);
        read.GetProperty("keepsNoPastValue").EnumerateArray().Select(name => name.GetString()).Should().Equal("fillPercent");
    }

    [Fact]
    public async Task A_kind_deleted_since_is_said_to_be_missing_from_the_answer()
    {
        var (past, reservoir) = AReservoirOfTwoKinds();
        past.Related(reservoir, past.Now.Is, past.HeldAndDeletedSince("Former kind", ("lining", "clay")));
        await using var server = await ServerOn(past);

        var read = await ReadAsync(server, ("thing", reservoir.ToString()), ("at", FirstOfMarch));

        Values(read).Should().NotContain(value => value.Name == "lining");
        read.GetProperty("notes").EnumerateArray().Should().ContainSingle().Which.GetString().Should().Contain("retracted");
    }

    [Fact]
    public async Task Two_kinds_above_each_other_in_a_circle_are_each_read_once()
    {
        var past = new APast();
        var first = past.Held("First", ("a", 1));
        var second = past.Held("Second", ("b", 2));
        past.Related(first, past.Now.Is, second);
        past.Related(second, past.Now.Is, first);
        await using var server = await ServerOn(past);

        var read = await ReadAsync(server, ("thing", first.ToString()), ("at", FirstOfMarch));

        Values(read).Select(value => value.Name).Should().Equal("a", "b");
        past.Asked.Should().HaveCount(2);
    }

    private const string Phone = "020 7946 0123";

    private static (APast Past, Guid ContactKind) AModelMarkingContactsAsPersonal()
    {
        var past = new APast();
        var contactKind = past.Held("Contact");
        var binds = past.Now.Thing("binds");
        past.Now.Relate(past.Now.Thing("personalDetail", PersonalDetails.Role), binds, contactKind);
        past.RelatedAtAnotherTime(PersonalDetails.Role, binds, contactKind);
        return (past, contactKind);
    }

    private static Guid ADeletedVisitor(APast past)
    {
        var visitor = past.HeldAndDeletedSince("Rowan", ("phone", Phone));
        past.Related(visitor, past.Now.Is, past.Held("Visitor"));
        return visitor;
    }

    private static async Task<string> RefusalToReadTheDeletedAsync(APast past, Guid thing)
    {
        await using var server = await ServerOn(past);
        var refusal = await RefusalAsync(server, ("thing", thing.ToString()), ("at", FirstOfMarch), ("retracted", true));
        refusal.Should().NotContain(Phone).And.NotContain("Rowan");
        return refusal;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_deleted_Thing_that_became_a_personal_detail_only_later_is_withheld(bool throughAKindDeletedSince)
    {
        var (past, contactKind) = AModelMarkingContactsAsPersonal();
        var visitor = ADeletedVisitor(past);
        var between = past.HeldAndDeletedSince("Site contact");
        past.RelatedAtAnotherTime(between, past.Now.Is, contactKind);
        past.RelatedAtAnotherTime(visitor, past.Now.Is, throughAKindDeletedSince ? between : contactKind);

        (await RefusalToReadTheDeletedAsync(past, visitor)).Should().Contain(PersonalDetails.Refusal);
    }

    [Fact]
    public async Task A_deleted_Thing_of_a_kind_that_is_no_longer_marked_personal_is_withheld()
    {
        var past = new APast();
        var contactKind = past.Held("Contact");
        past.RelatedAtAnotherTime(PersonalDetails.Role, past.Now.Thing("binds"), contactKind);
        var contact = past.HeldAndDeletedSince("Rowan", ("phone", Phone));
        past.Related(contact, past.Now.Is, contactKind);

        (await RefusalToReadTheDeletedAsync(past, contact)).Should().Contain(PersonalDetails.Refusal);
    }

    [Fact]
    public async Task A_deleted_Thing_that_never_was_a_personal_detail_is_answered_where_the_model_marks_them()
    {
        var (past, _) = AModelMarkingContactsAsPersonal();
        var visitor = ADeletedVisitor(past);
        await using var server = await ServerOn(past);

        var read = await ReadAsync(server, ("thing", visitor.ToString()), ("at", FirstOfMarch), ("retracted", true));

        Values(read).Should().Equal(("phone", Phone, null));
    }

    [Fact]
    public async Task A_deleted_Thing_is_withheld_where_the_list_of_its_kinds_was_cut()
    {
        var (past, _) = AModelMarkingContactsAsPersonal();
        past.LeavesOlderChangesOut = true;

        (await RefusalToReadTheDeletedAsync(past, ADeletedVisitor(past))).Should().Contain("cannot be told");
    }

    [Fact]
    public async Task A_deleted_Thing_is_withheld_where_the_list_lacks_a_kind_it_had_at_the_instant()
    {
        var (past, _) = AModelMarkingContactsAsPersonal();
        var visitor = ADeletedVisitor(past);
        past.RelatedThenAndNotListedAsAChange(visitor, past.Now.Is, past.Held("Guest"));

        (await RefusalToReadTheDeletedAsync(past, visitor)).Should().Contain("cannot be told");
    }

    [Fact]
    public async Task A_deleted_Thing_is_withheld_where_a_kind_deleted_since_has_no_kind_listed()
    {
        var (past, _) = AModelMarkingContactsAsPersonal();
        var visitor = ADeletedVisitor(past);
        past.Related(visitor, past.Now.Is, past.HeldAndDeletedSince("Former kind"));

        (await RefusalToReadTheDeletedAsync(past, visitor)).Should().Contain("cannot be told");
    }

    [Fact]
    public async Task A_personal_detail_is_withheld_in_the_past_too()
    {
        var (past, contactKind) = AModelMarkingContactsAsPersonal();
        var contact = past.Held("Rowan", ("phone", Phone));
        past.Now.Relate(contact, past.Now.Is, contactKind);
        await using var server = await ServerOn(past);

        var refusal = await RefusalAsync(server, ("thing", contact.ToString()), ("at", FirstOfMarch));

        refusal.Should().Contain(PersonalDetails.Refusal).And.NotContain(Phone);
        past.Asked.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_deleted_personal_detail_is_withheld(bool throughAnotherKind)
    {
        var (past, contactKind) = AModelMarkingContactsAsPersonal();
        var contact = past.HeldAndDeletedSince("Rowan", ("phone", Phone));
        var between = past.Held("Site contact");
        past.Related(contact, past.Now.Is, throughAnotherKind ? between : contactKind);
        past.Related(between, past.Now.Is, contactKind);
        await using var server = await ServerOn(past);

        var refusal = await RefusalAsync(server, ("thing", contact.ToString()), ("at", FirstOfMarch), ("retracted", true));

        refusal.Should().Contain(PersonalDetails.Refusal).And.NotContain(Phone).And.NotContain("Rowan");
    }

    [Fact]
    public async Task A_deleted_Thing_of_no_kind_is_withheld_where_the_model_marks_personal_details()
    {
        var (past, _) = AModelMarkingContactsAsPersonal();
        var contact = past.HeldAndDeletedSince("Rowan", ("phone", Phone));
        await using var server = await ServerOn(past);

        var refusal = await RefusalAsync(server, ("thing", contact.ToString()), ("at", FirstOfMarch), ("retracted", true));

        refusal.Should().Contain("cannot be told").And.NotContain(Phone).And.NotContain("Rowan");
    }

    [Fact]
    public async Task A_relationship_to_a_personal_detail_does_not_name_it()
    {
        var (past, contactKind) = AModelMarkingContactsAsPersonal();
        var contact = past.Held("Rowan", ("phone", Phone));
        past.Now.Relate(contact, past.Now.Is, contactKind);
        var project = past.Held("Hill farm project");
        past.Related(project, past.Held("names"), contact);
        await using var server = await ServerOn(past);

        var read = await ReadAsync(server, ("thing", project.ToString()), ("at", FirstOfMarch));

        read.GetProperty("relationships")[0].GetProperty("thingName").GetString().Should().Be(PersonalDetails.Withheld);
    }

    [Fact]
    public async Task An_instant_that_cannot_be_read_is_refused_and_nothing_is_asked()
    {
        var (past, reservoir) = AReservoirOfTwoKinds();
        await using var server = await ServerOn(past);

        var refusal = await RefusalAsync(server, ("thing", reservoir.ToString()), ("at", "last spring"));

        refusal.Should().Contain("last spring").And.Contain("2026-01-15");
        past.Asked.Should().BeEmpty();
    }
}
