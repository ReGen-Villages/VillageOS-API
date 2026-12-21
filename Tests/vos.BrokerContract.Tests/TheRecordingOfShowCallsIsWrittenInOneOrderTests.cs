using System.Text.Json.Nodes;
using FluentAssertions;
using vos.BrokerContract.Tests.AgainstTheEngine;
using Xunit;

namespace vos.BrokerContract.Tests;

public class TheRecordingOfShowCallsIsWrittenInOneOrderTests
{
    private const string SouthSlope = "90598a37-60b6-5172-922b-43809f17a4b1";
    private const string SouthPond = "68a9268c-4e88-51a4-bb2a-5e2d5522214c";
    private const string NorthPond = "11164076-43eb-5f34-a338-bf1bc10b7dbb";
    private const string DrainsInto = "77707b88-fbc1-5594-947b-7085701148f9";

    [Fact]
    public void Two_starts_whose_answers_differ_only_in_order_and_in_the_identifiers_the_engine_makes_write_the_same_text()
    {
        var once = Recording(toSouthPond: "11111111-1111-4111-8111-111111111111", toNorthPond: "22222222-2222-4222-8222-222222222222",
            madeBy: "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");
        var again = Recording(toSouthPond: "ffffffff-ffff-4fff-8fff-ffffffffffff", toNorthPond: "eeeeeeee-eeee-4eee-8eee-eeeeeeeeeeee",
            madeBy: "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb", inTheOtherOrder: true);

        TheReadsOfShowCallsAreRecordedTests.Written(again).Should().Be(TheReadsOfShowCallsAreRecordedTests.Written(once));
    }

    private static JsonObject Recording(string toSouthPond, string toNorthPond, string madeBy, bool inTheOtherOrder = false)
    {
        string[] InOrder(params string[] each) => inTheOtherOrder ? [.. Enumerable.Reverse(each)] : each;
        JsonNode Relationship(string id, string target) => new JsonObject
        {
            ["Id"] = id, ["SubjectId"] = SouthSlope, ["PredicateId"] = DrainsInto, ["TargetId"] = target, ["MadeBy"] = madeBy,
        };
        JsonNode Selection() => new JsonObject
        {
            ["watermark"] = 1,
            ["snapshot"] = new JsonObject
            {
                ["things"] = new JsonArray(new JsonObject
                {
                    ["Id"] = SouthSlope, ["Name"] = "Ålvik south slope",
                    ["Relationships"] = new JsonArray([.. InOrder(toSouthPond, toNorthPond).Select(id => (JsonNode)id)]),
                }),
                ["relationships"] = new JsonArray([.. InOrder(toSouthPond, toNorthPond)
                    .Select(id => Relationship(id, id == toSouthPond ? SouthPond : NorthPond))]),
            },
        };
        JsonNode Selector() => new JsonObject { ["ids"] = new JsonArray([.. InOrder(SouthSlope, DrainsInto).Select(id => (JsonNode)id)]) };

        return new JsonObject
        {
            ["firstSelection"] = Selection(),
            ["secondSelection"] = Selection(),
            ["relationships"] = new JsonObject(InOrder(toSouthPond, toNorthPond)
                .Select(id => KeyValuePair.Create(id, (JsonNode?)new JsonObject { ["Id"] = id, ["MadeBy"] = madeBy }))),
            ["firstSelector"] = Selector(),
            ["secondSelector"] = Selector(),
        };
    }
}
