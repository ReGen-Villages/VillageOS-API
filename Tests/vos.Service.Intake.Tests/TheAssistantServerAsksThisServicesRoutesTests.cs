extern alias hypha;

using System.Net;
using FluentAssertions;
using hypha::vos.Hypha.Tools.Intake;
using vos.Service.Intake.Models;
using vos.Service.Shared.Roles;
using Xunit;
using static vos.Service.Intake.Tests.AssistedExchange;

namespace vos.Service.Intake.Tests;

// Runs the assistant server's own client against this service, so a changed route, header or field fails here.
public sealed class TheAssistantServerAsksThisServicesRoutesTests : IDisposable
{
    private readonly IntakeWebApplicationFactory _service = new()
    {
        HandlerCallback = _ => ModelStub.Json(ModelStub.DeclarationAnswer(DeclaredModel.Seeded())),
    };

    public void Dispose()
    {
        _service.Dispose();
        if (Directory.Exists(_service.UnsentFileDirectory)) Directory.Delete(_service.UnsentFileDirectory, recursive: true);
    }

    private IntakeClient TheAssistantServersClient() => new("http://localhost", _service.Server.CreateHandler());

    [Fact]
    public async Task The_form_is_read_with_its_fields_and_the_words_they_take()
    {
        var form = await TheAssistantServersClient().ReadFormAsync(CancellationToken.None);

        form.GetProperty("fields").GetArrayLength().Should().Be(SubmissionLimits.Fields.Count);
        form.GetProperty("boundarySources").GetArrayLength().Should().BePositive();
        form.GetProperty("areaMethod").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task A_code_is_asked_for_and_the_state_follows_what_the_person_does_on_the_page()
    {
        var client = TheAssistantServersClient();
        using var browser = _service.CreateClient();

        var asked = await client.AskForACodeAsync(Address, CancellationToken.None);
        asked.Status.Should().Be((int)HttpStatusCode.OK);
        var opened = new Opened(
            asked.Body.GetProperty("handle").GetString()!, asked.Body.GetProperty("page").GetString()!,
            asked.Body.GetProperty("validForSeconds").GetInt32());

        (await client.ReadStateAsync(opened.Handle, CancellationToken.None)).Body.GetProperty("state").GetString().Should().Be("waiting");
        await TypeAsync(browser, opened, _service.Mailer.CodeSentTo(Address));
        (await client.ReadStateAsync(opened.Handle, CancellationToken.None)).Body.GetProperty("state").GetString().Should().Be("verified");
    }

    [Fact]
    public async Task A_form_and_a_reading_of_the_result_reach_their_routes_under_the_handle()
    {
        var client = TheAssistantServersClient();
        using var browser = _service.CreateClient();
        var opened = await VerifiedAsync(_service, browser);

        var sent = await client.SendAsync(opened.Handle, new { surprise = true }, CancellationToken.None);
        var read = await client.ReadFindingsAsync(
            opened.Handle, "no reference", Address, Guid.NewGuid(), CancellationToken.None);

        sent.Body.GetProperty("code").GetString().Should().Be(RefusalCode.SubmissionUnreadable);
        read.Body.GetProperty("code").GetString().Should().Be(RefusalCode.PageNotOffered);
    }

    [Fact]
    public void The_pages_the_assistant_server_names_are_pages_this_service_offers() =>
        IntakeTools.Pages.Values.Should().BeSubsetOf(LandIntakeRoles.SubmitterPages);
}
