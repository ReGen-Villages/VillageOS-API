using System.Text.Json.Nodes;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public sealed class ReadsTheToolMade(HttpMessageHandler engine) : DelegatingHandler(engine)
{
    private const string RelationshipPath = "/api/relationships/";

    public List<(JsonNode Selector, JsonNode Answer)> Selections { get; } = [];

    public SortedDictionary<string, JsonNode> Relationships { get; } = new(StringComparer.Ordinal);

    public void Forget()
    {
        Selections.Clear();
        Relationships.Clear();
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        var selector = path == "/api/snapshots" ? JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)) : null;

        var response = await base.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode) return response;

        if (selector is not null)
            Selections.Add((selector, await AnsweredAsync(response, cancellationToken)));
        else if (request.Method == HttpMethod.Get && path.StartsWith(RelationshipPath, StringComparison.Ordinal))
            Relationships[path[RelationshipPath.Length..]] = await AnsweredAsync(response, cancellationToken);
        return response;
    }

    private static async Task<JsonNode> AnsweredAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await response.Content.LoadIntoBufferAsync(cancellationToken);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken))!;
    }
}
