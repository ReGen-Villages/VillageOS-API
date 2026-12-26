using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace vos.Hypha.Tools.Pages;

// Given only by a server that keeps no session, where the library no longer knows what the first request declared.
public sealed record DeclaredInTheFirstRequest(bool DrawsViews);

[McpServerResourceType]
public static class PageView
{
    public const string Address = "ui://hypha/page";

    public const string NamedInAToolsMetadata = $$"""{"resourceUri":"{{Address}}"}""";

    private const string Kind = "text/html;profile=mcp-app";
    private const string Extension = "io.modelcontextprotocol/ui";
    private const string EmbeddedFile = "vos.Hypha.page-view.html";
    private const string FirstProtocolDeclaringInEachRequest = "2026-07-28";

    private static readonly Lazy<string> s_html = new(() =>
    {
        using var embedded = typeof(PageView).Assembly.GetManifestResourceStream(EmbeddedFile)
            ?? throw new InvalidOperationException($"The page view is not embedded as {EmbeddedFile}.");
        using var reader = new StreamReader(embedded);
        return reader.ReadToEnd();
    });

    public static bool IsBuilt { get; } = typeof(PageView).Assembly.GetManifestResourceInfo(EmbeddedFile) is not null;

    public static bool IsDrawnBy(McpServer connected, DeclaredInTheFirstRequest? earlier) =>
        IsBuilt
        && (connected.ClientCapabilities?.Extensions?.ContainsKey(Extension) == true
            || (earlier is { DrawsViews: true }
                && string.CompareOrdinal(connected.NegotiatedProtocolVersion, FirstProtocolDeclaringInEachRequest) < 0));

    public static bool IsDeclaredIn(JsonNode? firstRequest) =>
        firstRequest is JsonObject asked
        && asked["capabilities"] is JsonObject capabilities
        && capabilities["extensions"] is JsonObject extensions
        && extensions.ContainsKey(Extension);

    // It declares no outside address in its metadata, so a chat application lets it reach none.
#if VOS_PAGE_VIEW_IS_BUILT
    [McpServerResource(UriTemplate = Address, Name = "page", Title = "A page drawn in the chat", MimeType = Kind)]
#endif
    public static TextResourceContents Served() => new() { Uri = Address, MimeType = Kind, Text = s_html.Value };
}
