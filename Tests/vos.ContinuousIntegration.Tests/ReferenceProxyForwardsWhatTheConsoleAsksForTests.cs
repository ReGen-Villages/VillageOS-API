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

    // The intake service's other routes take requests from strangers, and are asked for on its own host.
    [Fact]
    public void The_main_host_sends_the_intake_service_the_changes_of_a_signed_in_person_and_nothing_else()
    {
        var toTheIntake = Regex.Matches(MainHost(), @"handle(?:_path)? (?<path>\S+) \{[^}]*localhost:7300")
            .Select(handle => handle.Groups["path"].Value);

        Assert.Equal("/intake/sites/*", Assert.Single(toTheIntake));
    }

    // The file is copied as written. A proxy told to skip the check hands a signed-in person's token to
    // whatever answers on the broker's port.
    [Fact]
    public void The_reference_proxy_is_not_told_to_skip_checking_an_upstream_certificate() =>
        Assert.DoesNotContain("tls_insecure_skip_verify", ReferenceCaddyfile());

    private static Dictionary<string, string> ForwardedInDevelopment() =>
        Regex.Matches(
                File.ReadAllText(Path.Combine(Repository, "vos.Trellis", "vite.config.ts")),
                @"'(?<path>(?:/[a-z]+)+)':\s*\{\s*target:\s*'(?<upstream>https?://localhost:\d+)'")
            .ToDictionary(match => match.Groups["path"].Value, match => match.Groups["upstream"].Value);

    private static string? UpstreamBehindTheProxy(string path) =>
        ForwardedByBlocksNamingAPath().GetValueOrDefault(path) ?? ForwardedByTheBlockNamingNoPath(MainHost());

    private static Dictionary<string, string> ForwardedByBlocksNamingAPath() =>
        Regex.Matches(ReferenceCaddyfile(), @"handle(?:_path)? (?<path>(?:/[a-z]+)+)/\* \{\s*(?:uri strip_prefix \S+\s*)?reverse_proxy " + Upstream)
            .ToDictionary(handle => handle.Groups["path"].Value, UpstreamOf);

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
