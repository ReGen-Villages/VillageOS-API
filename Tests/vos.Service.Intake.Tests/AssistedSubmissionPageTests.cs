using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using vos.Service.Intake.Models;
using Xunit;

namespace vos.Service.Intake.Tests;

public class AssistedSubmissionPageTests
{
    private const string Route = "/submissions/assisted";
    private const string StateRoute = "/submissions/assisted/state";
    private const string HandleHeader = "X-Submission-Handle";
    private const string Address = "ana.ferreira@example.pt";
    private const string OtherAddress = "joao.silva@example.pt";
    private static readonly TimeSpan PageLasts = TimeSpan.FromMinutes(30);

    private sealed record Opened(string Handle, string Page, int ValidForSeconds)
    {
        public string Link => Page.Split('/')[^1];
    }

    private static async Task<Opened> OpenAsync(HttpClient client, string emailAddress = Address)
    {
        var answer = await client.PostAsJsonAsync(Route, new { emailAddress });
        answer.StatusCode.Should().Be(HttpStatusCode.OK, await answer.Content.ReadAsStringAsync());
        return (await answer.Content.ReadFromJsonAsync<Opened>())!;
    }

    private static Task<HttpResponseMessage> TypeAsync(HttpClient client, Opened opened, string code) =>
        client.PostAsync(opened.Page, new FormUrlEncodedContent([new("code", code)]));

    private static async Task<HttpResponseMessage> AskStateAsync(HttpClient client, string? handle)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, StateRoute);
        if (handle is not null) request.Headers.Add(HandleHeader, handle);
        return await client.SendAsync(request);
    }

    private static async Task<string> StateAsync(HttpClient client, Opened opened)
    {
        var answer = await AskStateAsync(client, opened.Handle);
        answer.StatusCode.Should().Be(HttpStatusCode.OK, await answer.Content.ReadAsStringAsync());
        return (await answer.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("state").GetString()!;
    }

    [Fact]
    public async Task Asking_mails_a_code_and_answers_a_handle_a_page_and_how_long_they_last_and_never_the_code()
    {
        await using var service = new IntakeWebApplicationFactory();
        var client = service.CreateClient();

        var answer = await client.PostAsJsonAsync(Route, new { emailAddress = Address });
        var body = await answer.Content.ReadAsStringAsync();
        var opened = JsonSerializer.Deserialize<Opened>(body, JsonSerializerOptions.Web)!;

        opened.Page.Should().StartWith(Route + "/");
        opened.ValidForSeconds.Should().Be((int)PageLasts.TotalSeconds);
        body.Should().NotContain(service.Mailer.CodeSentTo(Address));
        (await StateAsync(client, opened)).Should().Be("waiting");
    }

    [Fact]
    public async Task The_handle_and_the_page_are_two_values_and_neither_does_the_work_of_the_other()
    {
        await using var service = new IntakeWebApplicationFactory();
        var client = service.CreateClient();
        var opened = await OpenAsync(client);

        opened.Page.Should().NotContain(opened.Handle);
        (await AskStateAsync(client, opened.Link)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await client.GetAsync($"{Route}/{opened.Handle}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_page_names_the_address_and_says_an_assistant_asked_and_carries_neither_script_nor_handle()
    {
        await using var service = new IntakeWebApplicationFactory();
        var client = service.CreateClient();
        var opened = await OpenAsync(client);

        var answer = await client.GetAsync(opened.Page);
        var page = await answer.Content.ReadAsStringAsync();

        answer.StatusCode.Should().Be(HttpStatusCode.OK);
        answer.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
        page.Should().Contain(Address).And.Contain("assistant").And.Contain("only if you asked");
        page.Should().NotContainEquivalentOf("<script").And.NotContain(opened.Handle);
        page.Should().NotContain(service.Mailer.CodeSentTo(Address));
    }

    [Fact]
    public async Task The_page_is_neither_kept_nor_framed_nor_named_to_another_site_and_may_run_nothing()
    {
        await using var service = new IntakeWebApplicationFactory();
        var client = service.CreateClient();
        var opened = await OpenAsync(client);

        var answer = await client.GetAsync(opened.Page);

        answer.Headers.CacheControl!.NoStore.Should().BeTrue();
        answer.Headers.GetValues("Referrer-Policy").Should().Equal("no-referrer");
        answer.Headers.GetValues("Content-Security-Policy").Single().Should()
            .Contain("default-src 'none'").And.Contain("frame-ancestors 'none'").And.Contain("form-action 'self'");
    }

    [Fact]
    public async Task An_address_is_written_into_the_page_as_text_never_as_markup()
    {
        await using var service = new IntakeWebApplicationFactory();
        var client = service.CreateClient();
        var opened = await OpenAsync(client, "<b>ana</b>@example.pt");

        (await client.GetStringAsync(opened.Page)).Should().NotContain("<b>ana</b>").And.Contain("&lt;b&gt;ana&lt;/b&gt;@example.pt");
    }

    private static async Task<string> PageReadInAsync(HttpClient client, string address, string? acceptLanguage)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        if (acceptLanguage is not null) request.Headers.Add("Accept-Language", acceptLanguage);
        return await (await client.SendAsync(request)).Content.ReadAsStringAsync();
    }

    [Theory]
    [InlineData("de", "<html lang=\"de\" dir=\"ltr\">")]
    [InlineData("es", "<html lang=\"es\" dir=\"ltr\">")]
    [InlineData("fr", "<html lang=\"fr\" dir=\"ltr\">")]
    [InlineData("it", "<html lang=\"it\" dir=\"ltr\">")]
    [InlineData("nl", "<html lang=\"nl\" dir=\"ltr\">")]
    [InlineData("ar", "<html lang=\"ar\" dir=\"rtl\">")]
    [InlineData("pt-PT, fr-CA;q=0.6, de;q=0.8", "<html lang=\"de\" dir=\"ltr\">")]
    [InlineData("pt-PT", "<html lang=\"en\" dir=\"ltr\">")]
    [InlineData(null, "<html lang=\"en\" dir=\"ltr\">")]
    public async Task The_page_is_in_the_first_language_the_browser_asks_for_that_the_pages_have(string? acceptLanguage, string opening)
    {
        await using var service = new IntakeWebApplicationFactory();
        var client = service.CreateClient();
        var opened = await OpenAsync(client);

        (await PageReadInAsync(client, opened.Page, acceptLanguage)).Should().Contain(opening);
        (await PageReadInAsync(client, $"{Route}/never-given", acceptLanguage)).Should().Contain(opening);
    }

    [Fact]
    public async Task Opening_the_page_changes_nothing()
    {
        await using var service = new IntakeWebApplicationFactory();
        var client = service.CreateClient();
        var opened = await OpenAsync(client);

        await client.GetAsync(opened.Page);

        (await StateAsync(client, opened)).Should().Be("waiting");
        (await TypeAsync(client, opened, service.Mailer.CodeSentTo(Address))).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_code_typed_on_the_page_verifies_the_handle()
    {
        await using var service = new IntakeWebApplicationFactory();
        var client = service.CreateClient();
        var opened = await OpenAsync(client);

        var answer = await TypeAsync(client, opened, service.Mailer.CodeSentTo(Address));

        answer.StatusCode.Should().Be(HttpStatusCode.OK);
        (await answer.Content.ReadAsStringAsync()).Should().Contain("type=\"file\"");
        (await StateAsync(client, opened)).Should().Be("verified");
    }

    [Fact]
    public async Task A_wrong_code_leaves_the_handle_waiting_and_the_page_asks_again()
    {
        await using var service = new IntakeWebApplicationFactory();
        var client = service.CreateClient();
        var opened = await OpenAsync(client);
        var code = service.Mailer.CodeSentTo(Address);

        var answer = await TypeAsync(client, opened, code == "000000" ? "000001" : "000000");

        answer.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await answer.Content.ReadAsStringAsync()).Should().Contain("name=\"code\"");
        (await StateAsync(client, opened)).Should().Be("waiting");
        (await TypeAsync(client, opened, code)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_code_verifies_the_handle_of_its_own_address_alone()
    {
        await using var service = new IntakeWebApplicationFactory();
        var client = service.CreateClient();
        var opened = await OpenAsync(client);
        var other = await OpenAsync(client, OtherAddress);

        await TypeAsync(client, opened, service.Mailer.CodeSentTo(Address));

        (await StateAsync(client, opened)).Should().Be("verified");
        (await StateAsync(client, other)).Should().Be("waiting");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_handle_and_the_page_end_after_half_an_hour(bool verified)
    {
        await using var service = new IntakeWebApplicationFactory();
        var client = service.CreateClient();
        var opened = await OpenAsync(client);
        if (verified) await TypeAsync(client, opened, service.Mailer.CodeSentTo(Address));

        service.Clock.Advance(PageLasts - TimeSpan.FromSeconds(1));
        (await StateAsync(client, opened)).Should().Be(verified ? "verified" : "waiting");

        service.Clock.Advance(TimeSpan.FromSeconds(2));
        (await StateAsync(client, opened)).Should().Be("ended");
        (await client.GetAsync(opened.Page)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await TypeAsync(client, opened, service.Mailer.CodeSentTo(Address))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-handle")]
    public async Task A_handle_this_service_never_gave_is_refused(string? handle)
    {
        await using var service = new IntakeWebApplicationFactory();

        (await AskStateAsync(service.CreateClient(), handle)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Requests_with_a_handle_from_one_source_are_counted_for_each_handle_and_not_for_the_source()
    {
        await using var service = new IntakeWebApplicationFactory();
        var client = service.CreateClient();
        var opened = await OpenAsync(client);
        var other = await OpenAsync(client, OtherAddress);

        for (var read = 0; read < RequestBudget.Fallback.RequestCount; read++)
        {
            (await AskStateAsync(client, opened.Handle)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await AskStateAsync(client, other.Handle)).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        (await AskStateAsync(client, opened.Handle)).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (await client.GetAsync(opened.Page)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Requests_with_a_handle_this_service_never_gave_are_counted_for_their_source()
    {
        await using var service = new IntakeWebApplicationFactory();
        var client = service.CreateClient();
        for (var read = 0; read < RequestBudget.Fallback.RequestCount; read++)
            (await AskStateAsync(client, $"never-given-{read}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        (await AskStateAsync(client, "never-given")).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Theory]
    [InlineData("ana.ferreira", RefusalCode.EmailAddressMalformed)]
    [InlineData(null, RefusalCode.EmailAddressMissing)]
    public async Task An_address_no_code_can_be_sent_to_is_refused_and_nothing_is_mailed(string? emailAddress, string code)
    {
        await using var service = new IntakeWebApplicationFactory();

        var answer = await service.CreateClient().PostAsJsonAsync(Route, new { emailAddress });

        answer.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await RefusalReading.ReadAsync(answer)).Code.Should().Be(code);
        service.Mailer.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task Codes_asked_for_by_an_assistant_and_by_the_form_share_one_limit_for_an_address()
    {
        await using var service = new IntakeWebApplicationFactory();
        var client = service.CreateClient();
        await client.PostAsJsonAsync("/submissions/verification", new { emailAddress = Address });
        for (var sent = 1; sent < AddressVerification.CodesPerAddress; sent++) await OpenAsync(client);

        var answer = await client.PostAsJsonAsync(Route, new { emailAddress = Address });

        answer.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        service.Mailer.Sent.Should().HaveCount(AddressVerification.CodesPerAddress);
    }

    [Fact]
    public async Task A_code_that_could_not_be_mailed_opens_nothing_and_costs_the_address_nothing()
    {
        await using var service = new IntakeWebApplicationFactory();
        var client = service.CreateClient();
        service.Mailer.Refuses = new InvalidOperationException("The mail server is down.");
        for (var attempt = 0; attempt < AddressVerification.CodesPerAddress; attempt++)
            (await client.PostAsJsonAsync(Route, new { emailAddress = Address })).StatusCode
                .Should().Be(HttpStatusCode.ServiceUnavailable);

        service.Mailer.Refuses = null;

        await OpenAsync(client);
    }
}
