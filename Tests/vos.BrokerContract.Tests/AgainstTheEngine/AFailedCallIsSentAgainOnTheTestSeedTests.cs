using System.Text.Json;
using FluentAssertions;
using vos.Tests.Shared;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class AFailedCallIsSentAgainOnTheTestSeedTests
{
    private static readonly Guid SouthSlope = Guid.Parse("90598a37-60b6-5172-922b-43809f17a4b1");
    private static readonly Guid Echo = Guid.Parse("935ecacf-0bab-5e00-82d0-9d68f5843e1c");
    private static readonly Guid SouthPond = Guid.Parse("68a9268c-4e88-51a4-bb2a-5e2d5522214c");
    private static readonly Guid Notifies = Guid.Parse("56971df0-b677-5202-913c-046319ce5260");

    private const string Reason = "the service is running again";

    [FactAgainstTheEngine]
    public async Task A_failed_call_is_sent_again_only_once_it_is_agreed_to_and_keeps_the_reason()
    {
        var engine = new TheEngine { SeedFile = TestSeeds.Catchments };
        await engine.InitializeAsync();
        try
        {
            // The engine calls only the connection a predicate names along notifies, and no predicate in the seed names echo.
            var drainsInto = await engine.DeclareAsync("drainsInto");
            await engine.RelateAsync(drainsInto, Notifies, Echo);
            await engine.RelateAsync(SouthSlope, drainsInto, SouthPond);
            await using var server = await HyphaAgainstTheEngine.StartAsync(engine, "editor");
            var failed = await TheFailedCallAsync(server, _ => true, "the call along echo has failed");
            var sending = new Dictionary<string, object?> { ["record"] = failed.GetProperty("record").GetString(), ["reason"] = Reason };

            var shown = await server.CallAsync("retry_call", sending);

            shown.IsError.Should().BeFalse(shown.Text);
            shown.TextAsJson.GetProperty("change").GetProperty("service").GetString().Should().Be("Echo service");
            var untouched = await TheFailedCallAsync(server, _ => true, "the call is still failed");
            LastAttemptOf(untouched).Should().Be(LastAttemptOf(failed), "only a preview was asked for");

            sending["preview"] = false;
            sending["confirm_digest"] = shown.TextAsJson.GetProperty("digest").GetString();
            var sent = await server.CallAsync("retry_call", sending);

            sent.IsError.Should().BeFalse(sent.Text);
            var failedAgain = await TheFailedCallAsync(
                server, call => LastAttemptOf(call) != LastAttemptOf(failed), "the call was tried again and has failed again");
            failedAgain.GetProperty("record").GetString().Should().Be(failed.GetProperty("record").GetString());
            failedAgain.GetProperty("lastRetryReason").GetString().Should().Be(Reason);
        }
        finally
        {
            await engine.DisposeAsync();
        }
    }

    private static string? LastAttemptOf(JsonElement call) => call.GetProperty("lastAttemptAt").GetString();

    private static async Task<JsonElement> TheFailedCallAsync(
        HyphaAgainstTheEngine server, Func<JsonElement, bool> holds, string expectation)
    {
        JsonElement? found = null;
        await Settle.UntilAsync(
            async () =>
            {
                var answer = await server.CallAsync("show_calls", new() { ["thing"] = SouthSlope.ToString() });
                answer.IsError.Should().BeFalse(answer.Text);
                found = answer.Structured.GetProperty("calls").EnumerateArray()
                    .Where(call => call.GetProperty("state").GetString() == "Failed" && holds(call))
                    .Select(call => (JsonElement?)call.Clone()).SingleOrDefault();
                return found is not null;
            },
            expectation);
        return found!.Value;
    }
}
