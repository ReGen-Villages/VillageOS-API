using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;

namespace vos.Service.Intake.Tests;

internal static class AssistedExchange
{
    public const string Route = "/submissions/assisted";
    public const string StateRoute = "/submissions/assisted/state";
    public const string HandleHeader = "X-Submission-Handle";
    public const string Address = "ana.ferreira@example.pt";
    public const string OtherAddress = "joao.silva@example.pt";
    public static readonly TimeSpan PageLasts = TimeSpan.FromMinutes(30);

    public sealed record Opened(string Handle, string Page, int ValidForSeconds)
    {
        public string Link => Page.Split('/')[^1];
    }

    public static async Task<Opened> OpenAsync(HttpClient client, string emailAddress = Address)
    {
        var answer = await client.PostAsJsonAsync(Route, new { emailAddress });
        answer.StatusCode.Should().Be(HttpStatusCode.OK, await answer.Content.ReadAsStringAsync());
        return (await answer.Content.ReadFromJsonAsync<Opened>())!;
    }

    public static Task<HttpResponseMessage> TypeAsync(HttpClient client, Opened opened, string code) =>
        client.PostAsync(opened.Page, new FormUrlEncodedContent([new("code", code)]));

    public static async Task<Opened> VerifiedAsync(IntakeWebApplicationFactory service, HttpClient client, string emailAddress = Address)
    {
        var opened = await OpenAsync(client, emailAddress);
        (await TypeAsync(client, opened, service.Mailer.CodeSentTo(emailAddress))).StatusCode.Should().Be(HttpStatusCode.OK);
        return opened;
    }

    public const string SmallSquare = "8.10,47.20 8.11,47.20 8.11,47.21 8.10,47.21 8.10,47.20";
    public const string MiddleSquare = "8.30,47.20 8.32,47.20 8.32,47.22 8.30,47.22 8.30,47.20";
    public const string LargeSquare = "8.20,47.20 8.24,47.20 8.24,47.24 8.20,47.24 8.20,47.20";

    public static readonly string ThreeSites = Kml(
        Placemark("north field", SmallSquare), Placemark("south field", LargeSquare), Placemark("west field", MiddleSquare));

    public static string Kml(params string[] placemarks) =>
        $"""<?xml version="1.0" encoding="UTF-8"?><kml xmlns="http://www.opengis.net/kml/2.2"><Document>{string.Concat(placemarks)}</Document></kml>""";

    public static string Placemark(string? name, params string[] rings) =>
        $"<Placemark>{(name is null ? "" : $"<name>{name}</name>")}<MultiGeometry>{string.Concat(rings.Select(Polygon))}</MultiGeometry></Placemark>";

    private static string Polygon(string ring) =>
        $"<Polygon><outerBoundaryIs><LinearRing><coordinates>{ring}</coordinates></LinearRing></outerBoundaryIs></Polygon>";

    public static async Task<HttpResponseMessage> AddAsync(HttpClient client, Opened opened, string text, string fileName = "land.kml")
    {
        using var form = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes(text)), "file", fileName } };
        return await client.PostAsync($"{opened.Page}/file", form);
    }

    public static async Task<string> AddedAsync(HttpClient client, Opened opened, string text)
    {
        var answer = await AddAsync(client, opened, text);
        var page = await answer.Content.ReadAsStringAsync();
        answer.StatusCode.Should().Be(HttpStatusCode.OK, page);
        return page;
    }

    public static Task<HttpResponseMessage> ChooseAsync(HttpClient client, Opened opened, params string[] sites) =>
        client.PostAsync($"{opened.Page}/sites",
            new FormUrlEncodedContent(sites.Select(site => new KeyValuePair<string, string>("site", site))));

    public static async Task<HttpResponseMessage> AskStateAsync(HttpClient client, string? handle)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, StateRoute);
        if (handle is not null) request.Headers.Add(HandleHeader, handle);
        return await client.SendAsync(request);
    }

    public static async Task<JsonElement> StateAnswerAsync(HttpClient client, Opened opened)
    {
        var answer = await AskStateAsync(client, opened.Handle);
        answer.StatusCode.Should().Be(HttpStatusCode.OK, await answer.Content.ReadAsStringAsync());
        return await answer.Content.ReadFromJsonAsync<JsonElement>();
    }

    public static async Task<string> StateAsync(HttpClient client, Opened opened) =>
        (await StateAnswerAsync(client, opened)).GetProperty("state").GetString()!;
}
