namespace vos.Taproot
{
    public class DeleteCommandHandler : CommandHandlerWithOutputOptions
    {
        public DeleteCommandHandler(string arg, TextWriter writer, MyceliumClient mycelium)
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
                case "thing":
                    await DeleteThingAsync(tok);
                    break;

                case "relationship":
                case "relation":
                    await DeleteRelationshipAsync(tok);
                    break;

                case "property":
                    await DeletePropertyAsync(tok);
                    break;

                case "rel-property":
                    await DeleteRelPropertyAsync(tok);
                    break;

                default:
                    throw new CommandRefusedException(Usage);
            }
        }

        private async Task DeleteThingAsync(string[] tok)
        {
            if (tok.Length == 0)
                throw new CommandRefusedException("Usage: delete thing <nameOrId> [--showguids]");

            var thingName = tok[0];
            var result = await _resolver.ResolveThingAsync(tok[0]);
            if (!result.IsSuccess)
                throw new CommandRefusedException(result.ErrorMessage);
            var id = result.Id;

            if (Guid.TryParse(tok[0], out _))
            {
                thingName = await _resolver.ResolveNameAsync(id);
            }

            var display = _options.FormatIdentifier(thingName, id);
            if (!await _mycelium.DeleteThingAsync(id))
                throw new CommandRefusedException($"Thing {display} not found");

            _writer.WriteLine($"Deleted thing {display}");
        }

        private async Task DeleteRelationshipAsync(string[] tok)
        {
            if (tok.Length == 0)
                throw new CommandRefusedException("Usage: delete relationship <id> [--showguids]");

            if (!Guid.TryParse(tok[0], out var id))
                throw new CommandRefusedException($"Invalid GUID format: {tok[0]}");

            if (!await _mycelium.DeleteRelationshipAsync(id))
                throw new CommandRefusedException($"Relationship {id} not found");

            var display = _options.ShowGuids ? id.ToString() : "relationship";
            _writer.WriteLine($"Deleted {display}");
        }

        private async Task DeletePropertyAsync(string[] tok)
        {
            if (tok.Length < 2)
                throw new CommandRefusedException("Usage: delete property <thingNameOrId> <propertyName> [--showguids]");

            var result = await _resolver.ResolveThingAsync(tok[0]);
            if (!result.IsSuccess)
                throw new CommandRefusedException(result.ErrorMessage);
            var thingId = result.Id;

            var propertyName = tok[1];

            var thingName = await _resolver.ResolveNameAsync(thingId);
            var thingDisplay = _options.FormatIdentifier(thingName, thingId);

            if (!await _mycelium.DeletePropertyAsync(thingId, propertyName))
                throw new CommandRefusedException($"Property '{propertyName}' not found on thing {thingDisplay}");

            _writer.WriteLine($"Deleted property '{propertyName}' from thing {thingDisplay}");
        }

        private async Task DeleteRelPropertyAsync(string[] tok)
        {
            if (tok.Length < 2)
                throw new CommandRefusedException("Usage: delete rel-property <relationshipId> <propertyName>");

            if (!Guid.TryParse(tok[0], out var relId))
                throw new CommandRefusedException("relationship must be specified by GUID.");

            if (!await _mycelium.DeleteRelationshipPropertyAsync(relId, tok[1]))
                throw new CommandRefusedException($"Property '{tok[1]}' not found on relationship {relId}");

            _writer.WriteLine($"Deleted property '{tok[1]}' from relationship {relId}");
        }

        private const string Usage = """
            Usage: delete thing <nameOrId> [--showguids]               - Delete a thing by name or ID
                   delete relationship <id> [--showguids]              - Delete a relationship by ID
                   delete property <thing> <propName> [--showguids]    - Delete a property from a thing
                   delete rel-property <relId> <propName>              - Delete a property from a relationship

            Note: <thing> can be either a GUID or a unique name.

            Options:
              --showguids, -g  Show GUIDs in addition to names
            """;
    }
}
