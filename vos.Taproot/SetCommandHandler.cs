namespace vos.Taproot
{
    public class SetCommandHandler : CommandHandlerWithOutputOptions
    {
        public SetCommandHandler(string arg, TextWriter writer, MyceliumClient mycelium)
            : base(arg, writer, mycelium)
        {
        }

        public async Task ExecuteAsync()
        {
            var tok = _arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (tok.Length < 3)
                throw new CommandRefusedException("""
                    Usage: set <thingNameOrId> <propertyName> <value> [--showguids]

                    Options:
                      --showguids, -g  Show GUIDs in addition to names
                    """);

            var result = await _resolver.ResolveThingAsync(tok[0]);
            if (!result.IsSuccess)
                throw new CommandRefusedException(result.ErrorMessage);
            var id = result.Id;

            var name = tok[1];
            var value = tok[2];

            await _mycelium.SetPropertyAsync(id, name, "string", value);

            var thingName = await _resolver.ResolveNameAsync(id);
            var thingDisplay = _options.FormatIdentifier(thingName, id);
            _writer.WriteLine($"Set {name} = {value} on {thingDisplay}");
        }
    }
}
