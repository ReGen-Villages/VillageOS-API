using System.Net;
using System.Net.Http.Json;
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
