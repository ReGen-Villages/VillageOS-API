namespace vos.Taproot;

// Rename a Thing in place, keeping its Id and all relationships:
//   rename <thing> <new-name>
// The <thing> is resolved by name or id; the new name is the rest of the argument (so it may contain
// spaces). Uses the broker's PUT /api/things/{id}/name — no delete+recreate, so relationships survive.
public class RenameCommandHandler
{
    private readonly TextWriter _writer;
    private readonly string _arg;
    private readonly MyceliumClient _mycelium;
    private readonly NameResolver _resolver;

    public RenameCommandHandler(string arg, TextWriter writer, MyceliumClient mycelium)
    {
        _arg = arg;
        _writer = writer;
        _mycelium = mycelium;
        _resolver = new NameResolver(mycelium);
    }

    public async Task ExecuteAsync()
    {
        var trimmed = _arg.Trim();
        var space = trimmed.IndexOf(' ');
        if (space < 0) throw new CommandRefusedException(Usage);

        var target = trimmed[..space];
        var newName = trimmed[(space + 1)..].Trim();
        if (string.IsNullOrWhiteSpace(newName)) throw new CommandRefusedException(Usage);

        var thing = await _resolver.ResolveThingAsync(target);
        if (!thing.IsSuccess) throw new CommandRefusedException(thing.ErrorMessage);

        if (!await _mycelium.RenameThingAsync(thing.Id, newName))
            throw new CommandRefusedException($"'{target}' was not found.");

        _writer.WriteLine($"Renamed {target} to {newName}.");
    }

    private const string Usage = """
        Usage: rename <thing> <new-name>
          Renames a Thing in place, keeping its Id and all edges. The new name may contain spaces.
        """;
}
