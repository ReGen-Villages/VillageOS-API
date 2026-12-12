namespace vos.Taproot;

// `call endpoint <subdomain> <json>` and `call service <handler> <json>`: post a body through the
// Mycelium to an endpoint service or to a handler's daemon, and print what came back.
public class CallCommandHandler : CommandHandlerWithOutputOptions
{
    public CallCommandHandler(string arg, TextWriter writer, MyceliumClient mycelium)
        : base(arg, writer, mycelium)
    {
    }

    public async Task ExecuteAsync()
    {
        var parts = _arg.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3)
            throw new CommandRefusedException(Usage);

        var body = parts[2].Trim();
        if (!CommandParser.IsJson(body))
            throw new CommandRefusedException("the body is not JSON. Nothing was sent.");

        switch (parts[0].ToLowerInvariant())
        {
            case "endpoint":
                CommandParser.WriteJsonOrText(_writer, await _mycelium.PostToEndpointAsync(parts[1], body));
                break;
            case "service":
                await RequestServiceAsync(parts[1], body);
                break;
            default:
                throw new CommandRefusedException(Usage);
        }
    }

    private async Task RequestServiceAsync(string handler, string body)
    {
        var resolved = await _resolver.ResolveThingAsync(handler);
        Guid handlerId;
        if (resolved.IsSuccess)
            handlerId = resolved.Id;
        else if (!Guid.TryParse(handler, out handlerId))
            throw new CommandRefusedException(resolved.ErrorMessage);

        CommandParser.WriteJsonOrText(_writer, await _mycelium.RequestServiceAsync(handlerId, body));
    }

    private const string Usage = """
        Usage: call endpoint <subdomain> <json>   - Post a body to an endpoint service and print its answer
               call service <handler> <json>     - Post a body to a handler's daemon, starting it if needed

        The body is the rest of the line and must be JSON; it is sent as typed.
        <handler> can be a GUID or a unique name.
        """;
}
