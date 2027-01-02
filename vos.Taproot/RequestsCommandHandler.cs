using System.Globalization;
using System.Net;
using System.Text.Json;

namespace vos.Taproot;

// `requests latest`, `requests follow`, `requests download` and `requests show`: the broker's log of the
// requests it passed to services, which is kept outside the model.
public class RequestsCommandHandler
{
    public const int DefaultFollowSeconds = 30;

    private const string RequestEvent = "request";
    private const string TimeFormat = "yyyy-MM-dd HH:mm:ss'Z'";

    private readonly string _arg;
    private readonly TextWriter _writer;
    private readonly MyceliumClient _mycelium;
    private readonly NameResolver _resolver;

    public RequestsCommandHandler(string arg, TextWriter writer, MyceliumClient mycelium)
    {
        _arg = arg ?? "";
        _writer = writer;
        _mycelium = mycelium;
        _resolver = new NameResolver(mycelium);
    }

    public async Task ExecuteAsync()
    {
        var tokens = CommandWords.Split(_arg);
        if (tokens.Length == 0)
            throw new CommandRefusedException(Usage);

        var arguments = tokens.Skip(1).ToArray();
        switch (tokens[0].ToLowerInvariant())
        {
            case "latest": await LatestAsync(arguments); break;
            case "follow": await FollowAsync(arguments); break;
            case "download": await DownloadAsync(arguments); break;
            case "show": await ShowAsync(arguments); break;
            default: throw new CommandRefusedException(Usage);
        }
    }

    private async Task LatestAsync(string[] arguments)
    {
        var connection = await ResolveConnectionAsync(arguments);
        var entries = await _mycelium.GetLatestRequestsAsync(CommandOptions.Number(arguments, "--limit"), connection);
        if (entries.GetArrayLength() == 0)
        {
            _writer.WriteLine("No requests in the last day.");
            return;
        }

        foreach (var entry in entries.EnumerateArray())
            _writer.WriteLine(Line(entry));
    }

    private async Task FollowAsync(string[] arguments)
    {
        var connection = await ResolveConnectionAsync(arguments);
        var seconds = CommandOptions.Number(arguments, "--for") ?? DefaultFollowSeconds;
        using var window = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        try
        {
            await foreach (var received in _mycelium.FollowRequestsAsync(connection, window.Token))
            {
                if (received.Name == RequestEvent)
                    _writer.WriteLine(Line(JsonSerializer.Deserialize<JsonElement>(received.Data)));
            }
        }
        catch (OperationCanceledException) when (window.IsCancellationRequested)
        {
        }

        _writer.WriteLine($"Followed for {seconds} s.");
    }

    private async Task DownloadAsync(string[] arguments)
    {
        var hour = CommandOptions.Value(arguments, "--hour");
        if (await _mycelium.DownloadRequestsAsync(hour) is not { } download)
            throw new CommandRefusedException(
                hour is null ? "No requests were recorded this hour." : $"No requests were recorded in hour {hour}.");

        var destination = CommandOptions.Positional(arguments).FirstOrDefault() ?? download.FileName;
        await using (var content = download.Content)
        await using (var target = File.Create(destination))
        {
            await content.CopyToAsync(target);
        }

        _writer.WriteLine($"Requests saved to {destination}");
    }

    private async Task ShowAsync(string[] arguments)
    {
        if (arguments.Length == 0 || !Guid.TryParse(arguments[0], out var id))
            throw new CommandRefusedException("Usage: requests show <request-id>");

        JsonElement? found;
        try
        {
            found = await _mycelium.GetRequestAsync(id);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Gone)
        {
            throw new CommandRefusedException(
                $"Request {id} is no longer kept: it was made before the period the request log keeps.");
        }

        if (found is not { } entry)
            throw new CommandRefusedException($"No request {id} is in the log you may read.");

        _writer.WriteLine($"Request {id}");
        _writer.WriteLine($"  Time:          {TimeOf(entry)}");
        _writer.WriteLine($"  Connection:    {entry.GetStringOrDefault("ConnectionName", "")} ({entry.GetStringOrDefault("ConnectionId", "")})");
        WriteIfPresent(entry, "Caller", "Caller");
        WriteIfPresent(entry, "SubjectId", "Subject");
        WriteIfPresent(entry, "RelationshipId", "Relationship");
        var status = entry.GetIntOrDefault("Status");
        var answered = status == 0 ? "nothing answered" : status.ToString();
        _writer.WriteLine($"  Answered:      {answered} after {DurationOf(entry)} ms");
        var kept = entry.GetIntOrDefault("BodyKeptBytes");
        _writer.WriteLine($"  Body:          {entry.GetIntOrDefault("BodyBytes")} bytes, {(kept == 0 ? "none" : $"{kept} bytes")} kept");
    }

    private void WriteIfPresent(JsonElement entry, string property, string label)
    {
        if (entry.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String)
            _writer.WriteLine($"  {label + ":",-15}{value.GetString()}");
    }

    private async Task<Guid?> ResolveConnectionAsync(string[] arguments)
    {
        if (CommandOptions.Value(arguments, "--connection") is not { } named) return null;

        var resolved = await _resolver.ResolveThingAsync(named);
        if (resolved.IsSuccess) return resolved.Id;

        throw new CommandRefusedException(resolved.ErrorMessage);
    }

    private static string Line(JsonElement entry) =>
        $"{TimeOf(entry)}  {entry.GetIntOrDefault("Status"),3}  {DurationOf(entry),5} ms  "
        + $"{entry.GetStringOrDefault("ConnectionName", "")}  {entry.GetStringOrDefault("Id", "")}";

    private static string TimeOf(JsonElement entry) =>
        entry.GetProperty("Time").GetDateTimeOffset().UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture);

    private static long DurationOf(JsonElement entry) => entry.GetProperty("DurationMilliseconds").GetInt64();

    private static readonly string Usage = $"""
        Usage: requests latest [--limit=N] [--connection=<connection>]   - The newest requests of the last day, oldest first
               requests follow [--for=SECONDS] [--connection=<connection>] - Print requests as they are recorded, then return
               requests download [--hour=yyyyMMddHH] [file]              - Save one hour's requests, this hour's by default
               requests show <request-id>                                - One request in full

        <connection> can be a GUID or a unique name. A line reads: time, status (0 when nothing
        answered), how long the service took, the connection, the request's identifier.
        A follow ends after --for seconds (default {DefaultFollowSeconds}).
        """;
}
