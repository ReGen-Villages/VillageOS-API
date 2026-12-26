using System.Text.Json;

namespace vos.Taproot;

// Accounts, administered through the same route the platform's Accounts page uses, so the
// command line and the console say the same things and refuse the same things. Accounts and models
// are named, not identified: a model's name is the rest of the line, spaces and all, because that is
// how a person knows it. A password is prompted for rather than taken from the line, where it would
// stay in the shell's history.
public class UserCommandHandler
{
    private readonly TextWriter _writer;
    private readonly TextReader _reader;
    private readonly string _arg;
    private readonly MyceliumClient _mycelium;

    public UserCommandHandler(string arg, TextReader reader, TextWriter writer, MyceliumClient mycelium)
    {
        _arg = arg;
        _reader = reader;
        _writer = writer;
        _mycelium = mycelium;
    }

    public async Task ExecuteAsync()
    {
        var tok = _arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tok.Length == 0)
            throw new CommandRefusedException(Usage);

        switch (tok[0])
        {
            case "list":
                await ListAsync();
                break;
            case "active":
                await ActiveAsync();
                break;
            case "create" when tok.Length >= 3:
                await CreateAsync(tok[1], tok[2], RestOfTheLine(tok, 3));
                break;
            case "create":
                throw new CommandRefusedException("Usage: user create <username> <role> [<model name>]");
            case "grant" or "revoke" when tok.Length >= 3:
                await SayAsync(new { view = tok[0], record = tok[1], model = RestOfTheLine(tok, 2) });
                break;
            case "grant" or "revoke":
                throw new CommandRefusedException($"Usage: user {tok[0]} <username> <model name>");
            case "role" when tok.Length >= 3:
                await SayAsync(new { view = "change-role", record = tok[1], role = tok[2] });
                break;
            case "role":
                throw new CommandRefusedException("Usage: user role <username> <admin|editor|viewer>");
            case "reset-password" when tok.Length >= 2:
                await SayAsync(new { view = "reset-password", record = tok[1], password = Prompt("New password: ") });
                break;
            case "reset-password":
                throw new CommandRefusedException("Usage: user reset-password <username>");
            case "delete" when tok.Length >= 2:
                await SayAsync(new { view = "delete", record = tok[1] });
                break;
            case "delete":
                throw new CommandRefusedException("Usage: user delete <username>");
            case "change-password" when tok.Length >= 2:
                await ChangePasswordAsync(tok[1]);
                break;
            default:
                throw new CommandRefusedException(Usage);
        }
    }

    private async Task ListAsync()
    {
        var accounts = await _mycelium.AdministerAccountsAsync(new { view = "accounts" });
        var rows = accounts.EnumerateArray().ToList();
        if (rows.Count == 0)
        {
            _writer.WriteLine("No accounts.");
            return;
        }

        _writer.WriteLine($"{"Account",-20} {"Role",-8} {"May enter",-40} {"Password",-28} Created");
        foreach (var row in rows)
        {
            _writer.WriteLine(
                $"{Text(row, "name"),-20} {Text(row, "role"),-8} {Worded(Text(row, "models")),-40} {Worded(Text(row, "password")),-28} {Text(row, "created")}");
        }
    }

    private static string Worded(string cell) => cell switch
    {
        "everyModel" => "every model",
        "mustChangeAtNextSignIn" => "must change at next sign-in",
        _ => cell,
    };

    private async Task ActiveAsync()
    {
        var answer = await _mycelium.AdministerAccountsAsync(new { view = "active-accounts" });
        var count = answer.GetProperty("count").GetInt32();
        if (count == 0)
        {
            _writer.WriteLine("No account is active: none has a request open or made one in the last five minutes.");
            return;
        }

        _writer.WriteLine($"{count} {(count == 1 ? "account" : "accounts")} active: a request open now, or one in the last five minutes.");
        _writer.WriteLine($"{"Account",-20} {"Last seen",-22} State");
        foreach (var row in answer.GetProperty("accounts").EnumerateArray())
            _writer.WriteLine($"{Text(row, "name"),-20} {Text(row, "lastSeen"),-22} {Text(row, "state")}");
    }

    private async Task CreateAsync(string username, string role, string? modelName)
    {
        var password = Prompt("First password: ");
        await SayAsync(modelName is null
            ? new { view = "create", username, password, role }
            : new { view = "create", username, password, role, models = new[] { modelName } });
    }

    private async Task SayAsync(object act)
    {
        var answer = await _mycelium.AdministerAccountsAsync(act);
        _writer.WriteLine(Text(answer, "said"));
    }

    private string Prompt(string question)
    {
        _writer.Write(question);
        return _reader.ReadLine() ?? "";
    }

    private static string? RestOfTheLine(string[] tok, int from) =>
        tok.Length > from ? string.Join(" ", tok.Skip(from)) : null;

    private static string Text(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) ? value.ToString() : "";

    private async Task ChangePasswordAsync(string userId)
    {
        if (!Guid.TryParse(userId, out var id))
            throw new CommandRefusedException("Usage: user change-password <user-guid>");

        var currentPassword = Prompt("Current password: ");
        var newPassword = Prompt("New password: ");

        await _mycelium.ChangePasswordAsync(id, currentPassword, newPassword);
        _writer.WriteLine("Password changed.");
    }

    private const string Usage = """
        Usage:
          user list                                  - Every account, its role and the models it may enter
          user active                                - How many accounts are active now, and which
          user create <username> <role> [<model name>] - Add an account; prompts for its first password
          user grant <username> <model name>         - Let an account enter a model
          user revoke <username> <model name>        - Take a model off an account
          user role <username> <admin|editor|viewer> - Change an account's role
          user reset-password <username>             - Set a password the person must then change
          user delete <username>                     - Remove an account
          user change-password <user-guid>           - Change your own password
        """;
}
