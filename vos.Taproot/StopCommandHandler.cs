namespace vos.Taproot
{
    public class StopCommandHandler : CommandHandlerWithOutputOptions
    {
        public StopCommandHandler(string arg, TextWriter writer, MyceliumClient mycelium)
            : base(arg, writer, mycelium)
        {
        }

        public async Task ExecuteAsync()
        {
            var tok = _arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (tok.Length == 0)
                throw new CommandRefusedException(Usage);

            var cmd = tok[0];
            tok = tok.Skip(1).ToArray();

            switch (cmd)
            {
                case "service":
                    await StopServiceAsync(tok);
                    break;

                default:
                    throw new CommandRefusedException(Usage);
            }
        }

        private async Task StopServiceAsync(string[] tok)
        {
            if (tok.Length == 0)
                throw new CommandRefusedException("Usage: stop service <handlerNameOrId> [--showguids]");

            var result = await _resolver.ResolveThingAsync(tok[0]);
            Guid handlerId;
            string handlerName;

            if (result.IsSuccess)
            {
                handlerId = result.Id;
                handlerName = await _resolver.ResolveNameAsync(handlerId);
            }
            else if (Guid.TryParse(tok[0], out handlerId))
            {
                handlerName = await _resolver.ResolveNameAsync(handlerId);
            }
            else
            {
                throw new CommandRefusedException(result.ErrorMessage);
            }

            var display = _options.FormatIdentifier(handlerName, handlerId);

            if (!await _mycelium.StopServiceAsync(handlerId))
                throw new CommandRefusedException($"Service {display} is not registered or has no running daemon");

            _writer.WriteLine($"Stop request sent to service {display}");
        }

        private const string Usage = """
            Usage: stop service <handlerNameOrId> [--showguids]  - Stop a running microservice

            Options:
              --showguids, -g  Show GUIDs in addition to names
            """;
    }
}
