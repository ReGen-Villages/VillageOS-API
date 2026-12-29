using System.Text.RegularExpressions;

namespace vos.Taproot;

// A command line as it is reported to the broker and on to the people the model names. Passwords are
// prompted for rather than typed, but a person can still type a key or a token as an option or as a
// property's value, and a message sent to a phone must never carry one.
public static class ReportedCommandLine
{
    public const string Mask = "****";

    private static readonly Regex SensitiveName = new("password|secret|token|key", RegexOptions.IgnoreCase);

    private static readonly Regex NamedValue = new("^(?<name>-{0,2}[^=\\s]+)=.+$");

    public static string For(string input)
    {
        var words = CommandWords.Read(input).ToList();
        var secretFrom = FirstWordOfASecretValue(words);
        var reported = words.TakeWhile(word => word != secretFrom).Select(Reported).ToList();
        if (reported.Count < words.Count) reported.Add(Mask);

        return string.Join(' ', reported);
    }

    private static CommandWord? FirstWordOfASecretValue(IEnumerable<CommandWord> typed)
    {
        CommandWord[] words = [.. typed.Where(word => !OutputOptions.IsOne(word))];
        return words switch
        {
            [var verb, _, var property, var value, ..]
                when Begins(verb, "set") && SensitiveName.IsMatch(property.Text) => value,
            [var verb, var noun, _, var property, _, var value, ..]
                when Begins(verb, "create") && (Begins(noun, "property") || Begins(noun, "rel-property"))
                                            && SensitiveName.IsMatch(property.Text) => value,
            _ => null,
        };
    }

    private static bool Begins(CommandWord word, string name) => word.Text.StartsWith(name, StringComparison.OrdinalIgnoreCase);

    // Text after a mark that is never closed is one word to its end, so what it holds cannot be told apart.
    private static string Reported(CommandWord word) => word.IsClosed ? WithoutNamedSecrets(word.AsTyped) : Mask;

    private static string WithoutNamedSecrets(string word)
    {
        if (NamedValue.Match(word) is { Success: true } named && SensitiveName.IsMatch(named.Groups["name"].Value))
            return $"{named.Groups["name"].Value}={Mask}";

        return word.Contains(' ') ? string.Join(' ', word.Split(' ').Select(WithoutNamedSecrets)) : word;
    }
}
