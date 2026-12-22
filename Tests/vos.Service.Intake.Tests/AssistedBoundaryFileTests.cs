using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using vos.Service.Intake.Services;
using vos.Service.Shared.Roles;
using Xunit;
using static vos.Service.Intake.Tests.AssistedExchange;

namespace vos.Service.Intake.Tests;

public sealed class AssistedBoundaryFileTests : IDisposable
{
    private readonly string _unsentFolder = Path.Combine(Path.GetTempPath(), "intake-unsent-" + Guid.NewGuid().ToString("N"));
    private readonly string _documentFolder = Path.Combine(Path.GetTempPath(), "intake-documents-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        foreach (var folder in (string[])[_unsentFolder, _documentFolder])
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    private IntakeWebApplicationFactory Service(long mostSites = 2)
    {
        var declarations = ModelStub.DeclarationAnswer(DeclaredModel.Seeded()
            .Stating("SitesOfOneFileStudiedTogether", (FormOptionsReader.MostSitesProperty, mostSites))
            .Bound(LandIntakeRoles.SitesStudiedTogether, "SitesOfOneFileStudiedTogether"));
        return new IntakeWebApplicationFactory
        {
            HandlerCallback = request => ModelStub.IsDeclarationRead(request)
                ? ModelStub.Json(declarations)
                : new HttpResponseMessage(HttpStatusCode.OK),
            DocumentDirectory = _documentFolder,
            UnsentFileDirectory = _unsentFolder,
            RunsTheReclaimPass = false,
        };
    }

    private static async Task<IReadOnlyList<JsonElement>> SitesAsync(HttpClient client, Opened opened) =>
        [.. (await StateAnswerAsync(client, opened)).GetProperty("sites").EnumerateArray()];

    private static IReadOnlyList<(string Value, bool Ticked)> TickBoxes(string page) =>
        [.. Regex.Matches(page, """<input type="checkbox" name="site" value="(\d+)"( checked)?>""")
            .Select(box => (box.Groups[1].Value, box.Groups[2].Success))];

    private string[] FilesHeld() => Directory.Exists(_unsentFolder) ? Directory.GetFiles(_unsentFolder) : [];

    [Fact]
    public async Task The_page_lists_every_area_of_the_file_largest_first_with_the_largest_alone_ticked()
    {
        await using var service = Service();
        var client = service.CreateClient();
        var opened = await VerifiedAsync(service, client);

        var page = await AddedAsync(client, opened, ThreeSites);

        TickBoxes(page).Should().Equal(("0", true), ("1", false), ("2", false));
        Regex.Matches(page, "(south|west|north) field").Select(name => name.Groups[1].Value).Should().Equal("south", "west", "north");
        page.Should().Contain("hectares").And.NotContainEquivalentOf("<script").And.NotContain(opened.Handle);
        (await client.GetStringAsync(opened.Page)).Should().Be(page);
    }

    [Fact]
    public async Task An_area_with_no_name_is_said_to_have_none_and_the_areas_of_one_shape_are_numbered()
    {
        await using var service = Service();
        var client = service.CreateClient();
        var opened = await VerifiedAsync(service, client);

        var page = await AddedAsync(client, opened, Kml(Placemark(null, LargeSquare), Placemark("islands", MiddleSquare, SmallSquare)));

        page.Should().Contain("Unnamed area").And.Contain("islands 1").And.Contain("islands 2");
    }

    [Fact]
    public async Task A_name_in_the_file_is_written_into_the_page_as_text_never_as_markup()
    {
        await using var service = Service();
        var client = service.CreateClient();
        var opened = await VerifiedAsync(service, client);

        var page = await AddedAsync(client, opened, Kml(Placemark("&lt;b&gt;field&lt;/b&gt;", LargeSquare)));

        page.Should().NotContain("<b>field</b>").And.Contain("&lt;b&gt;field&lt;/b&gt;");
    }

    [Fact]
    public async Task The_assistant_reads_the_chosen_sites_in_the_order_of_the_list_and_the_page_ends()
    {
        await using var service = Service();
        var client = service.CreateClient();
        var opened = await VerifiedAsync(service, client);
        await AddedAsync(client, opened, ThreeSites);
        (await SitesAsync(client, opened)).Should().BeEmpty();

        (await ChooseAsync(client, opened, "2", "0")).StatusCode.Should().Be(HttpStatusCode.OK);

        var sites = await SitesAsync(client, opened);
        sites.Select(site => site.GetProperty("name").GetString()).Should().Equal("south field", "north field");
        sites.Select(site => site.GetProperty("corners").GetInt32()).Should().Equal(4, 4);
        sites[0].GetProperty("hectares").GetDouble().Should().BeGreaterThan(sites[1].GetProperty("hectares").GetDouble());
        (await StateAsync(client, opened)).Should().Be("verified");
        (await client.GetAsync(opened.Page)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await AddAsync(client, opened, ThreeSites)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ChooseAsync(client, opened, "1")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData]
    [InlineData("0", "1", "2")]
    [InlineData("3")]
    [InlineData("-1")]
    [InlineData("south field")]
    public async Task A_choice_of_none_of_too_many_or_of_an_area_the_file_does_not_hold_is_refused_and_the_page_asks_again(params string[] chosen)
    {
        await using var service = Service(mostSites: 2);
        var client = service.CreateClient();
        var opened = await VerifiedAsync(service, client);
        await AddedAsync(client, opened, ThreeSites);

        var answer = await ChooseAsync(client, opened, chosen);

        answer.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var page = await answer.Content.ReadAsStringAsync();
        page.Should().Contain("role=\"alert\"");
        TickBoxes(page).Should().HaveCount(3);
        (await SitesAsync(client, opened)).Should().BeEmpty();
        (await ChooseAsync(client, opened, "0", "1")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_site_ticked_twice_is_one_site()
    {
        await using var service = Service();
        var client = service.CreateClient();
        var opened = await VerifiedAsync(service, client);
        await AddedAsync(client, opened, ThreeSites);

        await ChooseAsync(client, opened, "1", "1", "1");

        (await SitesAsync(client, opened)).Should().ContainSingle();
    }

    [Fact]
    public async Task A_file_with_more_corners_in_one_shape_than_a_submission_holds_is_refused_and_the_page_states_the_limit()
    {
        await using var service = Service();
        var client = service.CreateClient();
        var opened = await VerifiedAsync(service, client);
        var corners = Enumerable.Range(0, SubmissionLimits.MostBoundaryCorners + 1)
            .Select(corner => 2 * Math.PI * corner / (SubmissionLimits.MostBoundaryCorners + 1))
            .Select(angle => FormattableString.Invariant($"{8 + Math.Cos(angle) / 100:F9},{47 + Math.Sin(angle) / 100:F9}"))
            .ToList();

        var answer = await AddAsync(client, opened, Kml(Placemark("coast", string.Join(' ', [.. corners, corners[0]]))));

        answer.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await answer.Content.ReadAsStringAsync()).Should().Contain("2,000");
    }

    [Fact]
    public async Task A_file_larger_than_the_service_takes_is_refused_and_not_kept_and_the_page_states_the_limit()
    {
        await using var service = Service();
        var client = service.CreateClient();
        var opened = await VerifiedAsync(service, client);

        var answer = await AddAsync(client, opened, new string(' ', (int)SharedDocumentService.MaximumFileBytes + 1));

        answer.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        (await answer.Content.ReadAsStringAsync()).Should().Contain("larger than 25 MB").And.Contain($"action=\"{opened.Page}/file\"");
        FilesHeld().Should().BeEmpty();
    }

    [Fact]
    public async Task While_the_model_does_not_answer_the_page_asks_to_try_again_and_keeps_the_file_already_added()
    {
        await using var service = Service();
        var client = service.CreateClient();
        var opened = await VerifiedAsync(service, client);
        await AddedAsync(client, opened, ThreeSites);
        var answering = service.HandlerCallback;
        service.HandlerCallback = _ => throw new HttpRequestException("connection refused at 10.0.0.7");
        service.Clock.Advance(HeldDeclarations.HeldFor);

        foreach (var answer in new[]
                 {
                     await client.GetAsync(opened.Page),
                     await ChooseAsync(client, opened, "0"),
                     await AddAsync(client, opened, Kml(Placemark("east field", LargeSquare))),
                 })
        {
            answer.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
            (await answer.Content.ReadAsStringAsync()).Should().Contain("Try again in a few minutes").And.NotContain("10.0.0.7");
        }

        service.HandlerCallback = answering;
        TickBoxes(await client.GetStringAsync(opened.Page)).Should().HaveCount(3);
        FilesHeld().Should().ContainSingle();
    }

    [Fact]
    public async Task The_page_opened_again_after_the_code_asks_for_a_file_and_not_for_the_code()
    {
        await using var service = Service();
        var client = service.CreateClient();
        var opened = await VerifiedAsync(service, client);

        (await client.GetStringAsync(opened.Page)).Should().Contain($"action=\"{opened.Page}/file\"").And.NotContain("name=\"code\"");
    }

    [Fact]
    public async Task No_file_is_taken_before_the_code_is_typed()
    {
        await using var service = Service();
        var client = service.CreateClient();
        var opened = await OpenAsync(client);

        var answer = await AddAsync(client, opened, ThreeSites);

        answer.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await answer.Content.ReadAsStringAsync()).Should().Contain($"action=\"{opened.Page}\"").And.Contain("name=\"code\"");
        (await ChooseAsync(client, opened, "0")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        FilesHeld().Should().BeEmpty();
    }

    [Theory]
    [InlineData("land.pdf", "not a layer file")]
    [InlineData("land.kml", "not a layer file")]
    [InlineData("land.kml", "")]
    [InlineData("land.geojson", """{"type":"Feature","properties":{"name":"well"},"geometry":{"type":"Point","coordinates":[8.1,47.2]}}""")]
    public async Task A_file_with_no_boundary_to_read_is_refused_and_not_kept_and_the_page_asks_for_another(string fileName, string text)
    {
        await using var service = Service();
        var client = service.CreateClient();
        var opened = await VerifiedAsync(service, client);

        var answer = await AddAsync(client, opened, text, fileName);

        answer.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await answer.Content.ReadAsStringAsync()).Should().Contain("role=\"alert\"").And.Contain($"action=\"{opened.Page}/file\"");
        FilesHeld().Should().BeEmpty();
        await AddedAsync(client, opened, ThreeSites);
    }

    [Fact]
    public async Task A_kept_file_has_a_name_of_the_services_own_in_a_folder_apart_from_the_attached_documents()
    {
        await using var service = Service();
        var client = service.CreateClient();
        var opened = await VerifiedAsync(service, client);

        await AddedAsync(client, opened, ThreeSites);

        var kept = FilesHeld().Should().ContainSingle().Subject;
        Path.GetFileName(kept).Should().NotContain("land").And.NotContain(opened.Handle).And.NotContain(opened.Link);
        (await File.ReadAllTextAsync(kept)).Should().Be(ThreeSites);
        Directory.Exists(_documentFolder).Should().BeFalse();
    }

    [Fact]
    public async Task Another_file_takes_the_place_of_the_first()
    {
        await using var service = Service();
        var client = service.CreateClient();
        var opened = await VerifiedAsync(service, client);
        await AddedAsync(client, opened, ThreeSites);

        TickBoxes(await AddedAsync(client, opened, Kml(Placemark("east field", LargeSquare)))).Should().HaveCount(1);

        FilesHeld().Should().ContainSingle();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_kept_file_is_removed_within_a_minute_of_its_handle_ending(bool chosen)
    {
        await using var service = Service();
        var client = service.CreateClient();
        var opened = await VerifiedAsync(service, client);
        await AddedAsync(client, opened, ThreeSites);
        if (chosen) await ChooseAsync(client, opened, "0");

        service.Clock.Advance(PageLasts - TimeSpan.FromSeconds(1));
        FilesHeld().Should().ContainSingle();

        service.Clock.Advance(TimeSpan.FromMinutes(1));
        FilesHeld().Should().BeEmpty();
    }

    [Fact]
    public async Task The_chosen_sites_are_let_go_within_a_minute_of_the_handle_ending_and_the_answer_still_says_it_ended()
    {
        await using var service = Service();
        var client = service.CreateClient();
        var opened = await VerifiedAsync(service, client);
        await AddedAsync(client, opened, ThreeSites);
        await ChooseAsync(client, opened, "0");

        service.Clock.Advance(PageLasts - TimeSpan.FromSeconds(1));
        (await SitesAsync(client, opened)).Should().ContainSingle();

        service.Clock.Advance(TimeSpan.FromMinutes(1));
        (await SitesAsync(client, opened)).Should().BeEmpty();
        (await StateAsync(client, opened)).Should().Be("ended");
    }

    [Fact]
    public async Task Starting_removes_the_files_an_earlier_run_kept_and_nothing_else()
    {
        await using (var earlier = Service())
        {
            var earlierClient = earlier.CreateClient();
            await AddedAsync(earlierClient, await VerifiedAsync(earlier, earlierClient), ThreeSites);
        }
        var notOurs = Path.Combine(_unsentFolder, "notes.txt");
        await File.WriteAllTextAsync(notOurs, "kept by a person");
        FilesHeld().Should().HaveCount(2);

        await using var service = Service();
        service.CreateClient();

        FilesHeld().Should().Equal(notOurs);
    }

    [Fact]
    public async Task Files_past_the_most_the_service_keeps_are_refused_until_there_is_room()
    {
        await using var service = Service();
        service.MostUnsentFileMegabytes = 1;
        var client = service.CreateClient();
        var opened = await VerifiedAsync(service, client);
        var other = await VerifiedAsync(service, client, OtherAddress);
        var large = ThreeSites + new string(' ', 600 * 1024);
        await AddedAsync(client, opened, large);

        var answer = await AddAsync(client, other, large);

        answer.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await answer.Content.ReadAsStringAsync()).Should().Contain("role=\"alert\"");
        FilesHeld().Should().ContainSingle();

        await AddedAsync(client, opened, ThreeSites);
        await AddedAsync(client, other, large);
    }

    [Fact]
    public async Task The_oldest_handle_is_dropped_with_its_file_when_no_more_can_be_held()
    {
        await using var service = Service();
        var client = service.CreateClient();
        var oldest = await VerifiedAsync(service, client);
        await AddedAsync(client, oldest, ThreeSites);
        service.Clock.Advance(TimeSpan.FromSeconds(1));

        Opened? next = null;
        for (var opened = 1; opened <= AssistedSubmissions.MostHeld; opened++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Route)
            {
                Content = JsonContent.Create(new { emailAddress = $"person{opened}@example.pt" }),
            };
            request.Headers.Add("X-Forwarded-For", $"203.0.{opened / 250}.{opened % 250 + 1}");
            var answer = await client.SendAsync(request);
            answer.StatusCode.Should().Be(HttpStatusCode.OK);
            next ??= await answer.Content.ReadFromJsonAsync<Opened>();
        }

        (await AskStateAsync(client, oldest.Handle)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await StateAsync(client, next!)).Should().Be("waiting");
        FilesHeld().Should().BeEmpty();
    }
}
