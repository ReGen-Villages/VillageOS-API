using FluentAssertions;
using vos.Hypha.Tests.Https;
using vos.Hypha.Tools.Intake;
using Xunit;
using static vos.Hypha.Tests.Intake.IntakeServiceUnderTest;

namespace vos.Hypha.Tests.Intake;

public class AReadOnlyConnectionCannotSendASubmissionTests
{
    [Fact]
    public async Task It_is_offered_the_three_tools_that_read_and_neither_that_mails_a_code_nor_that_sends()
    {
        var intake = new IntakeServiceUnderTest();
        await using var server = await HttpsServerUnderTest.StartAsync(
            _ => "viewer", services => services.AddIntakeService(IntakeServiceUnderTest.Address, PublicForm, intake.Transport));
        var reading = await server.ConnectAsync(server.AccessTokenFor("x", scope: "read"));
        var writing = await server.ConnectAsync(server.AccessTokenFor("y", scope: "read write"));

        (await reading.ListToolsAsync()).Select(tool => tool.Name)
            .Should().Contain([DescribeTheForm, ReadTheState, ReadTheResult]).And.NotContain([AskForACode, SendTheForm]);
        (await writing.ListToolsAsync()).Select(tool => tool.Name).Should().Contain(SubmissionTools);
    }
}
