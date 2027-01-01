using System.Text.Json;
using FluentAssertions;
using ModelContextProtocol.Protocol;

namespace vos.Hypha.Tests;

internal static class AskingATool
{
    public static ValueTask<CallToolResult> AskAsync(
        ServerUnderTest server, string tool, params (string Name, object? Value)[] arguments) =>
        server.Client.CallToolAsync(tool, arguments.ToDictionary(argument => argument.Name, argument => argument.Value));

    public static async Task<JsonElement> AnswerAsync(
        ServerUnderTest server, string tool, params (string Name, object? Value)[] arguments)
    {
        var answer = await AskAsync(server, tool, arguments);
        answer.IsError.Should().NotBe(true, ServerUnderTest.TextOf(answer));
        return JsonSerializer.SerializeToElement(answer.StructuredContent);
    }

    public static async Task<string> RefusalAsync(
        ServerUnderTest server, string tool, params (string Name, object? Value)[] arguments)
    {
        var answer = await AskAsync(server, tool, arguments);
        answer.IsError.Should().BeTrue();
        return ServerUnderTest.TextOf(answer);
    }
}
