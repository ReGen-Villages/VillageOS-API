namespace vos.Taproot
{
    public class CreateCommandHandler : CommandHandlerWithOutputOptions
    {
        public CreateCommandHandler(string arg, TextWriter writer, MyceliumClient mycelium)
            : base(arg, writer, mycelium)
        {
        }

        public async Task ExecuteAsync()
        {
            var tok = _arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (tok.Length == 0)
                throw new CommandRefusedException(Usage);

            var cmd = tok[0];
            var args = tok.Skip(1).ToArray();

            switch (cmd)
            {
                case "thing":
                    await CreateThingAsync(args);
                    break;
                case "property":
                    await CreatePropertyAsync(args);
                    break;
                case "relation":
                    await CreateRelationAsync(args);
                    break;
                case "rel-property":
                    await CreateRelPropertyAsync(args);
                    break;
                default:
                    throw new CommandRefusedException(Usage);
            }
        }

        private const string ArchetypeOption = "--archetype";

        private async Task CreateThingAsync(string[] tok)
        {
            if (CommandOptions.Positional(tok).FirstOrDefault() is not { } newName)
                throw new CommandRefusedException($"Usage: create thing <name> [{ArchetypeOption}] [--showguids]");

            var result = await _mycelium.CreateThingAsync(newName, CommandOptions.Has(tok, ArchetypeOption));
            var id = result.TryGetProperty("Id", out var idProp) ? idProp.GetString() : "unknown";
            var name = result.TryGetProperty("Name", out var nameProp) ? nameProp.GetString() : "unknown";

            var display = _options.FormatIdentifier(name ?? "unknown", id ?? "unknown");
            _writer.WriteLine($"Created Thing: {display}");
        }

        private async Task CreatePropertyAsync(string[] tok)
        {
            if (tok.Length < 4)
                throw new CommandRefusedException("Usage: create property <thingNameOrId> <name> <type> <value> [--showguids]");

            var result = await _resolver.ResolveThingAsync(tok[0]);
            if (!result.IsSuccess)
                throw new CommandRefusedException(result.ErrorMessage);
            var thingId = result.Id;

            var name = tok[1];
            var type = tok[2];
            var value = tok[3];

            await _mycelium.AddPropertyAsync(thingId, name, type, value);

            var thingName = await _resolver.ResolveNameAsync(thingId);
            var thingDisplay = _options.FormatIdentifier(thingName, thingId);
            _writer.WriteLine($"Added property '{name}' to thing {thingDisplay}");
        }

        private async Task CreateRelationAsync(string[] tok)
        {
            if (tok.Length < 3)
                throw new CommandRefusedException("Usage: create relation <subjectNameOrId> <predicateNameOrId> <targetNameOrId> [--showguids]");

            var results = await _resolver.ResolveThingsAsync(tok[0], tok[1], tok[2]);

            if (!results[0].IsSuccess)
                throw new CommandRefusedException($"could not resolve the subject: {results[0].ErrorMessage}");

            if (!results[1].IsSuccess)
                throw new CommandRefusedException($"could not resolve the predicate: {results[1].ErrorMessage}");

            if (!results[2].IsSuccess)
                throw new CommandRefusedException($"could not resolve the target: {results[2].ErrorMessage}");

            var subjectId = results[0].Id;
            var predicateId = results[1].Id;
            var targetId = results[2].Id;

            var result = await _mycelium.CreateRelationshipAsync(subjectId, predicateId, targetId);
            var id = result.TryGetProperty("Id", out var idProp) ? idProp.GetString() : "unknown";

            var nameMap = await _resolver.GetGuidToNameMapAsync();
            var subjectName = nameMap.TryGetValue(subjectId.ToString().ToLowerInvariant(), out var sn) ? sn : subjectId.ToString();
            var predicateName = nameMap.TryGetValue(predicateId.ToString().ToLowerInvariant(), out var pn) ? pn : predicateId.ToString();
            var targetName = nameMap.TryGetValue(targetId.ToString().ToLowerInvariant(), out var tn) ? tn : targetId.ToString();

            var subjectDisplay = _options.FormatIdentifier(subjectName, subjectId);
            var targetDisplay = _options.FormatIdentifier(targetName, targetId);

            var relIdDisplay = _options.ShowGuids ? $" (Id: {id})" : "";
            _writer.WriteLine($"Created Relationship: {subjectDisplay} --[{predicateName}]--> {targetDisplay}{relIdDisplay}");
        }

        private async Task CreateRelPropertyAsync(string[] tok)
        {
            if (tok.Length < 4)
                throw new CommandRefusedException("Usage: create rel-property <relationshipId> <name> <type> <value>");

            if (!Guid.TryParse(tok[0], out var relId))
                throw new CommandRefusedException("relationship must be specified by GUID.");

            await _mycelium.SetRelationshipPropertyAsync(relId, tok[1], tok[2], tok[3]);
            _writer.WriteLine($"Added property '{tok[1]}' to relationship {relId}");
        }

        private const string Usage = $"""
            Usage: create thing <name> [{ArchetypeOption}] [--showguids]                     - Create a new thing
                   create property <thing> <name> <type> <value> [--showguids]         - Add a property to a thing
                   create rel-property <relId> <name> <type> <value>                   - Add a property to a relationship
                   create relation <subject> <predicate> <target> [--showguids]        - Create a relationship

            Note: <thing>, <subject>, <predicate>, <target> can be either a GUID or a unique name.

            Options:
              {ArchetypeOption}      Create the thing as a type. Other things can only be typed by a thing created this way
              --showguids, -g  Show GUIDs in addition to names
            """;
    }
}
