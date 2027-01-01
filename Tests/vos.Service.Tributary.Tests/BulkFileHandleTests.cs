using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using Xunit;
using static vos.Service.Tributary.Tests.MyceliumStub;

namespace vos.Service.Tributary.Tests;

// One file for many Things the model already holds: a zip archive whose lines are kept by a text they hold, and readings
// that each land on the Thing whose stated property is the reading's name.
public class BulkFileHandleTests : IDisposable
{
    private const string Wanted = "{\"code\":\"POL\",\"kind\":\"electricity\",\"changed\":\"2026-11-19T14:18:37-05:00\",\"value\":166.2}";
    private const string WantedOfNobody = "{\"code\":\"WORL\",\"kind\":\"electricity\",\"changed\":\"2026-11-19T14:18:37-05:00\",\"value\":29678.1}";
    private const string Other = "{\"code\":\"POL\",\"kind\":\"coal\",\"changed\":\"2026-11-19T14:18:37-05:00\",\"value\":9.9}";

    private const string Properties = """
    {
      "Endpoint.url":               {"Value":"https://bulk.test/file.zip"},
      "Endpoint.httpMethod":        {"Value":"GET"},
      "Endpoint.timeout":           {"Value":900},
      "Endpoint.cacheTtl":          {"Value":"300"},
      "Endpoint.keepsLinesHolding": {"Value":"\"kind\":\"electricity\""},
      "Endpoint.responseTransform": {"Value":"[$.{\"name\": code, \"properties\": {\"use\": value}, \"observedAt\": changed}]"}
    }
    """;

    private static readonly Guid FoundByRole = RoleIdentity.Of("foundBy");

    private readonly string _cacheDirectory = Path.Combine(Path.GetTempPath(), "vos-bulk-file-tests", Guid.NewGuid().ToString("N"));
    private readonly Guid _endpoint = Guid.NewGuid();
    private readonly Guid _placeKind = Guid.NewGuid();
    private readonly Guid _poland = Guid.NewGuid();

    private readonly List<(Guid Thing, string Body)> _observed = [];
    private readonly List<string> _fragments = [];
    private int _downloads;

    public void Dispose()
    {
        if (Directory.Exists(_cacheDirectory)) Directory.Delete(_cacheDirectory, recursive: true);
    }

    private static byte[] Zipped(params string[] lines)
    {
        using var archive = new MemoryStream();
        using (var zip = new ZipArchive(archive, ZipArchiveMode.Create, leaveOpen: true))
        using (var writer = new StreamWriter(zip.CreateEntry("file.txt").Open(), new UTF8Encoding(false)))
            foreach (var line in lines)
                writer.WriteLine(line);
        return archive.ToArray();
    }

    private static HttpResponseMessage Snapshot(IEnumerable<string> things, IEnumerable<string> edges) =>
        Json("{\"watermark\":0,\"snapshot\":{\"watermark\":0,\"things\":[" + string.Join(",", things)
            + "],\"relationships\":[" + string.Join(",", edges) + "]}}");

    private static string Stating(Guid id, string name, string property, string text) =>
        "{\"id\":\"" + id + "\",\"name\":\"" + name + "\",\"isArchetype\":false,\"properties\":{\"" + property
        + "\":{\"value\":\"" + text + "\",\"typeInfo\":\"vos.String\",\"mode\":null}},\"states\":[],\"relationships\":[]}";

    private HttpResponseMessage TheRegistration(bool kindRequiresTheLinesToKeep)
    {
        var (binds, isPredicate, observed, entityKind, foundBy) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var (readsBodyAs, cachesBy, zippedLines, diskCache, code) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        return Snapshot(
            [
                Thing(_endpoint, "EP"), Thing(binds, RoleBindings.BindsPredicateName), Thing(isPredicate, "is"),
                Thing(observed, "observed"), Thing(LandIntakeRoles.Observed.Id, "Observed"),
                Thing(entityKind, "entityKind"), Thing(LandIntakeRoles.EntityKind.Id, "EntityKind"), Thing(_placeKind, "Place"),
                Thing(foundBy, "foundBy"), Thing(FoundByRole, "FoundBy"), Stating(code, "Place code", "namedProperty", "code"),
                Thing(readsBodyAs, EndpointKindRoles.ResponseBody), Thing(zippedLines, "ZippedLinesResponse", kindRequiresTheLinesToKeep ? ["keepsLinesHolding"] : []),
                Thing(cachesBy, EndpointKindRoles.Caching), Thing(diskCache, "DiskCache", "cacheTtl"),
            ],
            [
                Edge(LandIntakeRoles.Observed.Id, binds, observed), Edge(LandIntakeRoles.EntityKind.Id, binds, entityKind),
                Edge(FoundByRole, binds, foundBy), Edge(_endpoint, entityKind, _placeKind), Edge(_endpoint, foundBy, code),
                Edge(_endpoint, readsBodyAs, zippedLines), Edge(_endpoint, cachesBy, diskCache),
            ]);
    }

    private async Task<TributaryWebApplicationFactory> FactoryAsync(
        Func<HttpResponseMessage> file, string properties = Properties, Func<HttpResponseMessage>? onWrite = null,
        Func<HttpResponseMessage>? onReadOfThePlaces = null, Func<HttpResponseMessage>? onRelate = null, bool kindRequiresTheLinesToKeep = true,
        params (Guid Id, string Code)[] morePlaces)
    {
        var factory = new TributaryWebApplicationFactory { CacheDirectory = _cacheDirectory };
        await factory.InitializeAsync();
        factory.HandlerCallback = request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.RequestUri.Host == "bulk.test")
            {
                _downloads++;
                return file();
            }
            var body = request.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? "";
            if (request.Method == HttpMethod.Post && path == "/api/snapshots")
                return body.Contains(_placeKind.ToString(), StringComparison.OrdinalIgnoreCase)
                    ? onReadOfThePlaces?.Invoke() ?? Snapshot(morePlaces.Prepend((_poland, "POL")).Select(place => Stating(place.Item1, "Place " + place.Item2, "code", place.Item2)), [])
                    : TheRegistration(kindRequiresTheLinesToKeep);
            if (request.Method == HttpMethod.Post && path == "/api/model/fragment")
            {
                if (onRelate is not null) return onRelate();
                lock (_fragments) _fragments.Add(body);
                return Json("{\"relationshipsCreated\":1}");
            }
            if (request.Method == HttpMethod.Post && path.EndsWith("/observations", StringComparison.Ordinal))
            {
                if (onWrite is not null) return onWrite();
                lock (_observed) _observed.Add((Guid.Parse(path.Split('/')[3]), body));
                return Json("""{"accepted":1}""");
            }
            return RouteFindThing(request, _endpoint, "EP") ?? RouteEffectiveProperties(request, _endpoint, properties)
                ?? new HttpResponseMessage(HttpStatusCode.NotFound);
        };
        return factory;
    }

    private static HttpResponseMessage AZipOf(params string[] lines) => Binary(Zipped(lines), "application/x-zip-compressed");

    [Fact]
    public async Task A_kept_line_lands_on_the_Thing_whose_stated_property_is_its_name_and_nothing_is_created()
    {
        await using var factory = await FactoryAsync(() => AZipOf(Other, Wanted, WantedOfNobody));
        using var client = factory.CreateClient();

        var answer = await client.PostAsJsonAsync("/handle", new { endpointName = "EP" });

        answer.StatusCode.Should().Be(HttpStatusCode.OK, await answer.Content.ReadAsStringAsync());
        var (thing, body) = _observed.Should().ContainSingle().Subject;
        thing.Should().Be(_poland);
        body.Should().Contain("166.2").And.NotContain("9.9");
        body.Should().Contain("2026-11-19T19:18:37", "a reading is dated with the instant the file states");
        _fragments.Should().NotContain(fragment => fragment.Contains("WORL"), "a name the model holds nowhere is left out");
    }

    [Fact]
    public async Task The_Thing_is_related_to_the_registration_that_wrote_onto_it()
    {
        await using var factory = await FactoryAsync(() => AZipOf(Wanted));
        using var client = factory.CreateClient();

        await client.PostAsJsonAsync("/handle", new { endpointName = "EP" });

        _fragments.Should().Contain(fragment =>
            fragment.Contains(_endpoint.ToString()) && fragment.Contains(_poland.ToString()));
    }

    [Fact]
    public async Task A_name_two_Things_state_is_left_out()
    {
        await using var factory = await FactoryAsync(() => AZipOf(Wanted), morePlaces: (Guid.NewGuid(), "POL"));
        using var client = factory.CreateClient();

        var answer = await client.PostAsJsonAsync("/handle", new { endpointName = "EP" });

        answer.StatusCode.Should().Be(HttpStatusCode.OK, await answer.Content.ReadAsStringAsync());
        _observed.Should().BeEmpty();
    }

    [Fact]
    public async Task A_second_call_reads_the_kept_lines_from_disk()
    {
        await using var factory = await FactoryAsync(() => AZipOf(Other, Wanted));
        using var client = factory.CreateClient();

        await client.PostAsJsonAsync("/handle", new { endpointName = "EP" });
        await client.PostAsJsonAsync("/handle", new { endpointName = "EP" });

        _downloads.Should().Be(1);
        _observed.Should().HaveCount(2);
        Directory.EnumerateFiles(_cacheDirectory, "*", SearchOption.AllDirectories).Select(File.ReadAllText)
            .Should().ContainSingle(kept => kept.Contains("electricity")).Which.Should().NotContain("coal");
    }

    [Fact]
    public async Task A_file_that_is_no_archive_is_told_and_not_kept()
    {
        await using var factory = await FactoryAsync(() => Binary(Encoding.UTF8.GetBytes("<html>moved</html>"), "text/html"));
        using var client = factory.CreateClient();

        var first = await client.PostAsJsonAsync("/handle", new { endpointName = "EP" });
        var second = await client.PostAsJsonAsync("/handle", new { endpointName = "EP" });

        first.StatusCode.Should().Be(HttpStatusCode.BadGateway);
        second.StatusCode.Should().Be(HttpStatusCode.BadGateway);
        _downloads.Should().Be(2, "an answer that could not be read is asked for again");
        _observed.Should().BeEmpty();
    }

    [Fact]
    public async Task A_provider_that_refuses_is_answered_in_its_own_words()
    {
        await using var factory = await FactoryAsync(() =>
            new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("no automated access", Encoding.UTF8, "text/plain") });
        using var client = factory.CreateClient();

        var answer = await client.PostAsJsonAsync("/handle", new { endpointName = "EP" });

        answer.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await answer.Content.ReadAsStringAsync()).Should().Contain("no automated access");
    }

    [Fact]
    public async Task A_registration_that_does_not_say_which_lines_to_keep_is_refused_before_the_call()
    {
        await using var factory = await FactoryAsync(() => AZipOf(Wanted), Properties.Replace("Endpoint.keepsLinesHolding", "Endpoint.somethingElse"));
        using var client = factory.CreateClient();

        var answer = await client.PostAsJsonAsync("/handle", new { endpointName = "EP" });

        answer.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await answer.Content.ReadAsStringAsync()).Should().Contain("keepsLinesHolding");
        _downloads.Should().Be(0);
    }

    [Fact]
    public async Task A_write_the_broker_has_no_room_for_can_be_tried_again()
    {
        await using var factory = await FactoryAsync(() => AZipOf(Wanted), onWrite: () => ReadingsQueueFull(retryAfter: null));
        using var client = factory.CreateClient();

        var answer = await client.PostAsJsonAsync("/handle", new { endpointName = "EP" });

        answer.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.Forbidden, HttpStatusCode.BadRequest)]
    public async Task Places_that_could_not_be_read_can_be_tried_again_only_where_the_broker_may_answer_later(
        HttpStatusCode ofTheBroker, HttpStatusCode answered)
    {
        await using var factory = await FactoryAsync(() => AZipOf(Wanted), onReadOfThePlaces: () => new HttpResponseMessage(ofTheBroker));
        using var client = factory.CreateClient();

        var answer = await client.PostAsJsonAsync("/handle", new { endpointName = "EP" });

        answer.StatusCode.Should().Be(answered);
        (await answer.Content.ReadAsStringAsync()).Should().Contain("could not read the Things the readings are about");
        _observed.Should().BeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.Forbidden, HttpStatusCode.BadRequest)]
    public async Task A_Thing_that_could_not_be_related_to_the_registration_gets_no_reading(
        HttpStatusCode ofTheBroker, HttpStatusCode answered)
    {
        await using var factory = await FactoryAsync(() => AZipOf(Wanted), onRelate: () => new HttpResponseMessage(ofTheBroker));
        using var client = factory.CreateClient();

        var answer = await client.PostAsJsonAsync("/handle", new { endpointName = "EP" });

        answer.StatusCode.Should().Be(answered);
        (await answer.Content.ReadAsStringAsync()).Should().Contain("Failed to relate entity to endpoint");
        _observed.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Bug10881_A_registration_with_two_texts_for_the_lines_to_keep_is_refused_before_the_call(bool kindRequiresTheLinesToKeep)
    {
        await using var factory = await FactoryAsync(
            () => AZipOf(Wanted), Properties.Replace("\"Endpoint.timeout\"", "\"Other.keepsLinesHolding\": {\"Value\":\"coal\"}, \"Endpoint.timeout\""),
            kindRequiresTheLinesToKeep: kindRequiresTheLinesToKeep);
        using var client = factory.CreateClient();

        var answer = await client.PostAsJsonAsync("/handle", new { endpointName = "EP" });

        answer.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await answer.Content.ReadAsStringAsync()).Should().Contain("ambiguous properties for keepsLinesHolding")
            .And.Contain("Endpoint.keepsLinesHolding").And.Contain("Other.keepsLinesHolding");
        _downloads.Should().Be(0);
    }
}
