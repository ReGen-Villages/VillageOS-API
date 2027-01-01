using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using vos.Service.Intake.Models;
using vos.Service.Intake.Services;
using vos.Service.Shared.Roles;
using Xunit;
using static vos.Service.Intake.Tests.AssistedExchange;

namespace vos.Service.Intake.Tests;

public sealed class AssistedSendingTests : IDisposable
{
    private readonly string _unsentFolder = Path.Combine(Path.GetTempPath(), "intake-unsent-" + Guid.NewGuid().ToString("N"));
    private readonly string _documentFolder = Path.Combine(Path.GetTempPath(), "intake-documents-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        foreach (var folder in (string[])[_unsentFolder, _documentFolder])
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    private sealed record Written(string Name, string Text);

    private sealed class Broker(bool declaresAPlaceForAFile = true)
    {
        private readonly string _declarations = ModelStub.DeclarationAnswer(
            declaresAPlaceForAFile
                ? WithoutAPlaceForAFile()
                    .WithArchetype("SharedDocument").Bound(LandIntakeRoles.SharedDocument, "SharedDocument")
                    .With("shares").Bound(LandIntakeRoles.Shares, "shares")
                : WithoutAPlaceForAFile());

        private static DeclaredModel WithoutAPlaceForAFile() => DeclaredModel.Seeded()
            .Stating("SitesOfOneFileStudiedTogether", (FormOptionsReader.MostSitesProperty, 5L))
            .Bound(LandIntakeRoles.SitesStudiedTogether, "SitesOfOneFileStudiedTogether");

        private readonly List<Written> _written = [];

        public Func<Written, HttpResponseMessage?> OnWrite { get; set; } = _ => null;

        public IReadOnlyList<string> Submissions => [.. _written.Where(IsASubmission).Select(written => written.Text)];
        public int FilesAttached => _written.Count(written => !IsASubmission(written));

        public static bool IsASubmission(Written written) => written.Name != "shared document";

        public HttpResponseMessage Answer(HttpRequestMessage request)
        {
            if (ModelStub.IsFragment(request))
            {
                var text = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                using var fragment = JsonDocument.Parse(text);
                var written = new Written(fragment.RootElement.GetProperty("Name").GetString()!, text);
                if (OnWrite(written) is { } refused) return refused;
                _written.Add(written);
                return ModelStub.Json("{}");
            }
            if (!ModelStub.IsDeclarationRead(request)) return ModelStub.Holds(request);
            return ModelStub.Json(ContactAskedFor(request) is { } contact
                ? BrokerSnapshot.WithTwoSubmissions().Thing(contact, "Contact", properties: new Dictionary<string, object>
                {
                    [FindingsReader.EmailAddressProperty] = new { typeInfo = "vos.String", value = Address },
                }).Opened()
                : _declarations);
        }

        private static Guid? ContactAskedFor(HttpRequestMessage request)
        {
            using var selector = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            return selector.RootElement.TryGetProperty("ids", out var ids) && ids is { ValueKind: JsonValueKind.Array }
                   && ids.GetArrayLength() == 1
                ? ids[0].GetGuid()
                : null;
        }
    }

    private IntakeWebApplicationFactory Service(Broker broker) => new()
    {
        HandlerCallback = broker.Answer,
        DocumentDirectory = _documentFolder,
        UnsentFileDirectory = _unsentFolder,
        RunsTheReclaimPass = false,
    };

    private static void AllowSubmissions(IntakeWebApplicationFactory service, int count)
    {
        var budgets = service.Services.GetRequiredService<RequestBudgets>();
        budgets.Replace(budgets.Current with { Submissions = new RequestBudget(count, TimeSpan.FromHours(1)) });
    }

    private static readonly object TheProject = new { name = "Willow Bend Regeneration" };

    private static object Contact(string emailAddress = Address) => new { name = "Ana Ferreira", emailAddress };

    private static readonly object AForm = new { project = TheProject, contact = Contact() };

    private static readonly object ADrawnParcel = new
    {
        boundarySource = WillowBend.Word("generated-from-stated-area"),
        boundary = new[]
        {
            new { latitude = 39.4988, longitude = -8.4168 }, new { latitude = 39.5036, longitude = -8.4168 },
            new { latitude = 39.5036, longitude = -8.4106 }, new { latitude = 39.4988, longitude = -8.4106 },
        },
    };

    private static readonly object AFormWithItsOwnBoundary =
        new { project = TheProject, contact = Contact(), site = new { name = "Willow Bend" }, parcel = ADrawnParcel };

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string? handle, object form)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/submissions") { Content = JsonContent.Create(form) };
        if (handle is not null) request.Headers.Add(HandleHeader, handle);
        return await client.SendAsync(request);
    }

    private static async Task<IReadOnlyList<JsonElement>> SubmissionsAsync(HttpResponseMessage answer) =>
        [.. JsonSerializer.Deserialize<JsonElement>(await answer.Content.ReadAsStringAsync()).GetProperty("submissions").EnumerateArray()];

    private static async Task<IReadOnlyList<bool>> SentAsync(HttpResponseMessage answer) =>
        [.. (await SubmissionsAsync(answer)).Select(submission => submission.GetProperty("sent").GetBoolean())];

    private const string NoPlaceForAFile = "The file was not kept: the model declares no place for one.";

    private static IEnumerable<string?> WhyFilesWereNotKept(IEnumerable<JsonElement> submissions) =>
        submissions.Select(submission => submission.GetProperty("fileNotKept").GetString());

    private static async Task<Opened> WithSitesChosenAsync(
        IntakeWebApplicationFactory service, HttpClient client, string file, params string[] sites)
    {
        var opened = await VerifiedAsync(service, client);
        await AddedAsync(client, opened, file);
        (await ChooseAsync(client, opened, sites)).StatusCode.Should().Be(HttpStatusCode.OK);
        return opened;
    }

    private static string Stated(string property, string number) =>
        $"\"{property}\":{{\"typeInfo\":\"{VosTypeNames.Double}\",\"value\":{number}";

    private int UnsentFiles() => Directory.Exists(_unsentFolder) ? Directory.GetFiles(_unsentFolder).Length : 0;

    [Fact]
    public async Task Each_chosen_site_is_a_submission_of_its_own_with_its_name_its_border_and_the_file()
    {
        var broker = new Broker();
        await using var service = Service(broker);
        var client = service.CreateClient();
        var opened = await WithSitesChosenAsync(service, client, ThreeSites, "0", "1");

        var answer = await SendAsync(client, opened.Handle, AForm);

        answer.StatusCode.Should().Be(HttpStatusCode.OK, await answer.Content.ReadAsStringAsync());
        var submissions = await SubmissionsAsync(answer);
        submissions.Select(submission => submission.GetProperty("name").GetString()).Should().Equal("south field", "west field");
        submissions.Should().OnlyContain(submission => submission.GetProperty("sent").GetBoolean());
        WhyFilesWereNotKept(submissions).Should().OnlyContain(reason => reason == null);
        broker.Submissions.Should().HaveCount(2);
        broker.Submissions[0].Should().Contain("south field").And.Contain(Stated("latitude", "47.22"));
        broker.Submissions[1].Should().Contain("west field").And.Contain(Stated("latitude", "47.21")).And.Contain(Stated("longitude", "8.31"));
        broker.Submissions.Should().OnlyContain(submission => submission.Contains(WillowBend.Word("imported-from-file")));

        foreach (var reference in submissions.Select(submission => submission.GetProperty("reference").GetString()!))
            Directory.GetFiles(Path.Combine(_documentFolder, reference)).Should().ContainSingle();
        UnsentFiles().Should().Be(0);
        (await StateAnswerAsync(client, opened)).GetProperty("sites").EnumerateArray()
            .Should().OnlyContain(site => site.GetProperty("sent").GetBoolean());
    }

    [Theory]
    [InlineData("Oasis", "Oasis")]
    [InlineData(null, "Willow Bend Regeneration")]
    public async Task An_area_with_no_name_takes_the_sites_name_or_else_the_projects(string? siteName, string expected)
    {
        var broker = new Broker();
        await using var service = Service(broker);
        var client = service.CreateClient();
        var opened = await WithSitesChosenAsync(service, client, Kml(Placemark(null, LargeSquare)), "0");

        var answer = await SendAsync(client, opened.Handle,
            new { project = TheProject, contact = Contact(), site = new { name = siteName } });

        answer.StatusCode.Should().Be(HttpStatusCode.OK, await answer.Content.ReadAsStringAsync());
        broker.Submissions.Should().ContainSingle().Which.Should().Contain($"{expected} Parcel-01");
    }

    [Fact]
    public async Task A_refusal_on_the_second_of_three_sites_leaves_the_first_sent_and_sending_again_sends_only_the_rest()
    {
        var broker = new Broker();
        await using var service = Service(broker);
        var client = service.CreateClient();
        AllowSubmissions(service, 1);
        var opened = await WithSitesChosenAsync(service, client, ThreeSites, "0", "1", "2");

        var refused = await SendAsync(client, opened.Handle, AForm);

        refused.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        refused.Headers.RetryAfter!.Delta.Should().Be(TimeSpan.FromHours(1));
        (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be(RefusalCode.TooManyRequests);
        (await SentAsync(refused)).Should().Equal(true, false, false);
        UnsentFiles().Should().Be(1);

        AllowSubmissions(service, 3);
        var sent = await SendAsync(client, opened.Handle, AForm);

        (await SentAsync(sent)).Should().Equal(true, true, true);
        broker.Submissions.Should().HaveCount(3);
        broker.Submissions.Count(submission => submission.Contains("south field")).Should().Be(1);
        broker.FilesAttached.Should().Be(3);
        UnsentFiles().Should().Be(0);
    }

    [Fact]
    public async Task A_file_that_could_not_be_attached_is_attached_by_sending_again_and_the_submission_is_not_written_twice()
    {
        var broker = new Broker { OnWrite = written => Broker.IsASubmission(written) ? null : new(HttpStatusCode.InternalServerError) };
        await using var service = Service(broker);
        var client = service.CreateClient();
        var opened = await WithSitesChosenAsync(service, client, ThreeSites, "0");

        var refused = await SendAsync(client, opened.Handle, AForm);

        refused.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await SentAsync(refused)).Should().Equal(false);
        UnsentFiles().Should().Be(1);

        broker.OnWrite = _ => null;
        (await SentAsync(await SendAsync(client, opened.Handle, AForm))).Should().Equal(true);

        broker.Submissions.Should().ContainSingle();
        broker.FilesAttached.Should().Be(1);
        UnsentFiles().Should().Be(0);
    }

    [Fact]
    public async Task When_the_model_stops_answering_part_way_the_answer_says_which_were_sent_and_sending_again_sends_only_the_rest()
    {
        var broker = new Broker
        {
            OnWrite = written => written.Text.Contains("west field")
                ? throw new HttpRequestException("connection refused at 10.0.0.7")
                : (HttpResponseMessage?)null,
        };
        await using var service = Service(broker);
        var client = service.CreateClient();
        AllowSubmissions(service, 5);
        var opened = await WithSitesChosenAsync(service, client, ThreeSites, "0", "1", "2");

        var stopped = await SendAsync(client, opened.Handle, AForm);

        stopped.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await stopped.Content.ReadAsStringAsync()).Should().Contain("cannot accept submissions").And.NotContain("10.0.0.7");
        (await SentAsync(stopped)).Should().Equal(true, false, false);
        UnsentFiles().Should().Be(1);

        broker.OnWrite = _ => null;
        (await SentAsync(await SendAsync(client, opened.Handle, AForm))).Should().Equal(true, true, true);

        broker.Submissions.Should().HaveCount(3);
        broker.FilesAttached.Should().Be(3);
        UnsentFiles().Should().Be(0);
    }

    [Fact]
    public async Task Where_the_model_declares_no_place_for_a_file_each_site_is_sent_and_the_answer_says_its_file_was_not_kept_and_why()
    {
        var broker = new Broker(declaresAPlaceForAFile: false);
        await using var service = Service(broker);
        var client = service.CreateClient();
        AllowSubmissions(service, 1);
        var opened = await WithSitesChosenAsync(service, client, ThreeSites, "0", "1");

        var stopped = await SendAsync(client, opened.Handle, AForm);

        (await SentAsync(stopped)).Should().Equal(true, false);
        WhyFilesWereNotKept(await SubmissionsAsync(stopped)).Should().Equal(NoPlaceForAFile, null);

        AllowSubmissions(service, 2);
        var sent = await SendAsync(client, opened.Handle, AForm);

        (await SentAsync(sent)).Should().Equal(true, true);
        WhyFilesWereNotKept(await SubmissionsAsync(sent)).Should().Equal(NoPlaceForAFile, NoPlaceForAFile);
        WhyFilesWereNotKept((await StateAnswerAsync(client, opened)).GetProperty("sites").EnumerateArray())
            .Should().Equal(NoPlaceForAFile, NoPlaceForAFile);
        broker.Submissions.Should().HaveCount(2);
        broker.FilesAttached.Should().Be(0);
        UnsentFiles().Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_page_says_that_the_file_will_not_be_kept_only_where_the_model_declares_no_place_for_one(bool declaresAPlace)
    {
        await using var service = Service(new Broker(declaresAPlace));
        var client = service.CreateClient();
        var opened = await VerifiedAsync(service, client);

        foreach (var page in new[]
                 {
                     await AddedAsync(client, opened, ThreeSites),
                     await client.GetStringAsync(opened.Page),
                     await (await ChooseAsync(client, opened, "9")).Content.ReadAsStringAsync(),
                 })
            page.Contains("the file itself will not be kept").Should().Be(!declaresAPlace);
    }

    [Fact]
    public async Task A_form_with_its_own_boundary_and_no_file_is_sent_once_and_the_page_ends()
    {
        var broker = new Broker();
        await using var service = Service(broker);
        var client = service.CreateClient();
        var opened = await VerifiedAsync(service, client);

        var first = await SubmissionsAsync(await SendAsync(client, opened.Handle, AFormWithItsOwnBoundary));
        var second = await SubmissionsAsync(await SendAsync(client, opened.Handle, AFormWithItsOwnBoundary));

        second.Single().GetProperty("reference").GetString().Should().Be(first.Single().GetProperty("reference").GetString());
        broker.Submissions.Should().ContainSingle();
        (await client.GetAsync(opened.Page)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_refused_form_leaves_the_page_open_for_a_file()
    {
        var broker = new Broker();
        await using var service = Service(broker);
        var client = service.CreateClient();
        var opened = await VerifiedAsync(service, client);

        var refused = await SendAsync(client, opened.Handle, AForm);

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await RefusalReading.ReadAsync(refused)).Code.Should().Be(RefusalCode.FieldMissing);
        await AddedAsync(client, opened, ThreeSites);
        (await ChooseAsync(client, opened, "0")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await SendAsync(client, opened.Handle, AForm)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Nothing_is_sent_before_the_code_under_an_unknown_handle_or_after_the_handle_ends()
    {
        var broker = new Broker();
        await using var service = Service(broker);
        var client = service.CreateClient();
        var waiting = await OpenAsync(client, OtherAddress);
        var ended = await VerifiedAsync(service, client);

        await RefusedAsync(waiting.Handle, RefusalCode.AddressNotVerified);
        await RefusedAsync(ended.Link, RefusalCode.TicketMissing);
        service.Clock.Advance(PageLasts);
        await RefusedAsync(ended.Handle, RefusalCode.TicketExpired);
        broker.Submissions.Should().BeEmpty();

        async Task RefusedAsync(string handle, string code)
        {
            var refused = await SendAsync(client, handle, AFormWithItsOwnBoundary);
            refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await RefusalReading.ReadAsync(refused)).Code.Should().Be(code);
        }
    }

    [Fact]
    public async Task A_form_naming_another_address_than_the_verified_one_is_refused()
    {
        var broker = new Broker();
        await using var service = Service(broker);
        var client = service.CreateClient();
        var opened = await VerifiedAsync(service, client);

        var refused = await SendAsync(client, opened.Handle,
            new { project = TheProject, contact = Contact(OtherAddress), site = new { name = "Willow Bend" }, parcel = ADrawnParcel });

        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await RefusalReading.ReadAsync(refused)).Code.Should().Be(RefusalCode.AddressNotVerified);
        broker.Submissions.Should().BeEmpty();
    }

    [Fact]
    public async Task Nothing_is_sent_while_the_person_has_a_file_there_and_no_site_ticked()
    {
        var broker = new Broker();
        await using var service = Service(broker);
        var client = service.CreateClient();
        var opened = await VerifiedAsync(service, client);
        await AddedAsync(client, opened, ThreeSites);

        var refused = await SendAsync(client, opened.Handle, AFormWithItsOwnBoundary);

        refused.StatusCode.Should().Be(HttpStatusCode.Conflict);
        broker.Submissions.Should().BeEmpty();
    }

    [Fact]
    public async Task A_second_sending_is_refused_while_the_first_is_under_way()
    {
        var broker = new Broker();
        await using var service = Service(broker);
        var client = service.CreateClient();
        var opened = await WithSitesChosenAsync(service, client, ThreeSites, "0", "1");
        HttpStatusCode? second = null;
        broker.OnWrite = _ =>
        {
            second ??= SendAsync(client, opened.Handle, AForm).GetAwaiter().GetResult().StatusCode;
            return null;
        };

        (await SentAsync(await SendAsync(client, opened.Handle, AForm))).Should().Equal(true, true);

        second.Should().Be(HttpStatusCode.Conflict);
        broker.Submissions.Should().HaveCount(2);
    }

    [Theory]
    [InlineData("the handle ends")]
    [InlineData("the handle is dropped")]
    public async Task A_file_is_kept_until_the_sending_that_reads_it_is_over(string during)
    {
        var broker = new Broker();
        await using var service = Service(broker);
        var client = service.CreateClient();
        var opened = await WithSitesChosenAsync(service, client, ThreeSites, "0", "1");
        broker.OnWrite = _ =>
        {
            if (during == "the handle ends") service.Clock.Advance(PageLasts + TimeSpan.FromMinutes(1));
            else
                for (var other = 0; other < AssistedSubmissions.MostHeld; other++)
                    service.Services.GetRequiredService<AssistedSubmissions>().Open($"person{other}@example.pt");
            broker.OnWrite = _ => null;
            return null;
        };

        (await SentAsync(await SendAsync(client, opened.Handle, AForm))).Should().Equal(true, true);

        broker.FilesAttached.Should().Be(2);
        UnsentFiles().Should().Be(0);
    }

    [Fact]
    public async Task The_result_is_read_under_the_handle_of_the_address_that_submission_names()
    {
        await using var service = new IntakeWebApplicationFactory
        {
            HandlerCallback = request =>
            {
                if (request.RequestUri!.AbsolutePath.EndsWith("/ranges", StringComparison.Ordinal))
                    return ModelStub.Json("""{"ThingId":"x","ThingName":"Study","OwnRanges":[],"InheritedRanges":[]}""");
                if (!ModelStub.IsDeclarationRead(request)) return new HttpResponseMessage(HttpStatusCode.OK);
                using var selector = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
                var model = BrokerSnapshot.WithTwoSubmissions();
                return ModelStub.Json(BrokerSnapshot.RootedAt(selector.RootElement) is { } site ? model.OpenedReaching(site) : model.Opened());
            },
            UnsentFileDirectory = _unsentFolder,
        };
        var client = service.CreateClient();
        var address = BrokerSnapshot.AddressOn("Willow Bend");
        var waiting = await OpenAsync(client, address);

        (await FindingsAsync(client, waiting.Handle, address)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await TypeAsync(client, waiting, service.Mailer.CodeSentTo(address))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await FindingsAsync(client, waiting.Handle, address)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await FindingsAsync(client, waiting.Handle, BrokerSnapshot.AddressOn("Alder Rise"))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private static async Task<HttpResponseMessage> FindingsAsync(HttpClient client, string handle, string emailAddress)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/submissions/findings")
        {
            Content = JsonContent.Create(new
            {
                submissionId = WillowBend.SubmissionId, emailAddress, page = LandIntakeRoles.SubmitterProDataPage.Id,
            }),
        };
        request.Headers.Add(HandleHeader, handle);
        return await client.SendAsync(request);
    }
}
