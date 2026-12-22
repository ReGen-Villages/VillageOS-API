using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using vos.Hypha.Tools.Intake;
using vos.Tests.Shared;
using static vos.Hypha.Tests.ServerUnderTest;

namespace vos.Hypha.Tests.Intake;

public sealed class IntakeServiceUnderTest
{
    public const string Address = "https://intake.test/api";
    public const string PublicForm = "https://www.example.test/submit";
    public const string Handle = "a-handle-only-the-assistant-holds";
    public const string Link = "a-link-only-the-person-opens";
    public const string EmailAddress = "ana.ferreira@example.pt";

    public const string DescribeTheForm = "describe_submission_form";
    public const string AskForACode = "ask_for_submission_code";
    public const string ReadTheState = "read_submission_state";
    public const string SendTheForm = "send_submission";
    public const string ReadTheResult = "read_submission_result";

    public static readonly string[] SubmissionTools = [DescribeTheForm, AskForACode, ReadTheState, SendTheForm, ReadTheResult];

    private readonly ConcurrentQueue<Asked> _asked = new();

    public IntakeServiceUnderTest() => Transport = new MockHttpMessageHandler(Answer);

    public sealed record Asked(string Route, string? Handle, string Body, bool CarriesACredential);

    public MockHttpMessageHandler Transport { get; }

    public IReadOnlyList<Asked> Requests => [.. _asked];

    public string State { get; set; } = "verified";

    public object[] Sites { get; set; } = [];

    public Func<string, HttpResponseMessage?> Instead { get; set; } = _ => null;

    public static object Site(string? name, double hectares, int corners, bool sent = false, int? part = null) =>
        new { reference = $"reference of {name}", name, part, hectares, corners, sent };

    public Task<ServerUnderTest> StartAsync(
        string role = "viewer", McpClientOptions? chatApplication = null, string? intakeUrl = Address,
        string? publicFormUrl = PublicForm) =>
        ServerUnderTest.StartAsync(
            MyceliumFor(() => role), chatApplication,
            configure: services => services.AddIntakeService(intakeUrl, publicFormUrl, Transport));

    public int Count(string route) => Requests.Count(asked => asked.Route == route);

    public static JsonElement AnswerIn(CallToolResult result) => JsonDocument.Parse(TextOf(result)).RootElement;

    private HttpResponseMessage Answer(HttpRequestMessage request)
    {
        var route = $"{request.Method} {request.RequestUri!.AbsolutePath}";
        _asked.Enqueue(new Asked(
            route,
            request.Headers.TryGetValues("X-Submission-Handle", out var handles) ? handles.Single() : null,
            request.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? "",
            request.Headers.Authorization is not null || request.Headers.ToString().Contains(ApiKey)));

        return Instead(route) ?? route switch
        {
            "GET /api/submissions/form-description" => Json("""{"fields":[{"field":"project.name","type":"text","required":true,"mostCharacters":200}]}"""),
            "GET /api/submissions/form" => Json(
                """
                {
                  "allocationCategories": [{"id":"00000000-0000-4000-9000-0000000000c1","name":"Orchard"}],
                  "hazardTypes": [], "hazardLevels": [], "boundarySources": [], "defaultProgramme": [],
                  "basemapSources": [{"name":"a map only a page draws"}],
                  "areaMethod": "meanSphereAreaMethod", "mostSitesStudiedTogether": 5
                }
                """),
            "POST /api/submissions/assisted" => Json($$"""{"handle":"{{Handle}}","page":"/submissions/assisted/{{Link}}","validForSeconds":1800}"""),
            "POST /api/submissions/assisted/state" => Json(JsonSerializer.Serialize(new { state = State, sites = Sites })),
            "POST /api/submissions" => Json("""{"submissions":[{"reference":"r1","name":null,"part":null,"hectares":null,"corners":null,"sent":true}]}"""),
            "POST /api/submissions/findings" => Json(
                """
                {
                  "specification": "how a page is laid out",
                  "scopeId": "00000000-0000-4000-9000-0000000000d1",
                  "things": [{"Id":"1","Name":"North field"},{"Id":"2","Name":"Spring"}],
                  "relationships": [{"Id":"3"}],
                  "ranges": {}, "awaitsDiscovery": true, "discoveryStopped": false
                }
                """),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        };
    }
}
