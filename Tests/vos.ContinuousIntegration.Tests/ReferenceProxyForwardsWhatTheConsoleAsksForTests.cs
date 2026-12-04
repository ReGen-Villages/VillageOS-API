using System.Text.RegularExpressions;
using vos.Tests.Shared;
using Xunit;

namespace vos.ContinuousIntegration.Tests;

// The console asks the address that served it for more than its own files, and its development server
// forwards each of those paths. Behind the proxy a path that reaches the wrong program is answered 200
// with HTML, so nothing reports a fault.
public class ReferenceProxyForwardsWhatTheConsoleAsksForTests
{
    // The broker serves its interface description in development alone.
    private static readonly string[] ServedOnlyInDevelopment = ["/swagger"];

    private static readonly string Repository = RepositoryRoot.Find();

    // The scheme counts as much as the port: the broker answers HTTPS alone, so a proxy reaching it over
    // plain HTTP gets an error for every request, which the console shows as the platform being down.
    [Fact]
    public void Every_path_the_development_server_forwards_is_forwarded_to_the_same_port_with_the_same_scheme()
    {
        var inDevelopment = ForwardedInDevelopment();
        Assert.Contains("/api", inDevelopment.Keys);

        var answeredWrongly = inDevelopment
            .Where(forwarded => !ServedOnlyInDevelopment.Contains(forwarded.Key))
            .Where(forwarded => UpstreamBehindTheProxy(forwarded.Key) != forwarded.Value)
            .Select(forwarded =>
                $"{forwarded.Key} goes to {forwarded.Value} in development and to "
                + $"{UpstreamBehindTheProxy(forwarded.Key) ?? "a file the proxy serves"} behind the proxy");

        Assert.Empty(answeredWrongly);
    }

    // Served by the broker, each console keeps the broker's headers, redirects and caching, and one added
    // under a path needs no change here.
    [Fact]
    public void The_main_host_serves_no_file_itself_and_sends_every_path_no_block_names_to_the_broker()
    {
        var mainHost = MainHost();

        Assert.DoesNotContain("file_server", mainHost);
        Assert.Equal(ForwardedInDevelopment()["/api"], ForwardedByTheBlockNamingNoPath(mainHost));
    }

    // The file is copied as written. A proxy told to skip the check hands a signed-in person's token to
    // whatever answers on the broker's port.
    [Fact]
    public void The_reference_proxy_is_not_told_to_skip_checking_an_upstream_certificate() =>
        Assert.DoesNotContain("tls_insecure_skip_verify", ReferenceCaddyfile());

    private static Dictionary<string, string> ForwardedInDevelopment() =>
        Regex.Matches(
                File.ReadAllText(Path.Combine(Repository, "vos.Trellis", "vite.config.ts")),
                @"'(?<path>/[a-z]+)':\s*\{\s*target:\s*'(?<upstream>https?://localhost:\d+)'")
            .ToDictionary(match => match.Groups["path"].Value, match => match.Groups["upstream"].Value);

    private static string? UpstreamBehindTheProxy(string path) =>
        ForwardedByBlocksNamingAPath().GetValueOrDefault(path) ?? ForwardedByTheBlockNamingNoPath(MainHost());

    // A path is forwarded by a handle block naming it, or by one naming a matcher that lists it.
    private static Dictionary<string, string> ForwardedByBlocksNamingAPath()
    {
        var caddyfile = ReferenceCaddyfile();
        var pathsByMatcher = Regex.Matches(caddyfile, @"(?<matcher>@\w+) path (?<paths>(?:/[a-z]+/\*[ \t]*)+)")
            .ToDictionary(
                match => match.Groups["matcher"].Value,
                match => Regex.Matches(match.Groups["paths"].Value, @"(?<path>/[a-z]+)/\*").Select(path => path.Groups["path"].Value).ToArray());

        var forwarded = new Dictionary<string, string>();
        foreach (Match handle in Regex.Matches(
                     caddyfile,
                     @"handle(?:_path)? (?:(?<path>/[a-z]+)/\*|(?<matcher>@\w+)) \{\s*reverse_proxy " + Upstream))
        {
            var paths = handle.Groups["path"].Success ? [handle.Groups["path"].Value] : pathsByMatcher[handle.Groups["matcher"].Value];
            foreach (var path in paths) forwarded[path] = UpstreamOf(handle);
        }
        return forwarded;
    }

    private static string? ForwardedByTheBlockNamingNoPath(string site)
    {
        var handle = Regex.Match(site, @"handle \{\s*reverse_proxy " + Upstream);
        return handle.Success ? UpstreamOf(handle) : null;
    }

    private const string Upstream = @"(?:(?<scheme>https?)://)?localhost:(?<port>\d+)";

    // An upstream with no scheme is reached over plain HTTP, as Caddy reads it.
    private static string UpstreamOf(Match handle) =>
        $"{(handle.Groups["scheme"].Success ? handle.Groups["scheme"].Value : "http")}://localhost:{handle.Groups["port"].Value}";

    // The file names the main host first.
    private static string MainHost() =>
        Regex.Match(ReferenceCaddyfile(), @"^\S+ \{$(?<body>.*?)^\}$", RegexOptions.Multiline | RegexOptions.Singleline)
            .Groups["body"].Value;

    private static string ReferenceCaddyfile() => File.ReadAllText(Path.Combine(Repository, "deploy", "Caddyfile"));
}
