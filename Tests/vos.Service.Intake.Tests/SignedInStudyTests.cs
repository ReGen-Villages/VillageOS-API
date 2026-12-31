using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using vos.Tests.Shared;

namespace vos.Service.Intake.Tests;

public abstract class SignedInStudyTests
{
    private static readonly Guid ServedModel = new("5b0f6b52-0c0e-4a7e-9a51-0f6f1f0e7a11");
    protected static readonly Guid AnotherModel = new("c2a4a7a5-6f7d-4b1c-8a39-6f1f7c0d2b22");
    private static readonly DateTimeOffset Expiry = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
    protected static readonly string ServiceToken = TestTokens.For(ServedModel, Expiry);

    protected sealed record Asked(HttpMethod Method, string Path, string? Bearer, string Body);

    protected readonly List<Asked> _asked = [];
    private readonly HashSet<string> _accepted = [];

    protected static string SignIn(string name, string role, Guid? model = null, string kind = "user") =>
        TestTokens.Jwt(new Dictionary<string, object>
        {
            [ClaimTypes.Name] = name,
            [ClaimTypes.Role] = role,
            ["vos:token_type"] = kind,
            ["vos:model_id"] = (model ?? ServedModel).ToString(),
            ["exp"] = Expiry.ToUnixTimeSeconds(),
        });

    protected string AcceptedSignIn(string name, string role, Guid? model = null, string kind = "user")
    {
        var token = SignIn(name, role, model, kind);
        _accepted.Add(token);
        return token;
    }

    private protected IntakeWebApplicationFactory Holding(
        Func<StudyChangeModel> model, HttpStatusCode? platformFails = null, Func<HttpResponseMessage>? written = null) => new()
    {
        Token = ServiceToken,
        HandlerCallback = request =>
        {
            var bearer = request.Headers.Authorization?.Parameter;
            var body = request.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? "";
            lock (_asked) _asked.Add(new Asked(request.Method, request.RequestUri!.AbsolutePath, bearer, body));

            if (request.RequestUri!.AbsolutePath == "/api/models")
                return platformFails is { } failure ? new HttpResponseMessage(failure)
                    : bearer is not null && _accepted.Contains(bearer)
                        ? ModelStub.Json(JsonSerializer.Serialize(new[]
                        {
                            new { Id = ServedModel, Name = "Willow Bend" }, new { Id = AnotherModel, Name = "Alder Rise" },
                        }))
                        : new HttpResponseMessage(HttpStatusCode.Unauthorized);
            return ModelStub.IsFragment(request) ? written?.Invoke() ?? ModelStub.Json("{}") : ModelStub.Json(model().Answer());
        },
    };

    protected List<Asked> Fragments => _asked.Where(asked => asked.Path == "/api/model/fragment").ToList();

    private protected static async Task<HttpResponseMessage> PostWithATicketAsync(
        IntakeWebApplicationFactory factory, HttpClient client, string route, object body, string ticketFor)
    {
        (await client.PostAsJsonAsync("/submissions/verification", new { emailAddress = ticketFor })).EnsureSuccessStatusCode();
        var exchanged = await client.PostAsJsonAsync("/submissions/ticket", new { emailAddress = ticketFor, code = factory.Mailer.CodeSentTo(ticketFor) });
        exchanged.EnsureSuccessStatusCode();
        var ticket = (await exchanged.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("ticket").GetString()!;

        using var request = new HttpRequestMessage(HttpMethod.Post, route) { Content = JsonContent.Create(body) };
        request.Headers.Add(SubmissionTicket.HeaderName, ticket);
        return await client.SendAsync(request);
    }
}
