namespace vos.Taproot
{
    public class StartCommandHandler : CommandHandlerWithOutputOptions
    {
        private readonly Dictionary<string, Func<string[], Task>> _commandHandlers;

        public StartCommandHandler(string arg, TextWriter writer, MyceliumClient mycelium)
            : base(arg, writer, mycelium)
        {
            _commandHandlers = new Dictionary<string, Func<string[], Task>>(StringComparer.OrdinalIgnoreCase)
            {
                ["service"] = StartServiceAsync
            };
        }

        public async Task ExecuteAsync()
        {
            var tok = _arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (tok.Length == 0)
                throw new CommandRefusedException(Usage);

            await ExecuteCommandAsync(tok[0], tok.Skip(1).ToArray());
        }

        private async Task ExecuteCommandAsync(string command, string[] args)
        {
            if (_commandHandlers.TryGetValue(command, out var handler))
                await handler(args);
            else
                throw new CommandRefusedException(Usage);
        }

        private async Task StartServiceAsync(string[] tok)
        {
            if (tok.Length == 0)
                throw new CommandRefusedException("Usage: start service <handlerNameOrId> [--showguids]");

            var (handlerId, handlerName) = await ResolveHandlerAsync(tok[0]);
            await ExecuteStartServiceAsync(handlerId, handlerName);
        }

        private async Task<(Guid Id, string Name)> ResolveHandlerAsync(string identifier)
        {
            var result = await _resolver.ResolveThingAsync(identifier);
            if (result.IsSuccess)
                return (result.Id, await _resolver.ResolveNameAsync(result.Id));

            if (Guid.TryParse(identifier, out var handlerId))
                return (handlerId, await _resolver.ResolveNameAsync(handlerId));

            throw new CommandRefusedException(result.ErrorMessage);
        }

        private async Task ExecuteStartServiceAsync(Guid handlerId, string handlerName)
        {
            var display = _options.FormatIdentifier(handlerName, handlerId);
            if (!await _mycelium.StartServiceAsync(handlerId))
                throw new CommandRefusedException($"Service {display} is not registered");

            _writer.WriteLine($"Service {display} started successfully");
        }

        private const string Usage = """
            Usage: start service <handlerNameOrId> [--showguids]  - Start a registered microservice

            Options:
              --showguids, -g  Show GUIDs in addition to names
            """;
    }
}
